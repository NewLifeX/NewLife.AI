namespace NewLife.AI.Tools;

/// <summary>工具描述特性。标注在 C# 方法上，使其可被 <see cref="ToolRegistry"/> 注册为 AI 可调用工具</summary>
/// <remarks>
/// 方法的 <c>&lt;param&gt;</c>）会被自动提取为工具描述。
/// <code>
/// [ToolDescription("get_weather", Category = "网络")]
/// public async Task&lt;String&gt; GetWeatherAsync(String city)
/// {
///     // ...
/// }
/// </code>
/// </remarks>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class ToolDescriptionAttribute : Attribute
{
    /// <summary>工具名称。覆盖默认的方法名（自动转为 snake_case）</summary>
    public String Name { get; }

    /// <summary>初始化工具描述特性，使用指定工具名</summary>
    /// <param name="name">工具名称，供模型识别</param>
    public ToolDescriptionAttribute(String name)
    {
        if (String.IsNullOrWhiteSpace(name)) throw new ArgumentNullException(nameof(name));
        Name = name.Trim();
    }

    /// <summary>初始化工具描述特性，工具名称由 <see cref="ToolSchemaBuilder"/> 依据方法名自动生成</summary>
    public ToolDescriptionAttribute() => Name = String.Empty;

    /// <summary>是否通过构造函数显式指定了工具名称</summary>
    public Boolean HasExplicitName => Name.Length > 0;

    /// <summary>是否系统工具。true 时每次 LLM 请求自动携带，无需 @引用；false 时需在消息中 @工具名 显式引用</summary>
    public Boolean IsSystem { get; set; }

    /// <summary>工具分类。用于后台管理分组与 @引用 展示，如基础/网络/知识/办公；不参与模型 Schema</summary>
    public String? Category { get; set; }

    /// <summary>触发词。以英文短语为源文，逗号分隔；消息命中任一触发词时可自动激活该工具，当前语言译文由词表 trigger: 词条提供</summary>
    public String? Triggers { get; set; }

    /// <summary>助手输出触发词。以英文短语为源文，逗号分隔；AI 上一轮回复命中任一触发词时可自动激活该工具</summary>
    public String? AssistantTriggers { get; set; }

    /// <summary>工具别名。逗号分隔，仅服务端路由与历史工具名归一化使用，不进入 LLM Schema</summary>
    public String? Aliases { get; set; }

    /// <summary>是否启用。false 时同步到配置表后将保持禁用状态，可用于临时下线工具</summary>
    public Boolean Enable { get; set; } = true;

    /// <summary>只读工具。true 时表示该工具不改变外部世界状态，可安全重试/并发</summary>
    public Boolean ReadOnly { get; set; }

    /// <summary>破坏性工具。true 时表示该工具可能产生不可逆副作用（如删除/发送），需审批</summary>
    public Boolean Destructive { get; set; }

    /// <summary>幂等工具。true 时同参重复调用结果相同，可按同名同参去重</summary>
    public Boolean Idempotent { get; set; } = true;
}
