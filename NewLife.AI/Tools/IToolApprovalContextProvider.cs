using NewLife.AI.Agents;

namespace NewLife.AI.Tools;

/// <summary>可选接口：支持请求上下文感知的工具审批提供者。实现后，工具循环会把当前请求的用户、项目、会话与助手消息编号一并传入</summary>
/// <remarks>与旧 <see cref="IToolApprovalProvider"/> 方法并存：有请求上下文时优先调用本接口，没有上下文时继续调用旧方法，保持既有实现兼容。</remarks>
public interface IToolApprovalContextProvider
{
    /// <summary>请求用户当场审批工具调用，并携带请求级归属上下文</summary>
    /// <param name="toolName">工具名称</param>
    /// <param name="argumentsJson">参数 JSON 字符串</param>
    /// <param name="context">请求级审批上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>审批结果</returns>
    Task<ToolApprovalResult> RequestApprovalAsync(String toolName, String? argumentsJson, ToolApprovalContext context, CancellationToken cancellationToken = default);

    /// <summary>创建延迟审批单并携带请求级归属上下文</summary>
    /// <param name="toolName">工具名称</param>
    /// <param name="argumentsJson">参数 JSON 字符串</param>
    /// <param name="context">请求级审批上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>审批请求；无法延迟审批时返回 null</returns>
    Task<ToolApprovalRequest?> CreateApprovalRequestAsync(String toolName, String? argumentsJson, ToolApprovalContext context, CancellationToken cancellationToken = default);
}
