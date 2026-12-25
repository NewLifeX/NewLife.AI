using NewLife.AI.Embedding;
using NewLife.AI.Interfaces;
using NewLife.AI.Tools;
using NewLife.AI.Turns;
using NewLife.ChatAI.Tools;
using NewLife.Collections;

namespace NewLife.ChatAI.Handlers;

/// <summary>工具上下文处理器。在 SkillActivationHandler 之后执行，负责按仓位上限完成工具选择，
/// 并将超出仓位的工具以纯文本目录形式注入 <see cref="IChatContext.TailSegments"/></summary>
/// <remarks>
/// <para>仓位填充优先级（高 → 低）：</para>
/// <list type="number">
/// <item>用户消息中的 @工具名 显式引用</item>
/// <item>SkillActivationHandler 已填入的技能引用工具（本处理器执行前已就绪）</item>
/// <item>用户消息触发词命中（NativeTool + MCP）</item>
/// <item>AI 上一轮回复触发词命中</item>
/// <item>历史 tool_call 补全（防路由缺失）</item>
/// <item>系统工具（IsSystem=true）补满剩余仓位</item>
/// <item>AI 意图路由直选：只补剩余仓位，工具名必须来自当前可见工具表</item>
/// <item>意图摘要/能力词 + 向量语义排名：对剩余未选工具排序，取 Top-N 填满剩余仓位</item>
/// </list>
/// <para>工具总数 ≤ <see cref="ChatSetting.ToolSlotLimit"/> 时全量加载，不注入目录。
/// 超出时将剩余工具以纯名称+描述格式注入尾部动态段（不含参数签名，防止 LLM 直接 tool_call）。</para>
/// </remarks>
/// <param name="toolProviders">工具提供者集合</param>
/// <param name="skillService">技能服务（可为 null）</param>
/// <param name="chatSetting">对话配置（读取 <see cref="ChatSetting.ToolSlotLimit"/>）</param>
/// <param name="localEmbedder">本地文本向量化器；不为 null 时启用向量语义排名补位</param>
/// <param name="toolRegistry">工具注册表；用于把历史记录中的旧工具名别名解析为新工具名</param>
/// <param name="intentRouter">意图路由服务；不为 null 且开关开启时，在剩余仓位内使用 AI 直选工具</param>
/// <param name="definitionProvider">按需装载工具定义的提供者；只有生成隐藏工具目录时才把它加入本轮工具表</param>
public class ToolContextHandler(IEnumerable<IToolProvider> toolProviders, SkillService? skillService, ChatSetting chatSetting, ILocalTextEmbedder? localEmbedder = null, ToolRegistry? toolRegistry = null, IIntentRouter? intentRouter = null, ToolDefinitionProvider? definitionProvider = null) : ITurnContributor, ITurnSourceScope
{
    /// <inheritdoc/>
    /// <remarks>网关透传模式下工具由客户端管理，不进入服务端工具选择</remarks>
    public ChatFlowSource SupportedSources => ChatFlowSource.Web | ChatFlowSource.Channel | ChatFlowSource.Schedule | ChatFlowSource.SubAgent;

    /// <inheritdoc/>
    public async ValueTask ContributeAsync(TurnDraft draft, CancellationToken cancellationToken = default)
    {
        if (draft.Context is not IChatContext context) return;

        // 关闭函数调用时，不激活任何工具（@引用/触发词/历史补全/全量填充/目录注入全部跳过）
        if (!chatSetting.EnableFunctionCalling)
            return;

        var providers = toolProviders.ToArray();
        var hiddenTools = context[ChatContextKeys.HiddenToolNames] as ISet<String>;
        Boolean IsHidden(String? name) => !name.IsNullOrEmpty() && hiddenTools != null && hiddenTools.Contains(name);
        var onDemandTools = context[ChatContextKeys.OnDemandToolNames] is IEnumerable<String> onDemandNames
            ? new HashSet<String>(onDemandNames, StringComparer.OrdinalIgnoreCase)
            : new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        Boolean IsOnDemand(String? name) => !name.IsNullOrEmpty() && onDemandTools.Contains(name);
        var messages = context.ContextMessages;
        var lastUserContent = context.UserMessage?.Content;
        var lastAssistantContent = context.AssistantMessage?.Content;
        lastUserContent ??= messages.LastOrDefault(m => m.Role == "user")?.Content as String;
        lastAssistantContent ??= messages.LastOrDefault(m => m.Role == "assistant")?.Content as String;

        // 追加式上下文会话不再按问题、历史或向量改变工具面。模型需要长尾工具时通过资源检索装载定义；
        // 顶层仅保留入口允许的系统工具，避免每轮从 tools 段开始让前缀缓存失效。
        if (context[ChatContextKeys.AppendOnlyPrompt] is true)
        {
            var fixedTools = StableToolSet.Build(providers, hiddenTools);
            var searchable = fixedTools.Any(t => t.Function?.Name == "search_resources");
            if (!searchable && definitionProvider != null)
            {
                draft.SelectedTools.Add(ToolDefinitionProvider.ToolName);
                fixedTools = StableToolSet.Build(providers, hiddenTools, true);
            }
            foreach (var tool in fixedTools)
            {
                if (tool.Function?.Name is { } name && !IsOnDemand(name)) draft.SelectedTools.Add(name);
            }

            // 固定表只承受系统核心和明确绑定的技能工具；按需检索得到的定义由工具循环在下一步追加。
            // 同一会话中实际调用过的工具继续随历史恢复，避免每轮重新搜索；不按本轮措辞重排。
            var available = providers
                .SelectMany(p => p.GetTools(null) ?? [])
                .Where(t => t.Function?.Name is { } name && !IsHidden(name))
                .Select(t => t.Function!.Name!)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            void AddAvailable(IEnumerable<String> names)
            {
                foreach (var raw in names)
                {
                    if (raw.IsNullOrWhiteSpace()) continue;
                    var name = toolRegistry?.ResolveName(raw.Trim()) ?? raw.Trim();
                    if (available.Contains(name)) draft.SelectedTools.Add(name);
                }
            }

            if (context["SkillToolNames"] is IEnumerable<String> boundSkillToolNames)
                AddAvailable(boundSkillToolNames);
            AddAvailable(messages
                .Where(m => m.Role.EqualIgnoreCase("assistant") && m.ToolCalls != null)
                .SelectMany(m => m.ToolCalls!)
                .Select(tc => tc.Function?.Name)
                .OfType<String>());

            // 首轮工作包等事前装载但尚未调用过的工具，也随上轮实际注入名单保留；
            // 只恢复当前入口仍可见且未隐藏的工具，避免每轮丢失已准备好的能力。
            if (context is MessageFlowContext flowHistoryInjected)
            {
                foreach (var message in flowHistoryInjected.HistoryMessages)
                {
                    if (!message.Role.EqualIgnoreCase("user") || message.ToolNames.IsNullOrEmpty()) continue;
                    AddAvailable(message.ToolNames.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
                }
            }

            // 追加式分支不再择机重算，但入口隐藏规则必须硬生效；显式引用或历史遗留都不能把隐藏工具带回本轮。
            if (hiddenTools is { Count: > 0 })
            {
                foreach (var name in hiddenTools) draft.SelectedTools.Remove(name);
            }

            context["ToolSelectionMode"] = "stable-core";
            return;
        }

        // 工具集随历史只增不减（粘滞）：工具定义位于请求前缀最前部，
        // 若随当前轮关键词来回增删，供应商前缀缓存（DeepSeek/OpenAI 上下文缓存）会从工具段开始整体失效
        var userText = BuildTriggerText(messages, "user");
        var assistantText = BuildTriggerText(messages, "assistant");

        // 工具选择优先级：用户消息 @ > 技能 @ > 历史 @/匹配 > 系统工具 > 向量补位
        // 当前用户消息的 @ 引用最高优先级，避免被技能包或触发词抢先占满仓位
        var allToolNames = providers.SelectMany(p => p.GetTools(null) ?? [])
            .Select(t => t.Function?.Name)
            .OfType<String>()
            .Where(n => !IsHidden(n))
            .ToList();
        if (toolRegistry != null)
        {
            foreach (var alias in toolRegistry.Aliases.Keys)
            {
                if (!allToolNames.Contains(alias, StringComparer.OrdinalIgnoreCase)) allToolNames.Add(alias);
            }
        }

        var currentUserContent = context.UserMessage?.Content
            ?? messages.LastOrDefault(m => m.Role == "user")?.Content as String;
        var currentAtReferenced = ToolDiscoveryProvider.ExtractReferencedTools(currentUserContent, allToolNames);
        foreach (var n in currentAtReferenced)
            draft.SelectedTools.Add(n);

        // 历史用户消息中的 @工具引用：当前消息已处理，这里补齐历史轮次
        var atReferenced = ToolDiscoveryProvider.ExtractReferencedTools(userText, allToolNames);
        foreach (var n in atReferenced)
            draft.SelectedTools.Add(n);

        // 技能内容里的 @工具（主技能 + 会话技能包 + 系统技能），由 SkillActivationHandler 预先收集
        if (context["SkillToolNames"] is ISet<String> skillToolNames)
        {
            foreach (var n in skillToolNames)
                draft.SelectedTools.Add(n);
        }

        // 助手回复中的 @工具名：兑现"在回复里 @ 即可激活"的承诺，下一轮注入完整 Schema
        var atReferencedByAssistant = ToolDiscoveryProvider.ExtractReferencedTools(assistantText, allToolNames);
        foreach (var n in atReferencedByAssistant)
            draft.SelectedTools.Add(n);

        // 触发词命中（NativeTool — 历史用户消息，命中后长期保留）
        if (skillService != null)
        {
            var matchedNative = skillService.MatchNativeToolNamesByContent(userText);
            foreach (var n in matchedNative)
                draft.SelectedTools.Add(n);

            // 助手输出触发词命中（NativeTool — 历史回复，保留工具但不重复注入提示）
            var matchedAssistant = skillService.MatchNativeToolNamesByAssistantContent(assistantText);
            foreach (var n in matchedAssistant)
                draft.SelectedTools.Add(n);

            // 仅上一轮回复命中时注入激活提示，引导模型主动调用已激活的工具
            var lastMatched = skillService.MatchNativeToolNamesByAssistantContent(lastAssistantContent);
            foreach (var n in lastMatched)
            {
                draft.TailSegments.Add(Localization.Translate("[System] Tool {0} was activated because the previous assistant reply matched its trigger words; call it in this round as needed.", n));
            }
        }

        // 触发词命中（MCP — 历史用户消息）
        foreach (var mcp in providers.OfType<McpClientService>())
        {
            var matchedMcp = mcp.MatchToolNamesByContent(userText);
            foreach (var n in matchedMcp)
                draft.SelectedTools.Add(n);
        }

        // 历史工具调用补全：扫描上下文历史中所有已用的 tool_call，将其工具名自动加入 SelectedTools
        // 部分模型（DeepSeek / Qwen 等）会从历史 context 中重新调用已使用过的工具，
        // 若未重新注册到路由表则触发 "Tool not found" 异常；此处确保历史用过的工具始终可路由
        foreach (var m in messages)
        {
            if (m.Role != "assistant" || m.ToolCalls == null) continue;
            foreach (var tc in m.ToolCalls)
            {
                if (tc.Function?.Name is { } name)
                    draft.SelectedTools.Add(name);
            }
        }

        // 历史轮次已实际注入的工具（user 消息 ToolNames 记录当轮可用工具）：只增不减，
        // 避免向量补位按当前问题重新排名，导致 tools 段每轮变化、前缀缓存整体失效
        if (context is MessageFlowContext flowHistory)
        {
            foreach (var message in flowHistory.HistoryMessages)
            {
                if (!message.Role.EqualIgnoreCase("user") || message.ToolNames.IsNullOrEmpty()) continue;
                foreach (var name in message.ToolNames.Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    var toolName = name.Trim();
                    if (!toolName.IsNullOrEmpty()) draft.SelectedTools.Add(toolName);
                }
            }
        }

        // 入口可声明本轮隐藏的工具（如子智能体屏蔽交互工具），选择与目录阶段都不暴露
        if (hiddenTools is { Count: > 0 })
        {
            foreach (var name in hiddenTools) draft.SelectedTools.Remove(name);
        }

        // 获取全量工具列表（null=不过滤）用于总数判断
        var allTools = providers.SelectMany(p => p.GetTools(null) ?? []).Where(t => !IsHidden(t.Function?.Name)).ToList();
        // 宿主已有带上下文的资源检索工具时，由它负责把命中工具的定义加入下一步，避免重复暴露两个发现入口
        var hasContextAwareSearch = allTools.Any(t => t.Function?.Name == "search_resources");

        // 旧工具名统一解析成正式名，避免历史 ToolNames / tool_call 里的别名把已改名的工具挡在 Schema 外
        if (toolRegistry != null && draft.SelectedTools.Count > 0)
        {
            var normalized = draft.SelectedTools.Select(toolRegistry.ResolveName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            draft.SelectedTools.Clear();
            foreach (var name in normalized) draft.SelectedTools.Add(name);
        }

        // 按需工具只能由触发词、显式引用、技能或历史带入；全量装载和自动补位都不能再次把它们变成常驻工具。
        var autoTools = allTools
            .Where(t => t.Function?.Name is { } name && (!IsOnDemand(name) || draft.SelectedTools.Contains(name)))
            .ToList();
        var threshold = chatSetting.ToolSlotLimit;

        // 全量模式：自动可选工具未超过仓位（或阈值 ≤ 0 表示无限制），直接全量加入 SelectedTools，不注入目录
        if (threshold <= 0 || autoTools.Count <= threshold)
        {
            foreach (var t in autoTools)
            {
                if (t.Function?.Name is { } n)
                    draft.SelectedTools.Add(n);
            }
            if (definitionProvider != null)
                draft.SelectedTools.Remove(ToolDefinitionProvider.ToolName);

            return;
        }

        // 渐进式仓位填充：高优先级工具已占位，用系统工具补满剩余仓位
        // GetTools(emptySet) 语义：系统工具（IsSystem=true）∪ emptySet = 仅系统工具
        var emptySet = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        var systemToolNames = providers
            .SelectMany(p => p.GetTools(emptySet) ?? [])
            .Select(t => t.Function?.Name)
            .OfType<String>()
            .Where(n => !IsHidden(n) && !IsOnDemand(n))
            .ToList();
        var systemNames = systemToolNames.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var remaining = threshold - draft.SelectedTools.Count;
        foreach (var sysName in systemToolNames)
        {
            if (remaining <= 0) break;
            if (draft.SelectedTools.Add(sysName))
                remaining--;
        }

        var intent = context[IntentRoutingResult.ContextKey] as IntentRoutingResult;
        var routedSkill = intent?.Skill ?? (context.SkillId > 0 ? Skill.FindById(context.SkillId) : null);

        // AI 直选：优先使用 IntentRoutingHandler 在同一次模型调用中返回的工具名；
        // 若没有结果（技能已由规则绑定、路由在 Before=19 跳过），且当前消息没有显式 @工具，再补一次工具直选。
        if (remaining > 0 && currentAtReferenced.Count == 0 && (intent?.Tools.Count > 0 || intentRouter is { IsEnabled: true }))
        {
            IList<String> aiTools = intent?.Tools ?? [];
            if (aiTools.Count == 0 && intentRouter is { IsEnabled: true } && (intent == null || !intent.ToolsEvaluated))
            {
                var candidates = autoTools
                    .Where(t => t.Function?.Name is { } name
                        && !draft.SelectedTools.Contains(name, StringComparer.OrdinalIgnoreCase)
                        && !systemNames.Contains(name))
                    .ToList();
                candidates = RankToolCandidates(candidates, lastUserContent, routedSkill, intent);

                aiTools = await intentRouter.SelectToolsAsync(context, candidates, draft.SelectedTools, Math.Min(remaining, 8), cancellationToken).ConfigureAwait(false);
            }

            foreach (var name in aiTools.Take(8))
            {
                if (remaining <= 0) break;
                var resolved = toolRegistry?.ResolveName(name) ?? name;
                if (allToolNames.Contains(resolved, StringComparer.OrdinalIgnoreCase) && draft.SelectedTools.Add(resolved))
                    remaining--;
            }
        }

        // 向量/能力词语义补位：查询词加入技能描述与路由意图摘要，能力词命中额外加权。
        // 无 embedder、无意图信号或用户消息为空时跳过，仓位留空（降级为纯文本目录曝光）。
        if (remaining > 0 && (localEmbedder != null || intent != null || context.SkillId > 0) && !lastUserContent.IsNullOrWhiteSpace())
        {
            var skill = routedSkill;
            var queryText = BuildToolQuery(lastUserContent!, skill, intent);
            var queryVec = localEmbedder?.Embed(queryText);
            var terms = ResolveCapabilityTerms(intent, skill);

            var ranked = autoTools
                .Where(t => t.Function?.Name is { } n && !draft.SelectedTools.Contains(n, StringComparer.OrdinalIgnoreCase))
                .Select(t =>
                {
                    var toolText = $"{t.Function!.Name}：{t.Function.Description ?? ""}".Trim();
                    var score = queryVec != null ? CosineSimilarity(queryVec, localEmbedder!.Embed(toolText)) : 0;
                    if (terms.Count > 0)
                    {
                        var hits = terms.Count(term => toolText.Contains(term, StringComparison.OrdinalIgnoreCase));
                        if (hits > 0) score += 0.2 + Math.Min(hits, 3) * 0.05;
                    }
                    return (Name: t.Function!.Name!, Score: score);
                })
                .Where(e => e.Score > 0.05)
                .OrderByDescending(x => x.Score);

            foreach (var item in ranked)
            {
                if (remaining <= 0) break;
                if (draft.SelectedTools.Add(item.Name))
                    remaining--;
            }
        }

        // 超出仓位的工具以纯文本目录注入尾部动态段（不含参数签名，防止 LLM 在无完整 schema 时直接 tool_call）
        // 目录随工具清单变化，属于轮次级内容；放尾部避免每次工具变化都把整段历史缓存冲掉
        var catalogExclude = new HashSet<String>(draft.SelectedTools, StringComparer.OrdinalIgnoreCase);
        if (hiddenTools != null)
        {
            foreach (var name in hiddenTools) catalogExclude.Add(name);
        }
        // 目录项只有名称和摘要，不能直接调用；必须把“先装载、下一步再调用”的规则写在目录首尾，
        // 否则模型容易把目录里的 @工具名 当作已暴露的 tool_call 直接发起，触发 TOOL_NOT_AVAILABLE。
        String? catalogHeader = null;
        String? catalogFooter = null;
        if (hasContextAwareSearch)
        {
            catalogHeader = Localization.Translate("Tool catalog only: the tools below are NOT loaded in this step and cannot be called directly. To load one, call search_resources with type=\"tool\" and detail=\"full\" first. Referencing @tool-name in a reply only activates it for a later turn:");
            catalogFooter = Localization.Translate("To call any tool from this catalog, first load its definition: call search_resources with type=\"tool\" and detail=\"full\" (use the tool name as query). After it is loaded, call the tool directly in the next step. Do not call a catalog tool before its definition is loaded.");
        }
        else if (definitionProvider != null)
        {
            catalogHeader = Localization.Translate("Tool catalog only: the tools below are NOT loaded in this step and cannot be called directly. To load one, call load_tool_definitions with its name first. Referencing @tool-name in a reply only activates it for a later turn:");
            catalogFooter = Localization.Translate("To call any tool from this catalog, first load its definition: call load_tool_definitions with the tool name. After it is loaded, call the tool directly in the next step. Do not call a catalog tool before its definition is loaded.");
        }
        var catalog = ToolDiscoveryProvider.BuildToolCatalog(providers, catalogExclude, catalogHeader, catalogFooter);
        if (!catalog.IsNullOrWhiteSpace())
        {
            draft.TailSegments.Add(catalog);
            context["ToolCatalogChars"] = catalog.Length;
        }
        if (definitionProvider != null)
        {
            if (!catalog.IsNullOrWhiteSpace() && !hasContextAwareSearch)
                draft.SelectedTools.Add(ToolDefinitionProvider.ToolName);
            else
                draft.SelectedTools.Remove(ToolDefinitionProvider.ToolName);
        }
    }

    #region 辅助
    /// <summary>工具直选候选预排。候选超过 60 个时按用户消息/技能描述/意图摘要的向量相似度取前 60</summary>
    /// <param name="candidates">未选工具候选</param>
    /// <param name="userContent">用户消息</param>
    /// <param name="skill">当前技能，可为 null</param>
    /// <param name="intent">意图路由结果，可为 null</param>
    /// <returns>预排后的候选，最多 60 个</returns>
    private List<ChatTool> RankToolCandidates(List<ChatTool> candidates, String? userContent, ISkill? skill, IntentRoutingResult? intent)
    {
        if (candidates.Count <= 60) return candidates;
        if (localEmbedder == null || userContent.IsNullOrWhiteSpace()) return candidates.Take(60).ToList();

        var queryVec = localEmbedder.Embed(BuildToolQuery(userContent!, skill, intent));
        return candidates
            .Select(t => (Tool: t, Score: CosineSimilarity(queryVec, localEmbedder.Embed($"{t.Function!.Name}：{t.Function.Description}"))))
            .OrderByDescending(e => e.Score)
            .Take(60)
            .Select(e => e.Tool)
            .ToList();
    }

    /// <summary>构建工具语义排名查询词。用户原话 + 意图摘要 + 技能描述，提升同义改写的召回</summary>
    /// <param name="userContent">用户消息</param>
    /// <param name="skill">当前技能，可为 null</param>
    /// <param name="intent">意图路由结果，可为 null</param>
    /// <returns>查询文本</returns>
    private static String BuildToolQuery(String userContent, ISkill? skill, IntentRoutingResult? intent)
    {
        var sb = Pool.StringBuilder.Get();
        sb.Append(userContent);
        if (intent?.Summary is { Length: > 0 } summary) sb.Append('\n').Append(summary);
        if (intent?.Capabilities is { Count: > 0 } capabilities) sb.Append('\n').Append(String.Join(" ", capabilities));
        if (skill?.Description is { Length: > 0 } description) sb.Append('\n').Append(description);
        return sb.Return(true);
    }

    /// <summary>解析能力词。优先使用 AI 路由输出，缺失时回退技能触发词</summary>
    /// <param name="intent">意图路由结果，可为 null</param>
    /// <param name="skill">当前技能，可为 null</param>
    /// <returns>去重后的能力词，最多 8 个</returns>
    private static IList<String> ResolveCapabilityTerms(IntentRoutingResult? intent, ISkill? skill)
    {
        var result = new List<String>();
        if (intent?.Capabilities is { Count: > 0 } capabilities)
        {
            foreach (var cap in capabilities)
            {
                var term = cap?.Trim();
                if (term.IsNullOrEmpty() || term.Length < 2 || result.Contains(term, StringComparer.OrdinalIgnoreCase)) continue;
                result.Add(term);
                if (result.Count >= 8) return result;
            }
        }

        if (result.Count == 0 && skill?.Triggers is { Length: > 0 } triggers)
        {
            foreach (var item in triggers.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (item.Length < 2 || result.Contains(item, StringComparer.OrdinalIgnoreCase)) continue;
                result.Add(item);
                if (result.Count >= 8) break;
            }
        }

        return result;
    }

    /// <summary>按角色拼接历史消息文本，用于触发词粘滞匹配。范围与窗口一致：
    /// 不做条数截断，否则匹配边界会随每轮消息增删滑动，工具集随之变化又破坏前缀缓存</summary>
    /// <param name="messages">上下文消息</param>
    /// <param name="role">消息角色</param>
    /// <returns>拼接文本</returns>
    private static String BuildTriggerText(IList<NewLife.AI.Models.ChatMessage> messages, String role)
    {
        var parts = new List<String>();
        for (var i = 0; i < messages.Count; i++)
        {
            var m = messages[i];
            if (!m.Role.EqualIgnoreCase(role)) continue;
            if (m.Content is not String text || text.Length == 0) continue;

            parts.Add(text);
        }

        return String.Join("\n", parts);
    }

    /// <summary>计算两个向量的余弦相似度（-1 ~ 1，归一化向量返回 0 ~ 1）</summary>
    /// <param name="a">向量 a</param>
    /// <param name="b">向量 b</param>
    private static Double CosineSimilarity(Single[] a, Single[] b)
    {
        var len = Math.Min(a.Length, b.Length);
        Double dot = 0, normA = 0, normB = 0;
        for (var i = 0; i < len; i++)
        {
            dot += (Double)a[i] * b[i];
            normA += (Double)a[i] * a[i];
            normB += (Double)b[i] * b[i];
        }
        var denom = Math.Sqrt(normA) * Math.Sqrt(normB);
        if (denom < 1e-10) return 0;
        return dot / denom;
    }

    #endregion
}
