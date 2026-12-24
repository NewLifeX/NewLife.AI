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
        var hiddenToolNames = request[ChatContextKeys.HiddenToolNames] is IEnumerable<String> hidden
            ? new HashSet<String>(hidden, StringComparer.OrdinalIgnoreCase)
            : new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        var (mergedTools, toolMap, providerToolNames, clientToolNames) = GetMergedTools(request, hiddenToolNames);
        // 客户端在 options.Tools 中显式声明的工具归客户端执行：这些名字不算入口隐藏项，整轮透传由客户端处理；
        // 服务端注入/装载范围已经在 GetMergedTools 内按完整隐藏集合排除。
        hiddenToolNames.ExceptWith(clientToolNames);
        if (mergedTools.Count == 0)
            return new ToolRequestPlan
            {
                MergedTools = mergedTools,
                ToolMap = toolMap,
                ProviderToolNames = providerToolNames,
                HiddenToolNames = hiddenToolNames,
                ClientToolNames = clientToolNames,
            };

        return new ToolRequestPlan
        {
            MergedTools = mergedTools,
            ToolMap = toolMap,
            ProviderToolNames = providerToolNames,
            HiddenToolNames = hiddenToolNames,
            ClientToolNames = clientToolNames,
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
    private (List<ChatTool> tools, Dictionary<String, IToolProvider> toolMap, HashSet<String> providerToolNames, HashSet<String> clientToolNames) GetMergedTools(IChatRequest? options, HashSet<String> hiddenToolNames)
    {
        var tools = new List<ChatTool>();
        var toolMap = new Dictionary<String, IToolProvider>(StringComparer.OrdinalIgnoreCase);
        var clientToolNames = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        // 允许的 Provider 工具路由：先排除入口隐藏项（如网关白名单之外的工具），再补充指向允许目标的别名。
        // 隐藏项既不能注入、也不能进入 ProviderToolNames 被按需装载，更不能路由到服务端执行。
        var providerNames = new Dictionary<String, IToolProvider>(StringComparer.OrdinalIgnoreCase);
        foreach (var provider in _providers)
        {
            foreach (var t in provider.GetTools(null))
            {
                var n = t.Function?.Name;
                if (!n.IsNullOrEmpty() && !hiddenToolNames.Contains(n) && !providerNames.ContainsKey(n))
                    providerNames[n] = provider;
            }
        }
        foreach (var provider in _providers)
        {
            // 服务端别名虽不进 tools Schema，仍是可路由的服务端工具；只有目标工具获准时才保留，
            // 避免通过旧别名识别/装载/路由已隐藏的工具。
            if (provider is IToolNameResolver resolver)
            {
                foreach (var alias in resolver.Aliases.Keys)
                {
                    if (alias.IsNullOrEmpty() || hiddenToolNames.Contains(alias) || providerNames.ContainsKey(alias)) continue;

                    var target = resolver.ResolveName(alias);
                    if (!target.IsNullOrEmpty() && providerNames.ContainsKey(target))
                        providerNames[alias] = provider;
                }
            }
        }
        foreach (var provider in _providers)
        {
            foreach (var t in provider.GetTools(_getSelectedTools()))
            {
                var name = t.Function?.Name;
                if (name == null || hiddenToolNames.Contains(name) || !seen.Add(name)) continue;

                tools.Add(t);
                toolMap[name] = provider;
            }
        }
        if (options?.Tools != null)
        {
            // 已在允许的服务端工具表中（toolMap）才走服务端路由；否则一律按客户端工具整轮透传。
            // 隐藏/未获准的 Provider 候选不会因客户端同名声明被重新路由到服务端执行；客户端已声明的同名工具仍保留在客户端侧。
            foreach (var t in options.Tools)
            {
                var name = t.Function?.Name;
                if (!name.IsNullOrEmpty() && !toolMap.ContainsKey(name))
                {
                    if (providerNames.ContainsKey(name))
                        _writeLog("Tool {0} in options.Tools is not in the allowed server tool set; it will be passed through to the client", [name]);
                    else
                        _writeLog("Tool {0} in options.Tools has no provider route; it will be passed through to the client", [name]);
                    clientToolNames.Add(name!);
                }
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
        // ProviderToolNames 只包含允许的服务端工具（排除入口隐藏项与客户端声明且未获服务端路由的同名工具），
        // definitionRequests 的 available 因此也只含允许装载的定义。
        var providerToolNames = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in providerNames.Keys)
        {
            if (!clientToolNames.Contains(name) || toolMap.ContainsKey(name))
                providerToolNames.Add(name);
        }
        return (ToolSchemaLocalizer.Localize(tools), toolMap, providerToolNames, clientToolNames);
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
