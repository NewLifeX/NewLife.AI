using NewLife.AI.Tools;

namespace NewLife.AI.Services;

/// <summary>工具调用配置的可变实现。供 SubAgent、CodingAgent、单元测试等需要动态覆盖默认值的场景使用</summary>
public class ToolSetting : IToolSetting, IToolRunBudgetSetting
{
    /// <summary>工具调用最大轮次。0=不限制，默认0；需要显式预算的调用方（子代理、评测等）可设为正整数</summary>
    public Int32 ToolMaxIterations { get; set; }

    /// <summary>工具结果最大字符数。0表示不限制</summary>
    public Int32 ToolResultMaxChars { get; set; }

    /// <summary>工具循环运行预算。为 null 时表示不限制</summary>
    public Tools.RunBudget? Budget { get; set; }
}
