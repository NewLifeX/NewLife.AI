namespace NewLife.AI.Turns;

/// <summary>回答来源。可以在进入上下文贡献者与模型之前直接给出完整答案（例如命中推荐缓存）；返回空表示交给后续流程。</summary>
/// <remarks>直接答案仍会经过输出守卫、结果改写与正常的事后持久化，不能绕过宿主的保存流程。</remarks>
public interface IAnswerSource
{
    /// <summary>尝试直接回答本轮</summary>
    /// <param name="context">回答来源上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>直接回答结果；返回空表示不回答</returns>
    ValueTask<AnswerSourceResult?> TryAnswerAsync(AnswerSourceContext context, CancellationToken cancellationToken = default);
}
