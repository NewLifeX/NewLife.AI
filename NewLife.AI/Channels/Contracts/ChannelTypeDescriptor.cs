namespace NewLife.AI.Channels;

/// <summary>渠道能力标记。描述一个渠道插件支持的消息类型与连接方式</summary>
[Flags]
public enum ChannelCapability
{
    /// <summary>无</summary>
    None = 0,

    /// <summary>文字消息</summary>
    Text = 1,

    /// <summary>图片消息</summary>
    Image = 2,

    /// <summary>文件消息</summary>
    File = 4,

    /// <summary>语音消息</summary>
    Voice = 8,

    /// <summary>群聊</summary>
    GroupChat = 16,

    /// <summary>互动卡片</summary>
    Card = 32,

    /// <summary>可接收平台回调</summary>
    Receive = 64,

    /// <summary>长连接（WebSocket/Stream）</summary>
    LongConnection = 128,
}

/// <summary>渠道类型描述。插件向宿主声明"我是谁、要填什么、能做什么"</summary>
public sealed class ChannelTypeDescriptor
{
    /// <summary>渠道类型。落库到 MessageChannel.ChannelType，必须全局唯一且稳定</summary>
    public String Type { get; set; } = "";

    /// <summary>显示名称</summary>
    public String Name { get; set; } = "";

    /// <summary>图标。使用前端内置图标名</summary>
    public String Icon { get; set; } = "hub";

    /// <summary>图标配色类。为空时前端使用默认灰色</summary>
    public String? Color { get; set; }

    /// <summary>分组。office=国内办公平台，international=国际平台，generic=通用，custom=自定义</summary>
    public String Group { get; set; } = "custom";

    /// <summary>能力标记</summary>
    public ChannelCapability Capabilities { get; set; } = ChannelCapability.Text;

    /// <summary>配置说明书</summary>
    public ChannelConfigSpec ConfigSpec { get; set; } = new();

    /// <summary>来源。builtin=内置，plugin=外部插件</summary>
    public String Source { get; set; } = "builtin";

    /// <summary>插件版本</summary>
    public String? Version { get; set; }

    /// <summary>是否只支持推送（不能接收回调）</summary>
    public Boolean PushOnly => (Capabilities & ChannelCapability.Receive) == 0;

    /// <summary>描述。显示在类型选择器下方</summary>
    public String? Description { get; set; }

    /// <summary>判断是否支持指定能力</summary>
    /// <param name="capability">能力标记</param>
    /// <returns>true=支持</returns>
    public Boolean Supports(ChannelCapability capability) => (Capabilities & capability) == capability;

    /// <summary>返回渠道类型的显示名称</summary>
    /// <returns></returns>
    public override String ToString() => String.IsNullOrEmpty(Name) ? Type : Name;
}
