namespace NewLife.AI.Tools;

/// <summary>步骤循环的连续失败计数状态，由 <see cref="IStepFailurePolicy"/> 更新</summary>
public sealed class StepFailureState
{
    /// <summary>连续整轮失败的次数；出现成功轮次时归零，注入换思路提示后也归零</summary>
    public Int32 ConsecutiveFailureRounds;

    /// <summary>连续整轮失败的次数；只有成功轮次才归零，用于判断最大连续错误预算</summary>
    public Int32 ConsecutiveErrorRounds;
}
