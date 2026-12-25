#nullable enable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Agents;
using NewLife.AI.Clients;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using NewLife.Serialization;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>按需装载工具定义：装载只改变下一步工具表，目标工具始终走正常直接调用</summary>
[DisplayName("按需装载工具定义")]
public class ToolDefinitionLoaderTests
{
    [Fact]
    [DisplayName("装载工具只由筛选集合点名，未选中和全量请求都不暴露")]
    public async Task Provider_IsOptInOnly()
    {
        var inner = new ScriptedClient();
        inner.Enqueue(Final("done"));
        var provider = new RecordingProvider();
        provider.Tools.Add(Tool("alpha"));
        var loader = new ToolDefinitionProvider();

        using var client = new ToolChatClient(inner, provider, loader);
        var response = await client.GetResponseAsync(NewRequest());

        Assert.Equal("done", response.Text);
        Assert.Equal(["alpha"], Names(inner.ToolSnapshots[0]));
        Assert.Empty(loader.GetTools());
        Assert.Empty(loader.GetTools(new HashSet<String>(StringComparer.OrdinalIgnoreCase) { "alpha" }));
        var definition = Assert.Single(loader.GetTools(new HashSet<String>(StringComparer.OrdinalIgnoreCase) { ToolDefinitionProvider.ToolName }));
        Assert.Equal(ToolDefinitionProvider.ToolName, definition.Function?.Name);
        Assert.Contains("\"names\"", definition.Function?.Parameters?.ToJson());
    }

    [Fact]
    [DisplayName("装载目标定义后下一步直接调用：装载阶段不执行目标，定义含完整参数")]
    public async Task Load_OnlyPublishesDefinition_ThenDirectCallExecutes()
    {
        var inner = new ScriptedClient();
        inner.Enqueue(LoaderRound("beta"));
        inner.Enqueue(ToolRound(("b1", "beta", "{\"value\":7}")));
        inner.Enqueue(Final("done"));
        var provider = new RecordingProvider();
        provider.Tools.Add(Tool("beta", "beta-ok", "value"));
        var callCountsAtRequest = new List<Int32>();
        inner.OnRequest = () => callCountsAtRequest.Add(provider.Calls.Count);

        using var client = new ToolChatClient(inner, provider, new ToolDefinitionProvider())
        {
            SelectedTools = SelectedWithLoader(),
        };
        var response = await client.GetResponseAsync(NewRequest());

        Assert.Equal("done", response.Text);
        Assert.Equal([0, 0, 1], callCountsAtRequest);
        Assert.Equal(3, inner.ToolSnapshots.Count);
        Assert.Equal(["load_tool_definitions"], Names(inner.ToolSnapshots[0]));
        Assert.Equal(["load_tool_definitions", "beta"], Names(inner.ToolSnapshots[1]));
        var loaded = Assert.Single(inner.ToolSnapshots[1]!, t => t.Function?.Name == "beta");
        Assert.Contains("\"value\"", loaded.Function?.Parameters?.ToJson());

        var loaderResult = Assert.Single(
            inner.MessageSnapshots[1].Where(m => m.Role == "tool" && m.ToolCallId == "c1"),
            m => (m.Content as String)?.Contains("availableNextStep") == true);
        var parsed = JsonParser.Decode(loaderResult.Content as String ?? "")!;
        Assert.Equal(["beta"], JsonStrings(parsed, "availableNextStep"));
        Assert.DoesNotContain("beta-ok", loaderResult.Content as String ?? "");

        var call = Assert.Single(provider.Calls);
        Assert.Equal("beta", call.ToolName);
        Assert.Contains("\"value\":7", call.Arguments);
    }

    [Fact]
    [DisplayName("装载多个工具后可在下一轮并行直接调用")]
    public async Task LoadedTools_CanBeCalledDirectlyInParallel()
    {
        var inner = new ScriptedClient();
        inner.Enqueue(LoaderRound("beta", "gamma"));
        inner.Enqueue(ToolRound(("b1", "beta", "{}"), ("g1", "gamma", "{}")));
        inner.Enqueue(Final("done"));
        var provider = new RecordingProvider();
        provider.Tools.Add(Tool("beta"));
        provider.Tools.Add(Tool("gamma"));

        using var client = new ToolChatClient(inner, provider, new ToolDefinitionProvider())
        {
            SelectedTools = SelectedWithLoader(),
        };
        var response = await client.GetResponseAsync(NewRequest());

        Assert.Equal("done", response.Text);
        Assert.Contains("beta", Names(inner.ToolSnapshots[1]));
        Assert.Contains("gamma", Names(inner.ToolSnapshots[1]));
        Assert.Equal(["beta", "gamma"], provider.Calls.Select(c => c.ToolName).OrderBy(n => n).ToArray());
    }

    [Fact]
    [DisplayName("未经装载的注册工具直接调用被拒绝，不执行也不出现在下一步")]
    public async Task UnloadedRegisteredTool_IsRejectedWithoutExecution()
    {
        var inner = new ScriptedClient();
        inner.Enqueue(ToolRound(("b1", "beta", "{}")));
        inner.Enqueue(Final("done"));
        var provider = new RecordingProvider();
        provider.Tools.Add(Tool("beta"));

        using var client = new ToolChatClient(inner, provider, new ToolDefinitionProvider())
        {
            SelectedTools = SelectedWithLoader(),
        };
        var response = await client.GetResponseAsync(NewRequest());

        Assert.Equal("done", response.Text);
        Assert.Empty(provider.Calls);
        Assert.Equal(["load_tool_definitions"], Names(inner.ToolSnapshots[0]));
        Assert.Equal(["load_tool_definitions"], Names(inner.ToolSnapshots[1]));
        var result = Assert.Single(inner.MessageSnapshots[1].Where(m => m.Role == "tool" && m.ToolCallId == "b1"));
        var content = result.Content as String ?? "";
        Assert.Contains("TOOL_NOT_AVAILABLE", content);
        // 错误必须携带可执行的装载方式，模型才能自行纠正，而不是直接放弃
        Assert.Contains("suggested_fix", content);
        Assert.Contains("load_tool_definitions", content);
    }

    [Fact]
    [DisplayName("未装载失败后按指引装载，下一步同参调用可正常执行")]
    public async Task LoadedAfterUnavailableFailure_SameArguments_Executes()
    {
        var inner = new ScriptedClient();
        inner.Enqueue(ToolRound(("b1", "beta", "{\"value\":7}")));
        inner.Enqueue(LoaderRound("beta"));
        inner.Enqueue(ToolRound(("b2", "beta", "{\"value\":7}")));
        inner.Enqueue(Final("done"));
        var provider = new RecordingProvider();
        provider.Tools.Add(Tool("beta", "beta-ok", "value"));

        using var client = new ToolChatClient(inner, provider, new ToolDefinitionProvider())
        {
            SelectedTools = SelectedWithLoader(),
        };
        var response = await client.GetResponseAsync(NewRequest());

        Assert.Equal("done", response.Text);
        Assert.Equal(4, inner.ToolSnapshots.Count);
        // 首次未装载只是可用性错误，不是参数或执行失败；装载后的同参调用必须真实执行，不能被同参失败缓存拦截
        var call = Assert.Single(provider.Calls);
        Assert.Equal("beta", call.ToolName);
        Assert.Equal("{\"value\":7}", call.Arguments);
    }

    [Fact]
    [DisplayName("未装载工具且本轮只有 search_resources 时，错误给出 search_resources 装载指引")]
    public async Task UnloadedTool_ErrorSuggestsContextAwareSearch()
    {
        var provider = new RecordingProvider();
        provider.Tools.Add(Tool("build_doc", "build-doc-ok", "title"));
        var search = new RecordingProvider();
        search.Tools.Add(Tool("search_resources", "search-ok"));
        var executor = new ToolExecutor();

        var result = await executor.ExecuteAsync(new ToolExecutionRequest
        {
            ToolName = "build_doc",
            ArgumentsJson = "{}",
            Providers = [search, provider],
            ToolMap = new Dictionary<String, IToolProvider>(StringComparer.OrdinalIgnoreCase)
            {
                ["search_resources"] = search,
            },
        });

        Assert.True(result.IsError);
        Assert.Empty(provider.Calls);
        Assert.Empty(search.Calls);
        var content = ToolResultProjection.ProjectLlm(result, "build_doc");
        Assert.Contains("TOOL_NOT_AVAILABLE", content);
        Assert.Contains("suggested_fix", content);
        Assert.Contains("search_resources", content);
        Assert.Contains("type=\\\"tool\\\"", content);
        Assert.Contains("detail=\\\"full\\\"", content);
        Assert.DoesNotContain("load_tool_definitions", content);
    }

    [Fact]
    [DisplayName("未注册的未知工具不会被当成客户端工具透传，也没有执行")]
    public async Task UnknownUndeclaredTool_IsRejectedNotPassedThrough()
    {
        var inner = new ScriptedClient();
        inner.Enqueue(ToolRound(("x1", "unknown_tool", "{}")));
        inner.Enqueue(Final("done"));
        var provider = new RecordingProvider();
        provider.Tools.Add(Tool("beta"));

        using var client = new ToolChatClient(inner, provider, new ToolDefinitionProvider())
        {
            SelectedTools = SelectedWithLoader(),
        };
        var response = Assert.IsType<ChatResponse>(await client.GetResponseAsync(NewRequest()));

        Assert.Equal("done", response.Text);
        Assert.Equal(ToolLoopStopReason.Completed, response.ToolRun!.StopReason);
        Assert.Empty(provider.Calls);
        Assert.Equal(["load_tool_definitions"], Names(inner.ToolSnapshots[0]));
        var result = Assert.Single(inner.MessageSnapshots[1].Where(m => m.Role == "tool" && m.ToolCallId == "x1"));
        Assert.Contains("TOOL_NOT_AVAILABLE", result.Content as String ?? "");
    }

    [Fact]
    [DisplayName("装载去重并解析别名；已可见、隐藏和未知名称不进入待装载集合")]
    public async Task Loader_NormalizesAndRejectsNames()
    {
        var registry = new ToolRegistry();
        foreach (var name in new[] { "alpha", "beta", "secret" })
            registry.AddTool(name, static (_, _, _) => Task.FromResult("ok"), name);
        registry.AddToolAlias("old_beta", "beta");

        var selected = new HashSet<String>(StringComparer.OrdinalIgnoreCase) { "alpha", ToolDefinitionProvider.ToolName };
        var requests = new ToolDefinitionRequests(selected, name => ToolNameHelper.Resolve(name, [registry]));
        requests.Update(["alpha", "beta", "secret", "old_beta", ToolDefinitionProvider.ToolName], ["secret"]);
        var loader = new ToolDefinitionProvider();
        var context = new ToolCallContext { DefinitionRequests = requests };
        var arguments = new { names = new[] { "beta", "old_beta", "beta", "alpha", "secret", "missing", " " } }.ToJson();

        Assert.False(context.RequestToolDefinition("alpha"));
        Assert.False(context.RequestToolDefinition("secret"));
        Assert.True(context.RequestToolDefinition("beta"));
        Assert.True(context.RequestToolDefinition("beta"));
        var first = await loader.CallToolAsync(ToolDefinitionProvider.ToolName, arguments, context);
        await loader.CallToolAsync(ToolDefinitionProvider.ToolName, arguments, context);
        var parsed = JsonParser.Decode(ToolResultProjection.ProjectLlm(first, ToolDefinitionProvider.ToolName))!;

        Assert.Equal(["beta"], JsonStrings(parsed, "availableNextStep"));
        Assert.Equal(["alpha"], JsonStrings(parsed, "alreadyAvailable"));
        Assert.Equal(["secret", "missing"], JsonStrings(parsed, "unavailable"));
        Assert.Equal(["beta"], requests.Drain());
        Assert.Empty(requests.Drain());
        Assert.False(requests.IsAvailable("secret"));
        Assert.Equal("beta", requests.Resolve("old_beta"));

        var noLoop = await loader.CallToolAsync(ToolDefinitionProvider.ToolName, arguments);
        Assert.Contains("only be loaded during a tool loop", ToolResultProjection.ProjectLlm(noLoop, ToolDefinitionProvider.ToolName));
    }

    [Fact]
    [DisplayName("装载后的写工具按真实名称审批，批准后直接恢复执行")]
    public async Task LoadedWriteTool_RecordsActualTargetAndResumes()
    {
        var inner = new ScriptedClient();
        inner.Enqueue(LoaderRound("write_file"));
        inner.Enqueue(ToolRound(("w1", "write_file", "{\"path\":\"a.txt\"}")));
        inner.Enqueue(Final("done"));
        var provider = new RecordingProvider();
        provider.Tools.Add(Tool("write_file"));
        var approval = new RecordingDeferredApprovalProvider(name => name == "write_file" ? ToolApprovalTier.Ask : ToolApprovalTier.Allow);
        var loader = new ToolDefinitionProvider();

        using var first = new ToolChatClient(inner, provider, loader)
        {
            SelectedTools = SelectedWithLoader(),
            ApprovalProvider = approval,
            DeferApprovals = true,
        };
        var firstRun = Assert.IsType<ChatResponse>(await first.GetResponseAsync(NewRequest())).ToolRun!;

        Assert.Equal(ToolLoopStopReason.WaitingForApproval, firstRun.StopReason);
        var pending = Assert.Single(firstRun.PendingApprovals);
        Assert.Equal("write_file", pending.ToolName);
        Assert.Equal("w1", pending.ToolCallId);
        Assert.Equal("a.txt", JsonParser.Decode(pending.Arguments!)!["path"]?.ToString());
        Assert.Empty(provider.Calls);
        Assert.Contains("write_file", approval.TierQueries);
        var deferred = Assert.Single(approval.DeferredRequests);
        Assert.Equal("write_file", deferred.ToolName);
        Assert.Equal("a.txt", JsonParser.Decode(deferred.ArgumentsJson!)!["path"]?.ToString());

        using var resumed = new ToolChatClient(inner, provider, loader)
        {
            SelectedTools = new HashSet<String>(StringComparer.OrdinalIgnoreCase) { ToolDefinitionProvider.ToolName, "write_file" },
            ApprovalProvider = approval,
            DeferApprovals = true,
            PendingApprovals = firstRun.PendingApprovals,
            ApprovalResponses = [new ToolApprovalResponse { RequestId = pending.Id, Approved = true }],
        };
        var second = Assert.IsType<ChatResponse>(await resumed.GetResponseAsync(new ChatRequest { Model = "test", Messages = firstRun.Messages }));
        var secondRun = Assert.IsType<ChatResponse>(second).ToolRun!;

        Assert.Equal("done", second.Text);
        Assert.Equal(ToolLoopStopReason.Completed, secondRun.StopReason);
        Assert.Empty(secondRun.PendingApprovals);
        var call = Assert.Single(provider.Calls);
        Assert.Equal("write_file", call.ToolName);
        Assert.Equal("{\"path\":\"a.txt\"}", call.Arguments);
    }

    private static HashSet<String> SelectedWithLoader()
        => new(StringComparer.OrdinalIgnoreCase) { ToolDefinitionProvider.ToolName };

    private static ChatTool Tool(String name, String result = "ok", params String[] properties)
        => new()
        {
            Type = "function",
            Function = new FunctionDefinition
            {
                Name = name,
                Description = $"{name} {result}",
                Parameters = properties.Length == 0 ? null : new
                {
                    type = "object",
                    properties = properties.ToDictionary(p => p, _ => new { type = "integer" }),
                },
            },
        };

    private static String[] Names(IList<ChatTool>? tools)
        => tools?.Select(t => t.Function?.Name ?? "").ToArray() ?? [];

    private static String[] JsonStrings(IDictionary<String, Object?> dict, String key)
        => dict.TryGetValue(key, out var value) && value is System.Collections.IEnumerable items and not String
            ? items.Cast<Object?>().Select(x => x?.ToString() ?? "").ToArray()
            : [];

    private static ChatRequest NewRequest() => new()
    {
        Model = "test",
        Messages = [new ChatMessage { Role = "user", Content = "测试" }],
    };

    private static ChatResponse LoaderRound(params String[] names)
        => ToolRound(("c1", ToolDefinitionProvider.ToolName, new { names }.ToJson()));

    private static ChatResponse ToolRound(params (String Id, String Name, String Arguments)[] calls)
    {
        var response = new ChatResponse { Object = "chat.completion" };
        var choice = response.Add(null, null, FinishReason.ToolCalls);
        choice.Message = new ChatMessage
        {
            Role = "assistant",
            ToolCalls = calls.Select(c => new ToolCall
            {
                Id = c.Id,
                Type = "function",
                Function = new FunctionCall { Name = c.Name, Arguments = c.Arguments },
            }).ToList(),
        };
        return response;
    }

    private static ChatResponse Final(String text)
    {
        var response = new ChatResponse { Object = "chat.completion" };
        response.Add(text, null, FinishReason.Stop);
        return response;
    }

    private sealed class ScriptedClient : IChatClient
    {
        private readonly Queue<IChatResponse> _responses = new();

        public List<IList<ChatTool>?> ToolSnapshots { get; } = [];

        public List<IList<ChatMessage>> MessageSnapshots { get; } = [];

        public Action? OnRequest { get; set; }

        public void Enqueue(IChatResponse response) => _responses.Enqueue(response);

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            ToolSnapshots.Add(request.Tools?.ToList());
            MessageSnapshots.Add(request.Messages?.ToList() ?? []);
            OnRequest?.Invoke();
            return Task.FromResult(_responses.Dequeue());
        }

        public IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public void Dispose() { }
    }

    private sealed class RecordingProvider : IToolProvider
    {
        private readonly Object _lock = new();
        private readonly List<(String ToolName, String? Arguments)> _calls = [];

        public List<ChatTool> Tools { get; } = [];

        public IReadOnlyList<(String ToolName, String? Arguments)> Calls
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
            lock (_lock) _calls.Add((toolName, arguments));
            return Task.FromResult<IToolResult>(new ToolResult($"{toolName}-ok"));
        }
    }

    private sealed class RecordingDeferredApprovalProvider(Func<String, ToolApprovalTier> getTier) : IToolApprovalProvider, IToolTierProvider, IDeferredToolApprovalProvider
    {
        public List<String> TierQueries { get; } = [];

        public List<(String ToolName, String? ArgumentsJson)> DeferredRequests { get; } = [];

        public ToolApprovalTier GetToolTier(String toolName)
        {
            TierQueries.Add(toolName);
            return getTier(toolName);
        }

        public Task<ToolApprovalResult> RequestApprovalAsync(String toolName, String? argumentsJson, CancellationToken cancellationToken = default)
            => Task.FromResult(ToolApprovalResult.Deny);

        public Task<ToolApprovalRequest?> CreateApprovalRequestAsync(String toolName, String? argumentsJson, CancellationToken cancellationToken = default)
        {
            DeferredRequests.Add((toolName, argumentsJson));
            return Task.FromResult<ToolApprovalRequest?>(new ToolApprovalRequest
            {
                Id = "approval-1",
                ToolName = toolName,
                Arguments = argumentsJson,
            });
        }
    }
}
