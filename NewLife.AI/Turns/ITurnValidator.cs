namespace NewLife.AI.Turns;

/// <summary>轮次校验器。在模型或回答来源产出最终内容之后、事后持久化之前做只读校验，并写入告警或元数据。</summary>
/// <remarks>校验器不能改正文，也不能自动重试；校验器自身抛异常只会追加一条告警。</remarks>
public interface ITurnValidator
{
    /// <summary>校验本轮结果</summary>
    /// <param name="outcome">本轮结果的只读视图；可向 Warnings 和 Items 写入内容</param>
    /// <param name="cancellationToken">取消令牌</param>
    ValueTask ValidateAsync(TurnOutcome outcome, CancellationToken cancellationToken = default);
}
