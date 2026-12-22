namespace NewLife.AI.Turns;

/// <summary>轮次结果改写器。在模型或回答来源产出完整内容后、持久化前检查全文，可按规则改写最终结果。</summary>
/// <remarks>与 <see cref="ITurnValidator"/> 的区别是允许改写 <see cref="TurnOutcome.Content"/> 与 <see cref="TurnOutcome.ThinkingContent"/>；
/// 用于输出内容安全等需要替换正文的策略。改写器自身抛异常只记日志，不影响本轮结果。</remarks>
public interface ITurnResultRewriter
{
    /// <summary>检查并改写本轮最终结果</summary>
    /// <param name="outcome">本轮结果的视图，可改写正文或思考内容</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    ValueTask RewriteAsync(TurnOutcome outcome, CancellationToken cancellationToken = default);
}
