using NewLife.AI.Models;
using NewLife.AI.Interfaces;
using NewLife.AI.Handlers;

namespace NewLife.AI.Turns;

/// <summary>一轮完成后的通知信息。只在本轮结果和状态落定后产生。</summary>
public sealed class TurnCompleted
{
    /// <summary>助手消息编号，同时作为本轮编号</summary>
    public Int64 MessageId { get; set; }

    /// <summary>会话编号</summary>
    public Int64 ConversationId { get; set; }

    /// <summary>入口来源。完成处理器可据此只处理需要的入口</summary>
    public ChatFlowSource Source { get; set; }

    /// <summary>当前用户编号</summary>
    public Int32 UserId { get; set; }

    /// <summary>本轮思考模式</summary>
    public ThinkingMode ThinkingMode { get; set; }

    /// <summary>本轮原始对话上下文，供仍需要上下文对象的完成处理器使用</summary>
    public IChatContext? Context { get; set; }

    /// <summary>任务模式轮次所属任务标识，普通对话为空</summary>
    public String? TaskId { get; set; }

    /// <summary>用户消息实体，可能为空</summary>
    public IChatMessage? UserMessage { get; set; }

    /// <summary>本轮用户输入文本，可能为空</summary>
    public String? UserInput { get; set; }

    /// <summary>会话实体，可能为空</summary>
    public IConversation? Conversation { get; set; }

    /// <summary>助手消息实体，可能为空</summary>
    public IChatMessage? AssistantMessage { get; set; }

    /// <summary>模型配置，可能为空</summary>
    public IModelConfig? ModelConfig { get; set; }

    /// <summary>本轮最终状态</summary>
    public TurnStatus Status { get; set; }

    /// <summary>完成原因（stop/length/error 等）</summary>
    public String? FinishReason { get; set; }

    /// <summary>本轮是否成功完成</summary>
    public Boolean Succeeded => Status == TurnStatus.Completed;

    /// <summary>最终正文</summary>
    public String Content { get; set; } = String.Empty;

    /// <summary>最终用量</summary>
    public UsageDetails? Usage { get; set; }

    /// <summary>错误码（失败或取消时）</summary>
    public String? ErrorCode { get; set; }

    /// <summary>校验后的结果视图，可能为空</summary>
    public TurnOutcome? Outcome { get; set; }
}
