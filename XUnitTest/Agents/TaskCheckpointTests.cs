#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Agents;
using NewLife.AI.Clients;
using NewLife.AI.Models;
using Xunit;

namespace XUnitTest.Agents;

/// <summary>TaskCheckpoint 任务存档与恢复测试</summary>
public class TaskCheckpointTests
{
    private static ChatResponse Final(String text)
    {
        var response = new ChatResponse { Object = "chat.completion" };
        response.Add(text, null, FinishReason.Stop);
        return response;
    }

    [Fact]
    [DisplayName("任务存档：第一轮后中断，第二次运行从检查点继续")]
    public async Task TaskLoop_ResumesFromCheckpoint()
    {
        var store = new InMemoryTaskCheckpointStore();
        var options = new TaskLoopOptions
        {
            MaxIterations = 5,
            TaskId = "task-1",
            CheckpointStore = store,
        };

        var first = new TaskLoop((messages, cancellationToken) => Task.FromResult<IChatResponse>(Final("first")))
        {
            Options = options,
        };
        var firstEvaluator = new DelegateTaskEvaluator((context, cancellationToken) =>
            new ValueTask<TaskEvaluation>(TaskEvaluation.Continue("retry")));

        await foreach (var step in first.RunAsync("goal", "system", firstEvaluator))
        {
            // 模拟进程在第一次任务循环后中断
            break;
        }

        var checkpoint = await store.LoadAsync("task-1");
        Assert.NotNull(checkpoint);
        Assert.Equal(1, checkpoint!.Iteration);
        Assert.Null(checkpoint.StopReason);
        Assert.Equal(4, checkpoint.Messages.Count);

        var restoredMessageCount = 0;
        var second = new TaskLoop((messages, cancellationToken) =>
        {
            restoredMessageCount = messages.Count;
            return Task.FromResult<IChatResponse>(Final("final"));
        })
        {
            Options = options,
        };
        var secondEvaluator = new DelegateTaskEvaluator((context, cancellationToken) =>
            new ValueTask<TaskEvaluation>(TaskEvaluation.Done("ok")));

        var steps = new List<TaskStep>();
        await foreach (var step in second.RunAsync("goal", "system", secondEvaluator))
            steps.Add(step);

        Assert.Single(steps);
        Assert.Equal(TaskLoopStopReason.Completed, steps[0].StopReason);
        Assert.Equal(2, steps[0].Iteration);
        Assert.Equal(4, restoredMessageCount);
    }

    [Fact]
    [DisplayName("文件检查点：保存、加载、列出、删除")]
    public async Task FileStore_RoundTrips()
    {
        var directory = Path.Combine(Path.GetTempPath(), "nlai-ckpt-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new FileTaskCheckpointStore(directory);
            var checkpoint = new TaskCheckpoint
            {
                TaskId = "task/1",
                Goal = "goal",
                Messages = [new ChatMessage { Role = "user", Content = "hi" }],
                TotalModelCalls = 2,
                State = new Dictionary<String, Object?> { ["plan"] = "step1" },
            };

            await store.SaveAsync(checkpoint);

            var loaded = await store.LoadAsync("task/1");
            Assert.NotNull(loaded);
            Assert.Equal("goal", loaded!.Goal);
            Assert.Single(loaded.Messages);
            Assert.Equal("hi", loaded.Messages[0].Content as String);
            Assert.Equal(2, loaded.TotalModelCalls);
            Assert.Equal("step1", loaded.State["plan"]?.ToString());

            var list = await store.ListAsync();
            Assert.Single(list);

            Assert.True(await store.DeleteAsync("task/1"));
            Assert.Null(await store.LoadAsync("task/1"));
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }
}
