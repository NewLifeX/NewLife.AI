namespace NewLife.AI.Tools;

/// <summary>默认步骤去重策略。同名同参一轮只执行一次；show_* 工具在同一请求内跨轮只执行一次；ask_user 豁免。</summary>
public sealed class StepDeduplicationPolicy : IStepDeduplicationPolicy
{
    /// <inheritdoc/>
    public StepDuplicateKind CheckDuplicate(String toolName, String? arguments, ISet<String> roundKeys, ISet<String> sessionKeys)
    {
        // ask_user 豁免：它每次调用问题不同
        if (toolName.EqualIgnoreCase("ask_user")) return StepDuplicateKind.None;

        var key = toolName + "|" + (arguments ?? "");

        // 跨轮次去重：show_* 工具在同一用户请求的多轮工具循环中只执行一次。
        // 占键在首次成功执行后（CollectToolResult）——执行前占键会吞掉失败后的重试（T-4）
        if (toolName.StartsWith("show_", StringComparison.OrdinalIgnoreCase) && sessionKeys.Contains(key))
            return StepDuplicateKind.PreviousRound;

        if (!roundKeys.Add(key))
            return StepDuplicateKind.SameRound;

        return StepDuplicateKind.None;
    }
}
