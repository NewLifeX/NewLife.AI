namespace NewLife.AI.Tools;

/// <summary>任务级工具运行预算账本。TaskLoop 跨外层轮次与审批恢复共享已消耗计数，避免每轮工具循环重新从零开始</summary>
internal sealed class ToolBudgetLedger
{
    /// <summary>本次工具循环开始前，任务已消耗的模型调用次数</summary>
    public Int32 ModelCallsBefore { get; set; }

    /// <summary>本次工具循环开始前，任务已消耗的工具调用次数</summary>
    public Int32 ToolCallsBefore { get; set; }

    /// <summary>本次工具循环开始前，任务已消耗的运行时长</summary>
    public TimeSpan ElapsedBefore { get; set; }

    /// <summary>跨外层轮次与审批恢复累计的同名同参工具调用次数，键与工具去重键一致</summary>
    public Dictionary<String, Int32> CallCounts { get; } = new(StringComparer.Ordinal);

    /// <summary>跨外层轮次与审批恢复累计的连续错误状态</summary>
    public StepFailureState Failure { get; } = new();
}
