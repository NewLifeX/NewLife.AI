using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using NewLife.AI.Models;
using NewLife.AI.Services;
using NewLife.AI.Turns;
using NewLife.ChatAI;
using NewLife.Log;
using Xunit;

namespace XUnitTest.Turns;

/// <summary>进程内轮次宿主的单元测试</summary>
[DisplayName("轮次宿主测试")]
public class InMemoryTurnHostTests
{
    [Fact]
    [DisplayName("订阅运行中的轮次会持续收到事件直到完成")]
    public async Task AttachAsync_ReplaysAndContinuesUntilCompleted()
    {
        var host = new InMemoryTurnHost();
        var run = host.GetOrCreateRun(301, 7);
        run.Append(new ChatStreamEvent { Type = "content_delta", Content = "A" });
        run.Append(new ChatStreamEvent { Type = "content_delta", Content = "B" });

        var tcs = new TaskCompletionSource<List<ChatStreamEvent>>(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = Task.Run(async () =>
        {
            var list = new List<ChatStreamEvent>();
            await foreach (var ev in host.AttachAsync(301))
                list.Add(ev);
            tcs.TrySetResult(list);
        });
        await Task.Delay(50);
        run.Append(new ChatStreamEvent { Type = "content_delta", Content = "C" });
        Assert.True(run.TryComplete());

        var events = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(3, events.Count);
        Assert.Equal("ABC", String.Concat(events.ConvertAll(e => e.Content)));
        Assert.Same(run, host.GetRun(301));
    }

    [Fact]
    [DisplayName("取消与移除通过宿主转发到登记表")]
    public void CancelAndRemove_ForwardToRegistry()
    {
        var host = new InMemoryTurnHost();
        var run = host.GetOrCreateRun(302);
        Assert.True(host.Cancel(302));
        Assert.Equal(TurnStatus.Cancelled, run.Status);
        Assert.False(host.Cancel(999));
        Assert.True(host.Remove(302));
        Assert.Null(host.GetRun(302));
    }

    [Fact]
    [DisplayName("订阅不存在的轮次返回空序列")]
    public async Task AttachAsync_Missing_YieldsEmpty()
    {
        var host = new InMemoryTurnHost();
        var events = new List<ChatStreamEvent>();
        await foreach (var ev in host.AttachAsync(999))
            events.Add(ev);
        Assert.Empty(events);
    }

    [Fact]
    [DisplayName("MessageFlow.GetTurnRun 查不到前台时回退查询后台运行记录")]
    public async Task MessageFlow_GetTurnRun_FallsBackToBackground()
    {
        var background = new BackgroundGenerationService(Logger.Null);
        var flow = new NewLife.ChatAI.Services.MessageFlow(null!, background, new ChatSetting(), null, Logger.Null);
        var release = new TaskCompletionSource<Boolean>(TaskCreationOptions.RunContinuationsAsynchronously);
        async IAsyncEnumerable<ChatStreamEvent> Stream([EnumeratorCancellation] CancellationToken ct = default)
        {
            yield return ChatStreamEvent.ContentDelta("x");
            await release.Task.WaitAsync(ct);
        }

        background.Register(5001, Stream());
        await Task.Delay(50);
        var run = flow.GetTurnRun(5001);

        Assert.NotNull(run);
        Assert.Same(background.GetRun(5001), run);
        release.TrySetResult(true);
        await Task.Delay(50);
    }

    [Fact]
    [DisplayName("MessageFlow.AttachTurnAsync 通过共享宿主回放前台事件并支持从位置订阅")]
    public async Task MessageFlow_AttachTurnAsync_ReplaysSharedHostEvents()
    {
        var host = new InMemoryTurnHost();
        var services = new ServiceCollection();
        services.AddSingleton<ITurnHost>(host);
        using var provider = services.BuildServiceProvider();
        var flow = new NewLife.ChatAI.Services.MessageFlow(null!, null, new ChatSetting(), null, Logger.Null, provider);
        var run = host.GetOrCreateRun(6001, 7);
        run.Append(ChatStreamEvent.ContentDelta("A"));
        run.Append(ChatStreamEvent.ContentDelta("B"));
        Assert.True(run.TryComplete());

        var all = new List<ChatStreamEvent>();
        await foreach (var ev in flow.AttachTurnAsync(6001))
            all.Add(ev);
        var tail = new List<ChatStreamEvent>();
        await foreach (var ev in flow.AttachTurnAsync(6001, 1))
            tail.Add(ev);

        Assert.Equal("AB", String.Concat(all.ConvertAll(e => e.Content)));
        Assert.Equal("B", String.Concat(tail.ConvertAll(e => e.Content)));
        Assert.Same(run, flow.GetTurnRun(6001));
    }
}
