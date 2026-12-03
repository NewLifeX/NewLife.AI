namespace NewLife.AI.Handlers;

/// <summary>对话插件元数据。标记处理器是否属于入口的必选插件集。</summary>
/// <remarks>
/// “必选”表示托管入口不能通过可选插件开关关闭，例如配额、内容安全、审计。
/// 入口适配器可结合 <see cref="ChatHandlerChain.IsMandatory"/> 组装自己的必选插件集。
/// </remarks>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
public sealed class ChatPluginAttribute : Attribute
{
    /// <summary>是否必选。默认 false（可选插件）</summary>
    public Boolean Mandatory { get; }

    /// <summary>插件分组。如 Safety、Quota、Knowledge、Memory</summary>
    public String? Group { get; set; }

    /// <summary>创建插件元数据</summary>
    /// <param name="mandatory">是否必选</param>
    public ChatPluginAttribute(Boolean mandatory) => Mandatory = mandatory;
}
