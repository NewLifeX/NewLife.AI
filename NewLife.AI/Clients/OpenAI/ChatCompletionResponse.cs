using System.Runtime.Serialization;
using NewLife.AI.Models;

namespace NewLife.AI.Clients.OpenAI;

/// <summary>OpenAI Chat Completion 响应。兼容 v1/chat/completions 协议（v1/responses 由 NewLifeAI 网关归一化为 chat.completion 格式后同样适用），同时实现 IChatResponse 可直接作为统一响应使用</summary>
/// <remarks>
/// 与内部统一 <see cref="ChatResponse"/> 的主要差异：
/// <list type="bullet">
/// <item>属性名 Choices（对应协议 choices），而非 Messages</item>
/// <item>Usage 使用 prompt_tokens/completion_tokens 命名（OpenAI 标准），而非 input_tokens/output_tokens</item>
/// <item>流式块 object 为 chat.completion.chunk，使用 delta 而非 message</item>
/// </list>
/// </remarks>
public class ChatCompletionResponse : IChatResponse, ITitledChatResponse
{
    #region 属性
    /// <summary>响应编号</summary>
    public String? Id { get; set; }

    /// <summary>对象类型。chat.completion 或 chat.completion.chunk</summary>
    public String? Object { get; set; }

    /// <summary>创建时间戳（Unix 秒）</summary>
    public Int64 Created { get; set; }

    /// <summary>模型编码</summary>
    public String? Model { get; set; }

    /// <summary>服务端指纹。OpenAI 返回的后端配置标识</summary>
    public String? SystemFingerprint { get; set; }

    /// <summary>服务等级。响应实际使用的 service_tier</summary>
    public String? ServiceTier { get; set; }

    /// <summary>顶层会话标题。Anthropic Messages / Responses 协议使用；Chat Completions 协议位于 message.title / delta.title</summary>
    public String? Title { get; set; }

    /// <summary>回复选择列表</summary>
    public IList<CompletionChoice>? Choices { get; set; }

    /// <summary>令牌用量统计</summary>
    public CompletionUsage? Usage { get; set; }
    #endregion

    #region IChatResponse 适配
    /// <summary>会话标题适配。优先顶层 Title，其次首个选择的 message.title / delta.title（Chat Completions 协议）</summary>
    [IgnoreDataMember]
    String? ITitledChatResponse.Title => Title ?? Choices?.FirstOrDefault()?.Message?.Title ?? Choices?.FirstOrDefault()?.Delta?.Title;

    /// <summary>创建时间戳。从 Unix 秒适配为 DateTimeOffset</summary>
    [IgnoreDataMember]
    DateTimeOffset IChatResponse.Created
    {
        get => Created > 0 ? Created.ToDateTimeOffset() : DateTimeOffset.UtcNow;
        set => Created = ToUnixSeconds(value);
    }

    /// <summary>消息选择列表。从 Choices 适配为 IList&lt;ChatChoice&gt;</summary>
    [IgnoreDataMember]
    private IList<ChatChoice>? _messages;

    /// <summary>消息选择列表适配</summary>
    [IgnoreDataMember]
    IList<ChatChoice>? IChatResponse.Messages
    {
        get
        {
            if (_messages == null && Choices != null)
            {
                var choices = new List<ChatChoice>(Choices.Count);
                foreach (var choice in Choices)
                {
                    choices.Add(new ChatChoice
                    {
                        Index = choice.Index,
                        Message = choice.Message,
                        Delta = choice.Delta,
                        FinishReason = FinishReasonHelper.Parse(choice.FinishReason),
                        Logprobs = choice.Logprobs,
                        ServerToolEvent = choice.ServerToolEvent,
                    });
                }
                _messages = choices;
            }
            return _messages;
        }
        set => _messages = value;
    }

    /// <summary>令牌用量统计。从 CompletionUsage 适配为 UsageDetails</summary>
    [IgnoreDataMember]
    private UsageDetails? _usageDetails;

    /// <summary>令牌用量适配</summary>
    [IgnoreDataMember]
    UsageDetails? IChatResponse.Usage
    {
        get
        {
            if (_usageDetails == null && Usage != null)
            {
                var inputAudio = Usage.PromptTokensDetails?.AudioTokens ?? 0;
                var outputAudio = Usage.CompletionTokensDetails?.AudioTokens ?? 0;
                _usageDetails = new UsageDetails
                {
                    InputTokens = Usage.PromptTokens,
                    OutputTokens = Usage.CompletionTokens,
                    TotalTokens = Usage.TotalTokens,
                    CachedInputTokens = Usage.ResolveCachedTokens(),
                    CacheCreationTokens = Usage.PromptTokensDetails?.CacheCreationInputTokens ?? 0,
                    ReasoningTokens = Usage.CompletionTokensDetails?.ReasoningTokens ?? 0,
                    InputAudioTokens = inputAudio,
                    InputTextTokens = Math.Max(0, Usage.PromptTokens - inputAudio),
                    OutputAudioTokens = outputAudio,
                    OutputTextTokens = Math.Max(0, Usage.CompletionTokens - outputAudio),
                };
            }
            return _usageDetails;
        }
        set => _usageDetails = value;
    }

    /// <summary>获取回复文本。多模态数组内容时提取 text 类型片段，避免返回数组 ToString 垃圾值</summary>
    [IgnoreDataMember]
    public String? Text
    {
        get
        {
            var choice = Choices?.FirstOrDefault();
            if (choice == null) return null;
            var msg = choice.Message ?? choice.Delta;
            var value = msg?.Content;
            if (value is String s) return s;
            if (value is IList<Object> list)
            {
                // 多模态内容数组：仅提取 text 类型片段
                var texts = new List<String>();
                foreach (var item in list)
                {
                    if (item is IDictionary<String, Object> d && d.TryGetValue("text", out var t) && t is String ts && !String.IsNullOrEmpty(ts))
                        texts.Add(ts);
                }
                return texts.Count > 0 ? String.Join("", texts) : null;
            }
            return value?.ToString();
        }
    }
    #endregion

    #region 转换
    /// <summary>转换为内部统一 ChatResponse</summary>
    /// <returns>等效的 ChatResponse 实例</returns>
    public ChatResponse ToChatResponse()
    {
        var response = new ChatResponse
        {
            Id = Id,
            Object = Object,
            Created = Created > 0 ? Created.ToDateTimeOffset() : DateTimeOffset.UtcNow,
            Model = Model,
            SystemFingerprint = SystemFingerprint,
            ServiceTier = ServiceTier,
            Title = ((ITitledChatResponse)this).Title,
        };

        if (Choices != null)
        {
            var choices = new List<ChatChoice>();
            foreach (var choice in Choices)
            {
                choices.Add(new ChatChoice
                {
                    Index = choice.Index,
                    Message = choice.Message,
                    Delta = choice.Delta,
                    FinishReason = FinishReasonHelper.Parse(choice.FinishReason),
                    Logprobs = choice.Logprobs,
                    ServerToolEvent = choice.ServerToolEvent,
                });
            }
            response.Messages = choices;
        }

        if (Usage != null)
        {
            var inputAudio = Usage.PromptTokensDetails?.AudioTokens ?? 0;
            var outputAudio = Usage.CompletionTokensDetails?.AudioTokens ?? 0;
            response.Usage = new UsageDetails
            {
                InputTokens = Usage.PromptTokens,
                OutputTokens = Usage.CompletionTokens,
                TotalTokens = Usage.TotalTokens,
                CachedInputTokens = Usage.ResolveCachedTokens(),
                CacheCreationTokens = Usage.PromptTokensDetails?.CacheCreationInputTokens ?? 0,
                ReasoningTokens = Usage.CompletionTokensDetails?.ReasoningTokens ?? 0,
                InputAudioTokens = inputAudio,
                InputTextTokens = Math.Max(0, Usage.PromptTokens - inputAudio),
                OutputAudioTokens = outputAudio,
                OutputTextTokens = Math.Max(0, Usage.CompletionTokens - outputAudio),
            };
        }

        return response;
    }

    /// <summary>从内部统一响应转换为 OpenAI 非流式响应</summary>
    /// <param name="response">内部统一响应</param>
    /// <returns>OpenAI 格式响应</returns>
    public static ChatCompletionResponse From(ChatResponse response)
    {
        var result = new ChatCompletionResponse
        {
            Id = response.Id.IsNullOrEmpty() ? $"chatcmpl-{Guid.NewGuid():N}" : response.Id,
            Object = response.Object ?? "chat.completion",
            // OpenAI 协议 created 为 Unix 秒；内部 ChatResponse 可能未赋值，此时用当前时间兜底
            Created = ToUnixSeconds(response.Created > DateTimeOffset.MinValue ? response.Created : DateTimeOffset.UtcNow),
            Model = response.Model,
            SystemFingerprint = response.SystemFingerprint,
            ServiceTier = response.ServiceTier,
            Title = response.Title,
        };

        if (response.Messages != null)
        {
            var choices = new List<CompletionChoice>();
            foreach (var choice in response.Messages)
            {
                choices.Add(new CompletionChoice
                {
                    Index = choice.Index,
                    Message = choice.Message,
                    FinishReason = choice.FinishReason?.ToApiString(),
                    Logprobs = choice.Logprobs,
                    ServerToolEvent = choice.ServerToolEvent,
                });
            }
            result.Choices = choices;
        }

        if (response.Usage != null)
            result.Usage = CompletionUsage.From(response.Usage);

        return result;
    }

    /// <summary>从内部统一流式块转换为 OpenAI 流式响应块</summary>
    /// <param name="chunk">内部统一流式块</param>
    /// <returns>OpenAI 格式流式块</returns>
    public static ChatCompletionResponse FromChunk(ChatResponse chunk)
    {
        var result = new ChatCompletionResponse
        {
            // 官方 SDK 要求块内 id 非空；调用方应为同一流的所有块设置相同 id
            Id = chunk.Id.IsNullOrEmpty() ? $"chatcmpl-{Guid.NewGuid():N}" : chunk.Id,
            Object = "chat.completion.chunk",
            Created = ToUnixSeconds(chunk.Created > DateTimeOffset.MinValue ? chunk.Created : DateTimeOffset.UtcNow),
            Model = chunk.Model,
            SystemFingerprint = chunk.SystemFingerprint,
            ServiceTier = chunk.ServiceTier,
            Title = chunk.Title,
        };

        if (chunk.Messages != null)
        {
            var choices = new List<CompletionChoice>();
            foreach (var choice in chunk.Messages)
            {
                choices.Add(new CompletionChoice
                {
                    Index = choice.Index,
                    Delta = choice.Delta,
                    FinishReason = choice.FinishReason?.ToApiString(),
                    Logprobs = choice.Logprobs,
                    ServerToolEvent = choice.ServerToolEvent,
                });
            }
            result.Choices = choices;
        }

        if (chunk.Usage != null)
            result.Usage = CompletionUsage.From(chunk.Usage);

        return result;
    }

    /// <summary>Unix 纪元。net45 无 DateTimeOffset.ToUnixTimeSeconds，统一手动换算</summary>
    private static readonly DateTimeOffset _unixEpoch = new(1970, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>DateTimeOffset 转 Unix 秒</summary>
    /// <param name="time">时间</param>
    /// <returns>Unix 秒</returns>
    private static Int64 ToUnixSeconds(DateTimeOffset time) => (Int64)(time.ToUniversalTime() - _unixEpoch).TotalSeconds;
    #endregion
}

/// <summary>OpenAI 回复选择项</summary>
public class CompletionChoice
{
    /// <summary>序号</summary>
    public Int32 Index { get; set; }

    /// <summary>消息内容（非流式）</summary>
    public ChatMessage? Message { get; set; }

    /// <summary>增量内容（流式）</summary>
    public ChatMessage? Delta { get; set; }

    /// <summary>结束原因。stop/length/tool_calls/content_filter</summary>
    public String? FinishReason { get; set; }

    /// <summary>对数概率。请求 logprobs=true 时返回</summary>
    public Object? Logprobs { get; set; }

    /// <summary>服务端工具事件。DeepSeek 流式联网搜索的 call_started/call_completed 等进度事件</summary>
    public Object? ServerToolEvent { get; set; }
}

/// <summary>OpenAI 令牌用量统计。使用 prompt_tokens/completion_tokens 命名</summary>
public class CompletionUsage
{
    /// <summary>提示令牌数</summary>
    public Int32 PromptTokens { get; set; }

    /// <summary>回复令牌数</summary>
    public Int32 CompletionTokens { get; set; }

    /// <summary>总令牌数</summary>
    public Int32 TotalTokens { get; set; }

    /// <summary>提示令牌详细信息。含缓存命中与缓存创建 Token 数</summary>
    public PromptTokensDetails? PromptTokensDetails { get; set; }

    /// <summary>缓存命中的提示令牌数。DeepSeek 旧版 API 与部分网关只返回该字段，不返回 prompt_tokens_details</summary>
    public Int32 PromptCacheHitTokens { get; set; }

    /// <summary>缓存未命中的提示令牌数。DeepSeek 旧版 API 与部分网关返回</summary>
    public Int32 PromptCacheMissTokens { get; set; }

    /// <summary>缓存命中的提示令牌数。Kimi/部分国内服务商在 usage 顶层直接返回 cached_tokens</summary>
    public Int32 CachedTokens { get; set; }

    /// <summary>回复令牌详细信息。含推理 Token 数（reasoning_tokens）</summary>
    public CompletionTokensDetails? CompletionTokensDetails { get; set; }

    /// <summary>读取缓存命中的提示令牌数。优先 prompt_tokens_details.cached_tokens，
    /// 缺失时回退 prompt_cache_hit_tokens（DeepSeek）与顶层 cached_tokens（Kimi 等）</summary>
    /// <returns>缓存命中的提示令牌数</returns>
    public Int32 ResolveCachedTokens()
    {
        var cached = PromptTokensDetails?.CachedTokens ?? 0;
        if (cached > 0) return cached;
        if (PromptCacheHitTokens > 0) return PromptCacheHitTokens;

        return CachedTokens;
    }

    /// <summary>从内部用量统计转换</summary>
    /// <param name="usage">内部用量统计</param>
    /// <returns>OpenAI 格式用量</returns>
    public static CompletionUsage From(UsageDetails usage)
    {
        var result = new CompletionUsage
        {
            PromptTokens = usage.InputTokens,
            CompletionTokens = usage.OutputTokens,
            TotalTokens = usage.TotalTokens,
            PromptTokensDetails = new PromptTokensDetails
            {
                CachedTokens = usage.CachedInputTokens,
                CacheCreationInputTokens = usage.CacheCreationTokens,
                AudioTokens = usage.InputAudioTokens,
            },
            PromptCacheHitTokens = usage.CachedInputTokens,
            PromptCacheMissTokens = usage.InputTokens > usage.CachedInputTokens ? usage.InputTokens - usage.CachedInputTokens : 0,
        };
        // 推理/音频 Token 仅在对应模型返回时携带，避免向不支持的服务商下发 0 值字段
        if (usage.ReasoningTokens > 0 || usage.OutputAudioTokens > 0)
            result.CompletionTokensDetails = new CompletionTokensDetails
            {
                ReasoningTokens = usage.ReasoningTokens,
                AudioTokens = usage.OutputAudioTokens,
            };
        return result;
    }
}

/// <summary>提示令牌详细信息。包含上下文缓存相关 Token 数</summary>
public class PromptTokensDetails
{
    /// <summary>命中缓存的 Token 数（隐式缓存或显式缓存命中时）</summary>
    public Int32 CachedTokens { get; set; }

    /// <summary>创建显式缓存消耗的额外 Token 数（首次命中缓存标记时，按标准价格 125% 计费）</summary>
    public Int32 CacheCreationInputTokens { get; set; }

    /// <summary>音频输入 Token 数。多模态音频模型返回</summary>
    public Int32 AudioTokens { get; set; }
}

/// <summary>回复令牌详细信息。包含推理 Token 数</summary>
public class CompletionTokensDetails
{
    /// <summary>推理 Token 数。思考模式模型（o 系列等）返回的推理过程 Token 消耗</summary>
    public Int32 ReasoningTokens { get; set; }

    /// <summary>音频输出 Token 数。多模态音频模型返回</summary>
    public Int32 AudioTokens { get; set; }

    /// <summary>被接受的预测 Token 数。使用 prediction 参数时返回</summary>
    public Int32 AcceptedPredictionTokens { get; set; }

    /// <summary>被拒绝的预测 Token 数。使用 prediction 参数时返回</summary>
    public Int32 RejectedPredictionTokens { get; set; }
}
