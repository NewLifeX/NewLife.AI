using NewLife.AI.Clients;
using NewLife.AI.Handlers;
using NewLife.AI.Models;
using NewLife.AI.Services;
using NewLife.Log;

namespace NewLife.AI.Tools;

/// <summary>工具循环的运行守卫：预算占用、上下文窗口折叠/截断与连续失败处置</summary>
internal sealed class ToolRunGuard
{
    private readonly Func<IStepBudgetPolicy> _getBudgetPolicy;
    private readonly Func<IStepFailurePolicy> _getFailurePolicy;
    private readonly Func<IStepContextFoldPolicy> _getContextFoldPolicy;
    private readonly Func<Int32> _getEscalationThreshold;
    private readonly Func<RunBudget?> _resolveBudget;
    private readonly Action<String, Object[]> _writeLog;

    public ToolRunGuard(
        Func<IStepBudgetPolicy> getBudgetPolicy,
        Func<IStepFailurePolicy> getFailurePolicy,
        Func<IStepContextFoldPolicy> getContextFoldPolicy,
        Func<Int32> getEscalationThreshold,
        Func<RunBudget?> resolveBudget,
        Action<String, Object[]> writeLog)
    {
        _getBudgetPolicy = getBudgetPolicy;
        _getFailurePolicy = getFailurePolicy;
        _getContextFoldPolicy = getContextFoldPolicy;
        _getEscalationThreshold = getEscalationThreshold;
        _resolveBudget = resolveBudget;
        _writeLog = writeLog;
    }

    /// <summary>模型调用前的预算检查。超限时把终止原因写进本次运行状态</summary>
    public Boolean IsModelBudgetExhausted(RunBudget? budget, ToolStepRunState state)
    {
        if (!_getBudgetPolicy().IsModelBudgetExhausted(budget, state.InitialModelCalls + state.ModelCalls, state.InitialElapsed + state.Watch.Elapsed)) return false;
        state.StopReason = ToolLoopStopReason.BudgetExhausted;
        state.BudgetExhausted = true;
        return true;
    }

    /// <summary>工具调用前的预算检查。通过时累计工具调用数；超限时置终止原因并返回 false</summary>
    public Boolean TryReserveToolCall(RunBudget? budget, ToolStepRunState state)
    {
        if (!_getBudgetPolicy().TryReserveToolCall(budget, state.InitialToolCalls + state.ToolCalls, state.InitialElapsed + state.Watch.Elapsed))
        {
            state.StopReason = ToolLoopStopReason.BudgetExhausted;
            state.BudgetExhausted = true;
            return false;
        }
        state.ToolCalls++;
        return true;
    }

    /// <summary>连续失败检测与升级。整轮所有工具均失败时递增计数，任一成功则归零；达到升级阈值时向消息列表注入换思路提示；
    /// 达到运行预算的硬上限时置 <see cref="ToolLoopStopReason.MaxConsecutiveErrors"/>，由调用方结束循环</summary>
    public void EvaluateFailureAndEscalate(List<ToolCallSummary> roundSummaries, List<ChatMessage> workMessages, ToolStepRunState state)
    {
        if (!_getFailurePolicy().Evaluate(roundSummaries, workMessages, state.Failure, _getEscalationThreshold(), _resolveBudget())) return;

        state.StopReason = ToolLoopStopReason.MaxConsecutiveErrors;
        state.BudgetExhausted = true;
        _writeLog("Tool calls failed for {0} consecutive rounds; aborting the tool loop", [state.Failure.ConsecutiveErrorRounds]);
    }

    /// <summary>上下文窗口预算检查（Token 守卫）。工具结果逐轮累积进消息列表，超限时优先折叠早期已消费
    /// 工具步、再截断内容、仍超才中断循环。字节不单独守卫：主流 Agent 框架均仅按 token 治理上下文，
    /// 网关字节上限（LiteLLM 默认 6MB）相对 token 窗口足够宽松（中文 1 token≈3B、ASCII≈4B，≤6B/token），
    /// Token 预算（窗口×0.85）到位时请求体字节不会先超</summary>
    /// <remarks>
    /// <para>预算由请求级 <c>MaxInputTokens</c>（token，模型窗口×0.85）传入。</para>
    /// <para>降级顺序：① 超折叠阈值（预算×0.6）时折叠早期已消费
    /// 工具步为摘要，消除每轮整包重发的二次方累积，保留最近一组完整；② 内容截断（只截不删保持
    /// assistant-tool 配对完整）；③ 全部截到最短仍超限 → 中断循环置 <see cref="ToolLoopStopReason.ContextLimit"/>。</para>
    /// <para>未设置预算（库直接使用者）时自动禁用，不影响既有行为。</para>
    /// </remarks>
    public Boolean CheckContextLimit(List<ChatMessage> workMessages, Int32 toolsTokens, IChatRequest? request, ToolStepRunState state)
    {
        var maxInput = request?["MaxInputTokens"]?.ToInt() ?? 0;
        if (maxInput <= 0) return false;

        var estimated = TokenEstimator.EstimateTokens(workMessages) + toolsTokens;
        DefaultSpan.Current?.AppendTag($"CheckContextLimit Tokens: {estimated} (budget {maxInput})");

        // ① 折叠早期已消费工具步：一旦超过 预算×0.6 即触发，而非等顶到硬预算才一次性压缩，
        //    使每轮整包重发的体积持续受控于 预算×0.6 附近，消除二次方累积（固定 0.6，平衡保留细节与受控体积）
        if (estimated >= maxInput * 0.6
            && _getContextFoldPolicy().TryFoldConsumedToolSteps(workMessages, maxInput, toolsTokens))
        {
            // 折叠后重新计量；仍超硬预算则继续走下方截断（单组超大结果等场景）
            estimated = TokenEstimator.EstimateTokens(workMessages) + toolsTokens;
            MarkBudgetFlag(request, ChatContextKeys.Compacted);
            _writeLog("Context is near budget (estimated {0:N0} tokens, budget {1:N0}); collapsed earlier tool steps and continuing", [estimated, maxInput]);
        }

        // ② 未超硬预算则无需截断/中断
        if (estimated < maxInput) return false;

        // ③ 超硬预算：先尝试截断消息内容（只截不删，保持 assistant-tool 配对完整），截到预算内则继续循环
        if (TokenEstimator.TryTruncateToBudget(workMessages, maxInput - toolsTokens))
        {
            MarkBudgetFlag(request, ChatContextKeys.HardTruncated);
            _writeLog("Context budget is near {0:N0} tokens (estimated {1:N0}); truncated tool results and continuing the tool loop", [maxInput, estimated]);
            return false;
        }

        state.StopReason = ToolLoopStopReason.ContextLimit;
        MarkBudgetFlag(request, ChatContextKeys.EarlyTruncated);
        _writeLog("Context budget reached {0:N0} tokens (estimated {1:N0}) and cannot be reduced further; aborting the tool loop", [maxInput, estimated]);
        return true;
    }

    /// <summary>记录本轮上下文预算降级标记。写在共享数据字典里，随请求快照落库</summary>
    private static void MarkBudgetFlag(IChatRequest? request, String key)
    {
        if (request?["IChatContext"] is IChatContext context) context[key] = true;
    }
}
