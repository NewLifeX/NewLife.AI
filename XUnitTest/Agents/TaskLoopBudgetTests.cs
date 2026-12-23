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
using NewLife.AI.Models;
using NewLife.AI.Services;
using NewLife.AI.Tools;
using Xunit;

namespace XUnitTest.Agents;

/// <summary>TaskLoop 任务级预算：跨外层轮次与检查点恢复累计，内层工具循环受剩余额度约束</summary>
[DisplayName("TaskLoop 任务级预算测试")]
public class TaskLoopBudgetTests
{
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

        public IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public void Dispose() { }
    }

    private sealed class ToolProvider : IToolProvider
    {
        public Int32 Calls { get; private set; }

        public IList<ChatTool> GetTools(ISet<String>? filterNames = null)
            =>
            [
                new ChatTool
                {
                    Type = "function",
                    Function = new FunctionDefinition
                    {
                        Name = "test_tool",
                        Description = "测试工具",
                        Parameters = new Dictionary<String, Object> { ["type"] = "object" },
                    },
                }
            ];

        public Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult<IToolResult>(new ToolResult("ok"));
        }
    }

    private sealed class DeferredApprovalProvider : IToolApprovalProvider, IToolTierProvider, IDeferredToolApprovalProvider
    {
        public ToolApprovalTier GetToolTier(String toolName) => ToolApprovalTier.Ask;

        public Task<ToolApprovalResult> RequestApprovalAsync(String toolName, String? argumentsJson, CancellationToken cancellationToken = default)
            => Task.FromResult(ToolApprovalResult.Deny);

        public Task<ToolApprovalRequest?> CreateApprovalRequestAsync(String toolName, String? argumentsJson, CancellationToken cancellationToken = default)
            => Task.FromResult<ToolApprovalRequest?>(new ToolApprovalRequest
            {
                Id = "approval-1",
                ToolName = toolName,
                Arguments = argumentsJson,
            });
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

    private static DelegateTaskEvaluator ContinueEvaluator() => new((context, cancellationToken) =>
        new ValueTask<TaskEvaluation>(TaskEvaluation.Continue("again")));

    private static async Task<List<TaskStep>> CollectAsync(TaskLoop loop, ITaskEvaluator evaluator)
    {
        var steps = new List<TaskStep>();
        await foreach (var step in loop.RunAsync("goal", null, evaluator))
            steps.Add(step);
        return steps;
    }

    [Fact]
    [DisplayName("MaxModelCalls=2 且外层 max5：每轮一次模型，共两次后以 BudgetExhausted 停止")]
    public async Task MaxModelCalls_StopsAcrossOuterIterations()
    {
        var inner = new ScriptedClient();
        for (var i = 0; i < 5; i++)
            inner.Enqueue(Final($"working {i + 1}"));
        var loop = new TaskLoop(inner)
        {
            Options = new TaskLoopOptions
            {
                MaxIterations = 5,
                MaxConsecutiveNoProgress = 0,
                Budget = new RunBudget { MaxModelCalls = 2 },
            },
        };

        var steps = await CollectAsync(loop, ContinueEvaluator());

        Assert.Equal(2, inner.Requests.Count);
        Assert.Equal(2, steps.Count);
        Assert.Null(steps[0].StopReason);
        Assert.Equal(TaskLoopStopReason.BudgetExhausted, steps[^1].StopReason);
        Assert.Equal(2, steps[^1].TotalModelCalls);
    }

    [Fact]
    [DisplayName("ToolSetting 上的 RunBudget 同样提升为任务级总上限")]
    public async Task ToolSettingBudget_StopsAcrossOuterIterations()
    {
        var inner = new ScriptedClient();
        inner.Enqueue(Final("first"));
        inner.Enqueue(Final("second"));
        var setting = new ToolSetting { Budget = new RunBudget { MaxModelCalls = 1 } };
        var loop = new TaskLoop(inner, setting)
        {
            Options = new TaskLoopOptions { MaxIterations = 5, MaxConsecutiveNoProgress = 0 },
        };

        var steps = await CollectAsync(loop, ContinueEvaluator());

        Assert.Single(inner.Requests);
        Assert.Single(steps);
        Assert.Equal(TaskLoopStopReason.BudgetExhausted, steps[0].StopReason);
        Assert.Equal(1, steps[0].TotalModelCalls);
    }

    [Fact]
    [DisplayName("MaxToolCalls=2：两个外层轮次各执行一个工具后停止，第三个模型工具轮不再开始")]
    public async Task MaxToolCalls_StopsAcrossOuterIterations()
    {
        var inner = new ScriptedClient();
        inner.Enqueue(ToolRound("c1", "{}"));
        inner.Enqueue(Final("round 1 done"));
        inner.Enqueue(ToolRound("c2", "{}"));
        inner.Enqueue(Final("round 2 done"));
        var provider = new ToolProvider();
        var evaluatorCalls = 0;
        var evaluator = new DelegateTaskEvaluator((context, cancellationToken) =>
        {
            evaluatorCalls++;
            return new ValueTask<TaskEvaluation>(TaskEvaluation.Continue("again"));
        });
        var loop = new TaskLoop(inner, new ToolSetting { ToolMaxIterations = 1 }, provider)
        {
            Options = new TaskLoopOptions
            {
                MaxIterations = 5,
                MaxConsecutiveNoProgress = 0,
                Budget = new RunBudget { MaxModelCalls = 10, MaxToolCalls = 2 },
            },
        };

        var steps = await CollectAsync(loop, evaluator);

        Assert.Equal(2, provider.Calls);
        Assert.Equal(4, inner.Requests.Count);
        Assert.Equal(2, steps.Count);
        Assert.Equal(TaskLoopStopReason.BudgetExhausted, steps[^1].StopReason);
        Assert.Equal(2, steps[^1].TotalToolCalls);
        Assert.Equal(1, evaluatorCalls);
    }

    [Fact]
    [DisplayName("RunBudget.MaxDuration 到期后不再发起下一轮模型调用")]
    public async Task MaxDuration_StopsBeforeNextIteration()
    {
        var inner = new ScriptedClient();
        for (var i = 0; i < 5; i++)
            inner.Enqueue(Final($"working {i + 1}"));
        var evaluator = new DelegateTaskEvaluator((context, cancellationToken) =>
        {
            Thread.Sleep(250);
            return new ValueTask<TaskEvaluation>(TaskEvaluation.Continue("again"));
        });
        var loop = new TaskLoop(inner)
        {
            Options = new TaskLoopOptions
            {
                MaxIterations = 5,
                MaxConsecutiveNoProgress = 0,
                Budget = new RunBudget { MaxDuration = TimeSpan.FromMilliseconds(100), MaxModelCalls = 10 },
            },
        };

        var steps = await CollectAsync(loop, evaluator);

        Assert.Single(inner.Requests);
        Assert.Equal(1, steps[^1].TotalModelCalls);
        Assert.Equal(TaskLoopStopReason.BudgetExhausted, steps[^1].StopReason);
    }

    [Fact]
    [DisplayName("从检查点恢复：已消耗的模型调用次数不重置，只为剩余额度再调用一次")]
    public async Task CheckpointResume_DoesNotResetConsumedModelCalls()
    {
        var store = new InMemoryTaskCheckpointStore();
        var options = new TaskLoopOptions
        {
            MaxIterations = 5,
            MaxConsecutiveNoProgress = 0,
            TaskId = "budget-resume",
            CheckpointStore = store,
            Resume = true,
            Budget = new RunBudget { MaxModelCalls = 2 },
        };
        var evaluator = ContinueEvaluator();
        var firstInner = new ScriptedClient();
        firstInner.Enqueue(Final("working"));
        var first = new TaskLoop(firstInner) { Options = options };

        await using (var enumerator = first.RunAsync("goal", null, evaluator).GetAsyncEnumerator())
        {
            Assert.True(await enumerator.MoveNextAsync());
            Assert.Null(enumerator.Current.StopReason);
        }
        Assert.Single(firstInner.Requests);
        var saved = await store.LoadAsync("budget-resume");
        Assert.NotNull(saved);
        Assert.Equal(1, saved!.TotalModelCalls);
        Assert.Null(saved.StopReason);

        var secondInner = new ScriptedClient();
        secondInner.Enqueue(Final("finished"));
        var second = new TaskLoop(secondInner) { Options = options };
        var steps = await CollectAsync(second, evaluator);

        Assert.Single(secondInner.Requests);
        Assert.Single(steps);
        Assert.Equal(2, steps[0].Iteration);
        Assert.Equal(2, steps[0].TotalModelCalls);
        Assert.Equal(TaskLoopStopReason.BudgetExhausted, steps[0].StopReason);
        var checkpoint = await store.LoadAsync("budget-resume");
        Assert.Equal(2, checkpoint!.TotalModelCalls);
        Assert.Equal(TaskLoopStopReason.BudgetExhausted, checkpoint.StopReason);
    }

    [Fact]
    [DisplayName("MaxRepeatedCalls 跨外层轮次累计：第二轮同参工具调用被拒绝，不再执行")]
    public async Task MaxRepeatedCalls_CountsAcrossOuterIterations()
    {
        var inner = new ScriptedClient();
        inner.Enqueue(ToolRound("c1", "{\"x\":1}"));
        inner.Enqueue(Final("round 1 done"));
        inner.Enqueue(ToolRound("c2", "{\"x\":1}"));
        inner.Enqueue(Final("round 2 done"));
        var provider = new ToolProvider();
        var evaluator = new DelegateTaskEvaluator((context, cancellationToken) =>
            new ValueTask<TaskEvaluation>(context.Iteration >= 2 ? TaskEvaluation.Done("ok") : TaskEvaluation.Continue("again")));
        var loop = new TaskLoop(inner, new ToolSetting { ToolMaxIterations = 1 }, provider)
        {
            Options = new TaskLoopOptions
            {
                MaxIterations = 5,
                MaxConsecutiveNoProgress = 0,
                Budget = new RunBudget { MaxModelCalls = 10, MaxRepeatedCalls = 1 },
            },
        };

        var steps = await CollectAsync(loop, evaluator);

        Assert.Equal(1, provider.Calls);
        Assert.Equal(2, steps.Count);
        Assert.Equal(1, steps[0].ToolRun!.ToolCalls);
        Assert.Equal(0, steps[1].ToolRun!.ToolCalls);
        Assert.Equal(1, steps[1].ToolRun!.RejectedCalls);
        Assert.Equal(TaskLoopStopReason.Completed, steps[^1].StopReason);
    }

    [Fact]
    [DisplayName("等待审批不重复计费：恢复后只执行挂起工具并继续一次模型，任务总计两次模型调用")]
    public async Task WaitingForApproval_DoesNotDoubleCount()
    {
        var store = new InMemoryTaskCheckpointStore();
        var options = new TaskLoopOptions
        {
            MaxIterations = 5,
            MaxConsecutiveNoProgress = 0,
            TaskId = "approval-budget",
            CheckpointStore = store,
            DeferApprovals = true,
            Budget = new RunBudget { MaxModelCalls = 3 },
        };
        var inner = new ScriptedClient();
        inner.Enqueue(ToolRound("c1", "{}"));
        inner.Enqueue(Final("done"));
        var provider = new ToolProvider();
        var approval = new DeferredApprovalProvider();
        var evaluator = new DelegateTaskEvaluator((context, cancellationToken) =>
            new ValueTask<TaskEvaluation>(TaskEvaluation.Done("ok")));

        var first = new TaskLoop(inner, new ToolSetting(), provider)
        {
            Options = options,
            ApprovalProvider = approval,
        };
        var firstSteps = await CollectAsync(first, evaluator);

        Assert.Single(firstSteps);
        Assert.Equal(TaskLoopStopReason.WaitingForApproval, firstSteps[0].StopReason);
        Assert.Equal(0, provider.Calls);
        Assert.Equal(1, firstSteps[0].TotalModelCalls);
        var pending = Assert.Single(firstSteps[0].ToolRun!.PendingApprovals);

        options.ApprovalResponses = [new ToolApprovalResponse { RequestId = pending.Id, Approved = true }];
        var second = new TaskLoop(inner, new ToolSetting(), provider)
        {
            Options = options,
            ApprovalProvider = approval,
        };
        var secondSteps = await CollectAsync(second, evaluator);

        Assert.Single(secondSteps);
        Assert.Equal(TaskLoopStopReason.Completed, secondSteps[0].StopReason);
        Assert.Equal(1, provider.Calls);
        Assert.Equal(1, secondSteps[0].TotalToolCalls);
        Assert.Equal(2, secondSteps[0].TotalModelCalls);
        Assert.Equal(2, inner.Requests.Count);
    }

    [Fact]
    [DisplayName("取消不记成普通失败也不重复计费：被取消的第二次调用不计入模型调用总数")]
    public async Task Cancelled_CallIsNotCounted()
    {
        using var cts = new CancellationTokenSource();
        var calls = 0;
        var loop = new TaskLoop((messages, cancellationToken) =>
        {
            calls++;
            if (calls == 1) return Task.FromResult<IChatResponse>(Final("first"));

            cts.Cancel();
            return Task.FromException<IChatResponse>(new OperationCanceledException(cts.Token));
        })
        {
            Options = new TaskLoopOptions
            {
                MaxIterations = 5,
                MaxConsecutiveNoProgress = 0,
                Budget = new RunBudget { MaxModelCalls = 5 },
            },
        };

        var steps = new List<TaskStep>();
        await foreach (var step in loop.RunAsync("goal", null, ContinueEvaluator(), cts.Token))
            steps.Add(step);

        Assert.Equal(2, calls);
        Assert.Equal(2, steps.Count);
        Assert.Equal(TaskLoopStopReason.Cancelled, steps[^1].StopReason);
        Assert.Equal(1, steps[^1].TotalModelCalls);
    }
}
