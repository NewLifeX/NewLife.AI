#nullable enable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>工具循环逐步刷新测试：模型发现新工具后下一步追加或回退完整工具表，同名定义变化必须重建基线。</summary>
[DisplayName("工具循环逐步刷新工具表")]
public class ToolSetUpdateLoopTests
{
    [Fact]
    [DisplayName("非流式：仅追加声明下，新发现工具放到末尾，旧工具前缀顺序不变")]
    public async Task NonStream_SelectedToolsExpand_AdditionOnly_Appends()
    {
        var inner = new ScriptedClient();
        inner.Enqueue(ToolRound("beta"));
        inner.Enqueue(Final("done"));
        var provider = new DynamicProvider();
        provider.Tools.Add(Tool("beta"));
        provider.Tools.Add(Tool("alpha"));
        using var client = new ToolChatClient(inner, provider)
        {
            SelectedTools = new HashSet<String>(StringComparer.OrdinalIgnoreCase) { "alpha" },
        };
        var request = NewRequest(new ChatRequestCapabilities { ToolAdditionOnly = true });

        var response = await client.GetResponseAsync(request);

        Assert.Equal("done", response.Text);
        Assert.Equal(2, inner.Requests.Count);
        Assert.Equal(["alpha"], Names(inner.Requests[0].Tools));
        Assert.Equal(["alpha", "beta"], Names(inner.Requests[1].Tools));
        var update = Assert.IsType<ToolSetUpdate>(inner.Requests[1][ChatContextKeys.ToolSetUpdate]);
        Assert.Equal(ToolSetChange.Append, update.Change);
        Assert.Equal(ChatToolUpdateMode.AdditionOnly, update.EffectiveMode);
        Assert.Equal(["beta"], provider.Calls);
    }

    [Fact]
    [DisplayName("非流式：全量模式下新发现工具按提供者当前顺序重建")]
    public async Task NonStream_SelectedToolsExpand_FullList_ResetsToProviderOrder()
    {
        var inner = new ScriptedClient();
        inner.Enqueue(ToolRound("beta"));
        inner.Enqueue(Final("done"));
        var provider = new DynamicProvider();
        provider.Tools.Add(Tool("beta"));
        provider.Tools.Add(Tool("alpha"));
        using var client = new ToolChatClient(inner, provider)
        {
            SelectedTools = new HashSet<String>(StringComparer.OrdinalIgnoreCase) { "alpha" },
        };

        var response = await client.GetResponseAsync(NewRequest());

        Assert.Equal("done", response.Text);
        Assert.Equal(["alpha"], Names(inner.Requests[0].Tools));
        Assert.Equal(["beta", "alpha"], Names(inner.Requests[1].Tools));
        var update = Assert.IsType<ToolSetUpdate>(inner.Requests[1][ChatContextKeys.ToolSetUpdate]);
        Assert.Equal(ToolSetChange.Reset, update.Change);
        Assert.Equal(ChatToolUpdateMode.FullList, update.EffectiveMode);
    }

    [Fact]
    [DisplayName("非流式：同名工具定义变化时即使声明仅追加也必须回退完整工具表")]
    public async Task NonStream_ToolDefinitionChanged_AdditionOnly_Resets()
    {
        var inner = new ScriptedClient();
        inner.Enqueue(ToolRound("alpha"));
        inner.Enqueue(Final("done"));
        var provider = new DynamicProvider();
        provider.Tools.Add(Tool("alpha", "v1"));
        provider.OnCall = name =>
        {
            if (name == "alpha") provider.Tools[0] = Tool("alpha", "v2");
        };
        using var client = new ToolChatClient(inner, provider)
        {
            SelectedTools = new HashSet<String>(StringComparer.OrdinalIgnoreCase) { "alpha" },
        };
        var request = NewRequest(new ChatRequestCapabilities { ToolAdditionOnly = true });

        var response = await client.GetResponseAsync(request);

        Assert.Equal("done", response.Text);
        Assert.Equal("v1", inner.Requests[0].Tools![0].Function!.Description);
        Assert.Equal("v2", inner.Requests[1].Tools![0].Function!.Description);
        var update = Assert.IsType<ToolSetUpdate>(inner.Requests[1][ChatContextKeys.ToolSetUpdate]);
        Assert.Equal(ToolSetChange.Reset, update.Change);
        Assert.Equal(["alpha"], update.Changed);
    }

    [Fact]
    [DisplayName("流式：模型发现新工具后下一步同样仅追加，旧工具在前")]
    public async Task Stream_SelectedToolsExpand_AdditionOnly_Appends()
    {
        var inner = new ScriptedStreamClient();
        inner.Enqueue(StreamToolRound("beta"));
        inner.Enqueue(StreamFinal("done"));
        var provider = new DynamicProvider();
        provider.Tools.Add(Tool("beta"));
        provider.Tools.Add(Tool("alpha"));
        using var client = new ToolChatClient(inner, provider)
        {
            SelectedTools = new HashSet<String>(StringComparer.OrdinalIgnoreCase) { "alpha" },
        };
        var request = NewRequest(new ChatRequestCapabilities { ToolAdditionOnly = true });

        var chunks = new List<IChatResponse>();
        await foreach (var chunk in client.GetStreamingResponseAsync(request))
            chunks.Add(chunk);

        Assert.Equal(2, inner.Requests.Count);
        Assert.Equal(["alpha"], Names(inner.Requests[0].Tools));
        Assert.Equal(["alpha", "beta"], Names(inner.Requests[1].Tools));
        var update = Assert.IsType<ToolSetUpdate>(inner.Requests[1][ChatContextKeys.ToolSetUpdate]);
        Assert.Equal(ToolSetChange.Append, update.Change);
        Assert.Equal(["beta"], provider.Calls);
    }

    private static ChatTool Tool(String name, String description = "d")
        => new()
        {
            Type = "function",
            Function = new FunctionDefinition { Name = name, Description = description },
        };

    private static String[] Names(IList<ChatTool>? tools) => tools == null ? [] : tools.Select(t => t.Function!.Name).ToArray();

    private static ChatRequest NewRequest(ChatRequestCapabilities? capabilities = null)
        => new()
        {
            Model = "test",
            Messages = [new ChatMessage { Role = "user", Content = "测试" }],
            Capabilities = capabilities,
        };

    private static ChatResponse ToolRound(String toolName)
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
                    Id = "c1",
                    Type = "function",
                    Function = new FunctionCall { Name = toolName, Arguments = "{}" },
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

    private static ChatResponse StreamToolRound(String toolName)
    {
        var response = new ChatResponse { Object = "chat.completion.chunk" };
        response.AddToolCallDelta("c1", toolName, "{}", FinishReason.ToolCalls);
        return response;
    }

    private static ChatResponse StreamFinal(String text)
    {
        var response = new ChatResponse { Object = "chat.completion.chunk" };
        response.AddDelta(text, null, FinishReason.Stop);
        return response;
    }

    private sealed class DynamicProvider : IToolProvider
    {
        public List<ChatTool> Tools { get; } = [];
        public List<String> Calls { get; } = [];
        public Action<String>? OnCall { get; set; }

        public IList<ChatTool> GetTools(ISet<String>? filterNames = null)
            => filterNames == null ? Tools.ToList() : Tools.Where(t => filterNames.Contains(t.Function!.Name)).ToList();

        public Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
        {
            Calls.Add(toolName);
            OnCall?.Invoke(toolName);
            return Task.FromResult<IToolResult>(new ToolResult("ok"));
        }
    }

    private sealed class ScriptedClient : IChatClient
    {
        private readonly Queue<IChatResponse> _responses = new();
        public List<IChatRequest> Requests { get; } = [];

        public void Enqueue(IChatResponse response) => _responses.Enqueue(response);

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            return Task.FromResult(_responses.Dequeue());
        }

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            yield return _responses.Dequeue();
            await Task.CompletedTask;
        }

        public void Dispose() { }
    }

    private sealed class ScriptedStreamClient : IChatClient
    {
        private readonly Queue<IChatResponse> _responses = new();
        public List<IChatRequest> Requests { get; } = [];

        public void Enqueue(IChatResponse response) => _responses.Enqueue(response);

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            yield return _responses.Dequeue();
            await Task.CompletedTask;
        }

        public void Dispose() { }
    }
}
