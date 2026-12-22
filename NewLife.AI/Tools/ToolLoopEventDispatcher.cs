using System.Linq;
using NewLife.AI.Clients;
using NewLife.AI.Handlers;
using NewLife.AI.Models;

namespace NewLife.AI.Tools;

/// <summary>工具循环回调与观察者的事件分发。每次分发读取调用方传入的当前委托，异常只记日志，不改变循环语义</summary>
internal static class ToolLoopEventDispatcher
{
    /// <summary>触发工具循环迭代回调（检查点持久化等）。同步异常与异步异常均记录日志，不中断工具循环</summary>
    public static void FireLoopIteration(
        Int32 iteration,
        Int32 maxIterations,
        UsageDetails? accumulatedUsage,
        IReadOnlyList<ToolCallSummary> toolCallHistory,
        CancellationToken cancellationToken,
        ToolStepRunState state,
        IChatRequest? request,
        Func<ToolLoopState, CancellationToken, Task>? onLoopIteration,
        IList<IToolLoopObserver> observers,
        Action<String, Object[]> writeLog)
    {
        if (onLoopIteration == null && observers.Count == 0) return;

        var totalTokens = accumulatedUsage?.TotalTokens ?? state.FallbackEstimatedTokens;
        var loopState = new ToolLoopState(iteration, maxIterations, totalTokens, toolCallHistory.ToList(), state.Failure.ConsecutiveErrorRounds);
        if (onLoopIteration != null)
        {
            try
            {
                var task = onLoopIteration.Invoke(loopState, cancellationToken);
                if (task != null)
                    _ = task.ContinueWith(t =>
                    {
                        if (t.IsFaulted)
                            writeLog("Tool loop iteration callback failed: {0}", [t.Exception?.GetBaseException().Message ?? ""]);
                    }, TaskScheduler.Default);
            }
            catch (Exception ex)
            {
                writeLog("Tool loop iteration callback failed: {0}", [ex.Message]);
            }
        }

        if (observers.Count == 0) return;

        var chatContext = GetChatContext(request);
        foreach (var observer in observers)
        {
            try
            {
                var task = observer.OnLoopIterationAsync(chatContext, loopState, cancellationToken).AsTask();
                if (task != null)
                    _ = task.ContinueWith(t =>
                    {
                        if (t.IsFaulted)
                            writeLog("Tool loop observer failed: {0}", [t.Exception?.GetBaseException().Message ?? ""]);
                    }, TaskScheduler.Default);
            }
            catch (Exception ex)
            {
                writeLog("Tool loop observer failed: {0}", [ex.Message]);
            }
        }
    }

    /// <summary>触发工具开始执行前的回调。回调拿到的就是实际传给工具的上下文；异常只记日志，不阻断执行</summary>
    public static async Task FireToolStartingAsync(
        String toolName,
        String? arguments,
        ToolCallContext context,
        CancellationToken cancellationToken,
        IChatRequest? request,
        Func<String, String?, ToolCallContext, CancellationToken, Task>? onToolStarting,
        IList<IToolLoopObserver> observers,
        Action<String, Object[]> writeLog)
    {
        if (onToolStarting != null)
        {
            try
            {
                await onToolStarting(toolName, arguments, context, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                writeLog("Tool starting callback failed for {0}: {1}", [toolName, ex.Message]);
            }
        }

        if (observers.Count == 0) return;

        var chatContext = GetChatContext(request);
        foreach (var observer in observers)
        {
            try
            {
                await observer.OnToolStartingAsync(chatContext, toolName, arguments, context, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                writeLog("Tool starting observer failed for {0}: {1}", [toolName, ex.Message]);
            }
        }
    }

    /// <summary>触发工具执行后回调。回调异常只记录日志，不中断工具执行</summary>
    public static async Task FireToolCompletedAsync(
        String toolName,
        String? arguments,
        IToolResult result,
        CancellationToken cancellationToken,
        IChatRequest? request,
        Func<String, String?, IToolResult, CancellationToken, Task>? onToolCompleted,
        IList<IToolLoopObserver> observers,
        Action<String, Object[]> writeLog)
    {
        if (onToolCompleted != null)
        {
            try
            {
                await onToolCompleted(toolName, arguments, result, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                writeLog("Tool completed callback failed for {0}: {1}", [toolName, ex.Message]);
            }
        }

        if (observers.Count == 0) return;

        var chatContext = GetChatContext(request);
        foreach (var observer in observers)
        {
            try
            {
                await observer.OnToolCompletedAsync(chatContext, toolName, arguments, result, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                writeLog("Tool completed observer failed for {0}: {1}", [toolName, ex.Message]);
            }
        }
    }

    /// <summary>触发轮次结束回调。回调异常只记录日志；回调可修改上下文中的消息列表</summary>
    public static async Task FireTurnEndAsync(
        ToolLoopTurnContext context,
        CancellationToken cancellationToken,
        Func<ToolLoopTurnContext, CancellationToken, Task>? onTurnEnd,
        Action<String, Object[]> writeLog)
    {
        if (onTurnEnd == null) return;

        try
        {
            await onTurnEnd(context, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            writeLog("Tool turn-end callback failed: {0}", [ex.Message]);
        }
    }

    /// <summary>触发审批挂起回调。回调异常只记录日志，不改变停止原因</summary>
    public static async Task FireApprovalRequiredAsync(
        ToolRunResult run,
        CancellationToken cancellationToken,
        IChatRequest? request,
        Func<ToolRunResult, CancellationToken, Task>? onApprovalRequired,
        IList<IToolLoopObserver> observers,
        Action<String, Object[]> writeLog)
    {
        if (onApprovalRequired != null)
        {
            try
            {
                await onApprovalRequired(run, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                writeLog("Tool approval-required callback failed: {0}", [ex.Message]);
            }
        }

        if (observers.Count == 0) return;

        var chatContext = GetChatContext(request);
        foreach (var observer in observers)
        {
            try
            {
                await observer.OnApprovalRequiredAsync(chatContext, run, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                writeLog("Tool approval-required observer failed: {0}", [ex.Message]);
            }
        }
    }

    private static IChatContext? GetChatContext(IChatRequest? request) => request?["IChatContext"] as IChatContext;
}
