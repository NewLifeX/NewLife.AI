using System.ComponentModel;
using NewLife.Log;
using NewLife.Serialization;

namespace NewLife.AI.Tools;

/// <summary>通用工具调度器。给模型一个稳定的执行入口，目标工具通过 search_resources 发现后按名称调用</summary>
/// <remarks>
/// <para>使用方式：先调用 <c>search_resources(type=tool, detail=full)</c> 获取目标工具的参数定义，
/// 再调用 <c>call_tool(name, arguments)</c>。这样 tools 段只需要保留一个固定的调度器，
/// 不需要把每个新发现的工具 schema 都加进请求的 tools 字段。</para>
/// <para>排他契约：本调度器只服务未进入当前 tools 段的工具。目标工具已在模型可见的工具列表中时，
/// 必须直接调用；经本调度器转发会被拒绝并返回纠正错误，避免模型把所有调用都塞进调度器、隐藏参数与并行情景。</para>
/// <para>调度器只负责按名称转发，目标工具的参数校验、权限与业务规则由目标工具自身负责。
/// 转发前按工具提供者当前暴露的工具清单做一次可用性校验，避免绕过 NativeTool 开关、
/// 自定义工具可见性与 MCP 工具范围调用未对当前用户开放的工具。</para>
/// </remarks>
/// <param name="serviceProvider">服务提供者，用于延迟解析 <see cref="ToolRegistry"/> 与工具提供者</param>
public class ToolDispatchToolService(IServiceProvider serviceProvider)
{
    private readonly ToolExecutor _fallbackExecutor = new();

    private ToolRegistry? Registry => serviceProvider.GetService(typeof(ToolRegistry)) as ToolRegistry;

    /// <summary>调用一个已注册的工具</summary>
    /// <param name="name">目标工具名，支持服务端别名</param>
    /// <param name="arguments">目标工具参数，JSON 对象或 JSON 字符串；无参数传 {}</param>
    /// <param name="context">工具调用上下文，原样传给目标工具</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>包含目标工具名与执行结果的 JSON 字符串；失败时返回 error 字段</returns>
    [ToolDescription("call_tool", Category = "基础", IsSystem = true)]
    [DisplayName("调用工具")]
    [Description("调用一个未出现在当前工具列表中的工具。目标工具已在工具列表里时必须直接调用，经本工具转发会被拒绝。先用 search_resources(type=tool, detail=full) 查看目标工具的参数定义，再传 name 和 arguments")]
    public async Task<String> CallTool(
        [Description("目标工具名")] String name,
        [Description("目标工具参数，JSON 对象或 JSON 字符串；无参数传 {}")] Object? arguments = null,
        ToolCallContext? context = null,
        CancellationToken cancellationToken = default)
    {
        var trimmed = name?.Trim() ?? "";
        var target = "";

        String Fail(String message)
        {
            var json = trimmed.IsNullOrEmpty()
                ? new { error = message }.ToJson()
                : new { tool = target, error = message }.ToJson();
            if (context != null) context.ToolResult = new ToolResult(json) { IsError = true };
            return json;
        }

        if (trimmed.IsNullOrEmpty()) return Fail("name is required");

        var registry = Registry;
        if (registry == null) return Fail("ToolRegistry unavailable");

        target = registry.ResolveName(trimmed);
        if (target.EqualIgnoreCase("call_tool"))
            return Fail("call_tool cannot call itself");

        // 排他契约：目标工具已在模型可见的 tools 段中时必须直接调用。
        // 返回可执行的纠正信息，促使模型下一轮改走直接调用，避免调度器吞掉所有工具调用
        if (context?.DirectToolNames is { Count: > 0 } directToolNames && directToolNames.Contains(target))
            return Fail($"tool '{target}' is directly available in the current tool list; call it directly instead of using call_tool");

        var providers = ResolveProviders();
        if (providers.Length == 0) return Fail("tool providers unavailable");

        // 以提供者当前暴露的工具清单为准：包含 NativeTool 启用状态、自定义工具用户可见性与 MCP 工具范围
        if (!CollectAvailableTools(providers).Contains(target))
            return Fail($"tool '{target}' is not registered or unavailable");

        var json = arguments switch
        {
            null => "{}",
            String text when !text.IsNullOrWhiteSpace() => text,
            String => "{}",
            _ => arguments.ToJson(),
        };

        var parentRequest = context?.ForwardingRequest;
        var executor = context?.ForwardingExecutor ?? _fallbackExecutor;
        var targetContext = context ?? new ToolCallContext();
        foreach (var provider in providers)
        {
            // 目标仍走统一执行器：熔断按目标工具累计，Output schema 与 ToolException 受众分离继续生效。
            // 外层 call_tool 已完成目标审批（或为直接 registry 调用、本就无审批策略），转发阶段不重复审批。
            var forwardedRequest = new ToolExecutionRequest
            {
                ToolName = target,
                ArgumentsJson = json,
                Context = targetContext,
                ToolMap = new Dictionary<String, IToolProvider>(StringComparer.OrdinalIgnoreCase) { [target] = provider },
                Providers = providers,
                ParentSpan = parentRequest?.ParentSpan,
                Approved = true,
                RethrowNotFound = true,
                FailureThreshold = parentRequest?.FailureThreshold ?? 5,
                CooldownSeconds = parentRequest?.CooldownSeconds ?? 60,
                Tracer = parentRequest?.Tracer,
                Log = parentRequest?.Log ?? Logger.Null,
            };

            IToolResult result;
            try
            {
                result = await executor.ExecuteAsync(forwardedRequest, cancellationToken).ConfigureAwait(false);
            }
            catch (KeyNotFoundException)
            {
                continue;
            }

            var payload = new { tool = target, result = ToolResultProjection.ProjectLlm(result, target), isError = result.IsError }.ToJson();
            // 通过上下文把目标工具的结果与多受众内容透传给外层工具循环。
            // 目标没有 User 受众时回退到外层载荷，保持此前“调用方至少能看到错误/状态”的行为。
            targetContext.ToolResult = ToolResult.ForAudiences(ToolResultProjection.ProjectUser(result) ?? payload, payload, result.IsError);
            return payload;
        }

        return Fail($"tool '{target}' is not registered or unavailable");
    }

    /// <summary>解析工具提供者。优先使用 DI 注册的提供者，未注册时回退到 <see cref="ToolRegistry"/></summary>
    /// <returns>工具提供者数组</returns>
    private IToolProvider[] ResolveProviders()
    {
        if (serviceProvider.GetService(typeof(IEnumerable<IToolProvider>)) is IEnumerable<IToolProvider> providers)
        {
            var list = providers.ToArray();
            if (list.Length > 0) return list;
        }

        var registry = Registry;
        return registry != null ? [registry] : [];
    }

    /// <summary>汇总各提供者当前暴露的工具名</summary>
    /// <param name="providers">工具提供者</param>
    /// <returns>工具名集合</returns>
    private static HashSet<String> CollectAvailableTools(IToolProvider[] providers)
    {
        var names = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        foreach (var provider in providers)
        {
            var tools = provider.GetTools(null);
            if (tools == null) continue;

            foreach (var tool in tools)
            {
                var toolName = tool.Function?.Name;
                if (!toolName.IsNullOrEmpty()) names.Add(toolName!);
            }
        }
        return names;
    }

}
