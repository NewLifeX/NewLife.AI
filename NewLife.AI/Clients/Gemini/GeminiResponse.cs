using System.Runtime.Serialization;
using NewLife.AI.Models;
using NewLife.Collections;
using NewLife.Serialization;

namespace NewLife.AI.Clients.Gemini;

/// <summary>Google Gemini API 响应。兼容 generateContent 协议</summary>
/// <remarks>
/// 与 OpenAI ChatCompletionResponse 的主要差异：
/// <list type="bullet">
/// <item>顶级使用 candidates 数组（非 choices），每个 candidate 含 content.parts[].text</item>
/// <item>角色为 "model"（而非 "assistant"）</item>
/// <item>使用 camelCase 命名（finishReason / usageMetadata / promptTokenCount 等）</item>
/// <item>流式与非流式结构相同，无需 data: [DONE] 结束标记</item>
/// </list>
/// </remarks>
public class GeminiResponse : IChatResponse
{
    #region 属性
    /// <summary>响应编号。Gemini 新版本返回</summary>
    public String? ResponseId { get; set; }

    /// <summary>模型版本。如 gemini-4-argon-001</summary>
    public String? ModelVersion { get; set; }

    /// <summary>候选回复列表</summary>
    public IList<GeminiCandidate>? Candidates { get; set; }

    /// <summary>提示词反馈。输入被拦截时返回</summary>
    public Object? PromptFeedback { get; set; }

    /// <summary>令牌用量统计</summary>
    public GeminiUsageMetadata? UsageMetadata { get; set; }
    #endregion

    #region IChatResponse 适配
    /// <summary>响应标识。Gemini 原生不返回此字段</summary>
    [IgnoreDataMember]
    public String? Id { get; set; }

    /// <summary>对象类型</summary>
    [IgnoreDataMember]
    String? IChatResponse.Object { get; set; }

    /// <summary>创建时间。Gemini 原生不返回此字段</summary>
    [IgnoreDataMember]
    public DateTimeOffset Created { get; set; }

    /// <summary>模型编码</summary>
    [IgnoreDataMember]
    public String? Model { get; set; }

    /// <summary>响应消息列表适配。将 Candidates 转换为 ChatChoice 列表</summary>
    [IgnoreDataMember]
    private IList<ChatChoice>? _messages;

    /// <summary>消息列表适配</summary>
    [IgnoreDataMember]
    IList<ChatChoice>? IChatResponse.Messages
    {
        get
        {
            if (_messages == null && Candidates != null)
            {
                var list = new List<ChatChoice>();
                foreach (var candidate in Candidates)
                {
                    var (text, reasoning, toolCalls, signature) = ExtractContent(candidate);
                    var finishReason = toolCalls?.Count > 0 ? FinishReason.ToolCalls : MapGeminiFinishReason(candidate.FinishReason);
                    var chatMsg = new ChatMessage { Role = "assistant", Content = text, ReasoningContent = reasoning, ToolCalls = toolCalls };
                    if (!signature.IsNullOrEmpty()) chatMsg["ThoughtSignature"] = signature;
                    var choice = new ChatChoice
                    {
                        Index = candidate.Index,
                        FinishReason = finishReason,
                        Message = chatMsg,
                        Delta = chatMsg,  // 同时设置 Delta，兼容流式场景
                    };
                    list.Add(choice);
                }
                _messages = list;
            }
            return _messages;
        }
        set => _messages = value;
    }

    /// <summary>用量统计适配</summary>
    [IgnoreDataMember]
    private UsageDetails? _usageDetails;

    /// <summary>用量统计适配</summary>
    [IgnoreDataMember]
    UsageDetails? IChatResponse.Usage
    {
        get
        {
            if (_usageDetails == null && UsageMetadata != null)
            {
                _usageDetails = new UsageDetails
                {
                    InputTokens = UsageMetadata.PromptTokenCount,
                    OutputTokens = UsageMetadata.CandidatesTokenCount,
                    TotalTokens = UsageMetadata.TotalTokenCount,
                    ReasoningTokens = UsageMetadata.ThoughtsTokenCount,
                    CachedInputTokens = UsageMetadata.CachedContentTokenCount,
                };
            }
            return _usageDetails;
        }
        set => _usageDetails = value;
    }

    /// <summary>首条回复文本。仅含正文，跳过 thought=true 的思考内容（思考应走 <see cref="ChatMessage.ReasoningContent"/>）</summary>
    [IgnoreDataMember]
    public String? Text
    {
        get
        {
            var parts = Candidates?.FirstOrDefault()?.Content?.Parts;
            if (parts == null) return null;
            return String.Join("", parts.Where(p => p.Text != null && p.Thought != true).Select(p => p.Text));
        }
    }
    #endregion

    #region 转换
    /// <summary>将 Gemini 原生响应转换为内部统一 ChatResponse</summary>
    /// <param name="model">模型编码</param>
    /// <param name="streaming">是否流式响应块</param>
    /// <returns>统一的 ChatResponse</returns>
    public ChatResponse ToChatResponse(String? model = null, Boolean streaming = false)
    {
        var response = new ChatResponse
        {
            Model = model,
            Object = streaming ? "chat.completion.chunk" : "chat.completion",
        };

        if (Candidates != null)
        {
            foreach (var candidate in Candidates)
            {
                var (text, reasoning, toolCalls, signature) = ExtractContent(candidate);
                var finishReason = toolCalls?.Count > 0 ? FinishReason.ToolCalls : MapGeminiFinishReason(candidate.FinishReason);

                ChatChoice choice;
                if (streaming)
                    choice = response.AddDelta(text, reasoning, finishReason);
                else
                    choice = response.Add(text, reasoning, finishReason);

                if (toolCalls?.Count > 0)
                {
                    // A-73：与 IChatResponse.Messages 适配器统一用 assistant 角色（下游 FromChatRequest 负责转 model）
                    var msg = streaming ? (choice.Delta ??= new ChatMessage { Role = "assistant" }) : (choice.Message ??= new ChatMessage { Role = "assistant" });
                    msg.ToolCalls = toolCalls;
                }
                if (!signature.IsNullOrEmpty())
                {
                    var msg = streaming ? (choice.Delta ??= new ChatMessage { Role = "assistant" }) : (choice.Message ??= new ChatMessage { Role = "assistant" });
                    msg["ThoughtSignature"] = signature;
                }
            }
        }

        if (UsageMetadata != null)
        {
            response.Usage = new UsageDetails
            {
                InputTokens = UsageMetadata.PromptTokenCount,
                OutputTokens = UsageMetadata.CandidatesTokenCount,
                TotalTokens = UsageMetadata.TotalTokenCount,
                ReasoningTokens = UsageMetadata.ThoughtsTokenCount,
                CachedInputTokens = UsageMetadata.CachedContentTokenCount,
            };
        }

        return response;
    }

    /// <summary>从内部统一响应转换为 Gemini 非流式响应</summary>
    /// <param name="response">内部统一响应</param>
    /// <returns>Gemini 格式响应</returns>
    public static GeminiResponse From(ChatResponse response)
    {
        var candidates = new List<GeminiCandidate>();

        if (response.Messages != null)
        {
            foreach (var choice in response.Messages)
            {
                var msg = choice.Message ?? choice.Delta;
                var parts = new List<GeminiResponsePart>();
                var signature = msg?["ThoughtSignature"] as String;

                if (msg?.ReasoningContent is { Length: > 0 } reasoning)
                    parts.Add(new GeminiResponsePart { Text = reasoning, Thought = true, ThoughtSignature = signature });

                if (msg?.Content != null)
                {
                    var text = msg.Content is String s ? s : msg.Content.ToString();
                    if (!text.IsNullOrEmpty())
                        parts.Add(new GeminiResponsePart { Text = text });
                }

                if (msg?.ToolCalls is { Count: > 0 })
                {
                    foreach (var tc in msg.ToolCalls)
                    {
                        Object? args = null;
                        if (tc.Function?.Arguments is { Length: > 0 } argsJson)
                            args = (Object?)JsonParser.Decode(argsJson) ?? argsJson;
                        parts.Add(new GeminiResponsePart
                        {
                            FunctionCall = new GeminiFunctionCall
                            {
                                Id = tc.Id,
                                Name = tc.Function?.Name,
                                Args = args ?? new Dictionary<String, Object?>(),
                            },
                            ThoughtSignature = signature,
                        });
                    }
                }

                if (parts.Count == 0)
                    parts.Add(new GeminiResponsePart { Text = "" });

                candidates.Add(new GeminiCandidate
                {
                    Content = new GeminiResponseContent { Parts = parts, Role = "model" },
                    // 只有上游显式给出 finish reason 才输出；普通内容增量不能伪造成 STOP，否则错误/取消与正常完成无法区分。
                    FinishReason = choice.FinishReason == null ? null : MapFinishReason(choice.FinishReason),
                    Index = choice.Index,
                });
            }
        }

        var result = new GeminiResponse
        {
            Candidates = candidates,
            ResponseId = response.Id,
            ModelVersion = response.Model,
        };

        if (response.Usage != null)
            result.UsageMetadata = GeminiUsageMetadata.From(response.Usage);

        return result;
    }

    /// <summary>从内部统一流式块转换为 Gemini 流式响应块。结构与非流式相同</summary>
    /// <param name="chunk">内部统一流式块</param>
    /// <returns>Gemini 格式流式块</returns>
    public static GeminiResponse FromChunk(ChatResponse chunk) => From(chunk);
    #endregion

    #region 辅助
    /// <summary>提取候选回复中的文本内容和工具调用</summary>
    private static (String text, String? reasoning, List<ToolCall>? toolCalls, String? signature) ExtractContent(GeminiCandidate candidate)
    {
        if (candidate.Content?.Parts == null) return ("", null, null, null);

        var sb = Pool.StringBuilder.Get();
        var reasoningSb = Pool.StringBuilder.Get();
        List<ToolCall>? toolCalls = null;
        String? signature = null;

        foreach (var part in candidate.Content.Parts)
        {
            if (!part.ThoughtSignature.IsNullOrEmpty()) signature = part.ThoughtSignature;

            if (part.Text != null)
            {
                if (part.Thought == true)
                    reasoningSb.Append(part.Text);
                else
                    sb.Append(part.Text);
            }
            else if (part.FunctionCall != null)
            {
                toolCalls ??= [];
                var argsJson = part.FunctionCall.Args switch
                {
                    null => "{}",
                    String argsText => argsText,
                    var argsValue => argsValue.ToJson(),
                };
                toolCalls.Add(new ToolCall
                {
                    Id = part.FunctionCall.Id ?? $"call_{toolCalls.Count}",
                    Type = "function",
                    Function = new FunctionCall
                    {
                        Name = part.FunctionCall.Name ?? "",
                        Arguments = argsJson,
                    },
                });
            }
        }

        var reasoning = reasoningSb.Return(true);
        return (sb.Return(true), reasoning.Length > 0 ? reasoning : null, toolCalls, signature);
    }

    /// <summary>映射 Gemini finishReason 到标准 finish_reason</summary>
    internal static FinishReason? MapGeminiFinishReason(String? finishReason) => finishReason switch
    {
        "STOP" => FinishReason.Stop,
        "MAX_TOKENS" => FinishReason.Length,
        "MALFORMED_FUNCTION_CALL" or "UNEXPECTED_TOOL_CALL" or "TOO_MANY_TOOL_CALLS" => FinishReason.ToolCalls,
        // 安全/内容拦截类：SAFETY、RECITATION（版权）、BLOCKLIST、PROHIBITED_CONTENT、SPII（敏感个人信息）、IMAGE_SAFETY、LANGUAGE
        "SAFETY" or "RECITATION" or "BLOCKLIST" or "PROHIBITED_CONTENT" or "SPII" or "IMAGE_SAFETY" or "LANGUAGE" => FinishReason.ContentFilter,
        _ => null,
    };

    /// <summary>将内部 finish_reason 映射为 Gemini finishReason</summary>
    /// <param name="reason">内部结束原因</param>
    /// <returns>Gemini 结束原因</returns>
    private static String MapFinishReason(FinishReason? reason) => reason switch
    {
        FinishReason.Stop => "STOP",
        FinishReason.Length => "MAX_TOKENS",
        FinishReason.ContentFilter => "SAFETY",
        _ => "STOP",
    };
    #endregion
}

/// <summary>Gemini 候选回复</summary>
public class GeminiCandidate
{
    /// <summary>回复内容</summary>
    public GeminiResponseContent? Content { get; set; }

    /// <summary>结束原因。STOP/MAX_TOKENS/SAFETY 等</summary>
    public String? FinishReason { get; set; }

    /// <summary>序号</summary>
    public Int32 Index { get; set; }

    /// <summary>安全评级列表</summary>
    public Object? SafetyRatings { get; set; }

    /// <summary>引用元数据</summary>
    public Object? CitationMetadata { get; set; }

    /// <summary>接地元数据（搜索/地图）</summary>
    public Object? GroundingMetadata { get; set; }
}

/// <summary>Gemini 回复内容</summary>
public class GeminiResponseContent
{
    /// <summary>内容片段列表</summary>
    public IList<GeminiResponsePart>? Parts { get; set; }

    /// <summary>角色。固定 "model"</summary>
    public String? Role { get; set; }
}

/// <summary>Gemini 内容片段</summary>
public class GeminiResponsePart
{
    /// <summary>文本内容</summary>
    public String? Text { get; set; }

    /// <summary>是否为思考内容。Gemini 2.5 模型 thinking 部分返回 thought=true</summary>
    public Boolean? Thought { get; set; }

    /// <summary>思考签名。Gemini 3 函数调用轮次需原样回传</summary>
    public String? ThoughtSignature { get; set; }

    /// <summary>函数调用</summary>
    public GeminiFunctionCall? FunctionCall { get; set; }
}

/// <summary>Gemini 函数调用</summary>
public class GeminiFunctionCall
{
    /// <summary>调用编号。Gemini 3 返回，用于与 functionResponse 对应</summary>
    public String? Id { get; set; }

    /// <summary>函数名称</summary>
    public String? Name { get; set; }

    /// <summary>函数参数</summary>
    public Object? Args { get; set; }
}

/// <summary>Gemini 令牌用量统计</summary>
public class GeminiUsageMetadata
{
    /// <summary>提示令牌数</summary>
    public Int32 PromptTokenCount { get; set; }

    /// <summary>候选回复令牌数</summary>
    public Int32 CandidatesTokenCount { get; set; }

    /// <summary>总令牌数</summary>
    public Int32 TotalTokenCount { get; set; }

    /// <summary>推理令牌数。Gemini 2.5 思考模型返回的 thinking 部分 Token 消耗</summary>
    public Int32 ThoughtsTokenCount { get; set; }

    /// <summary>命中缓存的输入令牌数</summary>
    public Int32 CachedContentTokenCount { get; set; }

    /// <summary>工具调用提示令牌数。Gemini 3 工具轮次返回</summary>
    public Int32 ToolUsePromptTokenCount { get; set; }

    /// <summary>从内部用量统计转换</summary>
    /// <param name="usage">内部用量统计</param>
    /// <returns>Gemini 格式用量</returns>
    public static GeminiUsageMetadata From(UsageDetails usage) => new()
    {
        PromptTokenCount = usage.InputTokens,
        CandidatesTokenCount = usage.OutputTokens,
        TotalTokenCount = usage.TotalTokens,
        ThoughtsTokenCount = usage.ReasoningTokens,
        CachedContentTokenCount = usage.CachedInputTokens,
    };
}
