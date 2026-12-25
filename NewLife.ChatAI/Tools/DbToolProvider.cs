using NewLife.AI.Tools;
using NewLife.Serialization;
using XCode.Membership;

namespace NewLife.ChatAI.Tools;

/// <summary>DB 工具提供者。从 <see cref="NativeTool"/> 与外部工具来源读取已启用工具定义，调用时按来源路由</summary>
/// <remarks>
/// 职责（单一）：工具定义的“可见性开关”。
/// <list type="bullet">
/// <item><description><b>GetTools</b>：读取已启用工具的 schema 注入 AI 请求（运行时可热开关）</description></item>
/// <item><description><b>CallToolAsync</b>：内置工具委托 <see cref="ToolRegistry"/>；外部工具委托 <see cref="ICustomToolSource"/>，并按调用者身份校验可见性</description></item>
/// </list>
/// 工具未在 Registry 中时抛 <see cref="KeyNotFoundException"/>，由上层 <c>ToolChatClient</c> 继续尝试下一个提供者。
/// </remarks>
/// <param name="registry">原生工具注册表（持有全部 .NET 工具实现）</param>
/// <param name="chatSetting">AI对话系统配置</param>
/// <param name="customToolSource">外部工具来源，应用层注册；为空时只提供内置工具</param>
public class DbToolProvider(ToolRegistry registry, IChatSetting chatSetting, ICustomToolSource? customToolSource = null) : IToolProvider, IToolNameResolver, IToolSemanticsProvider
{
    #region 别名解析
    /// <inheritdoc/>
    public IReadOnlyDictionary<String, String> Aliases => registry.Aliases;

    /// <inheritdoc/>
    public String ResolveName(String name) => registry.ResolveName(name);

    /// <inheritdoc/>
    public ToolExecutionSemantics? GetToolSemantics(String toolName) => registry.GetToolSemantics(toolName);
    #endregion

    #region 缓存
    private IList<ChatTool>? _toolsCache;
    private ISet<String>? _systemNamesCache;
    private Dictionary<String, ToolDescriptor>? _customToolsCache;
    private Int64 _toolsCacheExpiry;
    /// <summary>全量工具列表缓存 TTL（毫秒）。NativeTool 实体缓存 60 s，此处在其上再缓存 ChatTool 构建结果</summary>
    private const Int64 ToolsCacheTtlMs = 30_000;
    #endregion

    #region IToolProvider
    /// <summary>从 DB 读取已启用工具的定义列表。filterNames 为 null 时返回全量（含系统工具与非系统工具），用于目录展示和路由表构建；
    /// 非 null 时返回系统工具 + filterNames 指定工具（空集合 = 仅系统工具），用于 AI 请求注入</summary>
    /// <param name="filterNames">工具可见性过滤集合；null 返回全量，非 null 时系统工具恒携带 + 指定工具</param>
    /// <returns>工具定义列表；<see cref="IChatSetting.EnableFunctionCalling"/> 为 false 时返回空列表</returns>
    public IList<ChatTool> GetTools(ISet<String>? filterNames = null)
    {
        if (!chatSetting.EnableFunctionCalling) return [];

        // 确保全量缓存有效（RefreshCache 同时建立系统工具名集合）
        var now = Runtime.TickCount64;
        if (_toolsCache == null || now >= _toolsCacheExpiry)
            RefreshCache();

        var tools = _toolsCache!;

        // 缓存之上的用户级过滤：外部工具按角色/部门/项目可见性裁剪 schema。
        // 仅在能解析到当前用户时过滤；匿名或后台场景返回全量，由 CallToolAsync 兜底拒绝。
        var userId = ManageProvider.User?.Id ?? 0;
        if (userId > 0 && customToolSource != null && _customToolsCache is { Count: > 0 })
            tools = [.. tools.Where(t => t.Function?.Name is not { } name || !_customToolsCache.TryGetValue(name, out var tool) || customToolSource.IsVisibleTo(tool, userId))];

        if (filterNames == null) return tools;

        // 过滤：系统工具恒携带（每次请求自动注入）；非系统工具仅携带 filterNames 中引用的（从缓存中筛选，不再访问 DB）
        return [.. tools.Where(t => t.Function?.Name is { } name &&
            (_systemNamesCache!.Contains(name) || filterNames.Contains(name)))];
    }

    /// <summary>刷新全量工具缓存与系统工具名集合缓存</summary>
    private void RefreshCache()
    {
        var tools = new List<ChatTool>();
        var sysNames = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        var customs = new Dictionary<String, ToolDescriptor>(StringComparer.OrdinalIgnoreCase);

        foreach (var nt in NativeTool.FindAllEnabled())
        {
            if (nt.Name.IsNullOrEmpty()) continue;

            if (nt.IsSystem) sysNames.Add(nt.Name!);

            tools.Add(new ChatTool
            {
                Type = "function",
                Function = new FunctionDefinition
                {
                    Name = nt.Name!,
                    Description = nt.Description,
                    Parameters = ParseParameters(nt.Parameters),
                },
            });
        }

        foreach (var ct in customToolSource?.GetEnabledTools() ?? [])
        {
            if (ct.Name.IsNullOrEmpty()) continue;

            // 外部工具不作为系统工具自动注入
            customs[ct.Name!] = ct;
            tools.Add(new ChatTool
            {
                Type = "function",
                Function = new FunctionDefinition
                {
                    Name = ct.Name!,
                    Description = ct.Description,
                    Parameters = ParseParameters(ct.Parameters),
                },
            });
        }

        _toolsCache = tools;
        _systemNamesCache = sysNames;
        _customToolsCache = customs;
        _toolsCacheExpiry = Runtime.TickCount64 + ToolsCacheTtlMs;
    }

    private static Object? ParseParameters(String? json)
    {
        if (json.IsNullOrEmpty()) return null;

        try { return new JsonParser(json!).Decode(); }
        catch { return null; }
    }

    /// <summary>按名称调用工具。内置工具优先，其次自定义工具</summary>
    /// <param name="toolName">工具名称</param>
    /// <param name="arguments">参数 JSON 字符串</param>
    /// <param name="context">调用上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结构化工具结果；工具不存在时抛 <see cref="KeyNotFoundException"/></returns>
    async Task<IToolResult> IToolProvider.CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
    {
        // 1. 内置工具：命中则执行，未命中继续尝试自定义工具
        try
        {
            var result = await registry.InvokeAsync(toolName, arguments, context, cancellationToken).ConfigureAwait(false);

            // InvokeAsync 已将原始 IToolResult 存入 context.ToolResult（当工具方法返回 IToolResult 时），
            // 优先返回它以保留 ForUser/ForLlm 受众分离；否则用返回字符串构造 ToolResult
            if (context?.ToolResult is { } toolResult)
                return toolResult;

            return new ToolResult(result);
        }
        catch (KeyNotFoundException) when (FindCustomTool(toolName) != null)
        {
            // 2. 自定义工具：落到下方执行
        }

        var tool = FindCustomTool(toolName) ?? throw new KeyNotFoundException(Localization.Translate("Tool [{0}] is not registered", toolName));
        if (customToolSource == null) throw new KeyNotFoundException(Localization.Translate("Tool [{0}] is not registered", toolName));

        var text = await customToolSource.ExecuteAsync(tool, arguments, context, cancellationToken).ConfigureAwait(false);
        return new ToolResult(text);
    }

    private ToolDescriptor? FindCustomTool(String name)
    {
        if (name.IsNullOrEmpty()) return null;

        var now = Runtime.TickCount64;
        if (_toolsCache == null || now >= _toolsCacheExpiry)
            RefreshCache();

        return _customToolsCache != null && _customToolsCache.TryGetValue(name, out var tool) ? tool : null;
    }

    IList<ChatTool> IToolProvider.GetTools(ISet<String>? filterNames)
        => GetTools(filterNames);

    #endregion
}
