namespace NewLife.AI.Turns;

/// <summary>一轮对话使用的插件组合快照。入口选择或覆盖配置，插件本身不再判断来源。</summary>
/// <remarks>第一版把当前已注册的六个插件位与工具/过滤器开关装进同一对象，并支持打印核对；旧处理器仍由原链管理。</remarks>
public sealed class TurnProfile
{
    /// <summary>配置名称，通常取入口类型名</summary>
    public String Name { get; set; } = "default";

    /// <summary>是否持久化本轮消息</summary>
    public Boolean Persist { get; set; } = true;

    /// <summary>是否启用工具循环</summary>
    public Boolean EnableTools { get; set; }

    /// <summary>是否启用客户端过滤器</summary>
    public Boolean EnableFilters { get; set; } = true;

    /// <summary>准入与最终门禁</summary>
    public IList<ITurnGate> Gates { get; } = [];

    /// <summary>上下文贡献者</summary>
    public IList<ITurnContributor> Contributors { get; } = [];

    /// <summary>回答来源</summary>
    public IList<IAnswerSource> AnswerSources { get; } = [];

    /// <summary>输出守卫</summary>
    public IList<IOutputGuard> OutputGuards { get; } = [];

    /// <summary>轮次校验器</summary>
    public IList<ITurnValidator> Validators { get; } = [];

    /// <summary>轮次完成处理器</summary>
    public IList<ITurnCompletedHandler> CompletedHandlers { get; } = [];

    /// <summary>打印配置名称、开关与各插件数量，便于启动或排障时核对</summary>
    /// <returns>可读摘要</returns>
    public override String ToString()
        => $"{Name}(persist={Persist}, tools={EnableTools}, filters={EnableFilters}, gates={Gates.Count}, contributors={Contributors.Count}, sources={AnswerSources.Count}, guards={OutputGuards.Count}, validators={Validators.Count}, completed={CompletedHandlers.Count})";
}
