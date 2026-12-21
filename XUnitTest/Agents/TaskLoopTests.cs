#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Agents;
using NewLife.AI.Clients;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using Xunit;

namespace XUnitTest.Agents;

/// <summary>TaskLoop 外层任务循环测试</summary>
public class TaskLoopTests
{
    private static ChatResponse Final(String text)
    {
        var response = new ChatResponse { Object = "chat.completion" };
        response.Add(text, null, FinishReason.Stop);
        return response;
    }

    private static ChatResponse ToolRound(String id, String name)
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
                    Function = new FunctionCall { Name = name, Arguments = "{}" },
                }
            ],
        };
        return response;
    }

    [Fact]
    [DisplayName("任务循环：评估失败两次后成功，反馈进入下一轮")]
    public async Task Evaluator_FailsTwiceThenCompletes()
    {
        var attempts = 0;
        var messageCounts = new List<Int32>();
        var loop = new TaskLoop((messages, cancellationToken) =>
        {
            attempts++;
            return Task.FromResult<IChatResponse>(Final($"attempt {attempts}"));
        })
        {
            Options = new TaskLoopOptions { MaxIterations = 5 },
        };

        var evaluator = new DelegateTaskEvaluator((context, cancellationToken) =>
        {
            messageCounts.Add(context.Messages.Count);
            var result = context.Iteration >= 3
                ? TaskEvaluation.Done("ok")
                : TaskEvaluation.Continue($"retry {context.Iteration}");
            return new ValueTask<TaskEvaluation>(result);
        });

        var steps = new List<TaskStep>();
        await foreach (var step in loop.RunAsync("goal", "system", evaluator))
            steps.Add(step);

        Assert.Equal(3, steps.Count);
        Assert.Equal(3, attempts);
        Assert.Equal(TaskLoopStopReason.Completed, steps[^1].StopReason);
        Assert.Equal("retry 1", steps[0].Evaluation?.Feedback);
        Assert.Equal(3, messageCounts[0]);
        Assert.Equal(5, messageCounts[1]);
        Assert.Equal(7, messageCounts[2]);
    }

    [Fact]
    [DisplayName("任务循环：不释放调用方传入的客户端")]
    public async Task InnerClient_NotDisposedAcrossRounds()
    {
        var client = new DisposeTrackingClient();
        var loop = new TaskLoop(client, null)
        {
            Options = new TaskLoopOptions { MaxIterations = 3, MaxConsecutiveNoProgress = 0 },
        };

        var evaluator = new DelegateTaskEvaluator((context, cancellationToken) =>
        {
            var result = context.Iteration >= 2
                ? TaskEvaluation.Done("ok")
                : TaskEvaluation.Continue("again");
            return new ValueTask<TaskEvaluation>(result);
        });

        var steps = new List<TaskStep>();
        await foreach (var step in loop.RunAsync("goal", null, evaluator))
            steps.Add(step);

        Assert.Equal(2, steps.Count);
        Assert.Equal(TaskLoopStopReason.Completed, steps[^1].StopReason);
        Assert.Equal(0, client.DisposeCount);
    }

    [Fact]
    [DisplayName("任务循环：达到最大轮数时在最后一轮标记 MaxIterations")]
    public async Task MaxIterations_StopsOnLastStep()
    {
        var loop = new TaskLoop((messages, cancellationToken) => Task.FromResult<IChatResponse>(Final("working")))
        {
            Options = new TaskLoopOptions { MaxIterations = 2, MaxConsecutiveNoProgress = 0 },
        };

        var evaluator = new DelegateTaskEvaluator((context, cancellationToken) =>
            new ValueTask<TaskEvaluation>(TaskEvaluation.Continue("again")));

        var steps = new List<TaskStep>();
        await foreach (var step in loop.RunAsync("goal", null, evaluator))
            steps.Add(step);

        Assert.Equal(2, steps.Count);
        Assert.Equal(TaskLoopStopReason.MaxIterations, steps[^1].StopReason);
    }

    [Fact]
    [DisplayName("任务循环：连续无进展时提前停止")]
    public async Task NoProgress_Stops()
    {
        var loop = new TaskLoop((messages, cancellationToken) => Task.FromResult<IChatResponse>(Final("same")))
        {
            Options = new TaskLoopOptions { MaxIterations = 10, MaxConsecutiveNoProgress = 2 },
        };

        var evaluator = new DelegateTaskEvaluator((context, cancellationToken) =>
            new ValueTask<TaskEvaluation>(TaskEvaluation.Continue("same feedback")));

        var steps = new List<TaskStep>();
        await foreach (var step in loop.RunAsync("goal", null, evaluator))
            steps.Add(step);

        Assert.Equal(3, steps.Count);
        Assert.Equal(TaskLoopStopReason.NoProgress, steps[^1].StopReason);
    }

    [Fact]
    [DisplayName("进程退出码评估器：命令成功时判定完成")]
    public async Task ProcessExitEvaluator_DetectsSuccess()
    {
        var evaluator = new ProcessExitEvaluator("dotnet", "--version");
        var result = await evaluator.EvaluateAsync(new TaskEvaluationContext());

        Assert.True(result.IsDone);
    }

    [Fact]
    [DisplayName("完成标记评估器：出现标记才算完成")]
    public async Task CompletionMarker_Works()
    {
        var evaluator = new CompletionMarkerEvaluator("DONE");

        var done = await evaluator.EvaluateAsync(new TaskEvaluationContext { Output = "all DONE" });
        Assert.True(done.IsDone);

        var cont = await evaluator.EvaluateAsync(new TaskEvaluationContext { Output = "still working" });
        Assert.False(cont.IsDone);
        Assert.Contains("DONE", cont.Feedback);
    }

    [Fact]
    [DisplayName("LLM 评委：DONE 判定完成，CONTINUE 作为反馈")]
    public async Task LlmJudge_ParsesVerdict()
    {
        var evaluator = new LlmJudgeEvaluator((prompt, output, cancellationToken) =>
            Task.FromResult(output.Contains("ok") ? "DONE" : "CONTINUE 还需要补充"));

        var done = await evaluator.EvaluateAsync(new TaskEvaluationContext { Output = "ok" });
        Assert.True(done.IsDone);

        var cont = await evaluator.EvaluateAsync(new TaskEvaluationContext { Output = "not yet" });
        Assert.False(cont.IsDone);
        Assert.Contains("还需要补充", cont.Feedback);
    }

    [Fact]
    [DisplayName("组合评估器：全部通过才算完成")]
    public async Task Composite_RequireAll()
    {
        var yes = new DelegateTaskEvaluator((context, cancellationToken) => new ValueTask<TaskEvaluation>(TaskEvaluation.Done("yes")));
        var no = new DelegateTaskEvaluator((context, cancellationToken) => new ValueTask<TaskEvaluation>(TaskEvaluation.Continue("no")));
        var all = new CompositeEvaluator(yes, no);

        var result = await all.EvaluateAsync(new TaskEvaluationContext());
        Assert.False(result.IsDone);
        Assert.Contains("no", result.Feedback);

        var any = new CompositeEvaluator(yes, no) { RequireAll = false };
        var anyResult = await any.EvaluateAsync(new TaskEvaluationContext());
        Assert.True(anyResult.IsDone);
    }

    [Fact]
    [DisplayName("任务循环：等待审批时停止，审批响应后重跑同一轮")]
    public async Task WaitingForApproval_StopsAndResumesSameIteration()
    {
        var store = new InMemoryTaskCheckpointStore();
        var options = new TaskLoopOptions
        {
            MaxIterations = 5,
            TaskId = "approval-task",
            CheckpointStore = store,
        };

        var evaluatorCalls = 0;
        var evaluator = new DelegateTaskEvaluator((context, cancellationToken) =>
        {
            evaluatorCalls++;
            return new ValueTask<TaskEvaluation>(TaskEvaluation.Done("ok"));
        });

        var first = new TaskLoop((messages, cancellationToken) =>
        {
            var response = Final("waiting");
            response.ToolRun = new ToolRunResult
            {
                StopReason = ToolLoopStopReason.WaitingForApproval,
                PendingApprovals =
                [
                    new ToolApprovalRequest { Id = "approval-1", ToolCallId = "c1", ToolName = "test_tool" },
                ],
            };
            return Task.FromResult<IChatResponse>(response);
        })
        {
            Options = options,
        };

        var firstSteps = new List<TaskStep>();
        await foreach (var step in first.RunAsync("goal", "system", evaluator))
            firstSteps.Add(step);

        Assert.Single(firstSteps);
        Assert.Equal(TaskLoopStopReason.WaitingForApproval, firstSteps[0].StopReason);
        Assert.Equal(0, evaluatorCalls);

        var checkpoint = await store.LoadAsync("approval-task");
        Assert.NotNull(checkpoint);
        Assert.Equal(TaskLoopStopReason.WaitingForApproval, checkpoint!.StopReason);
        Assert.Single(checkpoint.PendingApprovals);

        options.ApprovalResponses =
        [
            new ToolApprovalResponse { RequestId = "approval-1", Approved = true },
        ];

        var second = new TaskLoop((messages, cancellationToken) => Task.FromResult<IChatResponse>(Final("done")))
        {
            Options = options,
        };

        var secondSteps = new List<TaskStep>();
        await foreach (var step in second.RunAsync("goal", "system", evaluator))
            secondSteps.Add(step);

        Assert.Single(secondSteps);
        Assert.Equal(1, secondSteps[0].Iteration);
        Assert.Equal(TaskLoopStopReason.Completed, secondSteps[0].StopReason);
        Assert.Equal(1, evaluatorCalls);
    }

    [Fact]
    [DisplayName("TaskLoop 审批恢复：保存完整工具消息并在批准后执行一次")]
    public async Task ApprovalResume_RestoresToolRoundMessages()
    {
        var store = new InMemoryTaskCheckpointStore();
        var options = new TaskLoopOptions
        {
            MaxIterations = 5,
            TaskId = "approval-real",
            CheckpointStore = store,
            DeferApprovals = true,
        };
        var toolProvider = new ApprovalTestToolProvider();
        var approvalProvider = new TestDeferredApprovalProvider();
        var inner = new ScriptedApprovalClient();
        inner.Enqueue(ToolRound("c1", "test_tool"));
        inner.Enqueue(Final("done"));
        var evaluatorCalls = 0;
        var evaluator = new DelegateTaskEvaluator((context, cancellationToken) =>
        {
            evaluatorCalls++;
            return new ValueTask<TaskEvaluation>(TaskEvaluation.Done("ok"));
        });

        var first = new TaskLoop(inner, new ToolSetting(), toolProvider)
        {
            Options = options,
            ApprovalProvider = approvalProvider,
        };
        var firstSteps = new List<TaskStep>();
        await foreach (var step in first.RunAsync("goal", "system", evaluator))
            firstSteps.Add(step);

        Assert.Single(firstSteps);
        Assert.Equal(TaskLoopStopReason.WaitingForApproval, firstSteps[0].StopReason);
        var checkpoint = await store.LoadAsync("approval-real");
        Assert.NotNull(checkpoint);
        Assert.Contains(checkpoint!.Messages, m => m.Role == "assistant" && m.ToolCalls is { Count: > 0 });
        Assert.Equal(0, toolProvider.Calls);

        options.ApprovalResponses =
        [
            new ToolApprovalResponse { RequestId = "approval-1", Approved = true },
        ];
        var second = new TaskLoop(inner, new ToolSetting(), toolProvider)
        {
            Options = options,
            ApprovalProvider = approvalProvider,
        };
        var secondSteps = new List<TaskStep>();
        await foreach (var step in second.RunAsync("goal", "system", evaluator))
            secondSteps.Add(step);

        Assert.Single(secondSteps);
        Assert.Equal(1, secondSteps[0].Iteration);
        Assert.Equal(TaskLoopStopReason.Completed, secondSteps[0].StopReason);
        Assert.Equal("done", secondSteps[0].Output);
        Assert.Equal(1, toolProvider.Calls);
        Assert.Equal(1, evaluatorCalls);
        Assert.Equal(2, inner.Requests.Count);
    }

    [Fact]
    [DisplayName("长任务集成：编译/测试失败后带反馈重跑，第二次通过")]
    public async Task ProcessExitEvaluator_RetriesAfterFailure()
    {
        var directory = Path.Combine(Path.GetTempPath(), "nlai-task-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            String fileName;
            String arguments;
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                var script = Path.Combine(directory, "check.cmd");
                File.WriteAllText(script, "@echo off\r\nif exist \"%~dp0marker.txt\" exit /b 0\r\necho first failure>\"%~dp0marker.txt\"\r\nexit /b 1\r\n");
                fileName = "cmd.exe";
                arguments = "/c \"" + script + "\"";
            }
            else
            {
                var script = Path.Combine(directory, "check.sh");
                File.WriteAllText(script, "#!/bin/sh\nif [ -f \"$(dirname \"$0\")/marker.txt\" ]; then exit 0; fi\ntouch \"$(dirname \"$0\")/marker.txt\"\nexit 1\n");
                fileName = "/bin/sh";
                arguments = script;
            }

            var evaluator = new ProcessExitEvaluator(fileName, arguments) { TimeoutSeconds = 30 };
            var loop = new TaskLoop((messages, cancellationToken) => Task.FromResult<IChatResponse>(Final("attempt")))
            {
                Options = new TaskLoopOptions { MaxIterations = 3, MaxConsecutiveNoProgress = 0 },
            };

            var steps = new List<TaskStep>();
            await foreach (var step in loop.RunAsync("goal", null, evaluator))
                steps.Add(step);

            Assert.Equal(2, steps.Count);
            Assert.False(steps[0].Evaluation?.IsDone);
            Assert.Contains("exit code", steps[0].Evaluation?.Feedback);
            Assert.Equal(TaskLoopStopReason.Completed, steps[^1].StopReason);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    private sealed class DisposeTrackingClient : IChatClient
    {
        public Int32 DisposeCount { get; private set; }

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult<IChatResponse>(Final("round"));

        public IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public void Dispose() => DisposeCount++;
    }

    private sealed class ScriptedApprovalClient : IChatClient
    {
        private readonly Queue<IChatResponse> _responses = new();

        public List<IChatRequest> Requests { get; } = [];

        public void Enqueue(IChatResponse response) => _responses.Enqueue(response);

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            return Task.FromResult(_responses.Dequeue());
        }

        public IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public void Dispose() { }
    }

    private sealed class ApprovalTestToolProvider : IToolProvider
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
                        Description = "Approval test tool",
                        Parameters = new Dictionary<String, Object> { ["type"] = "object" },
                    },
                }
            ];

        public Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult<IToolResult>(new ToolResult("tool-ok"));
        }
    }

    private sealed class TestDeferredApprovalProvider : IDeferredToolApprovalProvider
    {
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
}
