namespace NewLife.AI.Turns;

/// <summary>回答来源的查询上下文。</summary>
public sealed class AnswerSourceContext
{
    /// <summary>当前用户编号</summary>
    public Int32 UserId { get; set; }

    /// <summary>会话编号</summary>
    public Int64 ConversationId { get; set; }

    /// <summary>用户本轮输入文本，可能为空</summary>
    public String? Input { get; set; }
}
