namespace NewLife.AI.Models;

/// <summary>原生历史内工具声明（Anthropic Messages inline-tools beta）的降级原因</summary>
public static class ToolHistoryFallbackReasons
{
    /// <summary>当前协议客户端没有原生历史内工具声明能力</summary>
    public const String NotSupported = "in-history-tool-update-not-supported";

    /// <summary>当前客户端是 Anthropic 兼容代理（如 LiteLLM），不是直接的 Anthropic Messages 客户端</summary>
    public const String ProxyNotSupported = "in-history-tool-update-proxy-unsupported";

    /// <summary>客户端模型不在官方支持历史内工具声明的白名单内</summary>
    public const String ModelNotSupported = "in-history-tool-update-model-unsupported";

    /// <summary>上下文折叠、压缩或截断丢失/挪动了内部工具声明，本次及后续步骤回退顶层完整工具表</summary>
    public const String HistoryDeclarationsLost = "in-history-tool-update-history-declarations-lost";

    /// <summary>工具集出现删除、重排或同名定义变化，本步回退顶层完整工具表并清理前史内部声明</summary>
    public const String ResetFallsBackToFullList = "in-history-tool-update-reset-falls-back-to-full-list";
}

/// <summary>协议客户端对历史内工具追加的能力探测结果</summary>
public sealed record ToolHistorySupport
{
    /// <summary>是否支持在历史中追加工具定义并保持顶层 tools 不变</summary>
    public Boolean Supported { get; init; }

    /// <summary>不支持时的降级原因；支持时为空</summary>
    public String? FallbackReason { get; init; }

    /// <summary>支持原生历史内工具追加</summary>
    public static ToolHistorySupport Enabled { get; } = new() { Supported = true };

    /// <summary>构造不支持结果</summary>
    /// <param name="reason">降级原因</param>
    /// <returns>不支持的能力探测结果</returns>
    public static ToolHistorySupport Unsupported(String reason) => new() { Supported = false, FallbackReason = reason };
}

/// <summary>可探测原生历史内工具追加能力的协议客户端</summary>
/// <remarks>
/// 仅直接支持供应商原生历史内工具声明的协议客户端实现此接口。中间件沿委托链向内层查找实现者，
/// 找不到或探测结果不支持时保持现有降级为仅追加的行为，不伪造历史工具声明。
/// </remarks>
public interface IInlineToolHistorySupport
{
    /// <summary>探测指定模型是否支持原生历史内工具追加</summary>
    /// <param name="model">本次请求的模型编码；为空时由客户端使用自身默认模型</param>
    /// <returns>能力探测结果；不支持时必须带明确的降级原因</returns>
    ToolHistorySupport GetToolHistorySupport(String? model);
}
