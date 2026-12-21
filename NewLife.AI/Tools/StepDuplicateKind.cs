namespace NewLife.AI.Tools;

/// <summary>步骤循环中工具调用去重判定的结果类型</summary>
public enum StepDuplicateKind
{
    /// <summary>未命中重复，可以正常执行</summary>
    None = 0,
    /// <summary>与本轮前面某个同名同参调用重复</summary>
    SameRound = 1,
    /// <summary>与此前轮次中已成功执行的跨轮去重调用重复</summary>
    PreviousRound = 2,
}
