using System.ComponentModel;

namespace NewLife.AI.Models;

/// <summary>服务端联网搜索模式</summary>
public enum WebSearchMode
{
    /// <summary>自动。未显式指定时按用户输入关键词判断</summary>
    [Description("自动")]
    Auto = 0,

    /// <summary>强制开启。所有请求都声明服务商内置联网工具</summary>
    [Description("强制开启")]
    ForceOn = 1,

    /// <summary>不开启。不声明服务商内置联网工具</summary>
    [Description("不开启")]
    Off = 2,
}
