namespace NewLife.AI.Turns;

/// <summary>轮次门禁。在处理器链和模型调用之前检查请求是否允许进入本轮，可放行或拒绝。</summary>
/// <remarks>第一版只提供准入检查；配额预占等需要返回额度的门禁后续可扩展结果类型。</remarks>
public interface ITurnGate
{
    /// <summary>检查是否允许本轮继续</summary>
    /// <param name="context">门禁上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>放行或拒绝结果</returns>
    ValueTask<TurnGateResult> CheckAsync(TurnGateContext context, CancellationToken cancellationToken = default);
}
