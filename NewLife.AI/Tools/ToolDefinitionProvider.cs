using System.ComponentModel;
using NewLife.AI.Models;
using NewLife.Serialization;

namespace NewLife.AI.Tools;

/// <summary>按需提供工具定义的控制工具。只有调用方显式选中时才暴露，不计入普通工具目录</summary>
/// <remarks>
/// 该提供者只负责把工具定义加入后续模型请求，不执行任何目标工具。真正调用仍由模型直接发起，
/// 走统一的参数校验、审批、熔断与结果处理。
/// </remarks>
public sealed class ToolDefinitionProvider : IToolProvider
{
    /// <summary>模型可见的工具名</summary>
    public const String ToolName = "load_tool_definitions";

    private readonly ToolRegistry _registry = new();
    private readonly ToolDefinitionToolService _service = new();

    /// <summary>初始化工具定义提供者</summary>
    public ToolDefinitionProvider() => _registry.AddTools(_service);

    /// <inheritdoc />
    /// <remarks>
    /// 工具只在筛选集合点名时出现。目录构建和全量模式传入 null，不能把控制工具当成可执行目标展示。
    /// </remarks>
    public IList<ChatTool> GetTools(ISet<String>? filterNames = null)
    {
        if (filterNames == null || !filterNames.Contains(ToolName, StringComparer.OrdinalIgnoreCase)) return [];

        return ((IToolProvider)_registry).GetTools(new HashSet<String>(StringComparer.OrdinalIgnoreCase) { ToolName });
    }

    /// <inheritdoc />
    public Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
    {
        if (!toolName.EqualIgnoreCase(ToolName))
            throw new KeyNotFoundException($"Tool '{toolName}' is not provided by {nameof(ToolDefinitionProvider)}");

        return ((IToolProvider)_registry).CallToolAsync(ToolName, arguments, context, cancellationToken);
    }
}

/// <summary>装载工具定义的工具方法。只登记名称供下一步直接调用，不转发执行</summary>
internal sealed class ToolDefinitionToolService
{
    /// <summary>把尚未出现在工具表中的工具定义加入下一步模型请求</summary>
    /// <param name="names">要装载的工具名；应从当前目录中选择</param>
    /// <param name="context">工具调用上下文，由工具循环注入请求级装载状态</param>
    /// <returns>装载结果 JSON；不包含目标工具的执行结果</returns>
    [ToolDescription(ToolDefinitionProvider.ToolName, Category = "基础", ReadOnly = true)]
    [DisplayName("装载工具定义")]
    [Description("Load full tool definitions into the next model step. This only makes tools directly callable; it never executes them. Use names from the current tool catalog. Already available tools must be called directly.")]
    public String Load(
        [Description("Tool names from the current catalog to make directly callable in the next step")] String[] names,
        ToolCallContext? context = null)
    {
        var requests = context?.DefinitionRequests;
        if (requests == null)
            return new { error = "Tool definitions can only be loaded during a tool loop with a filtered tool set." }.ToJson();

        if (names == null || names.Length == 0)
            return new { error = "names must contain at least one tool name from the current catalog." }.ToJson();

        var queued = new List<String>();
        var alreadyAvailable = new List<String>();
        var unavailable = new List<String>();
        foreach (var raw in names)
        {
            var name = raw?.Trim();
            if (name.IsNullOrEmpty()) continue;

            var canonical = requests.Resolve(name!);
            if (!requests.IsAvailable(canonical))
            {
                if (!unavailable.Contains(name!, StringComparer.OrdinalIgnoreCase)) unavailable.Add(name!);
                continue;
            }

            if (requests.IsVisible(canonical))
            {
                if (!alreadyAvailable.Contains(canonical, StringComparer.OrdinalIgnoreCase)) alreadyAvailable.Add(canonical);
                continue;
            }

            requests.Enqueue(canonical);
            if (!queued.Contains(canonical, StringComparer.OrdinalIgnoreCase)) queued.Add(canonical);
        }

        return new
        {
            availableNextStep = queued,
            alreadyAvailable,
            unavailable,
            instruction = queued.Count > 0
                ? "The listed definitions will be available in the next model step. Call those tools directly; do not load them again."
                : "No definitions were loaded. Call already available tools directly.",
        }.ToJson();
    }
}

/// <summary>一次工具循环内待装载的工具名。只在非共享的请求状态中保存</summary>
internal sealed class ToolDefinitionRequests
{
    private readonly Object _lock = new();
    private readonly List<String> _pending = [];
    private readonly HashSet<String> _pendingNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly ISet<String> _selected;
    private readonly Func<String, String> _resolve;
    private HashSet<String> _available = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>初始化请求级装载状态</summary>
    /// <param name="selected">当前请求的工具选择集合</param>
    /// <param name="resolve">工具名别名解析器</param>
    public ToolDefinitionRequests(ISet<String> selected, Func<String, String> resolve)
    {
        _selected = selected;
        _resolve = resolve;
    }

    /// <summary>更新可装载的工具范围，排除入口隐藏的工具与控制工具自身</summary>
    /// <param name="available">提供者当前暴露的全部工具名</param>
    /// <param name="hidden">入口显式隐藏的工具名</param>
    public void Update(IEnumerable<String> available, IEnumerable<String> hidden)
    {
        var hiddenNames = new HashSet<String>(hidden, StringComparer.OrdinalIgnoreCase);
        var allowed = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in available)
        {
            if (name.IsNullOrEmpty() || name.EqualIgnoreCase(ToolDefinitionProvider.ToolName) || hiddenNames.Contains(name)) continue;

            allowed.Add(name);
        }

        _available = allowed;
    }

    /// <summary>解析工具别名</summary>
    /// <param name="name">工具名或别名</param>
    /// <returns>正式工具名</returns>
    public String Resolve(String name) => _resolve(name);

    /// <summary>判断工具是否在当前可装载范围内</summary>
    /// <param name="canonical">正式工具名</param>
    /// <returns>可以装载返回 true</returns>
    public Boolean IsAvailable(String canonical) => _available.Contains(canonical);

    /// <summary>判断工具是否已经直接出现在当前工具表</summary>
    /// <param name="canonical">正式工具名</param>
    /// <returns>已可见返回 true</returns>
    public Boolean IsVisible(String canonical) => _selected.Contains(canonical);

    /// <summary>登记一个待装载的工具名，重复登记不会增加后续工具表项</summary>
    /// <param name="canonical">正式工具名</param>
    /// <returns>已登记到下一步（含此前已登记）返回 true；已经直接可见返回 false</returns>
    public Boolean Enqueue(String canonical)
    {
        lock (_lock)
        {
            if (_selected.Contains(canonical)) return false;
            if (!_pendingNames.Add(canonical)) return true;

            _pending.Add(canonical);
            return true;
        }
    }

    /// <summary>取走本轮成功装载的工具名，供下一次模型请求前并入工具选择集合</summary>
    /// <returns>待激活的正式工具名</returns>
    public IReadOnlyList<String> Drain()
    {
        lock (_lock)
        {
            if (_pending.Count == 0) return [];

            var names = _pending.ToArray();
            _pending.Clear();
            _pendingNames.Clear();
            return names;
        }
    }
}
