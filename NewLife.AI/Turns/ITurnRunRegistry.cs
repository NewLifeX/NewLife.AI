namespace NewLife.AI.Turns;

/// <summary>运行时轮次登记表。按助手消息编号取得同一个 <see cref="TurnRun"/>，用于取消和事件订阅。</summary>
public interface ITurnRunRegistry
{
    /// <summary>取得或创建指定消息的运行记录</summary>
    /// <param name="messageId">助手消息编号</param>
    /// <param name="conversationId">会话编号，仅在首次创建时使用</param>
    /// <returns>运行记录</returns>
    TurnRun GetOrCreate(Int64 messageId, Int64 conversationId = 0);

    /// <summary>查询运行记录，不存在返回空</summary>
    /// <param name="messageId">助手消息编号</param>
    /// <returns>运行记录或空</returns>
    TurnRun? Get(Int64 messageId);

    /// <summary>取消正在运行的轮次</summary>
    /// <param name="messageId">助手消息编号</param>
    /// <returns>是否成功取消</returns>
    Boolean TryCancel(Int64 messageId);

    /// <summary>移除登记，用于任务清理；不会改变已存在的运行记录状态</summary>
    /// <param name="messageId">助手消息编号</param>
    /// <returns>是否找到并移除</returns>
    Boolean Remove(Int64 messageId);
}
