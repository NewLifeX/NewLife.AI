using NewLife.AI.Clients;
using NewLife.AI.Handlers;

namespace NewLife.AI.Tools;

/// <summary>工具审批请求上下文。承载请求级归属信息，供审批单关联用户、项目、会话与检查点</summary>
/// <remarks>由对话核心按当前请求写入，工具循环在创建审批单或当场请求审批时传给支持上下文感知的审批提供者。
/// 后台线程没有 <c>ManageProvider.User</c> 时仍能拿到真实归属。</remarks>
public class ToolApprovalContext
{
    /// <summary>请求用户编号</summary>
    public Int32 UserId { get; set; }

    /// <summary>请求项目编号。0=个人</summary>
    public Int32 ProjectId { get; set; }

    /// <summary>来源会话编号</summary>
    public Int64 ConversationId { get; set; }

    /// <summary>当前助手消息编号。宿主可据此关联检查点</summary>
    public Int64 AssistantMessageId { get; set; }

    /// <summary>从工具循环请求读取审批上下文。优先读取宿主显式写入的上下文，其次从对话上下文推导</summary>
    /// <param name="request">工具循环请求</param>
    /// <returns>审批上下文；请求未携带任何上下文信息时返回 null</returns>
    public static ToolApprovalContext? FromRequest(IChatRequest? request)
    {
        if (request == null) return null;
        if (request["ToolApprovalContext"] is ToolApprovalContext context) return context;

        if (request["IChatContext"] is IChatContext chat)
        {
            return new ToolApprovalContext
            {
                UserId = chat.UserId,
                ConversationId = chat.Conversation?.Id ?? 0,
                AssistantMessageId = chat.AssistantMessage?.Id ?? 0,
            };
        }

        return null;
    }
}
