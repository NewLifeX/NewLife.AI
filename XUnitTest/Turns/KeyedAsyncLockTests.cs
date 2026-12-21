using System;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Turns;
using Xunit;

namespace XUnitTest.Turns;

/// <summary>按键串行异步锁的单元测试</summary>
[DisplayName("按键串行异步锁测试")]
public class KeyedAsyncLockTests
{
    [Fact]
    [DisplayName("同一个键的第二个调用必须等第一个释放")]
    public async Task SameKey_Serializes()
    {
        var gate = new KeyedAsyncLock();
        var firstEntered = new TaskCompletionSource<Boolean>(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource<Boolean>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = Task.Run(async () =>
        {
            using var _ = await gate.LockAsync("a");
            firstEntered.TrySetResult(true);
            await releaseFirst.Task;
        });
        await firstEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var secondEntered = new TaskCompletionSource<Boolean>(TaskCreationOptions.RunContinuationsAsynchronously);
        var second = Task.Run(async () =>
        {
            using var _ = await gate.LockAsync("a");
            secondEntered.TrySetResult(true);
        });
        await Task.Delay(80);
        Assert.False(secondEntered.Task.IsCompleted);

        releaseFirst.TrySetResult(true);
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(secondEntered.Task.IsCompleted);
    }

    [Fact]
    [DisplayName("不同的键可以同时持有")]
    public async Task DifferentKeys_RunConcurrently()
    {
        var gate = new KeyedAsyncLock();
        using var first = await gate.LockAsync("a");
        var second = await gate.LockAsync("b").AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        second.Dispose();
    }

    [Fact]
    [DisplayName("等待被取消后不会卡住后续同键调用")]
    public async Task CancelledWaiter_DoesNotBlockLaterCaller()
    {
        var gate = new KeyedAsyncLock();
        var first = await gate.LockAsync("a");
        using var cts = new CancellationTokenSource(50);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await gate.LockAsync("a", cts.Token));

        first.Dispose();
        using var later = await gate.LockAsync("a").AsTask().WaitAsync(TimeSpan.FromSeconds(2));
    }
}
