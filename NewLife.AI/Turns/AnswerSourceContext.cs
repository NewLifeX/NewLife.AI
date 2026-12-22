using NewLife.AI.Handlers;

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

    /// <summary>消息流入口类型。回答来源可据此跳过不适用场景（例如重新生成不回放缓存）</summary>
    public FlowKind Kind { get; set; } = FlowKind.Stream;

    /// <summary>本轮消息流上下文。回答来源可读取上下文或写入内部标记，但不应直接改写正文</summary>
    public IChatContext? Context { get; set; }
}
