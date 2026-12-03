using NewLife.AI.Handlers;
using NewLife.AI.Interfaces;
using NewLife.AI.Models;

namespace NewLife.ChatAI.Services;

/// <summary>意图路由结果。由轻量模型在规则未命中时产出，供技能绑定、意图门控与工具补位共用</summary>
public sealed class IntentRoutingResult
{
    /// <summary>上下文扩展键。写入 <see cref="IChatContext"/> 的 Items，供后续处理器复用同一次识别结果</summary>
    public const String ContextKey = "IntentRouting";

    /// <summary>结果来源。ai=模型识别，skill=规则技能，none=未命中</summary>
    public String Source { get; set; } = "ai";

    /// <summary>匹配到的技能。未命中或置信度不足时为 null</summary>
    public ISkill? Skill { get; set; }

    /// <summary>置信度。0~1，低于阈值时不绑定技能</summary>
    public Double Confidence { get; set; }

    /// <summary>意图摘要。一句话概括用户本轮想做什么，用于工具语义排名</summary>
    public String? Summary { get; set; }

    /// <summary>能力词。描述完成本轮任务需要的能力，用于工具排名与 AI 直选兜底</summary>
    public IList<String> Capabilities { get; set; } = [];

    /// <summary>推荐工具名。AI 直选结果，仅补剩余仓位；未知或禁用工具会被丢弃</summary>
    public IList<String> Tools { get; set; } = [];

    /// <summary>本次路由是否评估过工具。false 表示调用时未提供工具候选，工具侧可再补一次直选</summary>
    public Boolean ToolsEvaluated { get; set; }

    /// <summary>是否来自缓存</summary>
    public Boolean FromCache { get; set; }
}

/// <summary>意图路由服务。规则未命中时用轻量模型识别技能与工具，供门控、技能激活与工具选择共用</summary>
/// <remarks>
/// <para>实现方负责开关判断、候选过滤、模型调用、结果校验与缓存；调用方只消费结果。</para>
/// <para>同一轮最多调用一次：技能路由与工具直选可在同一次 <see cref="RouteAsync"/> 中完成；
/// 工具侧仅在已有结果缺失时调用 <see cref="SelectToolsAsync"/> 兜底。</para>
/// </remarks>
public interface IIntentRouter
{
    /// <summary>是否启用。由实现方读取系统配置，关闭时调用方应跳过所有路由</summary>
    Boolean IsEnabled { get; }

    /// <summary>识别用户意图。返回匹配技能、意图摘要、能力词，以及可选的推荐工具名</summary>
    /// <param name="context">对话上下文</param>
    /// <param name="primaryOnly">是否只匹配主技能（场景门控/锁场景）</param>
    /// <param name="toolCandidates">工具直选候选；为 null 或空时不选工具</param>
    /// <param name="maxTools">最多返回的工具数</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>路由结果；开关关闭、无候选或调用失败时返回 null</returns>
    Task<IntentRoutingResult?> RouteAsync(IChatContext context, Boolean primaryOnly, IList<ChatTool>? toolCandidates, Int32 maxTools, CancellationToken cancellationToken);

    /// <summary>从候选工具中直选本轮最可能需要调用的工具。用于技能路由未执行但工具仓位仍有空位的场景</summary>
    /// <param name="context">对话上下文</param>
    /// <param name="candidates">候选工具（已排除系统工具与已选工具）</param>
    /// <param name="selected">当前已选工具名，用于提示模型避免重复</param>
    /// <param name="maxCount">最多返回数量</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>工具名列表；开关关闭、无候选或调用失败时返回空列表</returns>
    Task<IList<String>> SelectToolsAsync(IChatContext context, IList<ChatTool> candidates, ICollection<String> selected, Int32 maxCount, CancellationToken cancellationToken);
}
