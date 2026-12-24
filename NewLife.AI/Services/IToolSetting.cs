using NewLife.AI.Tools;

namespace NewLife.AI.Services;

/// <summary>工具调用配置接口。由 ChatSetting 实现，供 ChatClientBuilder.UseTools 使用，避免每次新增配置项都需修改 UseTools 重载签名</summary>
public interface IToolSetting
{
    /// <summary>工具调用最大轮次。0=不限制（默认）；正数才作为显式轮次上限</summary>
    Int32 ToolMaxIterations { get; }

    /// <summary>工具结果最大字符数。超过此长度时自动截断并追加省略提示，0表示不限制</summary>
    Int32 ToolResultMaxChars { get; }
}

/// <summary>工具循环运行预算配置。实现方可在配置中心提供模型/工具调用数、时长、重复调用和连续错误上限</summary>
public interface IToolRunBudgetSetting
{
    /// <summary>工具循环运行预算。为 null 时表示不限制</summary>
    RunBudget? Budget { get; }
}
