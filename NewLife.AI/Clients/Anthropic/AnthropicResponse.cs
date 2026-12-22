using System.Runtime.Serialization;
using NewLife.AI.Models;
using NewLife.Serialization;

namespace NewLife.AI.Clients.Anthropic;

/// <summary>Anthropic Messages API 响应。兼容 https://docs.anthropic.com/en/api/messages 协议，同时实现 IChatResponse 可直接作为统一响应使用</summary>
/// <remarks>
/// 与 OpenAI ChatCompletionResponse 的主要差异：
/// <list type="bullet">
/// <item>顶级 type 为 "message"，role 为 "assistant"</item>
/// <item>回复内容为 content 数组（每项含 type 和 text），而非 choices</item>
/// <item>结束原因字段名 stop_reason（如 end_turn / max_tokens / tool_use）</item>
/// <item>Usage 使用 input_tokens/output_tokens 命名</item>
/// </list>
/// </remarks>
public class AnthropicResponse : IChatResponse
{
    #region 属性
    /// <summary>响应编号</summary>
    public String? Id { get; set; }

    /// <summary>对象类型。固定 "message"</summary>
    public String? Type { get; set; }

    /// <summary>角色。固定 "assistant"</summary>
    public String? Role { get; set; }

    /// <summary>模型编码</summary>
    public String? Model { get; set; }

    /// <summary>内容块列表。[{type:"text", text:"..."}]</summary>
    public IList<AnthropicContentBlock>? Content { get; set; }

    /// <summary>停止原因。end_turn/max_tokens/tool_use/stop_sequence</summary>
    public String? StopReason { get; set; }

    /// <summary>命中的停止序列</summary>
    public String? StopSequence { get; set; }

    /// <summary>服务等级</summary>
    public String? ServiceTier { get; set; }

    /// <summary>令牌用量统计</summary>
    public AnthropicUsage? Usage { get; set; }
    #endregion

    #region IChatResponse 适配
    /// <summary>对象类型适配</summary>
    [IgnoreDataMember]
    String? IChatResponse.Object { get => Type ?? "message"; set { } }

    /// <summary>创建时间适配</summary>
    [IgnoreDataMember]
    DateTimeOffset IChatResponse.Created { get; set; }

    /// <summary>消息选择列表。从 Content 块适配为 IList&lt;ChatChoice&gt;</summary>
    [IgnoreDataMember]
    private IList<ChatChoice>? _messages;

    /// <summary>消息选择列表适配</summary>
    [IgnoreDataMember]
    IList<ChatChoice>? IChatResponse.Messages
    {
        get
        {
            if (_messages == null && Content != null)
            {
                List<ToolCall>? toolCalls = null;

                var textParts = new List<String>();
                var reasoningParts = new List<String>();

                foreach (var block in Content)
                {
                    if (block.Type == "text")
                        textParts.Add(block.Text ?? "");
                    else if (block.Type == "thinking")
                        reasoningParts.Add(block.Thinking ?? block.Text ?? "");
                    else if (block.Type == "tool_use")
                    {
                        toolCalls ??= [];
                        var inputRaw = block.Input;
                        toolCalls.Add(new ToolCall
                        {
                            Id = block.Id ?? "",
                            Type = "function",
                            Function = new FunctionCall
                            {
                                Name = block.Name ?? "",
                                Arguments = inputRaw is IDictionary<String, Object> inputDic
                                    ? inputDic.ToJson()
                                    : inputRaw as String ?? "{}",
                            },
                        });
                    }
                }

                var contentText = textParts.Count > 0 ? String.Join("", textParts) : null;
                var reasoningText = reasoningParts.Count > 0 ? String.Join("", reasoningParts) : null;
                var finishReason = MapStopReason(StopReason);

                var choice = new ChatChoice
                {
                    Index = 0,
                    FinishReason = finishReason,
                    Message = new ChatMessage
                    {
                        Role = "assistant",
                        Content = contentText,
                        ReasoningContent = reasoningText,
                        ToolCalls = toolCalls,
                    },
                };

                // 思考块签名与 redacted_thinking 数据：多轮/工具轮次需原样回传，随消息 Items 透传
                ExtractThinkingMeta(out var signature, out var redactedData);
                if (choice.Message != null && (signature != null || redactedData != null))
                {
                    if (signature != null) choice.Message["Signature"] = signature;
                    if (redactedData != null) choice.Message["RedactedThinking"] = redactedData;
                }

                _messages = [choice];
            }
            return _messages;
        }
        set => _messages = value;
    }

    /// <summary>令牌用量统计适配</summary>
    [IgnoreDataMember]
    private UsageDetails? _usageDetails;

    /// <summary>令牌用量适配</summary>
    [IgnoreDataMember]
    UsageDetails? IChatResponse.Usage
    {
        get
        {
            if (_usageDetails == null && Usage != null) _usageDetails = Usage.ToUsageDetails(includeInput: true);
            return _usageDetails;
        }
        set => _usageDetails = value;
    }

    /// <summary>获取回复文本</summary>
    [IgnoreDataMember]
    public String? Text
    {
        get
        {
            if (Content == null) return null;
            foreach (var block in Content)
            {
                if (block.Type == "text") return block.Text;
            }
            return null;
        }
    }
    #endregion

    #region 转换
    /// <summary>转换为内部统一 ChatResponse</summary>
    /// <param name="model">模型编码（Anthropic 响应可能不含模型信息）</param>
    /// <returns>等效的 ChatResponse 实例</returns>
    public ChatResponse ToChatResponse(String? model = null)
    {
        var response = new ChatResponse
        {
            Id = Id,
            Object = "chat.completion",
            Model = Model ?? model,
        };

        String? contentText = null;
        String? reasoningText = null;
        List<ToolCall>? toolCalls = null;

        if (Content != null)
        {
            var textParts = new List<String>();
            var reasoningParts = new List<String>();

            foreach (var block in Content)
            {
                if (block.Type == "text")
                    textParts.Add(block.Text ?? "");
                else if (block.Type == "thinking")
                    reasoningParts.Add(block.Thinking ?? block.Text ?? "");
                else if (block.Type == "tool_use")
                {
                    toolCalls ??= [];
                    var inputRaw = block.Input;
                    toolCalls.Add(new ToolCall
                    {
                        Id = block.Id ?? "",
                        Type = "function",
                        Function = new FunctionCall
                        {
                            Name = block.Name ?? "",
                            Arguments = inputRaw is IDictionary<String, Object> inputDic
                                ? inputDic.ToJson()
                                : inputRaw as String ?? "{}",
                        },
                    });
                }
            }

            contentText = textParts.Count > 0 ? String.Join("", textParts) : null;
            reasoningText = reasoningParts.Count > 0 ? String.Join("", reasoningParts) : null;
        }

        var finishReason = MapStopReason(StopReason);
        var choice = response.Add(contentText, reasoningText, finishReason);

        // 思考块签名与 redacted_thinking 数据：多轮/工具轮次需原样回传，随消息 Items 透传
        ExtractThinkingMeta(out var signature, out var redactedData);
        if (choice.Message != null && (signature != null || redactedData != null))
        {
            if (signature != null) choice.Message["Signature"] = signature;
            if (redactedData != null) choice.Message["RedactedThinking"] = redactedData;
        }

        if (toolCalls != null && toolCalls.Count > 0)
        {
            choice.Message ??= new ChatMessage { Role = "assistant" };
            choice.Message.ToolCalls = toolCalls;
        }

        if (Usage != null) response.Usage = Usage.ToUsageDetails(includeInput: true);

        return response;
    }

    /// <summary>映射 Anthropic stop_reason 到标准 finish_reason</summary>
    internal static FinishReason? MapStopReason(String? stopReason) => stopReason switch
    {
        "end_turn" => FinishReason.Stop,
        "stop_sequence" => FinishReason.Stop,
        "pause_turn" => FinishReason.Stop,
        "max_tokens" => FinishReason.Length,
        "model_context_window_exceeded" => FinishReason.Length,
        "tool_use" => FinishReason.ToolCalls,
        "refusal" => FinishReason.Refusal,
        _ => null,
    };

    /// <summary>提取思考块签名与 redacted_thinking 加密数据。Anthropic 多轮/工具轮次需将 thinking 块（含签名）原样回传，否则 API 返回 400</summary>
    /// <param name="signature">最后一个 thinking 块的签名</param>
    /// <param name="redactedData">redacted_thinking 块的加密数据列表（保持顺序）</param>
    private void ExtractThinkingMeta(out String? signature, out List<String>? redactedData)
    {
        signature = null;
        redactedData = null;
        if (Content == null) return;

        foreach (var block in Content)
        {
            if (block.Type == "thinking" && !block.Signature.IsNullOrEmpty())
                signature = block.Signature;
            else if (block.Type == "redacted_thinking" && !block.Data.IsNullOrEmpty())
            {
                redactedData ??= [];
                redactedData.Add(block.Data);
            }
        }
    }

    /// <summary>从内部统一响应转换为 Anthropic 非流式响应</summary>
    /// <param name="response">内部统一响应</param>
    /// <returns>Anthropic 格式响应</returns>
    public static AnthropicResponse From(ChatResponse response)
    {
        var content = new List<AnthropicContentBlock>();
        String? stopReason = null;

        if (response.Messages != null)
        {
            foreach (var choice in response.Messages)
            {
                var msg = choice.Message ?? choice.Delta;
                if (msg != null)
                {
                    // 思考块需带签名原样回传，供后续多轮/工具轮次使用
                    if (!msg.ReasoningContent.IsNullOrEmpty())
                    {
                        content.Add(new AnthropicContentBlock
                        {
                            Type = "thinking",
                            Thinking = msg.ReasoningContent,
                            Signature = msg["Signature"] as String,
                        });
                    }

                    var text = msg.Content is String s ? s : msg.Content?.ToString();
                    if (!text.IsNullOrEmpty() || !msg.Refusal.IsNullOrEmpty())
                        content.Add(new AnthropicContentBlock { Type = "text", Text = text ?? msg.Refusal });

                    if (msg.ToolCalls is { Count: > 0 })
                    {
                        foreach (var tc in msg.ToolCalls)
                        {
                            var input = tc.Function?.Arguments.IsNullOrEmpty() == false
                                ? JsonParser.Decode(tc.Function!.Arguments) ?? new Dictionary<String, Object?>()
                                : new Dictionary<String, Object?>();
                            content.Add(new AnthropicContentBlock
                            {
                                Type = "tool_use",
                                Id = tc.Id,
                                Name = tc.Function?.Name,
                                Input = input,
                            });
                        }
                    }
                }
                if (choice.FinishReason != null)
                    stopReason = MapFinishReason(choice.FinishReason);
            }
        }

        // Anthropic 协议要求 content 至少有一个块
        if (content.Count == 0)
            content.Add(new AnthropicContentBlock { Type = "text", Text = "" });

        return new AnthropicResponse
        {
            Id = response.Id != null && response.Id.StartsWith("msg_") ? response.Id : $"msg_{Guid.NewGuid():N}",
            Type = "message",
            Role = "assistant",
            Model = response.Model,
            Content = content,
            StopReason = stopReason ?? "end_turn",
            ServiceTier = response.ServiceTier,
            Usage = response.Usage != null ? AnthropicUsage.From(response.Usage) : null,
        };
    }
    #endregion

    #region 流式事件工厂
    /// <summary>创建流式开始事件（message_start + content_block_start）</summary>
    /// <param name="model">模型编码</param>
    /// <returns>SSE 事件列表</returns>
    public static IList<AnthropicStreamEvent> CreateStreamStart(String? model) =>
    [
        new AnthropicStreamEvent
        {
            EventName = "message_start",
            Type = "message_start",
            Message = new AnthropicResponse
            {
                Id = $"msg_{Guid.NewGuid():N}",
                Type = "message",
                Role = "assistant",
                Model = model,
                Content = [],
            },
        },
        new AnthropicStreamEvent
        {
            EventName = "content_block_start",
            Type = "content_block_start",
            Index = 0,
            ContentBlock = new AnthropicContentBlock { Type = "text", Text = "" },
        },
    ];

    /// <summary>从内部统一流式块创建 Anthropic SSE 事件列表</summary>
    /// <param name="chunk">内部统一流式块</param>
    /// <returns>SSE 事件列表（可能包含 content_block_delta、content_block_stop、message_delta）</returns>
    public static IList<AnthropicStreamEvent> CreateStreamDelta(ChatResponse chunk)
    {
        var events = new List<AnthropicStreamEvent>();
        if (chunk.Messages == null) return events;

        foreach (var choice in chunk.Messages)
        {
            var msg = choice.Delta ?? choice.Message;
            if (msg?.Content != null)
            {
                var text = msg.Content is String s ? s : msg.Content.ToString();
                events.Add(new AnthropicStreamEvent
                {
                    EventName = "content_block_delta",
                    Type = "content_block_delta",
                    Index = 0,
                    Delta = new AnthropicDelta { Type = "text_delta", Text = text },
                });
            }

            if (choice.FinishReason != null)
            {
                events.Add(new AnthropicStreamEvent
                {
                    EventName = "content_block_stop",
                    Type = "content_block_stop",
                    Index = 0,
                });

                var msgDelta = new AnthropicStreamEvent
                {
                    EventName = "message_delta",
                    Type = "message_delta",
                    Delta = new AnthropicDelta { StopReason = MapFinishReason(choice.FinishReason) },
                };
                if (chunk.Usage != null)
                    msgDelta.Usage = new AnthropicUsage { OutputTokens = chunk.Usage.OutputTokens };
                events.Add(msgDelta);
            }
        }

        return events;
    }

    /// <summary>创建流式结束事件（message_stop）</summary>
    /// <returns>SSE 事件</returns>
    public static AnthropicStreamEvent CreateStreamEnd() => new()
    {
        EventName = "message_stop",
        Type = "message_stop",
    };
    #endregion

    #region 辅助
    /// <summary>将内部 finish_reason 映射为 Anthropic stop_reason</summary>
    /// <param name="reason">内部结束原因</param>
    /// <returns>Anthropic 停止原因</returns>
    private static String MapFinishReason(FinishReason? reason) => reason switch
    {
        FinishReason.Stop => "end_turn",
        FinishReason.Length => "max_tokens",
        FinishReason.ToolCalls => "tool_use",
        FinishReason.ContentFilter => "refusal",
        FinishReason.Refusal => "refusal",
        _ => "end_turn",
    };
    #endregion
}

/// <summary>Anthropic 内容块</summary>
public class AnthropicContentBlock
{
    /// <summary>类型。text/image/tool_use/tool_result/thinking/redacted_thinking</summary>
    public String? Type { get; set; }

    /// <summary>文本内容（text 类型使用）</summary>
    public String? Text { get; set; }

    /// <summary>思考内容（thinking 类型使用）</summary>
    public String? Thinking { get; set; }

    /// <summary>思考签名（thinking 类型使用）。多轮/工具轮次需原样回传，API 校验签名完整性，缺失或改动返回 400</summary>
    public String? Signature { get; set; }

    /// <summary>加密数据（redacted_thinking 类型使用）。多轮/工具轮次需原样回传</summary>
    public String? Data { get; set; }

    /// <summary>工具调用编号（tool_use 类型使用）</summary>
    public String? Id { get; set; }

    /// <summary>工具名称（tool_use 类型使用）</summary>
    public String? Name { get; set; }

    /// <summary>工具调用参数（tool_use 类型使用）。反序列化后为 IDictionary</summary>
    public Object? Input { get; set; }
}

/// <summary>Anthropic 令牌用量统计</summary>
public class AnthropicUsage
{
    /// <summary>输入令牌数</summary>
    public Int32 InputTokens { get; set; }

    /// <summary>输出令牌数</summary>
    public Int32 OutputTokens { get; set; }

    /// <summary>缓存创建消耗的输入 Token 数。首次写入显式缓存时产生</summary>
    public Int32 CacheCreationInputTokens { get; set; }

    /// <summary>缓存命中读取的输入 Token 数。属于 input_tokens 的子集，按缓存价计费</summary>
    public Int32 CacheReadInputTokens { get; set; }

    /// <summary>从内部用量统计转换</summary>
    /// <param name="usage">内部用量统计</param>
    /// <returns>Anthropic 格式用量</returns>
    public static AnthropicUsage From(UsageDetails usage) => new()
    {
        InputTokens = Math.Max(0, usage.InputTokens - usage.CachedInputTokens - usage.CacheCreationTokens),
        OutputTokens = usage.OutputTokens,
        CacheCreationInputTokens = usage.CacheCreationTokens,
        CacheReadInputTokens = usage.CachedInputTokens,
    };

    /// <summary>转换为内部用量统计。Anthropic 的 input_tokens 不含缓存读写，统一加总后再计入输入</summary>
    /// <param name="includeInput">是否包含输入 Token。流式 message_delta 只携带输出时传 false，避免用部分值覆盖 message_start 的总输入</param>
    /// <returns>内部用量统计</returns>
    public UsageDetails ToUsageDetails(Boolean includeInput)
    {
        var input = includeInput ? InputTokens + CacheReadInputTokens + CacheCreationInputTokens : 0;
        return new UsageDetails
        {
            InputTokens = input,
            OutputTokens = OutputTokens,
            TotalTokens = includeInput ? input + OutputTokens : 0,
            CachedInputTokens = CacheReadInputTokens,
            CacheCreationTokens = CacheCreationInputTokens,
        };
    }
}

/// <summary>Anthropic SSE 流式事件。可表示 message_start / content_block_start / content_block_delta / content_block_stop / message_delta / message_stop</summary>
public class AnthropicStreamEvent
{
    /// <summary>SSE event: 字段名称。序列化时忽略</summary>
    [IgnoreDataMember]
    public String? EventName { get; set; }

    /// <summary>事件类型</summary>
    public String? Type { get; set; }

    /// <summary>内容块索引</summary>
    public Int32? Index { get; set; }

    /// <summary>消息体（message_start 事件使用）</summary>
    public AnthropicResponse? Message { get; set; }

    /// <summary>内容块（content_block_start 事件使用）</summary>
    public AnthropicContentBlock? ContentBlock { get; set; }

    /// <summary>增量数据（content_block_delta / message_delta 事件使用）</summary>
    public AnthropicDelta? Delta { get; set; }

    /// <summary>用量统计（message_delta 事件可携带）</summary>
    public AnthropicUsage? Usage { get; set; }

    /// <summary>将流式事件转换为内部统一 ChatResponse chunk</summary>
    /// <param name="model">模型编码</param>
    /// <returns>对应的 ChatResponse，无需转换时返回 null</returns>
    public ChatResponse? ToChunkResponse(String? model = null) => ToChunkResponse(model, null);

    /// <summary>将流式事件转换为内部统一 ChatResponse chunk。携带工具块状态时支持 tool_use + input_json_delta 流式工具调用</summary>
    /// <param name="model">模型编码</param>
    /// <param name="toolBlocks">工具块状态，键为 content_block index；可为 null（不解析流式工具参数）</param>
    /// <returns>对应的 ChatResponse，无需转换时返回 null</returns>
    public ChatResponse? ToChunkResponse(String? model, IDictionary<Int32, ToolCall>? toolBlocks)
    {
        var response = new ChatResponse
        {
            Model = model,
            Object = "chat.completion.chunk",
        };

        switch (Type)
        {
            case "message_start":
                // message_start 携带 input_tokens 及缓存读写 Token（cache_read_input_tokens / cache_creation_input_tokens），流式路径一并映射避免缓存计费缺失
                if (Message?.Usage != null)
                    response.Usage = Message.Usage.ToUsageDetails(includeInput: true);
                response.AddDelta(null, null, null);
                return response;

            case "content_block_start":
                // tool_use 块开始：记录 Id/Name，先产出带 Id/Name 的首个增量块（参数为空串，后续 delta 追加）
                if (ContentBlock?.Type == "tool_use" && !ContentBlock.Id.IsNullOrEmpty())
                {
                    var call = new ToolCall
                    {
                        Id = ContentBlock.Id,
                        Type = "function",
                        Function = new FunctionCall { Name = ContentBlock.Name ?? "", Arguments = "" },
                    };
                    var index = Index ?? 0;
                    toolBlocks?[index] = call;
                    response.AddToolCallDelta(call.Id, call.Function.Name, "", null, index);
                    return response;
                }

                // redacted_thinking 块：加密数据需随消息 Items 透传，供多轮/工具轮次原样回传
                if (ContentBlock?.Type == "redacted_thinking" && !ContentBlock.Data.IsNullOrEmpty())
                {
                    var rb = response.AddDelta(null, null, null);
                    rb.Delta ??= new ChatMessage { Role = "assistant" };
                    rb.Delta["RedactedThinking"] = new List<String> { ContentBlock.Data };
                    return response;
                }
                return null;

            case "content_block_delta":
                if (Delta?.Type == "text_delta")
                {
                    response.AddDelta(Delta.Text, null, null);
                    return response;
                }
                if (Delta?.Type == "thinking_delta")
                {
                    response.AddDelta(null, Delta.Thinking, null);
                    return response;
                }
                // thinking 块签名（signature_delta）：多轮/工具轮次原样回传必需，随消息 Items 透传
                if (Delta?.Type == "signature_delta" && !Delta.Signature.IsNullOrEmpty())
                {
                    var sc = response.AddDelta(null, null, null);
                    sc.Delta ??= new ChatMessage { Role = "assistant" };
                    sc.Delta["Signature"] = Delta.Signature;
                    return response;
                }
                // input_json_delta：按 content_block index 找到对应 tool_use，追加参数分片
                if (Delta?.Type == "input_json_delta" && !Delta.PartialJson.IsNullOrEmpty()
                    && toolBlocks != null && toolBlocks.TryGetValue(Index ?? 0, out var toolCall))
                {
                    // Name 只在 tool_use 首块发送；参数分片省略名称，避免按 Id 合并时重复拼接
                    response.AddToolCallDelta(toolCall.Id, String.Empty, Delta.PartialJson, null, Index ?? 0);
                    return response;
                }
                return null;

            case "content_block_stop":
                toolBlocks?.Remove(Index ?? 0);
                return null;

            case "message_delta":
                if (Delta?.StopReason != null)
                    response.AddDelta(null, null, AnthropicResponse.MapStopReason(Delta.StopReason));
                // message_delta 携带 output_tokens，部分 API 版本亦在此下发缓存读写 Token，一并映射
                if (Usage != null)
                    response.Usage = Usage.ToUsageDetails(includeInput: false);
                return response;

            case "message_stop":
                return null;

            default:
                return null;
        }
    }
}

/// <summary>Anthropic 增量数据</summary>
public class AnthropicDelta
{
    /// <summary>类型。text_delta / thinking_delta / signature_delta（内容增量时使用）</summary>
    public String? Type { get; set; }

    /// <summary>文本内容（text_delta 时使用）</summary>
    public String? Text { get; set; }

    /// <summary>思考内容（thinking_delta 时使用）</summary>
    public String? Thinking { get; set; }

    /// <summary>思考签名（signature_delta 时使用）。thinking 块收尾前单独下发，多轮回传必需</summary>
    public String? Signature { get; set; }

    /// <summary>停止原因（message_delta 时使用）</summary>
    public String? StopReason { get; set; }

    /// <summary>JSON 片段（input_json_delta 时使用）。工具调用参数流式分片下发，消费端按工具 Id 累积拼接</summary>
    public String? PartialJson { get; set; }
}
