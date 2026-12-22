#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Agents;
using NewLife.AI.Clients;
using NewLife.AI.Handlers;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>ToolChatClient 轮次钩子与延迟审批测试</summary>
public class ToolChatClientHooksTests
{
    private sealed class FakeInnerClient : IChatClient
    {
        public readonly List<IChatRequest> Requests = [];
        private readonly Queue<IChatResponse> _responses = new();

        public void Enqueue(IChatResponse response) => _responses.Enqueue(response);

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            return Task.FromResult(_responses.Dequeue());
        }

        public IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public void Dispose() { }
    }

    private sealed class FakeToolProvider : IToolProvider
    {
        public readonly List<(String Name, String? Arguments)> Calls = [];

        public ToolCallContext? LastContext { get; private set; }

        public IList<ChatTool> GetTools(ISet<String>? filterNames = null)
            =>
            [
                new ChatTool
                {
                    Type = "function",
                    Function = new FunctionDefinition { Name = "test_tool", Description = "测试工具" },
                }
            ];

        public Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
        {
            Calls.Add((toolName, arguments));
            LastContext = context;
            return Task.FromResult<IToolResult>(new ToolResult("{\"ok\":true}"));
        }
    }

    private sealed class StreamingFakeClient : IChatClient
    {
        private readonly Queue<IChatResponse[]> _responses = new();

        public void Enqueue(params IChatResponse[] chunks) => _responses.Enqueue(chunks);

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            foreach (var chunk in _responses.Dequeue())
                yield return chunk;
        }

        public void Dispose() { }
    }

    private sealed class FakeToolLoopObserver : IToolLoopObserver
    {
        public List<String> StartingTools { get; } = [];
        public List<String> CompletedTools { get; } = [];
        public Int32 Iterations { get; private set; }

        public ValueTask OnToolStartingAsync(IChatContext? chatContext, String toolName, String? arguments, ToolCallContext context, CancellationToken cancellationToken = default)
        {
            StartingTools.Add(toolName);
            context["Observed"] = true;
            return ValueTask.CompletedTask;
        }

        public ValueTask OnToolCompletedAsync(IChatContext? chatContext, String toolName, String? arguments, IToolResult result, CancellationToken cancellationToken = default)
        {
            CompletedTools.Add(toolName);
            return ValueTask.CompletedTask;
        }

        public ValueTask OnLoopIterationAsync(IChatContext? chatContext, ToolLoopState state, CancellationToken cancellationToken = default)
        {
            Iterations++;
            return ValueTask.CompletedTask;
        }

        public ValueTask OnApprovalRequiredAsync(IChatContext? chatContext, ToolRunResult run, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
    }

    private sealed class FakeDeferredApprovalProvider : IDeferredToolApprovalProvider
    {
        public Int32 RequestCount { get; private set; }

        public ToolApprovalTier GetToolTier(String toolName) => ToolApprovalTier.Ask;

        public Task<ToolApprovalResult> RequestApprovalAsync(String toolName, String? argumentsJson, CancellationToken cancellationToken = default)
            => Task.FromResult(ToolApprovalResult.Deny);

        public Task<ToolApprovalRequest?> CreateApprovalRequestAsync(String toolName, String? argumentsJson, CancellationToken cancellationToken = default)
        {
            RequestCount++;
            return Task.FromResult<ToolApprovalRequest?>(new ToolApprovalRequest
            {
                Id = "approval-1",
                ToolName = toolName,
                Arguments = argumentsJson,
            });
        }
    }

    private static ChatResponse ToolRound(String id, String arguments)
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
                    Function = new FunctionCall { Name = "test_tool", Arguments = arguments },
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

    private static ChatResponse StreamToolRound(String id, String arguments)
    {
        var response = new ChatResponse { Object = "chat.completion.chunk" };
        var choice = response.AddDelta(null, null, FinishReason.ToolCalls);
        choice.Delta = new ChatMessage
        {
            Role = "assistant",
            ToolCalls =
            [
                new ToolCall
                {
                    Id = id,
                    Type = "function",
                    Function = new FunctionCall { Name = "test_tool", Arguments = arguments },
                }
            ],
        };
        return response;
    }

    private static ChatRequest NewRequest() => new()
    {
        Model = "test",
        Messages = [new ChatMessage { Role = "user", Content = "测试" }],
    };

    [Fact]
    [DisplayName("轮次结束钩子：追加的消息进入下一次模型请求")]
    public async Task TurnEnd_AppendsMessageToNextRequest()
    {
        var inner = new FakeInnerClient();
        var provider = new FakeToolProvider();
        inner.Enqueue(ToolRound("c1", "{\"i\":1}"));
        inner.Enqueue(Final("done"));

        using var client = new ToolChatClient(inner, provider)
        {
            OnTurnEnd = (context, cancellationToken) =>
            {
                context.Messages.Add(new ChatMessage { Role = "user", Content = "CHECKPOINT" });
                return Task.CompletedTask;
            },
        };

        var response = await client.GetResponseAsync(NewRequest());

        Assert.Equal("done", response.Text);
        Assert.Equal(2, inner.Requests.Count);
        Assert.Contains(inner.Requests[1].Messages, m => m.Role == "user" && (m.Content as String) == "CHECKPOINT");
    }

    [Fact]
    [DisplayName("工具钩子：执行前后回调各触发一次")]
    public async Task ToolCallbacks_AreInvoked()
    {
        var inner = new FakeInnerClient();
        var provider = new FakeToolProvider();
        inner.Enqueue(ToolRound("c1", "{\"i\":1}"));
        inner.Enqueue(Final("done"));

        var starting = 0;
        var completed = 0;
        using var client = new ToolChatClient(inner, provider)
        {
            OnToolStarting = (name, arguments, context, cancellationToken) => { starting++; return Task.CompletedTask; },
            OnToolCompleted = (name, arguments, result, cancellationToken) => { completed++; return Task.CompletedTask; },
        };

        await client.GetResponseAsync(NewRequest());

        Assert.Equal(1, starting);
        Assert.Equal(1, completed);
    }

    [Fact]
    [DisplayName("工具循环观察者：开始/完成/轮次回调触发且可共享调用上下文")]
    public async Task ToolObservers_AreInvoked()
    {
        var inner = new FakeInnerClient();
        var provider = new FakeToolProvider();
        inner.Enqueue(ToolRound("c1", "{\"i\":1}"));
        inner.Enqueue(Final("done"));

        var observer = new FakeToolLoopObserver();
        using var client = new ToolChatClient(inner, provider);
        client.ToolObservers.Add(observer);

        await client.GetResponseAsync(NewRequest());

        Assert.Equal(["test_tool"], observer.StartingTools);
        Assert.Equal(["test_tool"], observer.CompletedTools);
        Assert.Equal(1, observer.Iterations);
        Assert.Equal(true, provider.LastContext!["Observed"]);
    }

    [Fact]
    [DisplayName("工具开始回调：写入的上下文与工具实际收到的是同一个对象")]
    public async Task ToolStarting_ContextIsSharedWithTool()
    {
        var inner = new FakeInnerClient();
        var provider = new FakeToolProvider();
        inner.Enqueue(ToolRound("c1", "{\"i\":1}"));
        inner.Enqueue(Final("done"));

        ToolCallContext? callbackContext = null;
        using var client = new ToolChatClient(inner, provider)
        {
            OnToolStarting = (name, arguments, context, cancellationToken) =>
            {
                callbackContext = context;
                context["ConversationId"] = 42;
                return Task.CompletedTask;
            },
        };

        await client.GetResponseAsync(NewRequest());

        Assert.NotNull(callbackContext);
        Assert.Same(callbackContext, provider.LastContext);
        Assert.Equal(42, provider.LastContext!["ConversationId"]);
        Assert.Equal("c1", callbackContext!.ToolCallId);
    }

    [Fact]
    [DisplayName("流式工具开始回调：工具拿到回调写入的会话，且仍产出完整 start 事件")]
    public async Task StreamingToolStarting_ContextReachesToolAndStartEventKeepsArguments()
    {
        var inner = new StreamingFakeClient();
        var provider = new FakeToolProvider();
        inner.Enqueue(StreamToolRound("c1", "{\"i\":1}"));
        inner.Enqueue(Final("done"));

        ToolCallContext? callbackContext = null;
        using var client = new ToolChatClient(inner, provider)
        {
            OnToolStarting = (name, arguments, context, cancellationToken) =>
            {
                callbackContext = context;
                context["ConversationId"] = 42;
                return Task.CompletedTask;
            },
        };

        var events = new List<ToolCallEventInfo>();
        await foreach (var chunk in client.GetStreamingResponseAsync(NewRequest()))
        {
            if (chunk is ChatResponse response && response.ToolCallEvents != null)
                events.AddRange(response.ToolCallEvents);
        }

        Assert.NotNull(callbackContext);
        Assert.Same(callbackContext, provider.LastContext);
        Assert.Equal(42, provider.LastContext!["ConversationId"]);
        Assert.Contains(events, e => e.Type == "start" && e.ToolCallId == "c1" && e.Value == "{\"i\":1}");
        Assert.Contains(events, e => e.Type == "done" && e.ToolCallId == "c1");
    }

    [Fact]
    [DisplayName("延迟审批恢复：开始回调先写入会话，被恢复的工具读到同一对象")]
    public async Task DeferredApprovalRecovery_StartingCallbackSharesContextWithTool()
    {
        var inner = new FakeInnerClient();
        var provider = new FakeToolProvider();
        var approval = new FakeDeferredApprovalProvider();
        inner.Enqueue(ToolRound("c1", "{\"i\":1}"));
        inner.Enqueue(Final("done"));
        using var first = new ToolChatClient(inner, provider)
        {
            ApprovalProvider = approval,
            DeferApprovals = true,
        };
        var firstRun = Assert.IsType<ChatResponse>(await first.GetResponseAsync(NewRequest())).ToolRun!;

        ToolCallContext? callbackContext = null;
        using var second = new ToolChatClient(inner, provider)
        {
            ApprovalProvider = approval,
            DeferApprovals = true,
            PendingApprovals = firstRun.PendingApprovals,
            ApprovalResponses = [new ToolApprovalResponse { RequestId = "approval-1", Approved = true }],
            OnToolStarting = (name, arguments, context, cancellationToken) =>
            {
                callbackContext = context;
                context["ConversationId"] = 42;
                return Task.CompletedTask;
            },
        };

        await second.GetResponseAsync(new ChatRequest { Model = "test", Messages = firstRun.Messages });

        Assert.NotNull(callbackContext);
        Assert.Same(callbackContext, provider.LastContext);
        Assert.Equal(42, provider.LastContext!["ConversationId"]);
        Assert.Equal("c1", provider.LastContext!.ToolCallId);
    }

    [Fact]
    [DisplayName("工具结果停止：ask_user 超时类结果在回传后终止循环")]
    public async Task ShouldStopAfterTool_StopsWithCancelled()
    {
        var inner = new FakeInnerClient();
        var provider = new FakeToolProvider();
        inner.Enqueue(ToolRound("c1", "{\"i\":1}"));

        using var client = new ToolChatClient(inner, provider)
        {
            ShouldStopAfterTool = _ => true,
        };

        var response = await client.GetResponseAsync(NewRequest());
        var run = Assert.IsType<ChatResponse>(response).ToolRun;

        Assert.NotNull(run);
        Assert.Equal(ToolLoopStopReason.Cancelled, run!.StopReason);
        Assert.Equal(1, run.ModelCalls);
        Assert.Equal(1, run.ToolCalls);
        Assert.Single(inner.Requests);
    }

    [Fact]
    [DisplayName("延迟审批：先暂停并保存待审批单，批准后从消息恢复执行")]
    public async Task DeferredApproval_PausesAndResumes()
    {
        var inner = new FakeInnerClient();
        var provider = new FakeToolProvider();
        var approval = new FakeDeferredApprovalProvider();
        inner.Enqueue(ToolRound("c1", "{\"i\":1}"));
        inner.Enqueue(Final("done"));

        using var first = new ToolChatClient(inner, provider)
        {
            ApprovalProvider = approval,
            DeferApprovals = true,
        };

        var firstResponse = await first.GetResponseAsync(NewRequest());
        var firstRun = Assert.IsType<ChatResponse>(firstResponse).ToolRun;

        Assert.NotNull(firstRun);
        Assert.Equal(ToolLoopStopReason.WaitingForApproval, firstRun!.StopReason);
        Assert.Single(firstRun.PendingApprovals);
        Assert.Equal("c1", firstRun.PendingApprovals[0].ToolCallId);
        Assert.Empty(provider.Calls);

        using var second = new ToolChatClient(inner, provider)
        {
            ApprovalProvider = approval,
            DeferApprovals = true,
            PendingApprovals = firstRun.PendingApprovals,
            ApprovalResponses =
            [
                new ToolApprovalResponse { RequestId = "approval-1", Approved = true },
            ],
        };

        var secondResponse = await second.GetResponseAsync(new ChatRequest
        {
            Model = "test",
            Messages = firstRun.Messages,
        });
        var secondRun = Assert.IsType<ChatResponse>(secondResponse).ToolRun;

        Assert.Equal("done", secondResponse.Text);
        Assert.NotNull(secondRun);
        Assert.Equal(ToolLoopStopReason.Completed, secondRun!.StopReason);
        Assert.Empty(secondRun.PendingApprovals);
        Assert.Single(provider.Calls);
    }

    [Fact]
    [DisplayName("流式延迟审批：输出待审批单后结束，不执行工具")]
    public async Task StreamingDeferredApproval_Stops()
    {
        var inner = new StreamingFakeClient();
        var provider = new FakeToolProvider();
        var approval = new FakeDeferredApprovalProvider();
        inner.Enqueue(StreamToolRound("c1", "{\"i\":1}"));

        using var client = new ToolChatClient(inner, provider)
        {
            ApprovalProvider = approval,
            DeferApprovals = true,
        };

        ChatResponse? last = null;
        await foreach (var chunk in client.GetStreamingResponseAsync(NewRequest()))
        {
            if (chunk is ChatResponse response) last = response;
        }

        Assert.NotNull(last);
        Assert.NotNull(last!.ToolRun);
        Assert.Equal(ToolLoopStopReason.WaitingForApproval, last.ToolRun!.StopReason);
        Assert.Single(last.ToolRun.PendingApprovals);
        Assert.Empty(provider.Calls);
    }
}
