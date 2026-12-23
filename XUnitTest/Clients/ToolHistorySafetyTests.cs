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
using NewLife.AI.Turns;
using NewLife.Serialization;
using Xunit;

namespace XUnitTest.Clients;

/// <summary>历史内工具声明的克隆、压缩/截断/配对策略破坏后的安全回退测试</summary>
[DisplayName("历史内工具声明的安全回退")]
public class ToolHistorySafetyTests
{
    [Fact]
    [DisplayName("步骤请求克隆：ToolAdditions 声明被保留且列表副本隔离")]
    public async Task StepRequest_Clone_PreservesToolAdditions()
    {
        var original = new ChatRequest
        {
            Model = "claude-sonnet-5.5",
            Tools = [Tool("alpha")],
            Messages =
            [
                new ChatMessage { Role = "user", Content = "hi" },
                new ChatMessage { Role = "system", ToolAdditions = [Tool("beta")] },
            ],
        };
        var inner = new CapturingChatClient();
        using var step = new StepRequestChatClient(inner, null, null);

        await step.GetResponseAsync(original);

        var sent = Assert.IsType<ChatRequest>(inner.LastRequest);
        var originalDeclaration = original.Messages[1];
        var sentDeclaration = Assert.Single(sent.Messages, m => m.ToolAdditions is { Count: > 0 });
        Assert.NotSame(originalDeclaration, sentDeclaration);
        Assert.NotSame(originalDeclaration.ToolAdditions, sentDeclaration.ToolAdditions);
        Assert.Equal(["beta"], sentDeclaration.ToolAdditions!.Select(t => t.Function!.Name).ToArray());
        // 内部工具声明字段不参与普通消息序列化
        Assert.DoesNotContain("ToolAdditions", sentDeclaration.ToJson());
        // 合法副本不被改写为回退模式
        Assert.Null(sent[ChatContextKeys.ToolSetUpdate]);
        Assert.Equal(["alpha"], sent.Tools!.Select(t => t.Function!.Name).ToArray());
    }

    [Fact]
    [DisplayName("Token 估算：历史内工具声明计入消息估算，内容截断不会删除声明")]
    public void TokenEstimator_CountsToolAdditions_AndTruncationKeepsDeclaration()
    {
        var plain = new ChatMessage { Role = "system" };
        var declaration = new ChatMessage { Role = "system", ToolAdditions = [Tool("beta")] };
        Assert.True(TokenEstimator.EstimateTokens(declaration) > TokenEstimator.EstimateTokens(plain));

        var messages = new List<ChatMessage>
        {
            declaration,
            new ChatMessage { Role = "user", Content = new String('好', 1000) },
        };
        Assert.True(TokenEstimator.TryTruncateToBudget(messages, 500));
        Assert.Single(messages, m => m.ToolAdditions is { Count: > 0 });
    }

    [Fact]
    [DisplayName("步骤策略丢失声明：发送副本回退顶层完整工具表并清理声明，观察者收到真实回退")]
    public async Task StepRequest_PolicyDropsDeclarations_FallsBackToFullTools()
    {
        var original = new ChatRequest
        {
            Model = "claude-sonnet-5.5",
            Tools = [Tool("alpha")],
            Messages =
            [
                new ChatMessage { Role = "user", Content = "hi" },
                new ChatMessage
                {
                    Role = "assistant",
                    ToolCalls =
                    [
                        new ToolCall
                        {
                            Id = "c1",
                            Type = "function",
                            Function = new FunctionCall { Name = "alpha", Arguments = "{}" },
                        }
                    ],
                },
                new ChatMessage { Role = "tool", Content = "ok", ToolCallId = "c1" },
                new ChatMessage { Role = "system", ToolAdditions = [Tool("beta")] },
            ],
        };
        var inner = new CapturingChatClient();
        var observer = new CapturingObserver();
        var policy = new DelegatePolicy(context =>
        {
            context.Request.Messages = context.Request.Messages
                .Where(m => m.ToolAdditions is not { Count: > 0 })
                .ToList();
        });
        using var step = new StepRequestChatClient(inner, [policy], [observer]);

        await step.GetResponseAsync(original);

        var sent = Assert.IsType<ChatRequest>(inner.LastRequest);
        Assert.Equal(["alpha", "beta"], sent.Tools!.Select(t => t.Function!.Name).ToArray());
        Assert.DoesNotContain(sent.Messages, m => m.ToolAdditions is { Count: > 0 });
        var update = Assert.IsType<ToolSetUpdate>(observer.Update);
        Assert.Equal(ToolSetChange.Reset, update.Change);
        Assert.Equal(ChatToolUpdateMode.InHistory, update.RequestedMode);
        Assert.Equal(ChatToolUpdateMode.FullList, update.EffectiveMode);
        Assert.Equal(ToolHistoryFallbackReasons.HistoryDeclarationsLost, update.FallbackReason);
        Assert.Equal(["beta"], update.Added.Select(t => t.Function!.Name).ToArray());
        Assert.Equal(["alpha", "beta"], update.Tools.Select(t => t.Function!.Name).ToArray());
        // 只改发送副本，不改步骤循环传入的原请求
        Assert.Equal(["alpha"], original.Tools!.Select(t => t.Function!.Name).ToArray());
    }

    [Fact]
    [DisplayName("步骤策略把声明挪到非法位置：位置校验失败回退顶层完整工具表并清理声明")]
    public async Task StepRequest_PolicyMovesDeclarationsToInvalidPlacement_FallsBackToFullTools()
    {
        var original = new ChatRequest
        {
            Model = "claude-sonnet-5.5",
            Tools = [Tool("alpha")],
            Messages =
            [
                new ChatMessage { Role = "user", Content = "hi" },
                new ChatMessage { Role = "system", ToolAdditions = [Tool("beta")] },
                new ChatMessage
                {
                    Role = "assistant",
                    ToolCalls =
                    [
                        new ToolCall
                        {
                            Id = "c1",
                            Type = "function",
                            Function = new FunctionCall { Name = "beta", Arguments = "{}" },
                        }
                    ],
                },
                new ChatMessage { Role = "tool", Content = "ok", ToolCallId = "c1" },
            ],
        };
        var inner = new CapturingChatClient();
        var policy = new DelegatePolicy(context =>
        {
            var list = context.Request.Messages;
            context.Request.Messages = list
                .Where(m => m.ToolAdditions is not { Count: > 0 })
                .Prepend(list.First(m => m.ToolAdditions is { Count: > 0 }))
                .ToList();
        });
        using var step = new StepRequestChatClient(inner, [policy], null);

        await step.GetResponseAsync(original);

        var sent = Assert.IsType<ChatRequest>(inner.LastRequest);
        Assert.Equal(["alpha", "beta"], sent.Tools!.Select(t => t.Function!.Name).ToArray());
        Assert.DoesNotContain(sent.Messages, m => m.ToolAdditions is { Count: > 0 });
        var update = Assert.IsType<ToolSetUpdate>(sent[ChatContextKeys.ToolSetUpdate]);
        Assert.Equal(ToolSetChange.Reset, update.Change);
        Assert.Equal(ToolHistoryFallbackReasons.HistoryDeclarationsLost, update.FallbackReason);
    }

    [Fact]
    [DisplayName("工具循环上下文折叠：声明被折到摘要之后时立即回退顶层完整工具表并清理声明")]
    public async Task ToolStepLoop_ContextFold_MisplacesDeclaration_FallsBackToFullTools()
    {
        var inner = new ScriptedClient { Support = ToolHistorySupport.Enabled };
        inner.Enqueue(ToolRound(ToolDefinitionProvider.ToolName, "{\"names\":[\"beta\"]}"));
        inner.Enqueue(ToolRound("beta"));
        inner.Enqueue(ToolRound("alpha"));
        inner.Enqueue(Final("done"));
        var provider = new DynamicProvider();
        provider.Tools.Add(Tool("alpha"));
        provider.Tools.Add(Tool("beta"));
        using var client = new ToolStepLoop(inner, new ToolDefinitionProvider(), provider)
        {
            SelectedTools = new HashSet<String>(StringComparer.OrdinalIgnoreCase) { ToolDefinitionProvider.ToolName, "alpha" },
        };
        var request = new ChatRequest
        {
            Model = "claude-sonnet-5.5",
            Capabilities = new ChatRequestCapabilities { ToolsInHistory = true },
            Messages = [new ChatMessage { Role = "user", Content = new String('x', 4000) }],
        };
        // 触发默认 StepContextFoldPolicy 折叠早期工具步（预算 ×0.6 阈值），但远未到硬中断阈值
        request["MaxInputTokens"] = 1400;

        var response = await client.GetResponseAsync(request);

        Assert.Equal("done", response.Text);
        Assert.Equal(4, inner.Requests.Count);
        // 第 2 次请求为原生追加：顶层仍是 loader+alpha，历史中含 beta 声明
        Assert.Equal([ToolDefinitionProvider.ToolName, "alpha"], Names(inner.Requests[1].Tools));
        Assert.Contains(inner.MessageSnapshots[1], m => m.ToolAdditions is { Count: > 0 });
        Assert.DoesNotContain(inner.MessageSnapshots[2], m => m.ToolAdditions is { Count: > 0 });
        // 折叠后声明被摘要隔开而失效，第 3 次请求立即回退顶层完整工具表并清理全部声明
        Assert.Equal([ToolDefinitionProvider.ToolName, "alpha", "beta"], Names(inner.Requests[2].Tools));
        var update = Assert.IsType<ToolSetUpdate>(inner.Updates[2]);
        Assert.Equal(ToolSetChange.Reset, update.Change);
        Assert.Equal(ChatToolUpdateMode.FullList, update.EffectiveMode);
        Assert.Equal(ToolHistoryFallbackReasons.HistoryDeclarationsLost, update.FallbackReason);
        Assert.Equal(["beta", "alpha"], provider.Calls);
    }

    private static ChatTool Tool(String name)
        => new()
        {
            Type = "function",
            Function = new FunctionDefinition { Name = name, Description = name },
        };

    private static String[] Names(IList<ChatTool>? tools) => tools == null ? [] : tools.Select(t => t.Function!.Name!).ToArray();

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

    private sealed class DelegatePolicy(Action<StepRequestContext> apply) : IStepRequestPolicy
    {
        public Task ApplyAsync(StepRequestContext context, CancellationToken cancellationToken = default)
        {
            apply(context);
            return Task.CompletedTask;
        }
    }

    private sealed class CapturingObserver : ITurnRequestObserver
    {
        public ToolSetUpdate? Update { get; private set; }

        public void Observe(IChatRequest request, IDictionary<String, Object?> items)
            => Update = items.TryGetValue(ChatContextKeys.ToolSetUpdate, out var value) ? value as ToolSetUpdate : null;
    }

    private sealed class CapturingChatClient : IChatClient
    {
        public IChatRequest? LastRequest { get; private set; }

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            LastRequest = request;
            var response = new ChatResponse { Object = "chat.completion" };
            response.Add("ok", null, FinishReason.Stop);
            return Task.FromResult<IChatResponse>(response);
        }

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            LastRequest = request;
            var response = new ChatResponse { Object = "chat.completion.chunk" };
            response.AddDelta("ok", null, FinishReason.Stop);
            yield return response;
            await Task.CompletedTask;
        }

        public void Dispose() { }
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

    private sealed class DynamicProvider : IToolProvider
    {
        public List<ChatTool> Tools { get; } = [];
        public List<String> Calls { get; } = [];

        public IList<ChatTool> GetTools(ISet<String>? filterNames = null)
            => filterNames == null ? Tools.ToList() : Tools.Where(t => filterNames.Contains(t.Function!.Name)).ToList();

        public Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
        {
            Calls.Add(toolName);
            return Task.FromResult<IToolResult>(new ToolResult("ok"));
        }
    }
}
