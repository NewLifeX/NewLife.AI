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
using NewLife.Serialization;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>工具循环逐步刷新测试：控制工具装载定义后下一步追加或回退完整工具表，同名定义变化必须重建基线。</summary>
[DisplayName("工具循环逐步刷新工具表")]
public class ToolSetUpdateLoopTests
{
    [Fact]
    [DisplayName("非流式：仅追加声明下，装载的新工具放到末尾，旧工具前缀顺序不变")]
    public async Task NonStream_DefinedTool_AdditionOnly_Appends()
    {
        var inner = new ScriptedClient();
        inner.Enqueue(LoaderRound("beta"));
        inner.Enqueue(ToolRound("beta"));
        inner.Enqueue(Final("done"));
        var provider = new DynamicProvider();
        provider.Tools.Add(Tool("beta"));
        provider.Tools.Add(Tool("alpha"));
        using var client = new ToolChatClient(inner, provider, new ToolDefinitionProvider())
        {
            SelectedTools = SelectedWithLoader(),
        };
        var request = NewRequest(new ChatRequestCapabilities { ToolAdditionOnly = true });

        var response = await client.GetResponseAsync(request);

        Assert.Equal("done", response.Text);
        Assert.Equal(3, inner.Requests.Count);
        Assert.Equal(["alpha", ToolDefinitionProvider.ToolName], Names(inner.Requests[0].Tools));
        Assert.Equal(["alpha", ToolDefinitionProvider.ToolName, "beta"], Names(inner.Requests[1].Tools));
        var update = Assert.IsType<ToolSetUpdate>(inner.Updates[1]);
        Assert.Equal(ToolSetChange.Append, update.Change);
        Assert.Equal(ChatToolUpdateMode.AdditionOnly, update.EffectiveMode);
        Assert.Equal(["beta"], provider.Calls);
    }

    [Fact]
    [DisplayName("非流式：全量模式下装载的新工具追加到末尾，后续步骤保持已发送顺序")]
    public async Task NonStream_DefinedTool_FullList_AppendsAndStaysStable()
    {
        var inner = new ScriptedClient();
        inner.Enqueue(LoaderRound("beta"));
        inner.Enqueue(ToolRound("beta"));
        inner.Enqueue(Final("done"));
        var provider = new DynamicProvider();
        provider.Tools.Add(Tool("beta"));
        provider.Tools.Add(Tool("alpha"));
        using var client = new ToolChatClient(inner, provider, new ToolDefinitionProvider())
        {
            SelectedTools = SelectedWithLoader(),
        };

        var response = await client.GetResponseAsync(NewRequest());

        Assert.Equal("done", response.Text);
        Assert.Equal(3, inner.Requests.Count);
        Assert.Equal(["alpha", ToolDefinitionProvider.ToolName], Names(inner.Requests[0].Tools));
        Assert.Equal(["alpha", ToolDefinitionProvider.ToolName, "beta"], Names(inner.Requests[1].Tools));
        Assert.Equal(["alpha", ToolDefinitionProvider.ToolName, "beta"], Names(inner.Requests[2].Tools));
        var update = Assert.IsType<ToolSetUpdate>(inner.Updates[1]);
        Assert.Equal(ToolSetChange.Append, update.Change);
        Assert.Equal(ChatToolUpdateMode.FullList, update.EffectiveMode);
        Assert.Null(inner.Updates[2]);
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
        var update = Assert.IsType<ToolSetUpdate>(inner.Updates[1]);
        Assert.Equal(ToolSetChange.Reset, update.Change);
        Assert.Equal(["alpha"], update.Changed);
    }

    [Fact]
    [DisplayName("流式：装载的新工具在下一步同样仅追加，旧工具在前")]
    public async Task Stream_DefinedTool_AdditionOnly_Appends()
    {
        var inner = new ScriptedStreamClient();
        inner.Enqueue(LoaderStreamRound("beta"));
        inner.Enqueue(StreamToolRound("beta"));
        inner.Enqueue(StreamFinal("done"));
        var provider = new DynamicProvider();
        provider.Tools.Add(Tool("beta"));
        provider.Tools.Add(Tool("alpha"));
        using var client = new ToolChatClient(inner, provider, new ToolDefinitionProvider())
        {
            SelectedTools = SelectedWithLoader(),
        };
        var request = NewRequest(new ChatRequestCapabilities { ToolAdditionOnly = true });

        var chunks = new List<IChatResponse>();
        await foreach (var chunk in client.GetStreamingResponseAsync(request))
            chunks.Add(chunk);

        Assert.Equal(3, inner.Requests.Count);
        Assert.Equal(["alpha", ToolDefinitionProvider.ToolName], Names(inner.Requests[0].Tools));
        Assert.Equal(["alpha", ToolDefinitionProvider.ToolName, "beta"], Names(inner.Requests[1].Tools));
        var update = Assert.IsType<ToolSetUpdate>(inner.Updates[1]);
        Assert.Equal(ToolSetChange.Append, update.Change);
        Assert.Equal(["beta"], provider.Calls);
    }

    [Fact]
    [DisplayName("非流式：原生 InHistory 追加后顶层 tools 不变，新增工具经历史声明下发且下一步可路由执行")]
    public async Task NonStream_NativeInHistory_Append_KeepsTopLevelAndExecutesAddedTool()
    {
        var inner = new ScriptedClient { Support = ToolHistorySupport.Enabled };
        inner.Enqueue(LoaderRound("beta"));
        inner.Enqueue(ToolRound("beta"));
        inner.Enqueue(ToolRound("beta"));
        inner.Enqueue(Final("done"));
        var provider = new DynamicProvider();
        provider.Tools.Add(Tool("beta"));
        provider.Tools.Add(Tool("alpha"));
        using var client = new ToolChatClient(inner, provider, new ToolDefinitionProvider())
        {
            SelectedTools = SelectedWithLoader(),
        };
        var request = NewRequest(new ChatRequestCapabilities { ToolsInHistory = true });
        request.Model = "claude-sonnet-5.5";

        var response = await client.GetResponseAsync(request);

        Assert.Equal("done", response.Text);
        Assert.Equal(4, inner.Requests.Count);
        Assert.Equal(["alpha", ToolDefinitionProvider.ToolName], Names(inner.Requests[0].Tools));
        Assert.Equal(["alpha", ToolDefinitionProvider.ToolName], Names(inner.Requests[1].Tools));
        Assert.Equal(["alpha", ToolDefinitionProvider.ToolName], Names(inner.Requests[2].Tools));
        Assert.DoesNotContain(inner.MessageSnapshots[0], m => m.ToolAdditions is { Count: > 0 });

        var second = inner.MessageSnapshots[1];
        var declaration = Assert.Single(second, m => m.ToolAdditions is { Count: > 0 });
        Assert.Equal("system", declaration.Role);
        Assert.Equal(["beta"], declaration.ToolAdditions!.Select(t => t.Function!.Name).ToArray());
        Assert.Equal("tool", second[^2].Role);
        Assert.Same(declaration, second[^1]);

        var update = Assert.IsType<ToolSetUpdate>(inner.Updates[1]);
        Assert.Equal(ToolSetChange.Append, update.Change);
        Assert.Equal(ChatToolUpdateMode.InHistory, update.EffectiveMode);
        Assert.Null(update.FallbackReason);
        Assert.Equal(["alpha", ToolDefinitionProvider.ToolName, "beta"], Names(update.Tools));
        // 追加后的下一步仍是 Unchanged：不重复追加声明，也不因提供者顺序与追加顺序不同而误判重排
        Assert.IsType<ToolSetUpdate>(inner.Updates[1]);
        Assert.Null(inner.Updates[2]);
        Assert.Same(declaration, Assert.Single(inner.MessageSnapshots[2], m => m.ToolAdditions is { Count: > 0 }));
        Assert.Equal(["beta", "beta"], provider.Calls);
    }

    [Fact]
    [DisplayName("非流式：客户端不支持原生追加时即使声明 InHistory 仍降级仅追加并记录原因")]
    public async Task NonStream_InHistory_ModelNotSupported_FallsBackToAdditionOnly()
    {
        var inner = new ScriptedClient { Support = ToolHistorySupport.Unsupported(ToolHistoryFallbackReasons.ModelNotSupported) };
        inner.Enqueue(LoaderRound("beta"));
        inner.Enqueue(ToolRound("beta"));
        inner.Enqueue(Final("done"));
        var provider = new DynamicProvider();
        provider.Tools.Add(Tool("beta"));
        provider.Tools.Add(Tool("alpha"));
        using var client = new ToolChatClient(inner, provider, new ToolDefinitionProvider())
        {
            SelectedTools = SelectedWithLoader(),
        };
        var request = NewRequest(new ChatRequestCapabilities { ToolsInHistory = true });
        request.Model = "claude-sonnet-4-6";

        var response = await client.GetResponseAsync(request);

        Assert.Equal("done", response.Text);
        Assert.Equal(["alpha", ToolDefinitionProvider.ToolName], Names(inner.Requests[0].Tools));
        Assert.Equal(["alpha", ToolDefinitionProvider.ToolName, "beta"], Names(inner.Requests[1].Tools));
        Assert.DoesNotContain(inner.MessageSnapshots[1], m => m.ToolAdditions is { Count: > 0 });
        var update = Assert.IsType<ToolSetUpdate>(inner.Updates[1]);
        Assert.Equal(ToolSetChange.Append, update.Change);
        Assert.Equal(ChatToolUpdateMode.AdditionOnly, update.EffectiveMode);
        Assert.Equal(ToolHistoryFallbackReasons.ModelNotSupported, update.FallbackReason);
        Assert.Equal(["beta"], provider.Calls);
    }

    [Fact]
    [DisplayName("非流式：客户端支持原生追加但模型未声明 InHistory 时仍发送顶层完整工具表并保持旧前缀")]
    public async Task NonStream_NativeSupport_WithoutDeclaration_StillFullList()
    {
        var inner = new ScriptedClient { Support = ToolHistorySupport.Enabled };
        inner.Enqueue(LoaderRound("beta"));
        inner.Enqueue(ToolRound("beta"));
        inner.Enqueue(Final("done"));
        var provider = new DynamicProvider();
        provider.Tools.Add(Tool("beta"));
        provider.Tools.Add(Tool("alpha"));
        using var client = new ToolChatClient(inner, provider, new ToolDefinitionProvider())
        {
            SelectedTools = SelectedWithLoader(),
        };
        var request = NewRequest();
        request.Model = "claude-sonnet-5.5";

        var response = await client.GetResponseAsync(request);

        Assert.Equal("done", response.Text);
        Assert.Equal(["alpha", ToolDefinitionProvider.ToolName], Names(inner.Requests[0].Tools));
        Assert.Equal(["alpha", ToolDefinitionProvider.ToolName, "beta"], Names(inner.Requests[1].Tools));
        Assert.Equal(["alpha", ToolDefinitionProvider.ToolName, "beta"], Names(inner.Requests[2].Tools));
        Assert.DoesNotContain(inner.MessageSnapshots[1], m => m.ToolAdditions is { Count: > 0 });
        var update = Assert.IsType<ToolSetUpdate>(inner.Updates[1]);
        Assert.Equal(ToolSetChange.Append, update.Change);
        Assert.Equal(ChatToolUpdateMode.FullList, update.EffectiveMode);
        Assert.Null(inner.Updates[2]);
    }

    [Fact]
    [DisplayName("流式：原生 InHistory 追加后顶层 tools 不变，新增工具经历史声明下发且下一步可路由执行")]
    public async Task Stream_NativeInHistory_Append_KeepsTopLevelAndExecutesAddedTool()
    {
        var inner = new ScriptedStreamClient { Support = ToolHistorySupport.Enabled };
        inner.Enqueue(LoaderStreamRound("beta"));
        inner.Enqueue(StreamToolRound("beta"));
        inner.Enqueue(StreamToolRound("beta"));
        inner.Enqueue(StreamFinal("done"));
        var provider = new DynamicProvider();
        provider.Tools.Add(Tool("beta"));
        provider.Tools.Add(Tool("alpha"));
        using var client = new ToolChatClient(inner, provider, new ToolDefinitionProvider())
        {
            SelectedTools = SelectedWithLoader(),
        };
        var request = NewRequest(new ChatRequestCapabilities { ToolsInHistory = true });
        request.Model = "claude-sonnet-5.5";

        var chunks = new List<IChatResponse>();
        await foreach (var chunk in client.GetStreamingResponseAsync(request))
            chunks.Add(chunk);

        Assert.Equal(4, inner.Requests.Count);
        Assert.Equal(["alpha", ToolDefinitionProvider.ToolName], Names(inner.Requests[0].Tools));
        Assert.Equal(["alpha", ToolDefinitionProvider.ToolName], Names(inner.Requests[1].Tools));
        Assert.Equal(["alpha", ToolDefinitionProvider.ToolName], Names(inner.Requests[2].Tools));
        var declaration = Assert.Single(inner.MessageSnapshots[1], m => m.ToolAdditions is { Count: > 0 });
        Assert.Equal("system", declaration.Role);
        Assert.Equal(["beta"], declaration.ToolAdditions!.Select(t => t.Function!.Name).ToArray());
        var update = Assert.IsType<ToolSetUpdate>(inner.Updates[1]);
        Assert.Equal(ToolSetChange.Append, update.Change);
        Assert.Equal(ChatToolUpdateMode.InHistory, update.EffectiveMode);
        Assert.Null(update.FallbackReason);
        Assert.Null(inner.Updates[2]);
        // 追加声明长期保留，第二步 Unchanged 不重复追加
        Assert.Single(inner.MessageSnapshots[2], m => m.ToolAdditions is { Count: > 0 });
        Assert.Equal(["beta", "beta"], provider.Calls);
    }

    [Fact]
    [DisplayName("非流式：原生追加后同名工具定义变化立即回退顶层完整工具表并清理全部历史内声明")]
    public async Task NonStream_NativeInHistory_ResetClearsPreviousDeclarations()
    {
        var inner = new ScriptedClient { Support = ToolHistorySupport.Enabled };
        inner.Enqueue(LoaderRound("beta"));
        inner.Enqueue(ToolRound("alpha"));
        inner.Enqueue(Final("done"));
        var provider = new DynamicProvider();
        provider.Tools.Add(Tool("alpha", "v1"));
        provider.Tools.Add(Tool("beta"));
        provider.OnCall = name =>
        {
            if (name == "alpha") provider.Tools[0] = Tool("alpha", "v2");
        };
        using var client = new ToolChatClient(inner, provider, new ToolDefinitionProvider())
        {
            SelectedTools = SelectedWithLoader(),
        };
        var request = NewRequest(new ChatRequestCapabilities { ToolsInHistory = true });
        request.Model = "claude-sonnet-5.5";

        var response = await client.GetResponseAsync(request);

        Assert.Equal("done", response.Text);
        Assert.Equal(3, inner.Requests.Count);
        // 第 2 次请求已原生追加 beta：顶层仍只有 alpha，beta 在历史声明里
        Assert.Equal(["alpha", ToolDefinitionProvider.ToolName], Names(inner.Requests[1].Tools));
        Assert.Contains(inner.MessageSnapshots[1], m => m.ToolAdditions is { Count: > 0 });
        Assert.DoesNotContain(inner.MessageSnapshots[2], m => m.ToolAdditions is { Count: > 0 });
        // 第 3 次请求前 alpha 定义变化触发 Reset：顶层完整、历史内声明全部清理
        Assert.Equal(["alpha", "beta", ToolDefinitionProvider.ToolName], Names(inner.Requests[2].Tools));
        Assert.Equal("v2", inner.Requests[2].Tools![0].Function!.Description);
        var update = Assert.IsType<ToolSetUpdate>(inner.Updates[2]);
        Assert.Equal(ToolSetChange.Reset, update.Change);
        Assert.Equal(ChatToolUpdateMode.FullList, update.EffectiveMode);
        Assert.Equal(ToolHistoryFallbackReasons.ResetFallsBackToFullList, update.FallbackReason);
        Assert.Equal(["alpha"], update.Changed);
        Assert.Equal(["alpha"], provider.Calls);
    }

    [Fact]
    [DisplayName("非流式：最终强制回答移除工具时同样清理历史内工具声明")]
    public async Task NonStream_FinalForcedAnswer_ClearsToolAdditions()
    {
        var inner = new ScriptedClient { Support = ToolHistorySupport.Enabled };
        inner.Enqueue(LoaderRound("beta"));
        inner.Enqueue(ToolRound("beta"));
        inner.Enqueue(Final("done"));
        var provider = new DynamicProvider();
        provider.Tools.Add(Tool("alpha"));
        provider.Tools.Add(Tool("beta"));
        using var client = new ToolChatClient(inner, provider, new ToolDefinitionProvider())
        {
            SelectedTools = SelectedWithLoader(),
            ToolSetting = new ToolSetting { ToolMaxIterations = 2 },
        };
        var request = NewRequest(new ChatRequestCapabilities { ToolsInHistory = true });
        request.Model = "claude-sonnet-5.5";

        var response = await client.GetResponseAsync(request);

        Assert.Equal("done", response.Text);
        Assert.Equal(3, inner.Requests.Count);
        Assert.Contains(inner.MessageSnapshots[1], m => m.ToolAdditions is { Count: > 0 });
        // 最后一轮不再暴露工具，历史内声明也必须清理，否则模型仍可调用已移除的工具
        Assert.DoesNotContain(inner.MessageSnapshots[2], m => m.ToolAdditions is { Count: > 0 });
        Assert.True(inner.Requests[2].Tools == null || inner.Requests[2].Tools.Count == 0);
        Assert.Equal(["beta"], provider.Calls);
    }

    private static ChatTool Tool(String name, String description = "d")
        => new()
        {
            Type = "function",
            Function = new FunctionDefinition { Name = name, Description = description },
        };

    private static String[] Names(IEnumerable<ChatTool>? tools) => tools == null ? [] : tools.Select(t => t.Function!.Name).ToArray();

    private static HashSet<String> SelectedWithLoader()
        => new(StringComparer.OrdinalIgnoreCase) { "alpha", ToolDefinitionProvider.ToolName };

    private static ChatResponse LoaderRound(params String[] names)
        => ToolRound(ToolDefinitionProvider.ToolName, new { names }.ToJson());

    private static ChatResponse LoaderStreamRound(params String[] names)
    {
        var response = new ChatResponse { Object = "chat.completion.chunk" };
        response.AddToolCallDelta("c1", ToolDefinitionProvider.ToolName, new { names }.ToJson(), FinishReason.ToolCalls);
        return response;
    }

    private static ChatRequest NewRequest(ChatRequestCapabilities? capabilities = null)
        => new()
        {
            Model = "test",
            Messages = [new ChatMessage { Role = "user", Content = "测试" }],
            Capabilities = capabilities,
        };

    private static ChatResponse ToolRound(String toolName, String arguments = "{}")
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
                    Function = new FunctionCall { Name = toolName, Arguments = arguments },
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

    private sealed class ScriptedClient : IChatClient, IInlineToolHistorySupport
    {
        private readonly Queue<IChatResponse> _responses = new();
        public List<IChatRequest> Requests { get; } = [];
        public List<IList<ChatMessage>> MessageSnapshots { get; } = [];
        public List<ToolSetUpdate?> Updates { get; } = [];
        public ToolHistorySupport Support { get; set; } = ToolHistorySupport.Unsupported(ToolHistoryFallbackReasons.NotSupported);

        public void Enqueue(IChatResponse response) => _responses.Enqueue(response);

        public ToolHistorySupport GetToolHistorySupport(String? model) => Support;

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            Capture(request);
            return Task.FromResult(_responses.Dequeue());
        }

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            Capture(request);
            yield return _responses.Dequeue();
            await Task.CompletedTask;
        }

        private void Capture(IChatRequest request)
        {
            Requests.Add(request);
            MessageSnapshots.Add(request.Messages.ToList());
            Updates.Add(request[ChatContextKeys.ToolSetUpdate] as ToolSetUpdate);
        }

        public void Dispose() { }
    }

    private sealed class ScriptedStreamClient : IChatClient, IInlineToolHistorySupport
    {
        private readonly Queue<IChatResponse> _responses = new();
        public List<IChatRequest> Requests { get; } = [];
        public List<IList<ChatMessage>> MessageSnapshots { get; } = [];
        public List<ToolSetUpdate?> Updates { get; } = [];
        public ToolHistorySupport Support { get; set; } = ToolHistorySupport.Unsupported(ToolHistoryFallbackReasons.NotSupported);

        public void Enqueue(IChatResponse response) => _responses.Enqueue(response);

        public ToolHistorySupport GetToolHistorySupport(String? model) => Support;

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            MessageSnapshots.Add(request.Messages.ToList());
            Updates.Add(request[ChatContextKeys.ToolSetUpdate] as ToolSetUpdate);
            yield return _responses.Dequeue();
            await Task.CompletedTask;
        }

        public void Dispose() { }
    }
}
