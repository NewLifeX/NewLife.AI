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
}
