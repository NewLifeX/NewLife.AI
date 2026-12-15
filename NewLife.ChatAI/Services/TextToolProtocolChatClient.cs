using System.Runtime.CompilerServices;
using System.Text;
using NewLife.AI.Clients;
using NewLife.Serialization;

namespace NewLife.ChatAI.Services;

/// <summary>文本工具协议适配客户端。包裹在原始协议客户端外层，用于上游不支持 OpenAI 原生工具消息的场景</summary>
/// <remarks>
/// <para>入站：assistant 的 tool_calls 历史与 tool 结果消息改写为纯文本（见 <see cref="TextToolProtocol.RewriteMessage"/>），
/// 避免上游因 tool_calls 字段直接拒绝请求。</para>
/// <para>出站：模型把工具调用写在正文里（Qwen3-Coder 的 &lt;tool_call&gt; 格式），
/// 本类在流式/非流式中解析这些文本块，还原为原生 tool_calls 增量，并把 finish_reason 改写为 tool_calls，
/// 使上层（网关、WorkBuddy 等原生 OpenAI 客户端）的工具循环可以正常工作。</para>
/// <para>回补：MindIE/vLLM 在带 tools 的流式请求中可能把工具调用文本整段丢弃（令牌已消耗但正文为空）。
/// 流结束时若检测到该异常且请求带 tools，改用非流式重发同一请求，把正文或工具块补回来。</para>
/// <para>提示：带 tools 的请求会在 system 消息末尾追加一次文本协议说明与工具清单，
/// 使不熟悉该格式的模型（如 llama）也能按约定输出调用块；无工具请求不注入。</para>
/// <para>启用条件由模型 Settings 的 TextToolProtocol 决定，见 <see cref="TextToolProtocol.IsEnabled"/>。</para>
/// </remarks>
/// <param name="innerClient">内层协议客户端</param>
internal sealed class TextToolProtocolChatClient(IChatClient innerClient) : DelegatingChatClient(innerClient)
{
    #region 非流式
    /// <inheritdoc/>
    public override async Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
    {
        RewriteRequest(request);

        var response = await base.GetResponseAsync(request, cancellationToken).ConfigureAwait(false);
        ConvertResponse(response);
        return response;
    }

    /// <summary>非流式响应还原：正文中的工具调用文本块转回原生 tool_calls</summary>
    /// <param name="response">上游响应</param>
    private static void ConvertResponse(IChatResponse response)
    {
        var choice = response?.Messages?.FirstOrDefault();
        var message = choice?.Message;
        if (message?.Content is not String text || text.Length == 0) return;

        var calls = Qwen3ToolCallParser.Extract(text, out var visible);
        if (calls.Count == 0) return;

        message.Content = visible;
        message.ToolCalls = BuildToolCalls(calls);
        if (choice != null) choice.FinishReason = FinishReason.ToolCalls;
    }
    #endregion

    #region 流式
    /// <inheritdoc/>
    public override async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        RewriteRequest(request);

        var parser = new Qwen3ToolCallParser();
        var done = new List<ParsedToolCall>();
        IChatResponse? last = null;
        // 仅含 finish_reason 的裸结束块延迟到流末尾下发，异常时用于回补决策
        IChatResponse? pendingFinish = null;
        var visibleChars = 0;
        // 上游在带 tools 的流式响应里会吞掉正文，但可能漏出换行等空白；只有空白同样视为被吞
        var visibleAllBlank = true;
        var hasNativeToolCalls = false;
        var stopped = false;

        await foreach (var chunk in base.GetStreamingResponseAsync(request, cancellationToken).ConfigureAwait(false))
        {
            last = chunk;
            var choice = chunk.Messages?.FirstOrDefault();
            var delta = choice?.Delta;

            if (delta?.Content is String text && text.Length > 0)
            {
                done.Clear();
                var visible = parser.Feed(text, done);
                delta.Content = visible.Length > 0 ? visible : null;
                visibleChars += visible.Length;
                if (visibleAllBlank && visible.Length > 0 && !visible.All(Char.IsWhiteSpace)) visibleAllBlank = false;

                if (done.Count > 0)
                {
                    // 同一块内收尾的 stop 必须让位给随后的 tool_calls 块，否则工具轮被上层判为非工具轮
                    var stopInChunk = choice?.FinishReason == FinishReason.Stop;
                    if (stopInChunk) choice.FinishReason = null;
                    yield return chunk;
                    for (var i = 0; i < done.Count; i++)
                    {
                        var finish = stopInChunk && i == done.Count - 1 ? FinishReason.ToolCalls : (FinishReason?)null;
                        yield return BuildToolCallChunk(chunk, done[i], parser.Calls.Count - done.Count + i, finish);
                    }
                    continue;
                }
            }

            if (delta?.ToolCalls is { Count: > 0 }) hasNativeToolCalls = true;

            // 模型通常在工具调用轮以 stop 收尾，改写为 tool_calls 让上层进入工具循环
            if (choice?.FinishReason == FinishReason.Stop)
            {
                stopped = true;
                if (parser.HasCalls || hasNativeToolCalls) choice.FinishReason = FinishReason.ToolCalls;
            }

            if (IsBareFinish(chunk))
            {
                pendingFinish = chunk;
                continue;
            }

            yield return chunk;
        }

        // 流结束时仍有残留：未闭合工具块或标记前缀按正文下发，避免内容丢失
        var tail = parser.Flush();
        if (tail.Length > 0 && last != null) yield return BuildTextChunk(last, tail);

        // 回补：带 tools 时上游流式丢弃工具文本，表现为 token 已消耗但正文与工具增量全空。
        // 部分轮次漏出换行等纯空白正文，同样按被吞处理。
        // 改用非流式重发同一请求（此时入站消息已改写，重发不会触发上游对 tool_calls 字段的拒绝）
        if (pendingFinish != null && (visibleChars == 0 || visibleAllBlank) && parser.Calls.Count == 0 && !hasNativeToolCalls
            && stopped && request.Tools is { Count: > 0 })
        {
            // 有 Usage 时以输出令牌非零作为“确实生成了内容”的证据；无 Usage 信息时不设门槛
            var usage = pendingFinish.Usage ?? last?.Usage;
            if (usage == null || usage.OutputTokens > 0)
            {
                var source = pendingFinish;
                var recovered = await InnerClient.GetResponseAsync(request, cancellationToken).ConfigureAwait(false);
                var recoveredMessage = recovered?.Messages?.FirstOrDefault()?.Message;

                if (recoveredMessage?.ToolCalls is { Count: > 0 } nativeCalls)
                {
                    for (var i = 0; i < nativeCalls.Count; i++)
                    {
                        var tc = nativeCalls[i];
                        yield return BuildToolCallChunk(source, tc.Function?.Name ?? "", tc.Function?.Arguments, i);
                    }
                    yield return BuildFinishChunk(source, FinishReason.ToolCalls, usage);
                    pendingFinish = null;
                }
                else if (recoveredMessage?.Content is String recoveredText && recoveredText.Length > 0)
                {
                    var recoveredCalls = Qwen3ToolCallParser.Extract(recoveredText, out var recoveredVisible);
                    var emitted = false;
                    if (recoveredVisible.Length > 0)
                    {
                        yield return BuildTextChunk(source, recoveredVisible);
                        emitted = true;
                    }
                    for (var i = 0; i < recoveredCalls.Count; i++)
                    {
                        yield return BuildToolCallChunk(source, recoveredCalls[i], i);
                        emitted = true;
                    }
                    if (emitted)
                    {
                        yield return BuildFinishChunk(source, recoveredCalls.Count > 0 ? FinishReason.ToolCalls : FinishReason.Stop, usage);
                        pendingFinish = null;
                    }
                }
            }
        }

        if (pendingFinish != null) yield return pendingFinish;
    }

    /// <summary>是否为仅携带结束原因的裸块（无正文、无思维链、无工具增量）</summary>
    /// <param name="chunk">响应块</param>
    /// <returns>裸结束块返回 true</returns>
    private static Boolean IsBareFinish(IChatResponse chunk)
    {
        var choice = chunk.Messages?.FirstOrDefault();
        if (choice?.FinishReason == null) return false;

        var delta = choice.Delta;
        if (delta == null) return true;

        return (delta.Content as String).IsNullOrEmpty()
            && delta.ReasoningContent.IsNullOrEmpty()
            && delta.ToolCalls is not { Count: > 0 };
    }

    /// <summary>工具调用增量块。上层（MessageFlow）按 delta.ToolCalls 聚合出 tool_call_start/done 事件</summary>
    /// <param name="source">上游原始块（借用 Id/Model 等元数据）</param>
    /// <param name="call">解析出的工具调用</param>
    /// <param name="index">并行调用序号</param>
    /// <param name="finish">可选结束原因。工具块与上游 stop 同块收尾时，由最后一个工具块承接 tool_calls</param>
    /// <returns>增量块</returns>
    private static IChatResponse BuildToolCallChunk(IChatResponse source, ParsedToolCall call, Int32 index, FinishReason? finish = null)
        => BuildToolCallChunk(source, call.Name, call.Arguments, index, finish);

    /// <summary>工具调用增量块</summary>
    /// <param name="source">上游原始块（借用 Id/Model 等元数据）</param>
    /// <param name="name">工具名称</param>
    /// <param name="arguments">参数字符串</param>
    /// <param name="index">并行调用序号</param>
    /// <param name="finish">可选结束原因</param>
    /// <returns>增量块</returns>
    private static IChatResponse BuildToolCallChunk(IChatResponse source, String name, String? arguments, Int32 index, FinishReason? finish = null)
    {
        var chunk = NewChunk(source);
        chunk.AddToolCallDelta(NewCallId(), name, arguments.IsNullOrEmpty() ? "{}" : arguments, finish, index);
        return chunk;
    }

    /// <summary>残留文本增量块</summary>
    private static IChatResponse BuildTextChunk(IChatResponse source, String text)
    {
        var chunk = NewChunk(source);
        chunk.AddDelta(text);
        return chunk;
    }

    /// <summary>结束原因块。回补路径用于补发 finish_reason，并沿用原始流末块的 Usage</summary>
    /// <param name="source">上游原始块（借用 Id/Model 等元数据）</param>
    /// <param name="finish">结束原因</param>
    /// <param name="usage">原始流末块的用量统计</param>
    /// <returns>增量块</returns>
    private static ChatResponse BuildFinishChunk(IChatResponse source, FinishReason finish, UsageDetails? usage)
    {
        var chunk = NewChunk(source);
        chunk.AddDelta(null, null, finish);
        chunk.Usage = usage;
        return chunk;
    }

    /// <summary>新建增量块并复制上游元数据</summary>
    /// <param name="source">上游原始块</param>
    /// <returns>空白增量块</returns>
    private static ChatResponse NewChunk(IChatResponse source) => new()
    {
        Id = source.Id,
        Object = source.Object,
        Created = source.Created,
        Model = source.Model,
    };
    #endregion

    #region 辅助
    /// <summary>协议说明注入标记。用于幂等判断，同一请求重复改写（如回补重发）不重复注入</summary>
    private const String InstructionMarker = "[文本工具协议]";

    /// <summary>就地改写请求消息（保留请求对象，避免丢失管道内写入的扩展数据）</summary>
    /// <param name="request">对话请求</param>
    private static void RewriteRequest(IChatRequest request)
    {
        var source = request?.Messages;
        if (source == null || source.Count == 0) return;

        List<AiChatMessage>? messages = null;
        for (var i = 0; i < source.Count; i++)
        {
            var rewritten = TextToolProtocol.RewriteMessage(source[i]);
            if (!ReferenceEquals(rewritten, source[i]))
            {
                messages ??= [.. source];
                messages[i] = rewritten;
            }
        }

        // 只有能原生输出 <tool_call> 文本的模型（如 qwen3-coder）才无需提示；
        // llama 等模型在无格式说明时只会把调用计划写进思考、不发调用块（llama-70B 实测），
        // 因此带工具时必须在 system 消息里显式给出文本协议与工具清单
        if (request!.Tools is { Count: > 0 })
        {
            messages ??= [.. source];
            if (!HasInstruction(messages))
            {
                var instruction = BuildInstruction(request.Tools);
                // 必须注入最后一条 system：MindIE 的 llama 模板在 user 之后还有 system 时
                // 只保留末尾 system，开头的 system 整段丢弃（实测 prompt_tokens 从 4108 跌到 39），
                // 注入首条 system 会让模型完全看不到协议说明
                var index = messages.FindLastIndex(m => "system".EqualIgnoreCase(m.Role ?? ""));
                if (index >= 0 && messages[index].Content is String systemText)
                {
                    messages[index] = new AiChatMessage
                    {
                        Role = messages[index].Role,
                        Name = messages[index].Name,
                        Content = systemText + "\n\n" + instruction,
                        ReasoningContent = messages[index].ReasoningContent,
                    };
                }
                else
                {
                    messages.Insert(0, new AiChatMessage { Role = "system", Content = instruction });
                }
            }
        }

        if (messages != null) request.Messages = messages;
    }

    /// <summary>消息中是否已包含协议说明</summary>
    private static Boolean HasInstruction(IList<AiChatMessage> messages)
    {
        foreach (var message in messages)
        {
            if ("system".EqualIgnoreCase(message.Role ?? "") && message.Content is String text && text.Contains(InstructionMarker))
                return true;
        }

        return false;
    }

    /// <summary>构造文本工具协议说明与工具清单</summary>
    private static String BuildInstruction(IList<ChatTool> tools)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"{InstructionMarker} 你可以调用工具。需要调用时，不要只在回复里描述计划，必须直接在正文中输出如下纯文本块（可一次输出多个）：");
        sb.AppendLine(Qwen3ToolCallParser.StartTag);
        sb.AppendLine("<function=工具名>");
        sb.AppendLine("<parameter=参数名>");
        sb.AppendLine("参数值");
        sb.AppendLine("</parameter>");
        sb.AppendLine("</function>");
        sb.AppendLine(Qwen3ToolCallParser.EndTag);
        sb.AppendLine("工具执行结果会以 <tool_response>...</tool_response> 形式返回，收到后再继续完成任务。");
        sb.AppendLine("可用工具：");
        foreach (var tool in tools)
        {
            var function = tool.Function;
            if (function == null || function.Name.IsNullOrEmpty()) continue;

            sb.Append("- ").Append(function.Name);
            if (!function.Description.IsNullOrEmpty())
                sb.Append("：").Append(function.Description.ReplaceLineEndings(" "));
            if (function.Parameters != null)
            {
                var schema = function.Parameters as String ?? function.Parameters.ToJson();
                if (!schema.IsNullOrEmpty()) sb.Append("；参数Schema：").Append(schema);
            }
            sb.AppendLine();
        }

        return sb.ToString().TrimEnd();
    }

    /// <summary>构造非流式工具调用列表</summary>
    private static IList<ToolCall> BuildToolCalls(IList<ParsedToolCall> calls)
    {
        var result = new List<ToolCall>(calls.Count);
        for (var i = 0; i < calls.Count; i++)
        {
            result.Add(new ToolCall
            {
                Index = i,
                Id = NewCallId(),
                Type = "function",
                Function = new NewLife.AI.Models.FunctionCall
                {
                    Name = calls[i].Name,
                    Arguments = calls[i].Arguments,
                },
            });
        }

        return result;
    }

    /// <summary>生成工具调用编号</summary>
    private static String NewCallId() => "call_" + Guid.NewGuid().ToString("N")[..24];
    #endregion
}
