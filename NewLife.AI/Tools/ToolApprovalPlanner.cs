using NewLife.AI.Agents;
using NewLife.AI.Models;

namespace NewLife.AI.Tools;

/// <summary>为一轮工具调用筛选需要延迟审批的项并创建审批单，不修改请求状态</summary>
internal static class ToolApprovalPlanner
{
    /// <summary>创建延迟审批单。仅延迟审批开启且存在可创建审批单的策略/提供者时处理 Ask 档工具</summary>
    /// <param name="toolCalls">本轮工具调用</param>
    /// <param name="deferApprovals">是否开启延迟审批</param>
    /// <param name="approvalPolicy">当前审批策略；非空时优先于旧提供者</param>
    /// <param name="approvalProvider">旧审批提供者</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>已创建并补齐调用信息的审批单列表；无待审批项时为空</returns>
    public static async Task<IReadOnlyList<ToolApprovalRequest>> CreateDeferredApprovalsAsync(
        IList<ToolCall> toolCalls,
        Boolean deferApprovals,
        IStepToolApprovalPolicy? approvalPolicy,
        IToolApprovalProvider? approvalProvider,
        CancellationToken cancellationToken)
    {
        var requests = new List<ToolApprovalRequest>();
        if (!deferApprovals) return requests;
        if (approvalPolicy == null && approvalProvider is not IDeferredToolApprovalProvider) return requests;

        foreach (var tc in toolCalls)
        {
            var name = tc.Function?.Name;
            if (name.IsNullOrEmpty()) continue;
            var tier = approvalPolicy?.GetToolTier(name) ?? approvalProvider!.GetToolTier(name);
            if (tier != ToolApprovalTier.Ask) continue;

            var request = approvalPolicy != null
                ? await approvalPolicy.CreateDeferredApprovalAsync(name, tc.Function?.Arguments, cancellationToken).ConfigureAwait(false)
                : await ((IDeferredToolApprovalProvider)approvalProvider!).CreateApprovalRequestAsync(name, tc.Function?.Arguments, cancellationToken).ConfigureAwait(false);
            if (request == null) continue;

            request.ToolCallId = tc.Id;
            if (request.ToolName.IsNullOrEmpty()) request.ToolName = name;
            request.Arguments ??= tc.Function?.Arguments;
            requests.Add(request);
        }

        return requests;
    }
}
