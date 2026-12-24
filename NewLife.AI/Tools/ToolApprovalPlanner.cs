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
    /// <param name="approvalContext">请求级审批上下文；支持上下文感知的提供者据此写入用户、项目、会话归属</param>
    /// <param name="providers">当前工具提供者，用于把工具别名归一为真实目标</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>已创建并补齐调用信息的审批单列表；无待审批项时为空</returns>
    public static async Task<IReadOnlyList<ToolApprovalRequest>> CreateDeferredApprovalsAsync(
        IList<ToolCall> toolCalls,
        Boolean deferApprovals,
        IStepToolApprovalPolicy? approvalPolicy,
        IToolApprovalProvider? approvalProvider,
        ToolApprovalContext? approvalContext,
        IEnumerable<IToolProvider>? providers,
        CancellationToken cancellationToken)
    {
        var requests = new List<ToolApprovalRequest>();
        if (!deferApprovals) return requests;
        if (approvalPolicy == null && approvalProvider is not IDeferredToolApprovalProvider) return requests;

        foreach (var tc in toolCalls)
        {
            var name = tc.Function?.Name;
            if (name.IsNullOrEmpty()) continue;
            var targetName = ToolNameHelper.Resolve(name!, providers);
            var targetArgs = tc.Function?.Arguments;
            var tier = (approvalPolicy as IToolArgumentTierProvider)?.GetToolTier(targetName, targetArgs)
                ?? approvalPolicy?.GetToolTier(targetName)
                ?? (approvalProvider as IToolArgumentTierProvider)?.GetToolTier(targetName, targetArgs)
                ?? approvalProvider!.GetToolTier(targetName);
            if (tier != ToolApprovalTier.Ask) continue;

            ToolApprovalRequest? request;
            if (approvalPolicy != null)
            {
                request = await approvalPolicy.CreateDeferredApprovalAsync(targetName, targetArgs, cancellationToken).ConfigureAwait(false);
            }
            else if (approvalContext != null && approvalProvider is IToolApprovalContextProvider contextProvider)
            {
                request = await contextProvider.CreateApprovalRequestAsync(targetName, targetArgs, approvalContext, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                request = await ((IDeferredToolApprovalProvider)approvalProvider!).CreateApprovalRequestAsync(targetName, targetArgs, cancellationToken).ConfigureAwait(false);
            }
            if (request == null) continue;

            request.ToolCallId = tc.Id;
            if (request.ToolName.IsNullOrEmpty()) request.ToolName = targetName;
            else request.ToolName = ToolNameHelper.Resolve(request.ToolName, providers);
            request.Arguments ??= targetArgs;
            // 无参数工具在部分协议中以 null/空串到达；审批单统一记录空对象，避免恢复时把合法无参调用误判为缺少原参数。
            // 旧检查点中仍然缺失 Arguments 的审批单不做兜底，恢复时按失败关闭处理。
            if (request.Arguments.IsNullOrWhiteSpace()) request.Arguments = "{}";
            requests.Add(request);
        }

        return requests;
    }
}
