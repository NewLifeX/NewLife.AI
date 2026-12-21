using NewLife.AI.Agents;

namespace NewLife.AI.Tools;

/// <summary>步骤循环的工具审批策略。负责查询工具权限档位、请求当场审批，以及创建延迟审批单。</summary>
/// <remarks>设置后优先于 <see cref="ToolChatClient.ApprovalProvider"/>；未设置时仍使用原审批提供者路径。</remarks>
public interface IStepToolApprovalPolicy
{
    /// <summary>查询工具权限档位</summary>
    /// <param name="toolName">工具名称</param>
    /// <returns>允许、询问或拒绝</returns>
    ToolApprovalTier GetToolTier(String toolName);

    /// <summary>请求用户当场审批</summary>
    /// <param name="toolName">工具名称</param>
    /// <param name="argumentsJson">参数 JSON 字符串</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>审批结果</returns>
    Task<ToolApprovalResult> RequestApprovalAsync(String toolName, String? argumentsJson, CancellationToken cancellationToken = default);

    /// <summary>创建延迟审批单；无法延迟审批时返回 null</summary>
    /// <param name="toolName">工具名称</param>
    /// <param name="argumentsJson">参数 JSON 字符串</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>审批请求；无法延迟审批时返回 null</returns>
    Task<ToolApprovalRequest?> CreateDeferredApprovalAsync(String toolName, String? argumentsJson, CancellationToken cancellationToken = default);
}
