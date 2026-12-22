namespace NewLife.AI.Models;

/// <summary>模型路由声明的请求增量能力。所有能力默认关闭，未知路由必须按保守策略处理</summary>
/// <remarks>
/// <para>能力只表示“允许”增量投递，不表示请求装配层已经产生增量。当前系统更新在声明
/// <see cref="SystemInHistory"/> 时改为历史末尾追加 system 消息；工具仍发送当前全量工具表，
/// 等待工具更新事件投影接入后再按 <see cref="ToolMode"/> 投递。</para>
/// <para>声明来自模型设置的显式配置，不按厂商或模型名称猜测；Qwen 等未声明路由一律回退。</para>
/// </remarks>
public sealed record ChatRequestCapabilities
{
    /// <summary>保守能力声明：系统更新顶部合并，工具发送当前全量工具表</summary>
    public static ChatRequestCapabilities Conservative { get; } = new();

    /// <summary>是否支持把系统更新作为历史中的 system 消息追加，而不是合并到首条 system</summary>
    public Boolean SystemInHistory { get; init; }

    /// <summary>是否支持只新增工具并保持已有工具定义及顺序不变</summary>
    public Boolean ToolAdditionOnly { get; init; }

    /// <summary>是否支持把工具新增记录追加在历史中</summary>
    public Boolean ToolsInHistory { get; init; }

    /// <summary>系统更新投递方式。未声明或未知时回退为顶部合并</summary>
    public ChatSystemUpdateMode SystemMode => SystemInHistory ? ChatSystemUpdateMode.InHistory : ChatSystemUpdateMode.MergeAtTop;

    /// <summary>工具新增投递方式。优先历史内追加，其次仅新增；均未声明时发送全量工具表</summary>
    public ChatToolUpdateMode ToolMode
    {
        get
        {
            if (ToolsInHistory) return ChatToolUpdateMode.InHistory;
            if (ToolAdditionOnly) return ChatToolUpdateMode.AdditionOnly;
            return ChatToolUpdateMode.FullList;
        }
    }
}

/// <summary>系统更新投递方式</summary>
public enum ChatSystemUpdateMode
{
    /// <summary>合并到首条 system，兼容所有未知路由</summary>
    MergeAtTop = 0,

    /// <summary>保留初始 system，将新增 system 段追加到历史中</summary>
    InHistory = 1,
}

/// <summary>工具新增投递方式</summary>
public enum ChatToolUpdateMode
{
    /// <summary>发送当前完整工具表，未知路由的安全回退</summary>
    FullList = 0,

    /// <summary>保持已有工具前缀不变，仅追加新增工具声明</summary>
    AdditionOnly = 1,

    /// <summary>在历史中追加工具新增记录</summary>
    InHistory = 2,
}
