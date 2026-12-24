namespace NewLife.AI.Models;

/// <summary>模型路由声明的请求增量能力。所有能力默认关闭，未知路由必须按保守策略处理</summary>
/// <remarks>
/// <para>能力只表示“允许”增量投递。声明 <see cref="SystemInHistory"/> 时系统更新改为追加到历史末尾的 system 消息；
/// 工具步骤会逐步重新扫描可见工具。无论声明 FullList 还是 AdditionOnly，旧工具定义不变时新增工具都追加到已发送列表末尾，
/// 提供者扫描顺序变化不重建已发送列表；删除、同名定义变化或未命名/重复等结构异常才回退为当前完整工具表。</para>
/// <para><see cref="ToolsInHistory"/> 仅声明希望使用原生历史内工具追加；必须由直接 Anthropic Messages 客户端确认支持且模型在官方白名单内，
/// 步骤循环才会写入供应商原生的 tool_addition 声明并保持顶层 tools 不变。其他协议、代理（如 LiteLLM）、未知或不支持的模型
/// 仍降级为仅追加，实际模式与降级原因记录在 toolset.change 事件中，不在历史消息里伪造工具声明。</para>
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

    /// <summary>系统更新投递方式（模型声明的请求意向）。未声明或未知时为顶部合并；
    /// 是否真正历史内生效还必须由协议客户端通过 <see cref="ISystemHistorySupport"/> 确认，实际模式以核心的 <see cref="SystemSetUpdate"/> 记录为准</summary>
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

    /// <summary>保留初始 system，把会变化的上下文作为带来源标记的 user 角色提醒追加到当前输入之后</summary>
    AppendReminder = 2,
}

/// <summary>工具新增投递方式</summary>
public enum ChatToolUpdateMode
{
    /// <summary>发送当前完整累计工具表，未知路由的安全回退；纯新增仍保持旧顺序并追加到末尾</summary>
    FullList = 0,

    /// <summary>显式声明仅追加：顶层的完整累计工具表保持旧前缀不变，仅把新增工具追加到末尾；删除或定义变化回退全量</summary>
    AdditionOnly = 1,

    /// <summary>模型声明希望把工具新增记录追加在历史中；仅在直接 Anthropic Messages 客户端确认支持且模型在白名单内时生效，否则降级为仅追加并记录原因</summary>
    InHistory = 2,
}
