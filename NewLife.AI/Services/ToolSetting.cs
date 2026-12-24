using NewLife.AI.Tools;

namespace NewLife.AI.Services;

/// <summary>工具调用配置的可变实现。仅保留调用方显式运行预算</summary>
public class ToolSetting : IToolSetting, IToolRunBudgetSetting
{
    /// <summary>工具循环运行预算。为 null 时表示不限制</summary>
    public Tools.RunBudget? Budget { get; set; }
}
