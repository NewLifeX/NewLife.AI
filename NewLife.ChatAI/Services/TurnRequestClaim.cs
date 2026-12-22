namespace NewLife.ChatAI.Services;

/// <summary>一次发送在共享缓存中的认领记录。用于多实例识别同一客户端请求并接回已有轮次。</summary>
public sealed class TurnRequestClaim
{
    /// <summary>请求指纹。本轮关键入参的稳定哈希，同编号请求必须一致</summary>
    public String RequestHash { get; set; } = "";

    /// <summary>用户消息编号</summary>
    public Int64 UserMessageId { get; set; }

    /// <summary>助手消息编号</summary>
    public Int64 AssistantMessageId { get; set; }
}
