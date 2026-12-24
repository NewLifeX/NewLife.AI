#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Agents;
using NewLife.AI.Models;
using NewLife.AI.Services;
using NewLife.AI.Tools;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>ToolChatClient 运行预算、终止原因和运行结果测试</summary>
public class ToolChatClientBudgetTests
{
    private sealed class FakeInnerClient : IChatClient
    {
        public readonly List<IChatRequest> Requests = [];
        private readonly Queue<IChatResponse> _nonStream = new();
        private readonly Queue<IChatResponse[]> _stream = new();

        public void Enqueue(IChatResponse response) => _nonStream.Enqueue(response);

        public void EnqueueStream(params IChatResponse[] chunks) => _stream.Enqueue(chunks);

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            return Task.FromResult(_nonStream.Dequeue());
        }

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            foreach (var chunk in _stream.Dequeue())
                yield return chunk;
        }

        public void Dispose() { }
    }

    private sealed class EchoInnerClient : IChatClient
    {
        public async Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            await Task.Delay(20, cancellationToken).ConfigureAwait(false);
            var text = request.Messages.LastOrDefault(m => m.Role == "user")?.Content as String ?? "";
            return Final(text);
        }

        public IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public void Dispose() { }
    }

    private sealed class FakeToolProvider : IToolProvider
    {
        public readonly List<(String Name, String? Arguments)> Calls = [];
        public Int32 DelayMs { get; set; }
        public Boolean Throw { get; set; }

        public IList<ChatTool> GetTools(ISet<String>? filterNames = null)
            =>
            [
                new ChatTool
                {
                    Type = "function",
                    Function = new FunctionDefinition { Name = "test_tool", Description = "测试工具" },
                }
            ];

        public async Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
        {
            Calls.Add((toolName, arguments));
            if (DelayMs > 0) await Task.Delay(DelayMs, cancellationToken).ConfigureAwait(false);
            if (Throw) throw new InvalidOperationException("模拟工具失败");
            return new ToolResult("{\"ok\":true}");
        }
    }

    private static ChatResponse ToolRound(String? content, params (String Id, String Name, String Arguments)[] calls)
    {
        var response = new ChatResponse { Object = "chat.completion" };
        var choice = response.Add(null, null, FinishReason.ToolCalls);
        choice.Message = new ChatMessage
        {
            Role = "assistant",
            Content = content,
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

    private static ChatResponse StreamFinal(String text)
    {
        var response = new ChatResponse { Object = "chat.completion.chunk" };
        response.AddDelta(text, null, FinishReason.Stop);
        return response;
    }

    private static ChatRequest NewRequest() => new()
    {
        Model = "test",
        Messages = [new ChatMessage { Role = "user", Content = "测试" }],
    };

    private sealed class CountingBudgetPolicy : IStepBudgetPolicy
    {
        private readonly StepBudgetPolicy _inner = new();

        public Int32 ModelChecks { get; private set; }
        public Int32 ToolChecks { get; private set; }

        public Boolean IsModelBudgetExhausted(RunBudget? budget, Int32 modelCalls, TimeSpan elapsed)
        {
            ModelChecks++;
            return _inner.IsModelBudgetExhausted(budget, modelCalls, elapsed);
        }

        public Boolean TryReserveToolCall(RunBudget? budget, Int32 toolCalls, TimeSpan elapsed)
        {
            ToolChecks++;
            return _inner.TryReserveToolCall(budget, toolCalls, elapsed);
        }
    }

    private sealed class CountingFailurePolicy : IStepFailurePolicy
    {
        private readonly StepFailurePolicy _inner = new();

        public Int32 Calls { get; private set; }

        public Boolean Evaluate(IList<ToolCallSummary> roundSummaries, IList<ChatMessage> workMessages, StepFailureState state, Int32 escalationThreshold, RunBudget? budget)
        {
            Calls++;
            return _inner.Evaluate(roundSummaries, workMessages, state, escalationThreshold, budget);
        }
    }

    [Fact]
    [DisplayName("自定义连续失败策略被注入后替代默认策略并参与终止判断")]
    public async Task CustomFailurePolicy_IsUsedForConsecutiveErrors()
    {
        var inner = new FakeInnerClient();
        var provider = new FakeToolProvider { Throw = true };
        inner.Enqueue(ToolRound("tool", ("c1", "test_tool", "{\"i\":1}")));
        inner.Enqueue(ToolRound("tool", ("c2", "test_tool", "{\"i\":2}")));
        var policy = new CountingFailurePolicy();
        using var client = new ToolChatClient(inner, provider)
        {
            Budget = new RunBudget { MaxConsecutiveErrorRounds = 2 },
            EscalationThreshold = 10,
            FailurePolicy = policy,
        };

        var response = await client.GetResponseAsync(NewRequest());
        var run = Assert.IsType<ChatResponse>(response).ToolRun;

        Assert.True(policy.Calls >= 2);
        Assert.Equal(ToolLoopStopReason.MaxConsecutiveErrors, run!.StopReason);
        Assert.Equal(2, run.ToolCalls);
    }

    [Fact]
    [DisplayName("自定义预算策略被注入后替代默认预算检查")]
    public async Task CustomBudgetPolicy_IsUsedForModelAndToolChecks()
    {
        var inner = new FakeInnerClient();
        var provider = new FakeToolProvider();
        inner.Enqueue(ToolRound("tool", ("c1", "test_tool", "{}")));
        inner.Enqueue(Final("完成"));
        var policy = new CountingBudgetPolicy();
        using var client = new ToolChatClient(inner, provider)
        {
            Budget = new RunBudget { MaxModelCalls = 5, MaxToolCalls = 5 },
            BudgetPolicy = policy,
        };

        var response = await client.GetResponseAsync(NewRequest());

        Assert.Equal("完成", response.Text);
        Assert.True(policy.ModelChecks >= 2);
        Assert.Equal(1, policy.ToolChecks);
        Assert.Single(provider.Calls);
    }

    [Fact]
    [DisplayName("模型调用预算：达到上限后以 BudgetExhausted 结束并返回运行结果")]
    public async Task MaxModelCalls_StopsWithBudgetExhausted()
    {
        var inner = new FakeInnerClient();
        var provider = new FakeToolProvider();
        inner.Enqueue(ToolRound("tool", ("c1", "test_tool", "{\"i\":1}")));
        inner.Enqueue(ToolRound("tool", ("c2", "test_tool", "{\"i\":2}")));

        using var client = new ToolChatClient(inner, provider)
        {
            Budget = new RunBudget { MaxModelCalls = 2 },
        };

        var response = await client.GetResponseAsync(NewRequest());
        var run = Assert.IsType<ChatResponse>(response).ToolRun;

        Assert.NotNull(run);
        Assert.Equal(ToolLoopStopReason.BudgetExhausted, run!.StopReason);
        Assert.Equal(2, run.ModelCalls);
        Assert.Equal(2, run.ToolCalls);
        Assert.Equal(0, run.RejectedCalls);
        Assert.Equal(2, inner.Requests.Count);
    }

    [Fact]
    [DisplayName("工具调用预算：超出总数的调用被拒绝并保持调用-结果配对")]
    public async Task MaxToolCalls_RejectsExtraCalls()
    {
        var inner = new FakeInnerClient();
        var provider = new FakeToolProvider();
        inner.Enqueue(ToolRound("tool",
            ("c1", "test_tool", "{\"i\":1}"),
            ("c2", "test_tool", "{\"i\":2}"),
            ("c3", "test_tool", "{\"i\":3}")));

        using var client = new ToolChatClient(inner, provider)
        {
            Budget = new RunBudget { MaxToolCalls = 2, MaxModelCalls = 5 },
        };

        var response = await client.GetResponseAsync(NewRequest());
        var run = Assert.IsType<ChatResponse>(response).ToolRun;

        Assert.NotNull(run);
        Assert.Equal(ToolLoopStopReason.BudgetExhausted, run!.StopReason);
        Assert.Equal(2, run.ToolCalls);
        Assert.Equal(1, run.RejectedCalls);
        Assert.Equal(2, provider.Calls.Count);
    }

    private sealed class DenyApprovalPolicy : IStepToolApprovalPolicy
    {
        public Int32 Calls { get; private set; }

        public ToolApprovalTier GetToolTier(String toolName)
        {
            Calls++;
            return ToolApprovalTier.Deny;
        }

        public Task<ToolApprovalResult> RequestApprovalAsync(String toolName, String? argumentsJson, CancellationToken cancellationToken = default)
            => Task.FromResult(ToolApprovalResult.Allow);

        public Task<ToolApprovalRequest?> CreateDeferredApprovalAsync(String toolName, String? argumentsJson, CancellationToken cancellationToken = default)
            => Task.FromResult<ToolApprovalRequest?>(null);
    }

    private sealed class AskApprovalPolicy : IStepToolApprovalPolicy
    {
        private readonly Boolean _approved;

        public AskApprovalPolicy(Boolean approved) => _approved = approved;

        public Int32 Requests { get; private set; }

        public ToolApprovalTier GetToolTier(String toolName) => ToolApprovalTier.Ask;

        public Task<ToolApprovalResult> RequestApprovalAsync(String toolName, String? argumentsJson, CancellationToken cancellationToken = default)
        {
            Requests++;
            return Task.FromResult(_approved ? ToolApprovalResult.Allow : ToolApprovalResult.Deny);
        }

        public Task<ToolApprovalRequest?> CreateDeferredApprovalAsync(String toolName, String? argumentsJson, CancellationToken cancellationToken = default)
            => Task.FromResult<ToolApprovalRequest?>(null);
    }

    [Fact]
    [DisplayName("自定义审批策略返回询问并被拒绝时不执行工具")]
    public async Task CustomApprovalPolicy_AskDenied_SkipsTool()
    {
        var inner = new FakeInnerClient();
        var provider = new FakeToolProvider();
        inner.Enqueue(ToolRound("tool", ("c1", "test_tool", "{}")));
        inner.Enqueue(Final("未执行"));
        var policy = new AskApprovalPolicy(false);
        using var client = new ToolChatClient(inner, provider) { ApprovalPolicy = policy };

        var response = await client.GetResponseAsync(NewRequest());

        Assert.Equal("未执行", response.Text);
        Assert.Equal(1, policy.Requests);
        Assert.Empty(provider.Calls);
    }

    [Fact]
    [DisplayName("自定义审批策略被注入后拦截工具执行，不调用原审批提供者")]
    public async Task CustomApprovalPolicy_DeniesToolAndSkipsProvider()
    {
        var inner = new FakeInnerClient();
        var provider = new FakeToolProvider();
        inner.Enqueue(ToolRound("tool", ("c1", "test_tool", "{}")));
        inner.Enqueue(Final("已拒绝"));
        var policy = new DenyApprovalPolicy();
        using var client = new ToolChatClient(inner, provider) { ApprovalPolicy = policy };

        var response = await client.GetResponseAsync(NewRequest());

        Assert.Equal("已拒绝", response.Text);
        Assert.True(policy.Calls >= 1);
        Assert.Empty(provider.Calls);
    }

    [Fact]
    [DisplayName("连续错误硬上限：连续整轮失败达到上限后以 MaxConsecutiveErrors 结束")]
    public async Task MaxConsecutiveErrors_Stops()
    {
        var inner = new FakeInnerClient();
        var provider = new FakeToolProvider { Throw = true };
        inner.Enqueue(ToolRound("tool", ("c1", "test_tool", "{\"i\":1}")));
        inner.Enqueue(ToolRound("tool", ("c2", "test_tool", "{\"i\":2}")));

        using var client = new ToolChatClient(inner, provider)
        {
            Budget = new RunBudget { MaxConsecutiveErrorRounds = 2 },
            EscalationThreshold = 10,
        };

        var response = await client.GetResponseAsync(NewRequest());
        var run = Assert.IsType<ChatResponse>(response).ToolRun;

        Assert.NotNull(run);
        Assert.Equal(ToolLoopStopReason.MaxConsecutiveErrors, run!.StopReason);
        Assert.Equal(2, run.ToolCalls);
        Assert.Equal(2, inner.Requests.Count);
    }

    [Fact]
    [DisplayName("单调用重复上限：同名同参第三次调用被拒绝，循环继续完成")]
    public async Task MaxRepeatedCalls_RejectsThirdCallAndCompletes()
    {
        var inner = new FakeInnerClient();
        var provider = new FakeToolProvider();
        inner.Enqueue(ToolRound("tool", ("c1", "test_tool", "{\"i\":1}")));
        inner.Enqueue(ToolRound("tool", ("c2", "test_tool", "{\"i\":1}")));
        inner.Enqueue(ToolRound("tool", ("c3", "test_tool", "{\"i\":1}")));
        inner.Enqueue(Final("done"));

        using var client = new ToolChatClient(inner, provider)
        {
            Budget = new RunBudget { MaxRepeatedCalls = 2 },
        };

        var response = await client.GetResponseAsync(NewRequest());
        var run = Assert.IsType<ChatResponse>(response).ToolRun;

        Assert.NotNull(run);
        Assert.Equal(ToolLoopStopReason.Completed, run!.StopReason);
        Assert.Equal(2, run.ToolCalls);
        Assert.Equal(1, run.RejectedCalls);
        Assert.Equal("done", response.Text);
    }

    [Fact]
    [DisplayName("轮次上限：最后一轮移除工具声明，强制模型用文字回答")]
    public async Task MaxIterations_RemovesToolsInFinalCall()
    {
        var inner = new FakeInnerClient();
        var provider = new FakeToolProvider();
        inner.Enqueue(ToolRound(null, ("c1", "test_tool", "{\"i\":1}")));
        inner.Enqueue(Final("final"));

        using var client = new ToolChatClient(inner, provider)
        {
            ToolSetting = new ToolSetting { ToolMaxIterations = 1 },
        };

        var response = await client.GetResponseAsync(NewRequest());
        var run = Assert.IsType<ChatResponse>(response).ToolRun;

        Assert.NotNull(run);
        Assert.Equal(ToolLoopStopReason.MaxIterations, run!.StopReason);
        Assert.Equal(2, run.ModelCalls);
        Assert.Equal("final", response.Text);
        Assert.Equal(2, inner.Requests.Count);
        Assert.True(inner.Requests[1].Tools == null || inner.Requests[1].Tools!.Count == 0);
    }

    [Fact]
    [DisplayName("默认不限制轮次：连续 12 轮工具调用后仍可在第 13 次模型调用正常结束")]
    public async Task DefaultToolSetting_AllowsMoreThanTenRounds()
    {
        var inner = new FakeInnerClient();
        var provider = new FakeToolProvider();
        for (var i = 0; i < 12; i++)
            inner.Enqueue(ToolRound(null, ($"c{i}", "test_tool", "{\"i\":1}")));
        inner.Enqueue(Final("done"));

        using var client = new ToolChatClient(inner, provider)
        {
            ToolSetting = new ToolSetting(),
        };

        var response = await client.GetResponseAsync(NewRequest());
        var run = Assert.IsType<ChatResponse>(response).ToolRun;

        Assert.NotNull(run);
        Assert.Equal(ToolLoopStopReason.Completed, run!.StopReason);
        Assert.Equal(13, run.ModelCalls);
        Assert.Equal(12, run.ToolCalls);
        Assert.Equal(12, provider.Calls.Count);
        Assert.Equal("done", response.Text);
        Assert.Equal(13, inner.Requests.Count);
        Assert.NotNull(inner.Requests[^1].Tools);
    }

    [Fact]
    [DisplayName("流式默认不限制轮次：连续 12 轮工具调用不会被强制收尾")]
    public async Task DefaultToolSetting_AllowsMoreThanTenRounds_Streaming()
    {
        var inner = new FakeInnerClient();
        var provider = new FakeToolProvider();
        for (var i = 0; i < 12; i++)
            inner.EnqueueStream(StreamToolRound($"c{i}", "{}"));
        inner.EnqueueStream(StreamFinal("done"));

        using var client = new ToolChatClient(inner, provider)
        {
            ToolSetting = new ToolSetting(),
        };

        ChatResponse? last = null;
        await foreach (var chunk in client.GetStreamingResponseAsync(NewRequest()))
        {
            if (chunk is ChatResponse response) last = response;
        }

        Assert.NotNull(last?.ToolRun);
        Assert.Equal(ToolLoopStopReason.Completed, last!.ToolRun!.StopReason);
        Assert.Equal(13, last.ToolRun.ModelCalls);
        Assert.Equal(12, last.ToolRun.ToolCalls);
        Assert.Equal(12, provider.Calls.Count);
        Assert.Equal(13, inner.Requests.Count);
    }

    [Fact]
    [DisplayName("运行结果：工具步耗时来自真实执行，不再恒为 0")]
    public async Task ToolRun_RecordsDuration()
    {
        var inner = new FakeInnerClient();
        var provider = new FakeToolProvider { DelayMs = 20 };
        inner.Enqueue(ToolRound(null, ("c1", "test_tool", "{\"i\":1}")));
        inner.Enqueue(Final("done"));

        using var client = new ToolChatClient(inner, provider)
        {
            ToolSetting = new ToolSetting { ToolMaxIterations = 1 },
        };

        var response = await client.GetResponseAsync(NewRequest());
        var run = Assert.IsType<ChatResponse>(response).ToolRun;

        Assert.NotNull(run);
        Assert.Single(run!.Steps);
        Assert.True(run.Steps[0].DurationMs >= 10, $"实际耗时 {run.Steps[0].DurationMs}ms");
    }

    [Fact]
    [DisplayName("并发共享客户端：每个响应携带独立的运行结果")]
    public async Task ConcurrentRequests_HaveIndependentRunResults()
    {
        using var client = new ToolChatClient(new EchoInnerClient(), new FakeToolProvider());

        var first = client.GetResponseAsync(new ChatRequest
        {
            Model = "test",
            Messages = [new ChatMessage { Role = "user", Content = "A" }],
        });
        var second = client.GetResponseAsync(new ChatRequest
        {
            Model = "test",
            Messages = [new ChatMessage { Role = "user", Content = "B" }],
        });

        var responses = await Task.WhenAll(first, second);
        var run1 = Assert.IsType<ChatResponse>(responses[0]).ToolRun;
        var run2 = Assert.IsType<ChatResponse>(responses[1]).ToolRun;

        Assert.Equal("A", responses[0].Text);
        Assert.Equal("B", responses[1].Text);
        Assert.NotNull(run1);
        Assert.NotNull(run2);
        Assert.Equal(1, run1!.ModelCalls);
        Assert.Equal(1, run2!.ModelCalls);
        Assert.Equal(ToolLoopStopReason.Completed, run1.StopReason);
        Assert.Equal(ToolLoopStopReason.Completed, run2.StopReason);
    }

    [Fact]
    [DisplayName("流式循环：最后一帧附带运行结果")]
    public async Task Streaming_EmitsRunResult()
    {
        var inner = new FakeInnerClient();
        var provider = new FakeToolProvider();
        inner.EnqueueStream(StreamToolRound("c1", "{\"i\":1}"));
        inner.EnqueueStream(StreamFinal("done"));

        using var client = new ToolChatClient(inner, provider);

        ChatResponse? last = null;
        await foreach (var chunk in client.GetStreamingResponseAsync(NewRequest()))
        {
            if (chunk is ChatResponse cr) last = cr;
        }

        Assert.NotNull(last);
        Assert.NotNull(last!.ToolRun);
        Assert.Equal(ToolLoopStopReason.Completed, last.ToolRun!.StopReason);
        Assert.Equal(1, last.ToolRun.ToolCalls);
        Assert.Equal(2, last.ToolRun.ModelCalls);
    }
}
