using NewLife.AI.Clients;
using NewLife.AI.Models;
using NewLife.AI.Services;
using NewLife.Log;

namespace NewLife.AI.Tools;

/// <summary>组装一次工具循环请求的工具目录、路由与选项，不保存请求级状态</summary>
internal sealed class ToolRequestComposer
{
    private readonly IReadOnlyList<IToolProvider> _providers;
    private readonly Func<ISet<String>?> _getSelectedTools;
    private readonly Func<ITracer?> _getTracer;
    private readonly Action<String, Object[]> _writeLog;

    public ToolRequestComposer(IReadOnlyList<IToolProvider> providers, Func<ISet<String>?> getSelectedTools, Func<ITracer?> getTracer, Action<String, Object[]> writeLog)
    {
        _providers = providers;
        _getSelectedTools = getSelectedTools;
        _getTracer = getTracer;
        _writeLog = writeLog;
    }

    /// <summary>聚合工具定义与路由；工具为空时只返回目录信息，不构造请求选项</summary>
    public ToolRequestPlan CreatePlan(IChatRequest request)
    {
        var (mergedTools, toolMap, providerToolNames) = GetMergedTools(request);
        var hiddenToolNames = request[ChatContextKeys.HiddenToolNames] is IEnumerable<String> hidden
            ? new HashSet<String>(hidden, StringComparer.OrdinalIgnoreCase)
            : new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        if (mergedTools.Count == 0)
            return new ToolRequestPlan
            {
                MergedTools = mergedTools,
                ToolMap = toolMap,
                ProviderToolNames = providerToolNames,
                HiddenToolNames = hiddenToolNames,
            };

        return new ToolRequestPlan
        {
            MergedTools = mergedTools,
            ToolMap = toolMap,
            ProviderToolNames = providerToolNames,
            HiddenToolNames = hiddenToolNames,
            DirectToolNames = GetDirectToolNames(mergedTools),
            Options = MergeToolOptions(request, mergedTools),
            ToolsTokens = TokenEstimator.EstimateTokens(mergedTools),
        };
    }

    /// <summary>构造不携带工具的请求选项，用于最后一轮强制模型用文字回答</summary>
    public ChatOptions CreateOptionsWithoutTools(IChatRequest? request)
    {
        var options = MergeToolOptions(request, []);
        options.Tools = null;
        options.ToolChoice = null;
        return options;
    }

    /// <summary>聚合所有提供者的工具定义，合并 options.Tools，同时建立工具名到 Provider 的路由字典与全部 Provider 工具名集合</summary>
    private (List<ChatTool> tools, Dictionary<String, IToolProvider> toolMap, HashSet<String> providerToolNames) GetMergedTools(IChatRequest? options)
    {
        var tools = new List<ChatTool>();
        var toolMap = new Dictionary<String, IToolProvider>(StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        // 全部 Provider 注册的工具路由（不受 SelectedTools 过滤），用于目录工具识别与同名客户端工具路由
        var providerNames = new Dictionary<String, IToolProvider>(StringComparer.OrdinalIgnoreCase);
        foreach (var provider in _providers)
        {
            foreach (var t in provider.GetTools(null))
            {
                var n = t.Function?.Name;
                if (!n.IsNullOrEmpty() && !providerNames.ContainsKey(n))
                    providerNames[n] = provider;
            }
            // 服务端别名虽不进 tools Schema，仍是可路由的服务端工具；不能让模型在历史/旧名称中调用时被误判为客户端工具。
            if (provider is ToolRegistry registry)
            {
                foreach (var alias in registry.Aliases.Keys)
                {
                    if (!alias.IsNullOrEmpty() && !providerNames.ContainsKey(alias))
                        providerNames[alias] = provider;
                }
            }
        }
        foreach (var provider in _providers)
        {
            foreach (var t in provider.GetTools(_getSelectedTools()))
            {
                var name = t.Function?.Name;
                if (name == null || !seen.Add(name)) continue;

                tools.Add(t);
                toolMap[name] = provider;
            }
        }
        if (options?.Tools != null)
        {
            // options.Tools 中的工具尝试按名字路由到已有 Provider（同名 StarChat 优先）；
            // 路由不到且非 Provider 注册 → 客户端工具，整轮透传由客户端执行
            foreach (var t in options.Tools)
            {
                var name = t.Function?.Name;
                if (!name.IsNullOrEmpty() && !toolMap.ContainsKey(name) && providerNames.TryGetValue(name, out var owner))
                    toolMap[name] = owner;
                else if (!name.IsNullOrEmpty() && !providerNames.ContainsKey(name))
                    _writeLog("Tool {0} in options.Tools has no provider route; it will be passed through to the client", [name]);
                tools.Add(t);
            }
        }

        // 埋点：记录注入给 LLM 的工具名单和 schema 总字符长度，便于评估 token 消耗
        if (tools.Count > 0)
        {
            var toolNames = String.Join(",", tools.Select(t => t.Function?.Name).Where(n => !n.IsNullOrEmpty()));
            using var schemaSpan = _getTracer()?.NewSpan("ai:tool:schema", null, tools.Count);
            schemaSpan?.AppendTag(toolNames);
        }

        // 工具描述按当前界面语言本地化后再提交 LLM（英文源文 + 词表，缺译文回退源文）
        return (ToolSchemaLocalizer.Localize(tools), toolMap, [.. providerNames.Keys]);
    }

    /// <summary>提取直接暴露给模型的工具名集合</summary>
    private static ISet<String>? GetDirectToolNames(List<ChatTool> tools)
    {
        if (tools.Count == 0) return null;

        var names = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        foreach (var tool in tools)
        {
            var name = tool.Function?.Name;
            if (!name.IsNullOrEmpty()) names.Add(name!);
        }
        return names;
    }

    /// <summary>克隆 ChatOptions 并注入合并后的工具列表（不修改调用方的原始选项）</summary>
    private static ChatOptions MergeToolOptions(IChatRequest? request, List<ChatTool> mergedTools)
    {
        var options = new ChatOptions
        {
            Model = request?.Model,
            Temperature = request?.Temperature,
            TopP = request?.TopP,
            TopK = request?.TopK,
            MaxTokens = request?.MaxTokens,
            Stop = request?.Stop,
            PresencePenalty = request?.PresencePenalty,
            FrequencyPenalty = request?.FrequencyPenalty,
            Seed = request?.Seed,
            Capabilities = (request as ChatOptions)?.Capabilities,
            User = request?.User,
            ReasoningEffort = request?.ReasoningEffort,
            EnableThinking = request?.EnableThinking,
            ResponseFormat = request?.ResponseFormat,
            ParallelToolCalls = request?.ParallelToolCalls,
            UserId = request?.UserId,
            ConversationId = request?.ConversationId,
        };
        // IChatRequest 只暴露公共字段；ChatRequest/ChatOptions 专有的采样、元数据与联网搜索等参数也须原样带到每一步。
        if (request is ChatOptions source)
        {
            options.N = source.N;
            options.LogitBias = source.LogitBias;
            options.ServiceTier = source.ServiceTier;
            options.Store = source.Store;
            options.Metadata = source.Metadata;
            options.PromptCacheKey = source.PromptCacheKey;
            options.SafetyIdentifier = source.SafetyIdentifier;
            options.Modalities = source.Modalities;
            options.Audio = source.Audio;
            options.Verbosity = source.Verbosity;
            options.Prediction = source.Prediction;
            options.WebSearchOptions = source.WebSearchOptions;
            options.EnableWebSearch = source.EnableWebSearch;
        }
        options.Tools = mergedTools;
        options.ToolChoice = request?.ToolChoice ?? "auto";
        // 直接引用共享 request.Items（故意设计）：与 ChatRequest.Create 保持一致，
        // 工具循环内协议层写入的扩展键值同步反映到原始 request，多轮持续保留。
        // 勿改为拷贝（A-53 曾误改，已恢复）
        options.Items = request?.Items ?? new Dictionary<String, Object?>();
        return options;
    }
}
