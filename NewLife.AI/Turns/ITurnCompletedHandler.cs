namespace NewLife.AI.Turns;

/// <summary>轮次完成处理器。在旧事后处理器全部跑完（通常已保存结果）之后执行幂等副作用，例如用量、标题、学习、触发或任务续跑。</summary>
/// <remarks>处理器不能修改已保存的正文或状态；失败只记日志，不影响本轮结果。重复通知时由处理器按消息编号保证幂等。</remarks>
public interface ITurnCompletedHandler
{
    /// <summary>处理一轮完成通知</summary>
    /// <param name="completed">本轮完成信息</param>
    /// <param name="cancellationToken">取消令牌</param>
    ValueTask HandleAsync(TurnCompleted completed, CancellationToken cancellationToken = default);
}
