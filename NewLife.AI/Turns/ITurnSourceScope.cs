using NewLife.AI.Handlers;

namespace NewLife.AI.Turns;

/// <summary>轮次插件的入口来源范围声明。由 <see cref="TurnProfile"/> 按本轮来源选择是否加入，插件自身不再判断来源。</summary>
public interface ITurnSourceScope
{
    /// <summary>插件适用的入口来源集合</summary>
    ChatFlowSource SupportedSources { get; }
}
