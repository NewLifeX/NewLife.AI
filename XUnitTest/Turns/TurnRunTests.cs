using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Models;
using NewLife.AI.Turns;
using Xunit;

namespace XUnitTest.Turns;

/// <summary>轮次运行时记录与登记表的单元测试</summary>
[DisplayName("轮次运行时记录测试")]
public class TurnRunTests
{
    [Fact]
    [DisplayName("追加事件后完成，可回放全部事件并保留用量")]
    public async Task AppendThenComplete_ReplaysEventsAndUsage()
    {
        var run = new TurnRun(101, 9);
        var usage = new UsageDetails { InputTokens = 3, OutputTokens = 4, TotalTokens = 7 };

        run.Append(new ChatStreamEvent { Type = "content_delta", Content = "你" });
        run.Append(new ChatStreamEvent { Type = "content_delta", Content = "好" });
        run.Append(new ChatStreamEvent { Type = "message_done", Usage = usage });

        Assert.True(run.TryComplete());
        Assert.Equal(TurnStatus.Completed, run.Status);
        Assert.True(run.IsTerminal);
        Assert.Equal(7, run.Usage?.TotalTokens);

        var events = new List<ChatStreamEvent>();
        await foreach (var ev in run.ReadEventsAsync(0))
            events.Add(ev);

        Assert.Equal(3, events.Count);
        Assert.Equal("你好", String.Concat(events.Where(e => e.Type == "content_delta").Select(e => e.Content)));
    }

    [Fact]
    [DisplayName("运行中的订阅者先收到实时事件，完成后自动结束")]
    public async Task LiveSubscriber_ReceivesEventsUntilCompleted()
    {
        var run = new TurnRun(102);
        var tcs = new TaskCompletionSource<List<ChatStreamEvent>>(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = Task.Run(async () =>
        {
            var list = new List<ChatStreamEvent>();
            await foreach (var ev in run.ReadEventsAsync(0))
                list.Add(ev);
            tcs.TrySetResult(list);
        });

        await Task.Delay(50);
        run.Append(new ChatStreamEvent { Type = "content_delta", Content = "A" });
        run.Append(new ChatStreamEvent { Type = "content_delta", Content = "B" });
        Assert.False(tcs.Task.IsCompleted);

        Assert.True(run.TryComplete(new UsageDetails { TotalTokens = 5 }));
        var events = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(2, events.Count);
        Assert.Equal("AB", String.Concat(events.Select(e => e.Content)));
    }

    [Fact]
    [DisplayName("取消后成为终态，后续完成或失败都不再生效")]
    public async Task Cancel_IsTerminal()
    {
        var run = new TurnRun(103);

        Assert.True(run.TryCancel());
        Assert.Equal(TurnStatus.Cancelled, run.Status);
        Assert.Equal("CANCELLED", run.ErrorCode);
        Assert.False(run.TryComplete());
        Assert.False(run.TryFail("late error"));
        Assert.Equal(TurnStatus.Cancelled, run.Status);

        run.Append(new ChatStreamEvent { Type = "content_delta", Content = "late" });
        var events = new List<ChatStreamEvent>();
        await foreach (var ev in run.ReadEventsAsync(0))
            events.Add(ev);
        Assert.Empty(events);
    }

    [Fact]
    [DisplayName("取消会触发本轮取消令牌，完成操作不会触发")]
    public void Cancel_SignalsCancellationToken()
    {
        var run = new TurnRun(106);
        Assert.False(run.CancellationToken.IsCancellationRequested);

        Assert.True(run.TryCancel());
        Assert.True(run.CancellationToken.IsCancellationRequested);

        var completed = new TurnRun(107);
        Assert.True(completed.TryComplete());
        Assert.False(completed.CancellationToken.IsCancellationRequested);
    }

    [Fact]
    [DisplayName("失败会记录错误码和错误信息，且不能再次完成")]
    public void Fail_RecordsError()
    {
        var run = new TurnRun(104);

        Assert.True(run.TryFail("provider unavailable", "STREAM_ERROR"));
        Assert.Equal(TurnStatus.Failed, run.Status);
        Assert.Equal("STREAM_ERROR", run.ErrorCode);
        Assert.Equal("provider unavailable", run.ErrorMessage);
        Assert.False(run.TryComplete());
    }

    [Fact]
    [DisplayName("从指定位置读取时跳过前面的事件")]
    public async Task ReadEventsFromOffset_SkipsEarlierEvents()
    {
        var run = new TurnRun(105);
        run.Append(new ChatStreamEvent { Type = "content_delta", Content = "0" });
        run.Append(new ChatStreamEvent { Type = "content_delta", Content = "1" });
        run.Append(new ChatStreamEvent { Type = "content_delta", Content = "2" });
        Assert.True(run.TryComplete());

        var events = new List<ChatStreamEvent>();
        await foreach (var ev in run.ReadEventsAsync(1))
            events.Add(ev);

        Assert.Equal(2, events.Count);
        Assert.Equal("1", events[0].Content);
        Assert.Equal("2", events[1].Content);
    }

    [Fact]
    [DisplayName("登记表按消息编号返回同一个运行记录，并可取消与移除")]
    public void Registry_ReusesRun_AndCancels()
    {
        var registry = new InMemoryTurnRunRegistry();
        var first = registry.GetOrCreate(201, 8);
        var second = registry.GetOrCreate(201);

        Assert.Same(first, second);
        Assert.Equal(8, first.ConversationId);
        Assert.Same(first, registry.Get(201));
        Assert.True(registry.TryCancel(201));
        Assert.Equal(TurnStatus.Cancelled, first.Status);
        Assert.False(registry.TryCancel(999));
        Assert.True(registry.Remove(201));
        Assert.Null(registry.Get(201));
    }

    [Fact]
    [DisplayName("并发完成、失败与取消只有一个操作能写入终态")]
    public async Task ConcurrentTerminalTransitions_HaveSingleWinner()
    {
        for (var round = 0; round < 32; round++)
        {
            var run = new TurnRun(300 + round);
            var tasks = Enumerable.Range(0, 12).Select(index => Task.Run(() => (index % 3) switch
            {
                0 => run.TryComplete(new UsageDetails { TotalTokens = index }),
                1 => run.TryFail("failed", "TEST"),
                _ => run.TryCancel(),
            })).ToArray();

            var results = await Task.WhenAll(tasks);
            Assert.Equal(1, results.Count(static result => result));
            Assert.True(run.IsTerminal);
            if (run.Status == TurnStatus.Failed) Assert.Equal("failed", run.ErrorMessage);
            if (run.Status == TurnStatus.Cancelled) Assert.Equal("CANCELLED", run.ErrorCode);
        }
    }

    [Fact]
    [DisplayName("取消回调抛异常时仍通知等待中的订阅者并保留取消终态")]
    public async Task CancelCallbackThrows_StillNotifiesSubscribers()
    {
        var run = new TurnRun(204);
        using var registration = run.CancellationToken.Register(static () => { throw new InvalidOperationException("callback failed"); });
        var reader = Task.Run(async () =>
        {
            await foreach (var _ in run.ReadEventsAsync(0)) { }
        });

        await Task.Delay(50);
        Assert.Throws<AggregateException>(() => { run.TryCancel(); });
        await reader.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(TurnStatus.Cancelled, run.Status);
        Assert.Equal("CANCELLED", run.ErrorCode);
    }

    [Fact]
    [DisplayName("追加事件时从零开始连续分配序号，供断线后从上次位置继续")]
    public async Task Append_AssignsContinuousSequenceNumbers()
    {
        var run = new TurnRun(202);
        var first = ChatStreamEvent.ContentDelta("A");
        var second = ChatStreamEvent.ContentDelta("B");
        var done = ChatStreamEvent.MessageDone();
        run.Append(first);
        run.Append(second);
        run.Append(done);
        Assert.True(run.TryComplete());

        var events = new List<ChatStreamEvent>();
        await foreach (var ev in run.ReadEventsAsync(0))
            events.Add(ev);

        Assert.Equal([0, 1, 2], events.ConvertAll(e => e.Seq!.Value));
        var tail = new List<ChatStreamEvent>();
        await foreach (var ev in run.ReadEventsAsync(2))
            tail.Add(ev);
        var only = Assert.Single(tail);
        Assert.Equal(2, only.Seq);
        Assert.Equal("message_done", only.Type);
    }

    [Fact]
    [DisplayName("登记表复用运行中记录，已终止记录在下一轮开始时重建")]
    public void Registry_ReusesRunning_ReplacesTerminal()
    {
        var registry = new InMemoryTurnRunRegistry();
        var first = registry.GetOrCreate(203, 9);
        Assert.Same(first, registry.GetOrCreate(203));

        Assert.True(first.TryComplete());
        Assert.Same(first, registry.Get(203));

        var second = registry.GetOrCreate(203, 9);
        Assert.NotSame(first, second);
        Assert.Equal(TurnStatus.Running, second.Status);
        Assert.Same(second, registry.Get(203));
    }
}
