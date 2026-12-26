using System.Diagnostics;
using NewLife.AI.Agents;
using NewLife.AI.Models;

namespace NewLife.AI.Tools;

/// <summary>单次工具循环的请求级状态。所有状态随方法局部变量创建，保证同一个客户端实例可被并发请求共享</summary>
internal sealed class ToolStepRunState
{
    private readonly Dictionary<String, Int32> _callCounts;
    private readonly StepFailureState _failure;

    /// <summary>初始化一次工具循环的请求级状态；传入任务级账本时共享预算基线和重复调用/连续错误状态</summary>
    /// <param name="ledger">任务级预算账本；为 null 时本次请求独享计数</param>
    /// <param name="priorModelCalls">同一逻辑轮次在审批恢复前已消耗的模型调用数</param>
    /// <param name="priorToolCalls">同一逻辑轮次在审批恢复前已消耗的工具调用数</param>
    /// <param name="priorElapsed">同一逻辑轮次在审批恢复前已消耗的运行时长</param>
    public ToolStepRunState(ToolBudgetLedger? ledger = null, Int32 priorModelCalls = 0, Int32 priorToolCalls = 0, TimeSpan priorElapsed = default)
    {
        _callCounts = ledger?.CallCounts ?? new Dictionary<String, Int32>(StringComparer.Ordinal);
        _failure = ledger?.Failure ?? new StepFailureState();
        PriorModelCalls = Math.Max(0, priorModelCalls);
        PriorToolCalls = Math.Max(0, priorToolCalls);
        InitialModelCalls = (ledger?.ModelCallsBefore ?? 0) + PriorModelCalls;
        InitialToolCalls = (ledger?.ToolCallsBefore ?? 0) + PriorToolCalls;
        InitialElapsed = (ledger?.ElapsedBefore ?? TimeSpan.Zero) + (priorElapsed > TimeSpan.Zero ? priorElapsed : TimeSpan.Zero);
    }

    /// <summary>已失败工具调用的参数键与首次失败原因</summary>
    public Dictionary<String, String> FailedKeys { get; } = new(StringComparer.Ordinal);

    /// <summary>同参数失败已发生的次数；达到工具语义允许的尝试上限后拦截</summary>
    public Dictionary<String, Int32> FailureAttempts { get; } = new(StringComparer.Ordinal);

    /// <summary>同名同参工具调用的次数</summary>
    public Dictionary<String, Int32> CallCounts => _callCounts;

    /// <summary>本次循环等待人工审批的工具调用</summary>
    public List<ToolApprovalRequest> PendingApprovals { get; } = [];

    /// <summary>已完成的全部工具调用摘要</summary>
    public List<ToolCallSummary> Steps { get; } = [];

    /// <summary>工作消息列表</summary>
    public List<ChatMessage>? Messages { get; set; }

    /// <summary>进入工具循环前的工作消息数量。运行结束后用它切出本次新增的工具轨迹。</summary>
    public Int32 InitialMessageCount { get; set; }

    /// <summary>本次运行实际使用的工具选择集合快照，供运行结果交给宿主恢复审批</summary>
    public HashSet<String>? SelectedTools { get; set; }

    /// <summary>本次运行耗时</summary>
    public Stopwatch Watch { get; } = Stopwatch.StartNew();

    /// <summary>缺少 Usage 时按消息估算的累计 Token</summary>
    public Int32 FallbackEstimatedTokens;

    /// <summary>连续失败状态</summary>
    public StepFailureState Failure => _failure;

    /// <summary>本次调用开始前任务已消耗的模型调用次数；用于把任务级预算约束到内层循环</summary>
    public Int32 InitialModelCalls { get; }

    /// <summary>同一逻辑轮次在审批恢复前已消耗的模型调用数，用于续接步骤编号与运行结果累计计数</summary>
    public Int32 PriorModelCalls { get; }

    /// <summary>同一逻辑轮次在审批恢复前已消耗的工具调用数，用于运行结果累计计数</summary>
    public Int32 PriorToolCalls { get; }

    /// <summary>本次调用开始前任务已消耗的工具调用次数</summary>
    public Int32 InitialToolCalls { get; }

    /// <summary>本次调用开始前任务已消耗的运行时长</summary>
    public TimeSpan InitialElapsed { get; }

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
