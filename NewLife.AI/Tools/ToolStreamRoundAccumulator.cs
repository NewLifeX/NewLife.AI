using NewLife.AI.Clients;
using NewLife.AI.Models;
using NewLife.Collections;

namespace NewLife.AI.Tools;

/// <summary>累积流式一轮模型响应中的正文、思考、工具调用和用量，供工具执行与下一轮消息回填使用</summary>
internal sealed class ToolStreamRoundAccumulator
{
    private readonly Func<UsageDetails?, UsageDetails, UsageDetails> _mergeChunkUsage;
    private readonly System.Text.StringBuilder _contentSb = Pool.StringBuilder.Get();
    private readonly System.Text.StringBuilder _reasoningSb = Pool.StringBuilder.Get();
    private readonly HashSet<String> _earlyStartedToolIds = new();
    private Boolean _contentTaken;
    private Boolean _reasoningTaken;

    public ToolStreamRoundAccumulator(Func<UsageDetails?, UsageDetails, UsageDetails> mergeChunkUsage)
    {
        _mergeChunkUsage = mergeChunkUsage;
    }

    /// <summary>本轮已合并的工具调用列表</summary>
    public List<ToolCall> ToolCalls { get; } = [];

    /// <summary>本轮结束原因（API 字符串）</summary>
    public String? FinishReason { get; private set; }

    /// <summary>本轮合并后的 Usage，可能为空</summary>
    public UsageDetails? Usage { get; private set; }

    /// <summary>Anthropic 思考签名</summary>
    public String? ThinkingSignature { get; private set; }

    /// <summary>Anthropic redacted_thinking 数据</summary>
    public List<String>? RedactedThinking { get; private set; }

    /// <summary>本轮聚合正文</summary>
    public String? Content { get; private set; }

    /// <summary>本轮聚合思考内容</summary>
    public String? Reasoning { get; private set; }

    /// <summary>消费一个流式 chunk，合并用量、结束原因、正文、思考、签名与工具调用增量。返回值是本 chunk 需要先于原始 chunk 发出的 early-start 事件</summary>
    public List<ToolCallEventInfo>? Observe(IChatResponse chunk)
    {
        if (chunk.Usage != null)
            Usage = _mergeChunkUsage(Usage, chunk.Usage);

        List<ToolCallEventInfo>? earlyEvents = null;
        var choice = chunk.Messages?.FirstOrDefault();
        if (choice != null)
        {
            // 防御：部分网关/代理在 tool_calls 之后补发 finish_reason=stop，
            // 已识别的工具回合标记不得被后续 stop 覆盖（否则工具永不执行）
            var fr = choice.FinishReason?.ToApiString();
            if (!fr.IsNullOrEmpty())
            {
                if (!FinishReason.EqualIgnoreCase("tool_calls", "stop"))
                    FinishReason = fr;
            }
            var delta = choice.Delta;
            if (delta != null)
            {
                // 累积正文内容（供追加 assistant 消息）
                var text = delta.Content as String;
                if (!text.IsNullOrEmpty()) _contentSb.Append(text);

                // 累积思维链内容（DeepSeek 思考模式要求：有工具调用时必须将 reasoning_content 一并回传）
                if (!delta.ReasoningContent.IsNullOrEmpty())
                    _reasoningSb.Append(delta.ReasoningContent);

                // 累积 Anthropic 思考签名与 redacted_thinking 数据（多轮/工具轮次原样回传必需）
                if (delta["Signature"] is String sig && !sig.IsNullOrEmpty())
                    ThinkingSignature = sig;
                if (delta["RedactedThinking"] is IList<String> reds)
                {
                    RedactedThinking ??= [];
                    RedactedThinking.AddRange(reds);
                }

                // 合并流式 tool_calls 增量
                if (delta.ToolCalls != null)
                {
                    foreach (var tc in delta.ToolCalls)
                    {
                        MergeToolCallDelta(ToolCalls, tc);
                    }

                    // 函数名首次已知时立即发出 tool_call_start 事件，打破 SVG/HTML 大参数流式传输期间的 SSE 静默。
                    // ask_user（检查点）需要前端用完整 arguments 解析问题组，故排除在外（其参数短，不会触发长时间静默）
                    foreach (var earlyTc in ToolCalls)
                    {
                        var earlyName = earlyTc.Function?.Name;
                        if (earlyName.IsNullOrEmpty()) continue;
                        if (earlyName.EqualIgnoreCase("ask_user")) continue;
                        if (earlyTc.Id.IsNullOrEmpty()) continue;
                        if (!_earlyStartedToolIds.Add(earlyTc.Id)) continue;
                        (earlyEvents ??= []).Add(new ToolCallEventInfo("start", earlyTc.Id, earlyName, null));
                    }
                }
            }
        }

        return earlyEvents;
    }

    /// <summary>整轮无真实 Usage 时按当前消息与本轮输出估算；返回本次是否新增了估算值</summary>
    public Boolean TryEstimateUsage(List<ChatMessage> workMessages, Int32 toolsTokens)
    {
        if (Usage != null) return false;

        Usage = ToolUsageAccumulator.EstimateRoundUsage(workMessages, toolsTokens, _contentSb, _reasoningSb, ToolCalls);
        return Usage != null;
    }

    /// <summary>取得本轮正文并归还正文池化缓存</summary>
    public String? TakeContent()
    {
        if (!_contentTaken)
        {
            Content = _contentSb.Return(true);
            _contentTaken = true;
        }
        return Content;
    }

    /// <summary>取得本轮思考内容并归还思考池化缓存</summary>
    public String? TakeReasoning()
    {
        if (!_reasoningTaken)
        {
            Reasoning = _reasoningSb.Return(true);
            _reasoningTaken = true;
        }
        return Reasoning;
    }

    /// <summary>归还尚未取用的池化文本缓存</summary>
    public void ReleaseBuffers()
    {
        if (!_contentTaken)
        {
            _contentSb.Return();
            _contentTaken = true;
        }
        if (!_reasoningTaken)
        {
            _reasoningSb.Return();
            _reasoningTaken = true;
        }
    }

    /// <summary>构建流式单轮聚合响应。流式下每轮由多个 chunk 拼合，供工具方法通过 <see cref="ToolCallContext.Response"/> 访问本轮模型输出</summary>
    public ChatResponse BuildRoundResponse()
    {
        if (!_contentTaken) TakeContent();
        if (!_reasoningTaken) TakeReasoning();

        var response = new ChatResponse { Object = "chat.completion.chunk" };
        var choice = response.Add(Content, Reasoning, FinishReasonHelper.Parse(FinishReason));
        if (ToolCalls.Count > 0)
        {
            choice.Message ??= new ChatMessage { Role = "assistant" };
            choice.Message.ToolCalls = ToolCalls.ToList();
        }
        return response;
    }

    /// <summary>合并流式 tool_call 增量到收集列表。OpenAI 流式协议中 tool_calls 分块到达</summary>
    private static void MergeToolCallDelta(List<ToolCall> collector, ToolCall delta)
    {
        if (delta == null) return;

        ToolCall? existing = null;
        if (!String.IsNullOrEmpty(delta.Id))
            existing = collector.FirstOrDefault(t => t.Id == delta.Id);
        if (existing == null && delta.Index != null)
            existing = collector.FirstOrDefault(t => t.Index == delta.Index);
        if (existing == null && !String.IsNullOrEmpty(delta.Id))
            existing = collector.LastOrDefault(t => t.Id.IsNullOrEmpty()); // 首块无 Id、后续才补 Id 的网关
        if (existing == null && String.IsNullOrEmpty(delta.Id) && delta.Index == null && collector.Count > 0)
            existing = collector[^1];  // 兜底取最后一个（单工具调用时常见）

        if (existing == null)
        {
            // 首块可能无 Id（部分网关只发 index 或两者都不带），无 Id 也需创建条目，
            // 否则该工具调用的所有后续增量块都会因收集器为空而丢失（A-73）
            collector.Add(new ToolCall
            {
                Index = delta.Index,
                Id = delta.Id ?? String.Empty,
                Type = delta.Type,
                Function = new FunctionCall
                {
                    Name = delta.Function?.Name ?? String.Empty,
                    Arguments = delta.Function?.Arguments ?? String.Empty,
                },
            });
            return;
        }

        if (existing.Id.IsNullOrEmpty() && !String.IsNullOrEmpty(delta.Id))
            existing.Id = delta.Id;
        if (existing?.Function != null && delta.Function != null)
        {
            if (!String.IsNullOrEmpty(delta.Function.Name))
            {
                // 有些协议（Anthropic/Bedrock 流式）每个参数分片都重复完整工具名，不能直接追加；
                // 同时兼容少数网关首块给前缀、后续给完整名或短分片的形态。
                var name = existing.Function.Name;
                var deltaName = delta.Function.Name;
                if (String.IsNullOrEmpty(name) || deltaName.StartsWith(name, StringComparison.Ordinal))
                    existing.Function.Name = deltaName;
                else if (!name.EndsWith(deltaName, StringComparison.Ordinal) && !name.Contains(deltaName, StringComparison.Ordinal))
                    existing.Function.Name = name + deltaName;
            }
            if (!String.IsNullOrEmpty(delta.Function.Arguments))
                existing.Function.Arguments += delta.Function.Arguments;
        }
    }
}
