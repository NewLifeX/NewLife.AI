using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Models;
using NewLife.AI.Services;
using NewLife.AI.Turns;
using NewLife.Log;
using Xunit;

namespace XUnitTest.Turns;

/// <summary>组合轮次宿主单元测试</summary>
[DisplayName("前后台组合轮次宿主测试")]
public class CompositeTurnHostTests
{
    [Fact]
    [DisplayName("前台无记录时查询与订阅回退到后台任务")]
    public async Task BackgroundFallback_GetAndAttach()
    {
        var background = new BackgroundGenerationService(Logger.Null);
        var host = new CompositeTurnHost(new InMemoryTurnHost(), background);
        async IAsyncEnumerable<ChatStreamEvent> Stream([EnumeratorCancellation] CancellationToken ct = default)
        {
            yield return ChatStreamEvent.ContentDelta("A");
            yield return ChatStreamEvent.ContentDelta("B");
            await Task.CompletedTask;
        }

        background.Register(7001, Stream());
        await Task.Delay(150);
        var run = host.GetRun(7001);
        var events = new List<ChatStreamEvent>();
        await foreach (var ev in host.AttachAsync(7001, 1))
            events.Add(ev);

        Assert.NotNull(run);
        Assert.Same(run, host.GetRun(7001));
        Assert.Equal("B", events[0].Content);
    }

    [Fact]
    [DisplayName("组合宿主优先返回前台记录并可同时取消后台任务")]
    public void ForegroundPreferred_AndBackgroundCancel()
    {
        var background = new BackgroundGenerationService(Logger.Null);
        var foreground = new InMemoryTurnHost();
        var host = new CompositeTurnHost(foreground, background);
        var fgRun = host.GetOrCreateRun(7002);
        Assert.Same(fgRun, host.GetRun(7002));
        Assert.True(host.Cancel(7002));
        Assert.Equal(TurnStatus.Cancelled, fgRun.Status);
        Assert.True(host.Remove(7002));
        Assert.Null(host.GetRun(7002));
    }
}
