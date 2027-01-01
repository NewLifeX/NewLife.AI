using NewLife.AI.Clients;
using NewLife.AI.Models;

namespace NewLife.AI.Tools;

/// <summary>处理一次工具调用的执行前去重/失败拦截与执行后回填、去重缓存和结果截断</summary>
internal sealed class ToolResultPipeline
{
    /// <summary>模型可见工具结果的固定裁剪阈值：超过 8192 个 Unicode 代码点才裁剪</summary>
    public const Int32 PruneThresholdChars = 8192;
    /// <summary>裁剪后保留的头部 Unicode 代码点数</summary>
    public const Int32 PruneHeadChars = 4096;
    /// <summary>裁剪后保留的尾部 Unicode 代码点数</summary>
    public const Int32 PruneTailChars = 1024;
    /// <summary>未启用运行预算时，同参失败默认可尝试的总次数（首次调用加两次重试）</summary>
    public const Int32 DefaultFailureAttempts = 3;

    private readonly Func<IStepDeduplicationPolicy> _getDedupPolicy;
    private readonly Func<IStepToolResultFactory> _getResultFactory;
    private readonly Func<IToolResultStorage?> _getResultStorage;
    private readonly Func<RunBudget?> _resolveBudget;
    private readonly Action<String, Object[]> _writeLog;
    private readonly Func<String, ToolExecutionSemantics> _getToolSemantics;

    public ToolResultPipeline(
        Func<IStepDeduplicationPolicy> getDedupPolicy,
        Func<IStepToolResultFactory> getResultFactory,
        Func<IToolResultStorage?> getResultStorage,
        Func<RunBudget?> resolveBudget,
        Action<String, Object[]> writeLog,
        Func<String, ToolExecutionSemantics> getToolSemantics)
    {
        _getDedupPolicy = getDedupPolicy;
        _getResultFactory = getResultFactory;
        _getResultStorage = getResultStorage;
        _resolveBudget = resolveBudget;
        _writeLog = writeLog;
        _getToolSemantics = getToolSemantics;
    }

    /// <summary>工具执行前的跳过判定：同轮/跨轮去重命中与跨轮重复失败拦截返回占位结果（不执行工具，前端不渲染卡片）；
    /// 未命中返回 null，由调用方启动真实执行。是否跳过需在执行前显式得知（决定流式 start 事件与占位分支），
    /// 不能依赖任务完成状态判断——真实执行的 async 任务在同步完成的工具下也可能立即完成</summary>
    /// <param name="tc">工具调用</param>
    /// <param name="dedupKeys">同轮去重集合（同名同参只执行第一次，轮级）</param>
    /// <param name="sessionDedupKeys">请求级跨轮去重集合（show_* 工具整请求只执行一次）</param>
    /// <param name="state">本次请求的运行状态</param>
    /// <returns>占位结果（去重/失败拦截命中）；未命中返回 null 表示应正常执行</returns>
    public IToolResult? TrySkipToolCall(ToolCall tc, HashSet<String> dedupKeys, HashSet<String> sessionDedupKeys, ToolStepRunState state)
    {
        var name = tc.Function!.Name;

        // 去重命中：直接返回占位结果，不执行工具
        var dup = TryBuildDedupResult(name, tc.Function.Arguments, dedupKeys, sessionDedupKeys);
        if (dup != null)
        {
            state.RejectedCalls++;
            return dup;
        }

        // 跨轮同参失败拦截：只读或幂等工具允许有限次重试；破坏性/非幂等工具失败一次即拦，防重复副作用。
        // 达到上限后回传最后一次失败原因，引导模型修改参数或换工具。
        var failedKey = name + "|" + (tc.Function.Arguments ?? "");
        if (!name.EqualIgnoreCase("ask_user") && state.FailedKeys.TryGetValue(failedKey, out var failedReason))
        {
            var maximum = GetFailureAttemptLimit(name);
            state.FailureAttempts.TryGetValue(failedKey, out var attempts);
            if (maximum > 0 && attempts >= maximum)
            {
                state.RejectedCalls++;
                return _getResultFactory().BuildRepeatFailureResult(name, failedReason);
            }
        }

        // 单调用重复上限：同名同参调用次数达到上限时只拒绝本次调用，循环继续
        var maxRepeated = _resolveBudget()?.MaxRepeatedCalls ?? 0;
        if (maxRepeated > 0 && !name.EqualIgnoreCase("ask_user"))
        {
            state.CallCounts.TryGetValue(failedKey, out var count);
            state.CallCounts[failedKey] = ++count;
            if (count > maxRepeated)
            {
                state.RejectedCalls++;
                return ToolResultHelper.Error("REPEATED_CALL_LIMIT", L.T("Tool {0} has been called with the same arguments {1} times; this call was rejected. Use the existing results or change the arguments.", name, count - 1));
            }
        }

        return null;
    }

    /// <summary>处理单个工具执行结果：去重复用（占位换缓存）、失败登记、追加 role=tool 回喂消息，更新工具结果表与轮摘要。
    /// 返回流式需产出的事件数据（成功 done / 失败 error；Value=用户完整内容，LlmResult=截断后内容），同步忽略返回值。
    /// 工作消息/去重缓存/失败登记等可变状态由调用方持有并以参数传入（就地更新）</summary>
    /// <param name="workMessages">工作消息列表（追加 role=tool 回喂消息）</param>
    /// <param name="dedupCache">请求级去重复用缓存（同名同参首次结果复用）</param>
    /// <param name="tc">工具调用</param>
    /// <param name="toolResult">工具执行结果</param>
    /// <param name="toolResults">本轮工具结果表（按工具名）</param>
    /// <param name="roundSummaries">本轮工具调用摘要</param>
    /// <param name="sessionDedupKeys">请求级跨轮去重键集合</param>
    /// <param name="round">当前 LLM 轮次（从 1 开始），随事件传给上层用于历史回放</param>
    /// <param name="request">当前请求，用于读取会话编号做工具结果隔离</param>
    /// <param name="state">本次请求的运行状态</param>
    /// <returns>流式需产出的事件数据；无 LLM 受众占位等场景调用方无需 yield 时返回 null 由调用方决定</returns>
    public ToolCallEventInfo? CollectToolResult(List<ChatMessage> workMessages, Dictionary<String, IToolResult> dedupCache,
        ToolCall tc, IToolResult toolResult, Dictionary<String, IToolResult> toolResults, List<ToolCallSummary> roundSummaries,
        HashSet<String> sessionDedupKeys, Int32 round, IChatRequest? request, ToolStepRunState state)
    {
        var name = tc.Function!.Name;
        var resultFactory = _getResultFactory();

        // 去重复用：占位结果且缓存已有首次结果 → 替换为复用结果（用户端完整展示，LLM 端简短说明不重复消耗 Token）；
        // 首次成功执行 → 写入缓存供后续去重复用
        var key = name + "|" + (tc.Function.Arguments ?? "");
        if (toolResult is ToolResult { IsError: false } tr && tr["DedupPlaceholder"] is true
            && dedupCache.TryGetValue(key, out var cached) && cached != null)
            toolResult = resultFactory.BuildReuseResult(name, cached);
        else if (!toolResult.IsError && ToolResultHelper.ProjectUser(toolResult) != null)
        {
            dedupCache[key] = toolResult;
            // show_* 跨轮去重：仅首次真实执行成功后才占键（T-4——原在执行前占键：首次执行失败后模型重试
            // 会被去重当"已跳过执行"成功语义回喂，吞掉失败反馈；且与跨轮失败自修复引导矛盾）
            if (name.StartsWith("show_", StringComparison.OrdinalIgnoreCase)
                && toolResult is ToolResult t2 && t2["DedupPlaceholder"] is not true)
                sessionDedupKeys.Add(key);
        }

        var llmContent = ToolResultHelper.ProjectLlm(toolResult, name);

        // 失败登记：同参失败写入请求级集合；后续同参调用只在工具的只读/幂等语义允许时重试。
        // TOOL_NOT_AVAILABLE 只是“定义尚未装载”的前置条件错误，不是参数或执行失败；指引要求装载后同参直接调用，
        // 因此不能登记为同参失败，否则装载成功后的重试仍会被 TrySkipToolCall 拦截。
        var repeatPlaceholder = toolResult is ToolResult tr3 && tr3["RepeatFailure"] is true;
        if (toolResult.IsError)
        {
            if (!repeatPlaceholder && !IsToolNotAvailable(llmContent))
            {
                if (!state.FailedKeys.ContainsKey(key))
                    state.FailedKeys[key] = ToolResultHelper.TruncateSummary(ToolResultHelper.ProjectUser(toolResult) ?? llmContent) ?? "Unknown error";
                state.FailureAttempts.TryGetValue(key, out var attempts);
                state.FailureAttempts[key] = attempts + 1;
            }
        }
        else
        {
            // 重试成功后清除失败记忆，后续再出现同参调用时重新获得完整尝试额度。
            state.FailedKeys.Remove(key);
            state.FailureAttempts.Remove(key);
        }

        var elapsedMs = toolResult is ToolResult tr2 ? tr2["ElapsedMs"].ToLong() : 0;
        toolResults[name] = toolResult;
        var summary = new ToolCallSummary(name, toolResult.IsError, elapsedMs);
        roundSummaries.Add(summary);
        state.Steps.Add(summary);

        // LLM 消息：提取 Llm 受众内容；无 Llm 内容时写占位（OpenAI 要求每个 tool_call 必须有对应 role=tool 回复）
        var llmResult = PruneAndExternalizeResult(llmContent, tc.Id, name, request?.ConversationId);
        workMessages.Add(new ChatMessage
        {
            Role = "tool",
            ToolCallId = tc.Id,
            Content = llmResult
        });

        // SSE 事件数据（流式方 yield）：取用户内容（不截断——固定裁剪仅控制发给 AI 的内容长度，
        // 给用户展示的 SVG/HTML/图表 JSON 必须完整，否则前端解析失败）
        var userContent = ToolResultHelper.ProjectUser(toolResult);
        var eventType = toolResult.IsError ? "error" : "done";
        // LlmResult 供历史回放（落库后下轮对话展开给 LLM），必须与发送给 LLM 的截断一致（5-A）：
        // 此前落库为未截断完整结果，导致历史底账拖着每个旧工具完整结果，多轮对话上下文持续膨胀
        return new ToolCallEventInfo(eventType, tc.Id, name, userContent, llmResult, round, DurationMs: elapsedMs);
    }

    /// <summary>检查指定工具的执行结果是否包含 LLM 受众内容</summary>
    public static Boolean HasLlmAudience(Dictionary<String, IToolResult> results, String toolName)
        => results.TryGetValue(toolName, out var result)
            && (result is IStructuredToolResult { Output: { Json.Length: > 0 } } || result.Contents.Any(c => c.Audience.HasFlag(ToolAudience.Llm)));

    /// <summary>同轮/跨轮去重检查。命中去重时返回占位结果（ask_user 豁免），未命中返回 null 表示正常执行</summary>
    /// <param name="toolName">工具名称</param>
    /// <param name="arguments">参数 JSON 字符串（模型原文）</param>
    /// <param name="dedupKeys">同轮去重集合（同名同参只执行第一次）</param>
    /// <param name="sessionDedupKeys">请求级跨轮去重集合（show_* 工具整请求只执行一次）</param>
    /// <returns>去重占位结果，未命中返回 null</returns>
    private IToolResult? TryBuildDedupResult(String toolName, String? arguments, HashSet<String> dedupKeys, HashSet<String> sessionDedupKeys)
    {
        var kind = _getDedupPolicy().CheckDuplicate(toolName, arguments, dedupKeys, sessionDedupKeys);
        if (kind == StepDuplicateKind.PreviousRound)
        {
            _writeLog("Skipped duplicate tool call {0} from a previous round", [toolName]);
            return _getResultFactory().BuildDedupResult(toolName, L.T("Duplicate call from a previous round; execution skipped"));
        }
        if (kind == StepDuplicateKind.SameRound)
        {
            _writeLog("Skipped duplicate tool call {0} in the same round (same name and arguments)", [toolName]);
            return _getResultFactory().BuildDedupResult(toolName, L.T("Duplicate of an earlier call; execution skipped"));
        }
        return null;
    }

    /// <summary>是否为“工具定义尚未装载”的可恢复前置条件错误；装载后相同参数应允许重试</summary>
    private static Boolean IsToolNotAvailable(String? llmContent)
        => !llmContent.IsNullOrEmpty() && llmContent!.Contains("\"error_code\":\"TOOL_NOT_AVAILABLE\"", StringComparison.Ordinal);

    /// <summary>同参数失败允许的总尝试次数。未启用运行预算时，可重试工具默认 3 次，破坏性/非幂等工具仅 1 次。</summary>
    /// <param name="toolName">工具名称</param>
    /// <returns>允许尝试次数；0 表示不限</returns>
    private Int32 GetFailureAttemptLimit(String toolName)
    {
        var semantics = _getToolSemantics(toolName);
        if (!semantics.CanRetryAfterFailure) return 1;

        var budget = _resolveBudget();
        return budget == null ? DefaultFailureAttempts : budget.MaxRepeatedCalls;
    }

    /// <summary>按 DSH 工具结果裁剪策略处理模型可见结果：超过 8192 个代码点才保留头部 4096 与尾部 1024，中间插入省略标记。
    /// 配置了 <see cref="IToolResultStorage"/> 时，超长结果先完整写盘，上下文只保留裁剪结果与回读指针；用户展示内容保持完整。</summary>
    private String? PruneAndExternalizeResult(String? result, String? toolCallId, String? toolName, String? conversationId)
    {
        var preview = PruneForModel(result);
        if (preview == null) return result;

        var storage = _getResultStorage();
        if (storage == null || toolCallId.IsNullOrEmpty() || conversationId.IsNullOrEmpty()) return preview;

        var pointer = storage.Save(conversationId, toolCallId, toolName ?? "tool", result!);
        return pointer == null ? preview : preview + "\n\n" + pointer.ToPromptText();
    }

    /// <summary>固定头/中/尾裁剪：超过阈值时保留开头 4096 与结尾 1024 个 Unicode 代码点，不拆开代理对；未超阈值返回 null。</summary>
    private static String? PruneForModel(String? content)
    {
        if (String.IsNullOrEmpty(content)) return null;

        var total = CodePointLength(content!);
        if (total <= PruneThresholdChars) return null;

        var headLen = CharIndexAtCodePoint(content, PruneHeadChars);
        var tailStart = CharIndexAtCodePoint(content, total - PruneTailChars);
        var omitted = total - PruneHeadChars - PruneTailChars;
        var omittedText = L.T("\n...(Content too long; {0} characters in the middle were omitted, original length {1} characters; narrow the range or call the tool again for the full content)...\n", omitted, total);
        return content.Substring(0, headLen) + omittedText + content.Substring(tailStart);
    }

    /// <summary>统计 Unicode 代码点数（代理对按 1 个字符计）。</summary>
    private static Int32 CodePointLength(String content)
    {
        var count = 0;
        for (var i = 0; i < content.Length; i++)
        {
            if (Char.IsHighSurrogate(content[i]) && i + 1 < content.Length && Char.IsLowSurrogate(content[i + 1])) i++;
            count++;
        }
        return count;
    }

    /// <summary>返回第 codePointIndex 个代码点对应的 UTF-16 下标；越界返回字符串长度。</summary>
    private static Int32 CharIndexAtCodePoint(String content, Int32 codePointIndex)
    {
        if (codePointIndex <= 0) return 0;
        var index = 0;
        var count = 0;
        while (index < content.Length && count < codePointIndex)
        {
            if (Char.IsHighSurrogate(content[index]) && index + 1 < content.Length && Char.IsLowSurrogate(content[index + 1])) index += 2;
            else index++;
            count++;
        }
        return index;
    }
}
