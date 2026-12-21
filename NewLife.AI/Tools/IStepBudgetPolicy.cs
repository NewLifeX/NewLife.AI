namespace NewLife.AI.Tools;

/// <summary>步骤循环的预算策略。判断是否还能发起新的模型调用或工具调用。</summary>
/// <remarks>只做判断，不修改调用方状态；计数累加与终止原因由步骤循环负责。</remarks>
public interface IStepBudgetPolicy
{
    /// <summary>模型调用前检查运行时长与模型调用次数上限</summary>
    /// <param name="budget">运行预算；为空或无限制时返回 false</param>
    /// <param name="modelCalls">已完成的模型调用次数</param>
    /// <param name="elapsed">本次运行已耗时</param>
    /// <returns>预算是否已耗尽</returns>
    Boolean IsModelBudgetExhausted(RunBudget? budget, Int32 modelCalls, TimeSpan elapsed);

    /// <summary>工具调用前检查运行时长与工具调用总数上限</summary>
    /// <param name="budget">运行预算；为空或无限制时返回 true</param>
    /// <param name="toolCalls">已执行的工具调用次数</param>
    /// <param name="elapsed">本次运行已耗时</param>
    /// <returns>是否允许再执行一次工具调用；通过后由调用方累加计数</returns>
    Boolean TryReserveToolCall(RunBudget? budget, Int32 toolCalls, TimeSpan elapsed);
}
