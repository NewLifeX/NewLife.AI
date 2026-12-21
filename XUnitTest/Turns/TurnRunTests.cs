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
    public void Cancel_IsTerminal()
    {
        var run = new TurnRun(103);

        Assert.True(run.TryCancel());
        Assert.Equal(TurnStatus.Cancelled, run.Status);
        Assert.Equal("CANCELLED", run.ErrorCode);
        Assert.False(run.TryComplete());
        Assert.False(run.TryFail("late error"));
        Assert.Equal(TurnStatus.Cancelled, run.Status);

        run.Append(new ChatStreamEvent { Type = "content_delta", Content = "late" });
        Assert.Equal(0, run.EventCount);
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
}
