namespace NewLife.AI.Turns;

/// <summary>轮次存活心跳。运行期间周期续写消息心跳，供其他实例判断该 Running 轮次仍存活。</summary>
public interface ITurnLiveness
{
    /// <summary>开始为指定助手消息续写存活心跳；返回空表示无需心跳。</summary>
    /// <param name="messageId">助手消息编号</param>
    /// <returns>释放后立即停止心跳</returns>
    IDisposable? Begin(Int64 messageId);
}
