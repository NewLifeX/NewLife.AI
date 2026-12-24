namespace NewLife.AI.Models;

/// <summary>系统更新在历史内投递的降级原因</summary>
public static class SystemHistoryFallbackReasons
{
    /// <summary>当前协议客户端没有原生历史内 system 能力，核心已把系统更新合并到首条 system</summary>
    public const String NotSupported = "in-history-system-update-not-supported";
}

/// <summary>已知支持历史内系统提示词更新的模型判断。与协议客户端确认能力配合使用，避免单凭模型名放行</summary>
public static class SystemHistoryModels
{
    /// <summary>判断是否为支持历史内 system 增量的 DeepSeek Flash 系列模型</summary>
    /// <param name="model">模型编码，可带提供方路径前缀</param>
    /// <returns>属于已知支持范围返回 true</returns>
    public static Boolean IsDeepSeekFlash(String? model)
    {
        if (model.IsNullOrWhiteSpace()) return false;

        var id = model.Trim();
        var slash = id.LastIndexOf('/');
        if (slash >= 0) id = id[(slash + 1)..];
        return id.Equals("deepseek-flash", StringComparison.OrdinalIgnoreCase)
            || id.Equals("deepseek-v4-flash", StringComparison.OrdinalIgnoreCase)
            || id.Equals("deepseek-v4-flash-vision-exp", StringComparison.OrdinalIgnoreCase)
            || id.Equals("deepseek-v4.1-flash", StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>协议客户端对历史内系统更新能力的探测结果</summary>
public sealed record SystemHistorySupport
{
    /// <summary>是否支持把系统更新作为历史中的 system 消息原样发送到上游</summary>
    public Boolean Supported { get; init; }

    /// <summary>不支持时的降级原因；支持时为空</summary>
    public String? FallbackReason { get; init; }

    /// <summary>支持原生历史内系统更新</summary>
    public static SystemHistorySupport Enabled { get; } = new() { Supported = true };

    /// <summary>构造不支持结果</summary>
    /// <param name="reason">降级原因</param>
    /// <returns>不支持的能力探测结果</returns>
    public static SystemHistorySupport Unsupported(String reason) => new() { Supported = false, FallbackReason = reason };
}

/// <summary>可探测“系统更新追加在历史消息中”能力的协议客户端</summary>
/// <remarks>
/// 只有真正把历史中的 system 消息原样发到上游、且上游明确接受该语义的协议客户端才实现此接口。
/// 仅声明模型设置并不代表协议支持；未实现或返回不支持时，核心必须把系统更新合并到顶部并记录降级原因，
/// 不得先追加到历史再被协议层悄悄搬回顶部。
/// </remarks>
public interface ISystemHistorySupport
{
    /// <summary>探测指定模型是否支持原生历史内系统更新</summary>
    /// <param name="model">本次请求的模型编码；为空时由客户端使用自身默认模型</param>
    /// <returns>能力探测结果；不支持时必须带明确的降级原因</returns>
    SystemHistorySupport GetSystemHistorySupport(String? model);
}

/// <summary>一轮请求中系统更新的能力契约记录：请求模式、实际生效模式、降级原因与本次处理的分段数</summary>
public sealed class SystemSetUpdate
{
    /// <summary>模型或调用方请求的投递方式</summary>
    public ChatSystemUpdateMode RequestedMode { get; init; }

    /// <summary>核心最终采用的投递方式；未获协议确认时必为 <see cref="ChatSystemUpdateMode.MergeAtTop"/></summary>
    public ChatSystemUpdateMode EffectiveMode { get; init; }

    /// <summary>降级原因；未降级时为空</summary>
    public String? FallbackReason { get; init; }

    /// <summary>本次待处理的系统增量分段数</summary>
    public Int32 Segments { get; init; }

    /// <summary>是否已把系统增量写入本轮消息（无系统段时为 false）</summary>
    public Boolean Applied { get; init; }
}
