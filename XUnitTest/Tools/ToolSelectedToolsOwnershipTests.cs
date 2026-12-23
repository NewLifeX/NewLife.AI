#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using NewLife;
using NewLife.AI.Clients;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>按需装载工具时的请求隔离：请求内快照可写，调用方集合与并发请求不受影响</summary>
[DisplayName("工具选择集合所有权测试")]
public class ToolSelectedToolsOwnershipTests
{
    private sealed class ScriptedClient : IChatClient
    {
        private readonly Queue<IChatResponse> _responses = new();

        public List<List<String>> ToolSnapshots { get; } = [];

        public void Enqueue(IChatResponse response) => _responses.Enqueue(response);

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            ToolSnapshots.Add(request.Tools?.Select(t => t.Function?.Name ?? "").ToList() ?? []);
            return Task.FromResult(_responses.Dequeue());
        }

        public IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public void Dispose() { }
    }

    private sealed class ConcurrentClient : IChatClient
    {
        private readonly Object _lock = new();
        private readonly Dictionary<String, Int32> _counts = new(StringComparer.Ordinal);

        public List<(String Marker, List<String> Tools)> Snapshots { get; } = [];

        public TaskCompletionSource<Boolean> ASecondRequestSeen { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            var marker = request.Messages?.FirstOrDefault(m => m.Role.EqualIgnoreCase("user"))?.Content as String ?? "";
            Int32 count;
            lock (_lock)
            {
                _counts.TryGetValue(marker, out count);
                count++;
                _counts[marker] = count;
                Snapshots.Add((marker, request.Tools?.Select(t => t.Function?.Name ?? "").ToList() ?? []));
            }

            if (marker == "A")
            {
                if (count == 1) return LoaderRound("beta");
                if (count == 2)
                {
                    ASecondRequestSeen.TrySetResult(true);
                    await Task.Delay(20, cancellationToken).ConfigureAwait(false);
                    return ToolRound("b1", "beta", "{}");
                }
                return Final("A done");
            }

            return Final("B done");
        }

        public IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public void Dispose() { }
    }

    private sealed class RecordingProvider : IToolProvider
    {
        private readonly Object _lock = new();
        private readonly List<String> _calls = [];

        public List<ChatTool> Tools { get; } = [];

        public IReadOnlyList<String> Calls
        {
            get
            {
                lock (_lock) return _calls.ToArray();
            }
        }

        public IList<ChatTool> GetTools(ISet<String>? filterNames = null)
            => filterNames == null ? Tools.ToList() : Tools.Where(t => filterNames.Contains(t.Function?.Name ?? "")).ToList();

        public Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
        {
            lock (_lock) _calls.Add(toolName);
            return Task.FromResult<IToolResult>(new ToolResult($"{toolName}-ok"));
        }
    }

    private sealed class ReadOnlyStringSet : ISet<String>
    {
        private readonly HashSet<String> _inner;

        public ReadOnlyStringSet(params String[] values) => _inner = new HashSet<String>(values, StringComparer.OrdinalIgnoreCase);

        public Int32 Count => _inner.Count;

        public Boolean IsReadOnly => true;

        public Boolean Add(String item) => throw new NotSupportedException();

        public void ExceptWith(IEnumerable<String> other) => throw new NotSupportedException();

        public void IntersectWith(IEnumerable<String> other) => throw new NotSupportedException();

        public Boolean IsProperSubsetOf(IEnumerable<String> other) => _inner.IsProperSubsetOf(other);

        public Boolean IsProperSupersetOf(IEnumerable<String> other) => _inner.IsProperSupersetOf(other);

        public Boolean IsSubsetOf(IEnumerable<String> other) => _inner.IsSubsetOf(other);

        public Boolean IsSupersetOf(IEnumerable<String> other) => _inner.IsSupersetOf(other);

        public Boolean Overlaps(IEnumerable<String> other) => _inner.Overlaps(other);

        public Boolean SetEquals(IEnumerable<String> other) => _inner.SetEquals(other);

        public void SymmetricExceptWith(IEnumerable<String> other) => throw new NotSupportedException();

        public void UnionWith(IEnumerable<String> other) => throw new NotSupportedException();

        void ICollection<String>.Add(String item) => throw new NotSupportedException();

        public void Clear() => throw new NotSupportedException();

        public Boolean Contains(String item) => _inner.Contains(item);

        public void CopyTo(String[] array, Int32 arrayIndex) => _inner.CopyTo(array, arrayIndex);

        public Boolean Remove(String item) => throw new NotSupportedException();

        public IEnumerator<String> GetEnumerator() => _inner.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private static ChatTool Tool(String name) => new()
    {
        Type = "function",
        Function = new FunctionDefinition
        {
            Name = name,
            Description = $"{name} tool",
            Parameters = new Dictionary<String, Object> { ["type"] = "object" },
        },
    };

    private static ChatResponse LoaderRound(String name) => ToolRound("c1", ToolDefinitionProvider.ToolName, "{\"names\":[\"" + name + "\"]}");

    private static ChatResponse ToolRound(String id, String name, String arguments)
    {
        var response = new ChatResponse { Object = "chat.completion" };
        var choice = response.Add(null, null, FinishReason.ToolCalls);
        choice.Message = new ChatMessage
        {
            Role = "assistant",
            ToolCalls =
            [
                new ToolCall
                {
                    Id = id,
                    Type = "function",
                    Function = new FunctionCall { Name = name, Arguments = arguments },
                }
            ],
        };
        return response;
    }

    private static ChatResponse Final(String text)
    {
        var response = new ChatResponse { Object = "chat.completion" };
        response.Add(text, null, FinishReason.Stop);
        return response;
    }

    private static ChatRequest NewRequest(String text = "测试") => new()
    {
        Model = "test",
        Messages = [new ChatMessage { Role = "user", Content = text }],
    };

    [Fact]
    [DisplayName("同一 client 与同一集合连续两次请求：A 装载 beta 不改调用方集合，B 首轮不含 beta")]
    public async Task SequentialRequests_LoadDoesNotMutateCallerSetOrLeakToNextRequest()
    {
        var inner = new ScriptedClient();
        inner.Enqueue(LoaderRound("beta"));
        inner.Enqueue(ToolRound("b1", "beta", "{}"));
        inner.Enqueue(Final("A done"));
        inner.Enqueue(Final("B done"));
        var provider = new RecordingProvider();
        provider.Tools.Add(Tool("beta"));
        var selected = new HashSet<String>(StringComparer.OrdinalIgnoreCase) { ToolDefinitionProvider.ToolName };

        using var client = new ToolChatClient(inner, provider, new ToolDefinitionProvider()) { SelectedTools = selected };
        var first = await client.GetResponseAsync(NewRequest("A"));
        var second = await client.GetResponseAsync(NewRequest("B"));

        Assert.Equal("A done", first.Text);
        Assert.Equal("B done", second.Text);
        Assert.Equal(["beta"], provider.Calls.ToArray());
        Assert.Equal([ToolDefinitionProvider.ToolName], selected.ToArray());
        // 调用方入参不变，但运行结果必须带着本次装载后的工具选择，宿主才能保存并在审批恢复时原样带回。
        var runTools = ((ChatResponse)first).ToolRun!.SelectedTools;
        Assert.NotNull(runTools);
        Assert.Contains("beta", runTools);
        Assert.Contains(ToolDefinitionProvider.ToolName, runTools);
        Assert.Equal(4, inner.ToolSnapshots.Count);
        Assert.Equal([ToolDefinitionProvider.ToolName], inner.ToolSnapshots[0]);
        Assert.Contains("beta", inner.ToolSnapshots[1]);
        Assert.Equal([ToolDefinitionProvider.ToolName], inner.ToolSnapshots[3]);
    }

    [Fact]
    [DisplayName("同一 client 与同一集合并发 A/B：无集合异常、不互相追加 beta")]
    public async Task ConcurrentRequests_UsingSharedClientAndSet_DoNotInterfere()
    {
        var inner = new ConcurrentClient();
        var provider = new RecordingProvider();
        provider.Tools.Add(Tool("beta"));
        var selected = new HashSet<String>(StringComparer.OrdinalIgnoreCase) { ToolDefinitionProvider.ToolName };
        using var client = new ToolChatClient(inner, provider, new ToolDefinitionProvider()) { SelectedTools = selected };

        var firstTask = client.GetResponseAsync(NewRequest("A"));
        await inner.ASecondRequestSeen.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var secondTask = client.GetResponseAsync(NewRequest("B"));
        var responses = await Task.WhenAll(firstTask, secondTask);

        Assert.Equal("A done", responses[0].Text);
        Assert.Equal("B done", responses[1].Text);
        Assert.Equal(["beta"], provider.Calls.ToArray());
        Assert.Equal([ToolDefinitionProvider.ToolName], selected.ToArray());
        var bRequests = inner.Snapshots.Where(s => s.Marker == "B").ToList();
        Assert.Single(bRequests);
        Assert.Equal([ToolDefinitionProvider.ToolName], bRequests[0].Tools.ToArray());
        Assert.Equal(3, inner.Snapshots.Count(s => s.Marker == "A"));
    }

    [Fact]
    [DisplayName("只读 ISet 可作为 SelectedTools：快照可写，装载后可直接调用目标工具")]
    public async Task ReadOnlySet_CanBeUsed()
    {
        var inner = new ScriptedClient();
        inner.Enqueue(LoaderRound("beta"));
        inner.Enqueue(ToolRound("b1", "beta", "{}"));
        inner.Enqueue(Final("done"));
        var provider = new RecordingProvider();
        provider.Tools.Add(Tool("beta"));
        var selected = new ReadOnlyStringSet(ToolDefinitionProvider.ToolName);

        using var client = new ToolChatClient(inner, provider, new ToolDefinitionProvider()) { SelectedTools = selected };
        var response = await client.GetResponseAsync(NewRequest());

        Assert.Equal("done", response.Text);
        Assert.Equal(["beta"], provider.Calls.ToArray());
        Assert.Equal(1, selected.Count);
        Assert.True(selected.Contains(ToolDefinitionProvider.ToolName));
        Assert.False(selected.Contains("beta"));
    }

    [Fact]
    [DisplayName("全量模式（SelectedTools=null）的运行结果仍为 null，不能误当空集合收窄")]
    public async Task FullToolSet_RunResultKeepsNullSemantics()
    {
        var inner = new ScriptedClient();
        inner.Enqueue(Final("done"));
        var provider = new RecordingProvider();
        provider.Tools.Add(Tool("beta"));
        using var client = new ToolChatClient(inner, provider) { SelectedTools = null };

        var response = await client.GetResponseAsync(NewRequest());

        Assert.Equal("done", response.Text);
        Assert.Null(((ChatResponse)response).ToolRun!.SelectedTools);
    }
}
