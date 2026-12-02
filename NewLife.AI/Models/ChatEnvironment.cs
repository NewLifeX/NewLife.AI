namespace NewLife.AI.Models;

/// <summary>对话环境。日期、时区、位置、平台与语言等锚点信息，用于减少模型调用工具查询环境</summary>
/// <remarks>
/// <para>日期只到天，避免每次请求时间戳变化破坏 Prompt Cache 前缀命中；精确时刻由 get_current_time 工具按需获取。</para>
/// <para>位置优先级：客户端显式位置 → 用户设置城市 → IP 归属地，由入口与位置解析器负责。</para>
/// </remarks>
public record ChatEnvironment
{
    /// <summary>当前时刻。默认取服务器当前时间，入口可传入客户端时间用于测试或跨时区场景</summary>
    public DateTimeOffset Now { get; init; } = DateTimeOffset.Now;

    /// <summary>客户端时区标识。支持 IANA（Asia/Shanghai）与 Windows 标识，为空或无法解析时回退服务器本地时区</summary>
    public String? TimeZoneId { get; init; }

    /// <summary>位置。用户显式提供或解析得到的城市名，为空时省略整段</summary>
    public String? Location { get; init; }

    /// <summary>平台。Web / API / 渠道类型 / Scheduled，为空时默认 Web</summary>
    public String? Platform { get; init; }

    /// <summary>语言。使用该语言自身书写（如 中文、English），为空时按当前 UI 文化推断</summary>
    public String? Language { get; init; }

    /// <summary>客户端 IP。由入口从连接信息写入，用于解析 IP 归属地</summary>
    public String? ClientIp { get; init; }
}
