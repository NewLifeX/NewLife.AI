using NewLife.AI.Models;

namespace NewLife.AI.Turns;

/// <summary>轮次宿主。对运行时提供打开、查询、订阅、取消与清理统一入口。</summary>
public interface ITurnHost
{
    /// <summary>取得或创建指定消息的运行记录</summary>
    /// <param name="messageId">助手消息编号，同时作为本轮编号</param>
    /// <param name="conversationId">会话编号，仅在首次创建时使用</param>
    /// <returns>运行记录</returns>
    TurnRun GetOrCreateRun(Int64 messageId, Int64 conversationId = 0);

    /// <summary>查询运行记录，不存在返回空</summary>
    /// <param name="messageId">助手消息编号</param>
    /// <returns>运行记录或空</returns>
    TurnRun? GetRun(Int64 messageId);

    /// <summary>从指定位置订阅事件；运行中持续等待新事件，结束后读完剩余事件退出</summary>
    /// <param name="messageId">助手消息编号</param>
    /// <param name="fromIndex">起始事件位置，从 0 开始</param>
    /// <param name="cancellationToken">订阅取消令牌</param>
    /// <returns>事件序列；记录不存在时为空</returns>
    IAsyncEnumerable<ChatStreamEvent> AttachAsync(Int64 messageId, Int32 fromIndex = 0, CancellationToken cancellationToken = default);

    /// <summary>取消正在运行的轮次</summary>
    /// <param name="messageId">助手消息编号</param>
    /// <returns>是否成功取消</returns>
    Boolean Cancel(Int64 messageId);

    /// <summary>移除登记，用于轮次清理</summary>
    /// <param name="messageId">助手消息编号</param>
    /// <returns>是否找到并移除</returns>
    Boolean Remove(Int64 messageId);
}
