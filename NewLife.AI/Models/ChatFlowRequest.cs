using NewLife.AI.Agents;
using NewLife.AI.Handlers;
using NewLife.AI.Interfaces;
using NewLife.AI.Tools;
using NewLife.AI.Turns;

namespace NewLife.AI.Models;

/// <summary>对话流请求。由入口适配器准备好，交给消息层核心执行。</summary>
/// <remarks>
/// <para>本类型只承载“一次对话需要什么”，不负责查数据库、拼系统提示词或协议转换。
/// 这些工作由入口适配器完成，核心只处理已经准备好的消息。</para>
/// <para>默认不启用过滤器与工具；适配器需要时显式打开，保证零插件核心也能运行。</para>
/// </remarks>
public class ChatFlowRequest
{
    /// <summary>来源。Web / Gateway / Channel 等，供处理器做来源判断</summary>
    public ChatFlowSource Source { get; set; } = ChatFlowSource.Web;

    /// <summary>本轮插件配置快照。为空表示调用方没有通过 Profile 选择插件组合</summary>
    public TurnProfile? Profile { get; set; }

    /// <summary>当前用户编号</summary>
    public Int32 UserId { get; set; }

    /// <summary>会话编号。仅作为上下文标识，核心不会据此查询数据库</summary>
    public Int64 ConversationId { get; set; }

    /// <summary>用户消息编号。用于事件回传与处理器读取</summary>
    public Int64 UserMessageId { get; set; }

    /// <summary>助手消息编号。用于事件回传与处理器读取</summary>
    public Int64 AssistantMessageId { get; set; }

    /// <summary>模型配置。核心据此选择服务商与能力</summary>
    public IModelConfig Model { get; set; } = null!;

    /// <summary>已经准备好的消息列表。应包含 system、历史与当前用户消息</summary>
    public IList<ChatMessage> Messages { get; set; } = [];

    /// <summary>模型调用选项</summary>
    public ChatOptions Options { get; set; } = new();

    /// <summary>思考模式</summary>
    public ThinkingMode ThinkingMode { get; set; }

    /// <summary>流程类型。null 时 Chat 通道默认 Chat，Stream 通道默认 Stream</summary>
    public FlowKind? Kind { get; set; }

    /// <summary>显式绑定的技能编号。0 表示不指定，由插件按会话/项目解析</summary>
    public Int32 SkillId { get; set; }

    /// <summary>本轮环境信息。日期/时区/位置/平台/语言</summary>
    public ChatEnvironment Environment { get; set; } = new();

    /// <summary>历史消息（接口形式）。供需要多轮信息的处理器读取，核心不查询数据库</summary>
    public IList<IChatMessage> HistoryMessages { get; set; } = [];

    /// <summary>会话实体（可选）。由入口适配器提供，核心不主动查询</summary>
    public IConversation? Conversation { get; set; }

    /// <summary>用户消息实体（可选）。由入口适配器提供</summary>
    public IChatMessage? UserMessage { get; set; }

    /// <summary>助手消息实体（可选）。由入口适配器提供</summary>
    public IChatMessage? AssistantMessage { get; set; }

    /// <summary>扩展数据。供门禁、贡献者、观察者与完成处理器交换状态</summary>
    public IDictionary<String, Object?> Items { get; set; } = new Dictionary<String, Object?>(StringComparer.OrdinalIgnoreCase);

    /// <summary>是否启用客户端层工具。默认 false，保证零插件核心可运行</summary>
    public Boolean EnableTools { get; set; }

    /// <summary>是否在客户端管道最内层装配字节统计。默认 true；网关纯透传可关闭以保持旧行为</summary>
    public Boolean EnableUsageByte { get; set; } = true;

    /// <summary>延迟审批恢复时的待审批工具调用。非空时注入工具循环并从检查点工作消息恢复</summary>
    public IList<ToolApprovalRequest>? PendingApprovals { get; set; }

    /// <summary>延迟审批恢复时的审批结果。批准与拒绝都交还工具循环，拒绝作为 USER_DENIED 工具结果继续</summary>
    public IList<ToolApprovalResponse>? ApprovalResponses { get; set; }

    /// <summary>审批恢复前同一逻辑轮次已消耗的模型调用数；用于继续步骤编号与运行预算</summary>
    public Int32 ToolResumeModelCalls { get; set; }

    /// <summary>审批恢复前同一逻辑轮次已消耗的工具调用数；用于继续运行预算</summary>
    public Int32 ToolResumeToolCalls { get; set; }

    /// <summary>审批恢复前同一逻辑轮次已消耗的运行时长；用于继续运行预算</summary>
    public TimeSpan ToolResumeElapsed { get; set; }
}
