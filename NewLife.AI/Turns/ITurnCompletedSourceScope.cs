using NewLife.AI.Handlers;

namespace NewLife.AI.Turns;

/// <summary>完成处理器的来源范围声明。由入口的 <see cref="TurnProfile"/> 按来源选择是否加入本轮，处理器自身不再判断来源。</summary>
public interface ITurnCompletedSourceScope
{
    /// <summary>处理器适用的入口来源集合</summary>
    ChatFlowSource SupportedSources { get; }
}
