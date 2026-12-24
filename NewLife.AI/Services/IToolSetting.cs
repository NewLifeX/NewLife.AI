using NewLife.AI.Tools;

namespace NewLife.AI.Services;

/// <summary>工具调用配置标记接口。由 ChatSetting 实现，供 ChatClientBuilder.UseTools 传递；轮次上限与结果字符上限已改为固定策略，不再提供配置项</summary>
public interface IToolSetting
{
}

/// <summary>工具循环运行预算配置。实现方可在配置中心提供模型/工具调用数、时长、重复调用和连续错误上限</summary>
public interface IToolRunBudgetSetting
{
    /// <summary>工具循环运行预算。为 null 时表示不限制</summary>
    RunBudget? Budget { get; }
}
