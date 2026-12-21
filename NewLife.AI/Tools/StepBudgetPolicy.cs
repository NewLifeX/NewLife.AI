namespace NewLife.AI.Tools;

/// <summary>默认步骤预算策略。按运行时长、模型调用数与工具调用总数判断是否超限。</summary>
public sealed class StepBudgetPolicy : IStepBudgetPolicy
{
    /// <inheritdoc/>
    public Boolean IsModelBudgetExhausted(RunBudget? budget, Int32 modelCalls, TimeSpan elapsed)
    {
        if (budget == null || budget.IsEmpty) return false;
        if (budget.MaxDuration > TimeSpan.Zero && elapsed >= budget.MaxDuration) return true;
        if (budget.MaxModelCalls > 0 && modelCalls >= budget.MaxModelCalls) return true;
        return false;
    }

    /// <inheritdoc/>
    public Boolean TryReserveToolCall(RunBudget? budget, Int32 toolCalls, TimeSpan elapsed)
    {
        if (budget == null || budget.IsEmpty) return true;
        if (budget.MaxDuration > TimeSpan.Zero && elapsed >= budget.MaxDuration) return false;
        if (budget.MaxToolCalls > 0 && toolCalls >= budget.MaxToolCalls) return false;
        return true;
    }
}
