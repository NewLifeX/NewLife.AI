namespace NewLife.AI.Turns;

/// <summary>输出守卫。在正文或思考增量发给调用方之前检查，可改写、放行或拦截。</summary>
/// <remarks>
/// 第一版只检查流式正文与思考增量；非流式结果暂不经过守卫。守卫抛异常按失败处理，不再下发当前增量。
/// </remarks>
public interface IOutputGuard
{
    /// <summary>检查一个待下发的输出块</summary>
    /// <param name="chunk">增量文本与所属助手消息</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>放行、改写或拦截</returns>
    ValueTask<OutputGuardResult> CheckAsync(OutputChunk chunk, CancellationToken cancellationToken = default);
}
