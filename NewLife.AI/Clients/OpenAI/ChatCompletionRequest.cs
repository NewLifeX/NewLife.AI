using System.Runtime.Serialization;
using NewLife.AI.Models;

namespace NewLife.AI.Clients.OpenAI;

/// <summary>对话完成请求。兼容 OpenAI ChatCompletion 标准，同时实现 IChatRequest 可直接作为统一请求在管道中传递</summary>
public class ChatCompletionRequest : IChatRequest
{
    #region 属性
    /// <summary>模型编码</summary>
    public String? Model { get; set; }

    /// <summary>消息列表</summary>
    public IList<ChatMessage> Messages { get; set; } = [];

    /// <summary>温度。0~2，越高越随机，默认1</summary>
    public Double? Temperature { get; set; }

    /// <summary>核采样。0~1，与Temperature二选一</summary>
    public Double? TopP { get; set; }

    /// <summary>Top K</summary>
    public Int32? TopK { get; set; }

    /// <summary>最大生成令牌数</summary>
    public Int32? MaxTokens { get; set; }

    /// <summary>最大生成令牌数（推理模型专用字段）。OpenAI o 系列 / gpt-5 系列要求使用 max_completion_tokens 而非 max_tokens，FromChatRequest/BuildBody 按模型自动选择</summary>
    public Int32? MaxCompletionTokens { get; set; }

    /// <summary>是否流式输出</summary>
    public Boolean Stream { get; set; }

    /// <summary>流式选项。Stream=true 时附带，请求包含用量统计</summary>
    public IDictionary<String, Object>? StreamOptions { get; set; }

    /// <summary>停止词列表。OpenAI 协议允许单个字符串或字符串数组，入站时由转换器统一为列表</summary>
#if NET8_0_OR_GREATER
    [System.Text.Json.Serialization.JsonConverter(typeof(FlexibleStringListConverter))]
#endif
    public IList<String>? Stop { get; set; }

    /// <summary>存在惩罚。-2~2</summary>
    public Double? PresencePenalty { get; set; }

    /// <summary>频率惩罚。-2~2</summary>
    public Double? FrequencyPenalty { get; set; }

    /// <summary>可用工具列表。用于函数调用</summary>
    public IList<ChatTool>? Tools { get; set; }

    /// <summary>工具选择策略。auto/none/required 或指定工具名</summary>
    public Object? ToolChoice { get; set; }

    /// <summary>用户标识。用于追踪和限流</summary>
    public String? User { get; set; }

    /// <summary>推理强度。支持值由模型决定，如 high/max（DeepSeek），low/medium/high（OpenAI o3/o4）</summary>
    public String? ReasoningEffort { get; set; }

    /// <summary>是否启用思考模式。null=不设置，true=开启，false=关闭。仅支持的模型有效（如 Qwen3 系列、QwQ 等）</summary>
    public Boolean? EnableThinking { get; set; }

    /// <summary>思考模式配置。DeepSeek 等模型使用 <c>thinking: {type: "enabled"|"disabled"}</c></summary>
    /// <remarks>
    /// DeepSeek 不识别 Qwen 风格的 <c>enable_thinking</c>，只认 <c>thinking</c> 对象。
    /// 由 <see cref="FromChatRequest"/> 按模型家族自动填充，确保 DeepSeek 模型经任意 OpenAI 兼容服务商接入时都能正确开关思考。
    /// </remarks>
    public ChatThinking? Thinking { get; set; }

    /// <summary>响应格式。用于结构化输出，如 {"type":"json_schema","json_schema":{...}}。支持的服务商：DashScope、OpenAI 等</summary>
    public Object? ResponseFormat { get; set; }

    /// <summary>是否允许并行工具调用。null=不设置，true=允许，false=禁止</summary>
    public Boolean? ParallelToolCalls { get; set; }

    /// <summary>候选回复数量。仅 OpenAI Chat Completions 生效</summary>
    public Int32? N { get; set; }

    /// <summary>词元偏置。将指定 Token 编号的概率提高或降低（-100~100）</summary>
    public IDictionary<String, Int32>? LogitBias { get; set; }

    /// <summary>服务等级。auto/default/flex/priority</summary>
    public String? ServiceTier { get; set; }

    /// <summary>是否存储对话，供后续检索或蒸馏</summary>
    public Boolean? Store { get; set; }

    /// <summary>请求元数据。最多 16 个键值对</summary>
    public IDictionary<String, String>? Metadata { get; set; }

    /// <summary>提示缓存键。相同前缀请求路由到同一缓存节点</summary>
    public String? PromptCacheKey { get; set; }

    /// <summary>安全标识。按最终用户维度做滥用检测</summary>
    public String? SafetyIdentifier { get; set; }

    /// <summary>输出模态。如 ["text"] 或 ["text","audio"]</summary>
    public IList<String>? Modalities { get; set; }

    /// <summary>音频输出配置。如 {"voice":"alloy","format":"wav"}</summary>
    public Object? Audio { get; set; }

    /// <summary>输出详略程度。GPT-5 系列支持 low/medium/high</summary>
    public String? Verbosity { get; set; }

    /// <summary>预测输出，用于预测式解码降低延迟</summary>
    public Object? Prediction { get; set; }

    /// <summary>联网搜索选项</summary>
    public Object? WebSearchOptions { get; set; }

    /// <summary>服务端联网工具。true=声明 deepseek_web_search/deepseek_read_url 等内置工具；false=不声明；null=按用户提问自动判断</summary>
    public Boolean? EnableWebSearch { get; set; }

    /// <summary>随机种子。可复现的确定性生成（OpenAI 原生支持，经 Items["Seed"] 透传）</summary>
    public Int32? Seed { get; set; }

    /// <summary>是否返回对数概率（OpenAI 原生支持，经 Items["Logprobs"] 透传）</summary>
    public Boolean? Logprobs { get; set; }

    /// <summary>Top 对数概率数量。配合 <see cref="Logprobs"/> 使用（经 Items["TopLogprobs"] 透传）</summary>
    public Int32? TopLogprobs { get; set; }

    /// <summary>扩展数据。用于在中间件管道中传递非结构化的自定义上下文</summary>
    [IgnoreDataMember]
    public IDictionary<String, Object?> Items { get; set; } = new Dictionary<String, Object?>();

    /// <summary>索引器，方便访问扩展数据</summary>
    [IgnoreDataMember]
    public Object? this[String key] { get => Items.TryGetValue(key, out var value) ? value : null; set => Items[key] = value; }

    /// <summary>用户编号。内部管道传递，不参与序列化</summary>
    [IgnoreDataMember]
    public String? UserId { get; set; }

    /// <summary>会话编号。内部管道传递，不参与序列化</summary>
    [IgnoreDataMember]
    public String? ConversationId { get; set; }
    #endregion

    #region 方法
    /// <summary>从内部统一 ChatRequest 构建 OpenAI 协议请求</summary>
    /// <param name="request">内部统一请求</param>
    /// <returns>可直接 ToJson 序列化的 OpenAI 协议请求</returns>
    public static ChatCompletionRequest FromChatRequest(IChatRequest request)
    {
        var result = new ChatCompletionRequest
        {
            Model = request.Model,
            Stream = request.Stream,
            Temperature = request.Temperature,
            TopP = request.TopP,
            TopK = request.TopK,
            Stop = request.Stop,
            PresencePenalty = request.PresencePenalty,
            FrequencyPenalty = request.FrequencyPenalty,
            ToolChoice = JsonValueHelper.Normalize(request.ToolChoice),
            User = request.User,
            EnableThinking = request.EnableThinking,
            Thinking = CreateThinking(request),
            ReasoningEffort = request.ReasoningEffort,
            ResponseFormat = JsonValueHelper.Normalize(request.ResponseFormat),
            ParallelToolCalls = request.ParallelToolCalls,
            UserId = request.UserId,
            ConversationId = request.ConversationId,
        };

        // OpenAI 原生扩展参数：统一 ChatOptions 或 Items 扩展键
        var options = request as ChatOptions;
        var native = request as ChatCompletionRequest;
        result.N = options?.N ?? native?.N ?? request["N"] as Int32?;
        result.LogitBias = options?.LogitBias ?? native?.LogitBias ?? request["LogitBias"] as IDictionary<String, Int32>;
        result.ServiceTier = options?.ServiceTier ?? native?.ServiceTier ?? request["ServiceTier"] as String;
        result.Store = options?.Store ?? native?.Store ?? request["Store"] as Boolean?;
        result.Metadata = options?.Metadata ?? native?.Metadata ?? request["Metadata"] as IDictionary<String, String>;
        result.PromptCacheKey = options?.PromptCacheKey ?? native?.PromptCacheKey ?? request["PromptCacheKey"] as String;
        result.SafetyIdentifier = options?.SafetyIdentifier ?? native?.SafetyIdentifier ?? request["SafetyIdentifier"] as String;
        result.Modalities = options?.Modalities ?? native?.Modalities ?? request["Modalities"] as IList<String>;
        result.Audio = JsonValueHelper.Normalize(options?.Audio ?? native?.Audio ?? request["Audio"]);
        result.Verbosity = options?.Verbosity ?? native?.Verbosity ?? request["Verbosity"] as String;
        result.Prediction = JsonValueHelper.Normalize(options?.Prediction ?? native?.Prediction ?? request["Prediction"]);
        result.WebSearchOptions = JsonValueHelper.Normalize(options?.WebSearchOptions ?? native?.WebSearchOptions ?? request["WebSearchOptions"]);
        result.EnableWebSearch = options?.EnableWebSearch ?? native?.EnableWebSearch ?? request["EnableWebSearch"] as Boolean?;

        // 最大生成令牌数：OpenAI 推理模型（o 系列 / gpt-5）要求 max_completion_tokens，其余模型使用 max_tokens
        if (request.MaxTokens != null)
        {
            if (IsMaxCompletionTokensModel(request.Model))
                result.MaxCompletionTokens = request.MaxTokens;
            else
                result.MaxTokens = request.MaxTokens;
        }

        // 透传扩展数据，避免管道中协议专属元数据丢失（与 ToChatRequest 对称）
        if (request is ChatOptions co && co.Items is { Count: > 0 })
        {
            foreach (var kv in co.Items)
                result[kv.Key] = kv.Value;
        }

        // OpenAI 原生生成参数：seed / logprobs / top_logprobs（Seed 走一等公民属性，Items 键名兼容旧调用方）
        var seed = request.Seed ?? (request["Seed"] as Int32?);
        if (seed != null) result.Seed = seed.Value;
        var logprobs = request["Logprobs"] as Boolean?;
        if (logprobs != null) result.Logprobs = logprobs.Value;
        var topLogprobs = request["TopLogprobs"] as Int32?;
        if (topLogprobs != null) result.TopLogprobs = topLogprobs.Value;

        if (request.Stream)
            result.StreamOptions = new Dictionary<String, Object> { ["include_usage"] = true };

        // 转换消息列表：处理 Contents（类型化多模态内容）→ Content（OpenAI 协议格式）
        var messages = new List<ChatMessage>();
        foreach (var msg in request.Messages)
        {
            if (ShouldSkipAssistantMessage(msg)) continue;

            var cm = new ChatMessage
            {
                Role = msg.Role,
                Name = msg.Name,
                ToolCallId = msg.ToolCallId,
                ToolCalls = msg.ToolCalls,
                ReasoningContent = msg.ReasoningContent,
                Annotations = msg.Annotations,
                ServerToolCalls = msg.ServerToolCalls,
            };

            if (msg.Contents != null && msg.Contents.Count > 0)
                cm.Content = BuildContent(msg.Contents);
            else
                cm.Content = msg.Content;

            messages.Add(cm);
        }
        result.Messages = messages;

        // 转换工具定义
        if (request.Tools != null && request.Tools.Count > 0)
            result.Tools = JsonValueHelper.NormalizeTools(request.Tools);

        return result;
    }

    /// <summary>构建 OpenAI 格式的请求体字典。仅包含非空字段，避免部分模型（如 qwen-max）拒绝 null 值</summary>
    /// <param name="request">统一请求接口</param>
    /// <returns>可直接序列化为 JSON 的字典，不含 null 条目</returns>
    public static IDictionary<String, Object> BuildBody(IChatRequest request)
    {
        var dic = new Dictionary<String, Object>();

        if (!request.Model.IsNullOrEmpty()) dic["model"] = request.Model!;

        // 构建消息列表
        var messages = new List<Object>(request.Messages.Count);
        foreach (var msg in request.Messages)
        {
            if (ShouldSkipAssistantMessage(msg)) continue;

            var m = new Dictionary<String, Object> { ["role"] = msg.Role };

            // 多模态内容（Contents）优先于原始 Content 字段
            if (msg.Contents != null && msg.Contents.Count > 0)
                m["content"] = BuildContent(msg.Contents);
            else if (msg.Content != null)
                m["content"] = msg.Content;

            if (!msg.Name.IsNullOrEmpty()) m["name"] = msg.Name!;
            if (!msg.ToolCallId.IsNullOrEmpty()) m["tool_call_id"] = msg.ToolCallId!;
            // DeepSeek 思考模式：有工具调用的 assistant 轮次必须回传 reasoning_content，否则返回 400
            if (!msg.ReasoningContent.IsNullOrEmpty()) m["reasoning_content"] = msg.ReasoningContent!;
            // DeepSeek 服务端工具：多轮对话原样回传，signature 才能把读过的网页拼回上下文
            if (msg.ServerToolCalls != null) m["server_tool_calls"] = JsonValueHelper.Normalize(msg.ServerToolCalls);

            if (msg.ToolCalls != null && msg.ToolCalls.Count > 0)
            {
                var toolCalls = new List<Object>(msg.ToolCalls.Count);
                foreach (var tc in msg.ToolCalls)
                {
                    var tcDic = new Dictionary<String, Object> { ["id"] = tc.Id!, ["type"] = tc.Type! };
                    if (tc.Function != null)
                    {
                        var args = String.IsNullOrEmpty(tc.Function.Arguments) ? "{}" : tc.Function.Arguments;
                        tcDic["function"] = new Dictionary<String, Object?> { ["name"] = tc.Function.Name, ["arguments"] = args };
                    }
                    toolCalls.Add(tcDic);
                }
                m["tool_calls"] = toolCalls;
            }
            messages.Add(m);
        }
        // 内容放到最后，方便在埋点上查看参数
        //dic["messages"] = messages;

        // stream 与 stream_options 仅在 stream=true 时写入；非流式请求不含这两个字段，避免 qwen-max 等模型的严格校验
        if (request.Stream)
        {
            dic["stream"] = true;
            dic["stream_options"] = new Dictionary<String, Object> { ["include_usage"] = true };
        }

        if (request.Temperature != null) dic["temperature"] = request.Temperature.Value;
        if (request.TopP != null) dic["top_p"] = request.TopP.Value;
        if (request.TopK != null) dic["top_k"] = request.TopK.Value;
        if (request.MaxTokens != null)
        {
            // OpenAI 推理模型要求 max_completion_tokens（o 系列 / gpt-5），其余模型用 max_tokens
            if (IsMaxCompletionTokensModel(request.Model))
                dic["max_completion_tokens"] = request.MaxTokens.Value;
            else
                dic["max_tokens"] = request.MaxTokens.Value;
        }
        if (request.Stop != null && request.Stop.Count > 0) dic["stop"] = request.Stop;
        if (request.PresencePenalty != null) dic["presence_penalty"] = request.PresencePenalty.Value;
        if (request.FrequencyPenalty != null) dic["frequency_penalty"] = request.FrequencyPenalty.Value;
        if (request.User != null) dic["user"] = request.User;

        if (request.Tools != null && request.Tools.Count > 0)
        {
            var tools = new List<Object>(request.Tools.Count);
            foreach (var tool in request.Tools)
            {
                var t = new Dictionary<String, Object> { ["type"] = tool.Type };
                if (tool.Function != null)
                {
                    var fn = new Dictionary<String, Object?> { ["name"] = tool.Function.Name };
                    if (tool.Function.Description != null) fn["description"] = tool.Function.Description;
                    if (tool.Function.Parameters != null) fn["parameters"] = JsonValueHelper.Normalize(tool.Function.Parameters);
                    t["function"] = fn;
                }
                tools.Add(t);
            }
            dic["tools"] = tools;
        }
        if (request.ToolChoice != null) dic["tool_choice"] = JsonValueHelper.Normalize(request.ToolChoice);
        if (request.ReasoningEffort != null) dic["reasoning_effort"] = request.ReasoningEffort;
        if (request.EnableThinking != null) dic["enable_thinking"] = request.EnableThinking.Value;
        if (request is ChatCompletionRequest { Thinking: { } thinking }) dic["thinking"] = thinking;
        if (request.ResponseFormat != null) dic["response_format"] = JsonValueHelper.Normalize(request.ResponseFormat);
        if (request.ParallelToolCalls != null) dic["parallel_tool_calls"] = request.ParallelToolCalls.Value;
        // OpenAI 原生参数：优先取统一 ChatOptions / 原生 ChatCompletionRequest，其次取 Items 扩展键（兼容自定义 IChatRequest 实现）
        var options = request as ChatOptions;
        var native = request as ChatCompletionRequest;
        var n = options?.N ?? native?.N ?? request["N"] as Int32?;
        var logitBias = options?.LogitBias ?? native?.LogitBias ?? request["LogitBias"] as IDictionary<String, Int32>;
        var serviceTier = options?.ServiceTier ?? native?.ServiceTier ?? request["ServiceTier"] as String;
        var store = options?.Store ?? native?.Store ?? request["Store"] as Boolean?;
        var metadata = options?.Metadata ?? native?.Metadata ?? request["Metadata"] as IDictionary<String, String>;
        var promptCacheKey = options?.PromptCacheKey ?? native?.PromptCacheKey ?? request["PromptCacheKey"] as String;
        var safetyIdentifier = options?.SafetyIdentifier ?? native?.SafetyIdentifier ?? request["SafetyIdentifier"] as String;
        var modalities = options?.Modalities ?? native?.Modalities ?? request["Modalities"] as IList<String>;
        var audio = options?.Audio ?? native?.Audio ?? request["Audio"];
        var verbosity = options?.Verbosity ?? native?.Verbosity ?? request["Verbosity"] as String;
        var prediction = options?.Prediction ?? native?.Prediction ?? request["Prediction"];
        var webSearchOptions = options?.WebSearchOptions ?? native?.WebSearchOptions ?? request["WebSearchOptions"];

        if (n != null) dic["n"] = n.Value;
        if (logitBias is { Count: > 0 }) dic["logit_bias"] = logitBias;
        if (serviceTier != null) dic["service_tier"] = serviceTier;
        if (store != null) dic["store"] = store.Value;
        if (metadata is { Count: > 0 }) dic["metadata"] = metadata;
        if (promptCacheKey != null) dic["prompt_cache_key"] = promptCacheKey;
        if (safetyIdentifier != null) dic["safety_identifier"] = safetyIdentifier;
        if (modalities is { Count: > 0 }) dic["modalities"] = modalities;
        if (audio != null) dic["audio"] = JsonValueHelper.Normalize(audio);
        if (verbosity != null) dic["verbosity"] = verbosity;
        if (prediction != null) dic["prediction"] = JsonValueHelper.Normalize(prediction);
        if (webSearchOptions != null) dic["web_search_options"] = JsonValueHelper.Normalize(webSearchOptions);
        if (native is { StreamOptions: { Count: > 0 } streamOptions }) dic["stream_options"] = streamOptions;
        // OpenAI 原生生成参数：seed / logprobs / top_logprobs（Seed 走一等公民属性，Items 键名兼容旧调用方）
        var seed = request.Seed ?? (request["Seed"] as Int32?);
        if (seed != null) dic["seed"] = seed.Value;
        var logprobs = request["Logprobs"] as Boolean?;
        if (logprobs != null) dic["logprobs"] = logprobs.Value;
        var topLogprobs = request["TopLogprobs"] as Int32?;
        if (topLogprobs != null) dic["top_logprobs"] = topLogprobs.Value;
        dic["messages"] = messages;

        return dic;
    }

    /// <summary>按模型家族创建思考配置。仅 DeepSeek 系列使用 thinking 对象，其余模型沿用 enable_thinking</summary>
    /// <param name="request">统一请求</param>
    /// <returns>思考配置，非 DeepSeek 模型或未指定思考开关时返回 null</returns>
    private static ChatThinking? CreateThinking(IChatRequest request)
    {
        if (request.EnableThinking == null || request.Model.IsNullOrEmpty()) return null;
        if (request.Model!.IndexOf("deepseek", StringComparison.OrdinalIgnoreCase) < 0) return null;

        return new ChatThinking { Type = request.EnableThinking.Value ? "enabled" : "disabled" };
    }

    /// <summary>解析 thinking 对象中的开关值</summary>
    /// <param name="thinking">思考配置</param>
    /// <returns>true=enabled，false=disabled，无法识别返回 null</returns>
    private static Boolean? ParseThinking(ChatThinking? thinking)
    {
        if (thinking?.Type.IsNullOrEmpty() != false) return null;
        if (thinking!.Type.EqualIgnoreCase("enabled")) return true;
        if (thinking.Type.EqualIgnoreCase("disabled")) return false;
        return null;
    }

    /// <summary>判断模型是否要求使用 max_completion_tokens 字段（OpenAI o 系列 / gpt-5 系列推理模型）。其余模型使用标准 max_tokens</summary>
    /// <param name="model">模型编码</param>
    /// <returns>要求 max_completion_tokens 返回 true</returns>
    internal static Boolean IsMaxCompletionTokensModel(String? model)
    {
        if (model.IsNullOrEmpty()) return false;
        return model.StartsWith("o1", StringComparison.OrdinalIgnoreCase)
            || model.StartsWith("o3", StringComparison.OrdinalIgnoreCase)
            || model.StartsWith("o4", StringComparison.OrdinalIgnoreCase)
            || model.StartsWith("gpt-5", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>判断是否应跳过非法 assistant 消息。某些服务商（如 DeepSeek）要求 assistant 至少提供 content 或 tool_calls</summary>
    /// <param name="message">待检查消息</param>
    /// <returns>应跳过返回 true，否则返回 false</returns>
    private static Boolean ShouldSkipAssistantMessage(ChatMessage message)
    {
        if (!message.Role.EqualIgnoreCase("assistant")) return false;

        var hasContent = message.Contents != null && message.Contents.Count > 0 || message.Content != null;
        var hasToolCalls = message.ToolCalls != null && message.ToolCalls.Count > 0;

        return !hasContent && !hasToolCalls;
    }

    /// <summary>将 AIContent 集合转换为 OpenAI 格式的 content 字段值</summary>
    /// <param name="contents">AIContent 列表</param>
    /// <returns>字符串（单一文本）或内容数组（多模态）</returns>
    public static Object BuildContent(IList<AIContent> contents)
    {
        // 单一纯文本且无缓存标记时直接返回字符串，省去数组封装
        if (contents.Count == 1 && contents[0] is TextContent singleText && singleText.CacheControl.IsNullOrEmpty())
            return singleText.Text;

        // 多段纯文本同样折叠为字符串。部分服务端（如华为 MindIE）无法解析数组形态的 content，
        // 会把整段消息判定为 0 token 并报 “Messages token length must be in (0, ...], but got 0”
        var textOnly = true;
        foreach (var item in contents)
        {
            if (item is not TextContent text || !text.CacheControl.IsNullOrEmpty())
            {
                textOnly = false;
                break;
            }
        }
        if (textOnly)
        {
            var texts = new String[contents.Count];
            for (var i = 0; i < contents.Count; i++) texts[i] = ((TextContent)contents[i]).Text ?? "";
            return String.Join("\n", texts);
        }

        var parts = new List<Object>(contents.Count);
        foreach (var item in contents)
        {
            if (item is TextContent text)
            {
                var textDic = new Dictionary<String, Object> { ["type"] = "text", ["text"] = text.Text };
                if (!text.CacheControl.IsNullOrEmpty())
                    textDic["cache_control"] = new Dictionary<String, Object> { ["type"] = text.CacheControl! };
                parts.Add(textDic);
            }
            else if (item is ImageContent img)
            {
                String url;
                if (img.Data != null && img.Data.Length > 0)
                    url = $"data:{img.MediaType ?? "image/jpeg"};base64,{Convert.ToBase64String(img.Data)}";
                else
                    url = img.Uri ?? "";

                var imgDic = new Dictionary<String, Object> { ["url"] = url };
                if (img.Detail != null) imgDic["detail"] = img.Detail;
                parts.Add(new Dictionary<String, Object> { ["type"] = "image_url", ["image_url"] = imgDic });
            }
            else if (item is AudioContent audio)
            {
                // Omni 模型音频输入格式：{"type":"input_audio","input_audio":{"data":"...","format":"wav"}}
                String audioData;
                if (audio.Data != null && audio.Data.Length > 0)
                    audioData = Convert.ToBase64String(audio.Data);
                else
                    audioData = audio.Uri ?? "";

                // MediaType 如 "audio/wav" → "wav"；MediaType 为空则默认 "wav"
                var mediaType = audio.MediaType ?? "audio/wav";
                var format = mediaType.Contains('/') ? mediaType.Split('/')[^1] : mediaType;

                var audioDic = new Dictionary<String, Object> { ["data"] = audioData, ["format"] = format };
                parts.Add(new Dictionary<String, Object> { ["type"] = "input_audio", ["input_audio"] = audioDic });
            }
        }
        return parts;
    }

    /// <summary>转换为内部统一的 ChatRequest</summary>
    /// <returns>等效的 ChatRequest 实例</returns>
    public ChatRequest ToChatRequest()
    {
        var messages = new List<ChatMessage>();
        if (Messages != null)
        {
            foreach (var msg in Messages)
            {
                var cm = new ChatMessage
                {
                    Role = msg.Role,
                    // A-64：与 FromChatRequest 对称复制 Name/ToolCallId/ReasoningContent，
                    // 否则 tool 消息回送丢 tool_call_id 触发 400、DeepSeek 思考轮丢 reasoning_content 触发 400
                    Name = msg.Name,
                    ToolCallId = msg.ToolCallId,
                    ReasoningContent = msg.ReasoningContent,
                    Refusal = msg.Refusal,
                    Annotations = msg.Annotations,
                    ServerToolCalls = msg.ServerToolCalls,
                    ToolCalls = msg.ToolCalls,
                    Contents = msg.Contents,
                };

                // Contents 已有类型化内容时直接使用；否则从 Content 解析多模态数组
                if (cm.Contents == null || cm.Contents.Count == 0)
                {
                    if (msg.Content is String str)
                        cm.Content = str;
                    else if (msg.Content != null)
                    {
                        // Content 可能是 OpenAI 格式的多模态数组（IList/JsonElement 等）
                        var contents = ChatMessage.ParseMultimodalContent(msg.Content);
                        if (contents != null && contents.Count > 0)
                            cm.Contents = contents;
                        else
                            cm.Content = msg.Content + "";
                    }
                }

                messages.Add(cm);
            }
        }

        var req = new ChatRequest()
        {
            Model = Model,
            Messages = messages,
            Stream = Stream,
            Temperature = Temperature,
            TopP = TopP,
            TopK = TopK,
            MaxTokens = MaxTokens ?? MaxCompletionTokens,
            Stop = Stop,
            PresencePenalty = PresencePenalty,
            FrequencyPenalty = FrequencyPenalty,
            Seed = Seed,
            Tools = JsonValueHelper.NormalizeTools(Tools),
            ToolChoice = JsonValueHelper.Normalize(ToolChoice),
            User = User,
            EnableThinking = ParseThinking(Thinking) ?? EnableThinking,
            ReasoningEffort = ReasoningEffort,
            UserId = UserId,
            ConversationId = ConversationId,
            ResponseFormat = JsonValueHelper.Normalize(ResponseFormat),
            ParallelToolCalls = ParallelToolCalls,
            N = N,
            LogitBias = LogitBias,
            ServiceTier = ServiceTier,
            Store = Store,
            Metadata = Metadata,
            PromptCacheKey = PromptCacheKey,
            SafetyIdentifier = SafetyIdentifier,
            Modalities = Modalities,
            Audio = JsonValueHelper.Normalize(Audio),
            Verbosity = Verbosity,
            Prediction = JsonValueHelper.Normalize(Prediction),
            WebSearchOptions = JsonValueHelper.Normalize(WebSearchOptions),
            EnableWebSearch = EnableWebSearch,
            Items = Items,
        };

        // logprobs 不属于统一接口，放 Items 供 FromChatRequest/BuildBody 透传上游
        if (Logprobs != null) req["Logprobs"] = Logprobs;
        if (TopLogprobs != null) req["TopLogprobs"] = TopLogprobs;

        return req;
    }
    #endregion
}

/// <summary>思考模式配置。DeepSeek 等 OpenAI 兼容平台使用 <c>thinking: {type: "enabled"|"disabled"}</c></summary>
public class ChatThinking
{
    /// <summary>开关类型。enabled=开启思考，disabled=关闭思考</summary>
    public String? Type { get; set; }
}
