using System.Diagnostics;
using NewLife.AI.Agents;
using NewLife.AI.Models;

namespace NewLife.AI.Tools;

/// <summary>单次工具循环的请求级状态。所有状态随方法局部变量创建，保证同一个客户端实例可被并发请求共享</summary>
internal sealed class ToolStepRunState
{
    /// <summary>已失败工具调用的参数键与首次失败原因</summary>
    public Dictionary<String, String> FailedKeys { get; } = new(StringComparer.Ordinal);

    /// <summary>同名同参工具调用的次数</summary>
    public Dictionary<String, Int32> CallCounts { get; } = new(StringComparer.Ordinal);

    /// <summary>本次循环等待人工审批的工具调用</summary>
    public List<ToolApprovalRequest> PendingApprovals { get; } = [];

    /// <summary>已完成的全部工具调用摘要</summary>
    public List<ToolCallSummary> Steps { get; } = [];

    /// <summary>工作消息列表</summary>
    public List<ChatMessage>? Messages { get; set; }

    /// <summary>本次运行耗时</summary>
    public Stopwatch Watch { get; } = Stopwatch.StartNew();

    /// <summary>缺少 Usage 时按消息估算的累计 Token</summary>
    public Int32 FallbackEstimatedTokens;

    /// <summary>连续失败状态</summary>
    public StepFailureState Failure { get; } = new();

    /// <summary>已发起的模型调用次数（含最终强制回答）</summary>
    public Int32 ModelCalls;

    /// <summary>已执行并占用预算的工具调用数</summary>
    public Int32 ToolCalls;

    /// <summary>被拒绝或跳过的工具调用数</summary>
    public Int32 RejectedCalls;

    /// <summary>终止原因</summary>
    public ToolLoopStopReason StopReason = ToolLoopStopReason.Completed;

    /// <summary>本轮工具结果已完整回传后是否应结束循环</summary>
    public Boolean BudgetExhausted;
}
