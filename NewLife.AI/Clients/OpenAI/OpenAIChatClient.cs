using NewLife.AI.Embedding;
using NewLife.Serialization;

namespace NewLife.AI.Clients.OpenAI;

/// <summary>OpenAI 原生多模态对话客户端。在 <see cref="OpenAIClientBase"/> 聊天与模型列表能力之上，扩展图像/视频/语音/嵌入等多模态能力</summary>
/// <remarks>
/// 大部分国内外服务商均兼容 OpenAI Chat Completions 协议，但多模态能力各有差异。
/// 仅在确有多模态实现时才应继承此类；若仅需聊天与模型列表，请直接继承 <see cref="OpenAIClientBase"/>。
/// 类上标注的多个 <see cref="AiClientAttribute"/> 由 <see cref="AiClientRegistry"/> 反射扫描自动注册。
/// </remarks>
/// <remarks>用连接选项初始化 OpenAI 客户端</remarks>
// ── OpenAI 原生 ──────────────────────────────────────────────────────────────────────
[AiClient("OpenAI", "OpenAI", "https://api.openai.com", Description = "OpenAI GPT 系列模型", Order = 1)]
// GPT-6 系列（2026-12 在售：6.3 Astra 新旗舰；6.2 Astra/Sol、6.1 Sol/Terra、6 Luna 保留）
[AiClientModel("gpt-6.3-astra", "GPT-6.3 Astra", Code = "OpenAI", Thinking = true, Vision = true, Audio = true, FunctionCalling = true, ContextLength = 1050000, MaxOutputTokens = 128000, ReasoningEfforts = "low,medium,high,xhigh,max", InputPrice = 55.2, OutputPrice = 276, CachedInputPrice = 2.76, CacheCreationPrice = 69)]
[AiClientModel("gpt-6.2-astra", "GPT-6.2 Astra", Code = "OpenAI", Thinking = true, Vision = true, FunctionCalling = true, ContextLength = 1050000, MaxOutputTokens = 128000, ReasoningEfforts = "low,medium,high,xhigh,max", InputPrice = 55.2, OutputPrice = 276, CachedInputPrice = 2.76, CacheCreationPrice = 69)]
[AiClientModel("gpt-6.2-sol", "GPT-6.2 Sol", Code = "OpenAI", Thinking = true, Vision = true, FunctionCalling = true, ContextLength = 1050000, MaxOutputTokens = 128000, ReasoningEfforts = "low,medium,high,xhigh,max", InputPrice = 13.8, OutputPrice = 69, CachedInputPrice = 0.69, CacheCreationPrice = 17.25)]
[AiClientModel("gpt-6-astra", "GPT-6 Astra", Code = "OpenAI", Thinking = true, Vision = true, FunctionCalling = true, ContextLength = 1050000, MaxOutputTokens = 128000, ReasoningEfforts = "low,medium,high,xhigh,max", InputPrice = 69, OutputPrice = 345, CachedInputPrice = 6.9, CacheCreationPrice = 86.25)]
[AiClientModel("gpt-6.1-sol", "GPT-6.1 Sol", Code = "OpenAI", Thinking = true, Vision = true, FunctionCalling = true, ContextLength = 1050000, MaxOutputTokens = 128000, ReasoningEfforts = "low,medium,high,xhigh,max", InputPrice = 13.8, OutputPrice = 69, CachedInputPrice = 0.69, CacheCreationPrice = 17.25)]
[AiClientModel("gpt-6.1-terra", "GPT-6.1 Terra", Code = "OpenAI", Thinking = true, Vision = true, FunctionCalling = true, ContextLength = 1050000, MaxOutputTokens = 128000, ReasoningEfforts = "none,low,medium,high,xhigh,max", InputPrice = 6.9, OutputPrice = 34.5, CachedInputPrice = 0.345, CacheCreationPrice = 8.625)]
[AiClientModel("gpt-6-luna", "GPT-6 Luna", Code = "OpenAI", Thinking = true, Vision = true, FunctionCalling = true, ContextLength = 1050000, MaxOutputTokens = 128000, ReasoningEfforts = "none,low,medium,high,xhigh,max", InputPrice = 0.69, OutputPrice = 3.45, CachedInputPrice = 0.069, CacheCreationPrice = 0.8625)]
[AiClientModel("gpt-5.6", "GPT-5.6", Code = "OpenAI", Thinking = true, Vision = true, FunctionCalling = true, ContextLength = 1050000, MaxOutputTokens = 128000, ReasoningEfforts = "none,low,medium,high,xhigh,max", InputPrice = 34.5, OutputPrice = 207, CachedInputPrice = 3.45, CacheCreationPrice = 43.125)]
[AiClientModel("gpt-5.5", "GPT-5.5", Code = "OpenAI", Vision = true, FunctionCalling = true, ContextLength = 1050000, MaxOutputTokens = 128000, InputPrice = 34.5, OutputPrice = 207, CachedInputPrice = 3.45)]
[AiClientModel("gpt-5.4", "GPT-5.4", Code = "OpenAI", Vision = true, FunctionCalling = true, ContextLength = 1050000, MaxOutputTokens = 128000, InputPrice = 17.25, OutputPrice = 103.5, CachedInputPrice = 1.725)]
[AiClientModel("gpt-5.4-mini", "GPT-5.4 Mini", Code = "OpenAI", Vision = true, FunctionCalling = true, ContextLength = 400000, MaxOutputTokens = 128000, InputPrice = 5.175, OutputPrice = 31.05, CachedInputPrice = 0.5175)]
// 图像代表（历史 GPT-4.x/o4-mini 由模型元数据表承载，o4-mini 已于 2026-10-23 关停）
[AiClientModel("dall-e-3", "DALL·E 3", Code = "OpenAI", ImageGeneration = true, FunctionCalling = false, InputPrice = 0.276)]
public partial class OpenAIChatClient : OpenAIClientBase,
    IImageClient, IVideoClient, ISpeechClient, ITranscriptionClient, IEmbeddingClient
{
    #region 属性
    /// <inheritdoc/>
    public override String Name { get; set; } = "OpenAI";

    /// <summary>默认语音合成模型。OpenAI 已公告 tts-1/tts-1-hd/gpt-4o-mini-tts 于 2027-01-06 停用，替代的 gpt-realtime-2.1-mini 走 Realtime API</summary>
    /// <remarks>兼容服务商如需沿用 /v1/audio/speech 的模型（如 tts-1），请在 SpeechRequest.Model 或 AiClientOptions.Model 中显式指定</remarks>
    public virtual String DefaultSpeechModel => "gpt-realtime-2.1-mini";
    #endregion

    #region 构造
    /// <param name="options">连接选项（Endpoint、ApiKey、Model 等）</param>
    public OpenAIChatClient(AiClientOptions options) : base(options) { }

    /// <summary>以 API 密钥和可选模型快速创建 OpenAI 兼容客户端</summary>
    /// <param name="apiKey">API 密钥</param>
    /// <param name="model">默认模型编码，为空时由每次请求指定</param>
    /// <param name="endpoint">API 地址覆盖；为空时使用内置默认地址</param>
    public OpenAIChatClient(String apiKey, String? model = null, String? endpoint = null)
        : this(new AiClientOptions { ApiKey = apiKey, Model = model, Endpoint = endpoint }) { }
    #endregion

    #region 文生图
    /// <summary>文生图。按 DALL·E 3 / OpenAI 兼容格式调用 /v1/images/generations 生成图像</summary>
    /// <param name="request">图像生成请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>图像生成响应，失败时返回 null</returns>
    public virtual async Task<ImageGenerationResponse?> TextToImageAsync(ImageGenerationRequest request, CancellationToken cancellationToken = default)
    {
        // A-73：CombineApiUrl 自动去重 endpoint 末尾版本段，避免 .../v1/v1/images/generations
        var url = CombineApiUrl(_options.GetEndpoint(DefaultEndpoint), "/v1/images/generations");

        var json = await PostAsync(url, request, null, _options, cancellationToken).ConfigureAwait(false);
        return ParseImageGenerationResponse(json);
    }

    /// <summary>解析图像生成响应 JSON</summary>
    /// <param name="json">响应 JSON 字符串</param>
    /// <returns>解析后的响应对象，解析失败时返回 null</returns>
    protected virtual ImageGenerationResponse? ParseImageGenerationResponse(String json)
    {
        var dic = JsonParser.Decode(json);
        if (dic == null) return null;

        var resp = new ImageGenerationResponse
        {
            Created = dic["created"].ToLong().ToDateTime(),
        };

        if (dic["data"] is IList<Object> dataList)
        {
            var items = new List<ImageData>(dataList.Count);
            foreach (var item in dataList)
            {
                if (item is not IDictionary<String, Object> d) continue;
                items.Add(new ImageData
                {
                    Url = d["url"] as String,
                    B64Json = d["b64_json"] as String,
                    RevisedPrompt = d["revised_prompt"] as String,
                    RaiFilteredReason = d["rai_filtered_reason"] as String,
                });
            }
            resp.Data = [.. items];
        }

        return resp;
    }
    #endregion

    #region 语音合成（TTS）
    /// <summary>语音合成（TTS）。按模型自动路由：实时模型（含 -realtime）走 Realtime API WebSocket，其余走 /v1/audio/speech</summary>
    /// <remarks>
    /// OpenAI 已公告 tts-1/tts-1-hd/gpt-4o-mini-tts 于 2027-01-06 停用，替代模型 gpt-realtime-2.1-mini 仅提供 Realtime API。
    /// Realtime 输出 PCM16 24kHz 单声道：请求 pcm 时原样返回，其余格式包装为 WAV（无法在库内转码）。
    /// </remarks>
    /// <param name="request">语音合成请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>音频字节流（Realtime 默认 WAV，其余格式由 request.ResponseFormat 决定）</returns>
    public virtual async Task<Byte[]> SpeechAsync(SpeechRequest request, CancellationToken cancellationToken = default)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));
        if (String.IsNullOrWhiteSpace(request.Input)) throw new ArgumentException(L.T("Text to synthesize cannot be empty"), nameof(request));

        var model = ResolveSpeechModel(request.Model);
        request.Model = model;
        if (IsRealtimeSpeechModel(model)) return await RealtimeSpeechAsync(request, cancellationToken).ConfigureAwait(false);

        // 非流式合成必须返回音频二进制；即使调用方误填 stream_format，也不能让服务端改回 SSE 事件流
        request.StreamFormat = null;

        // A-73：CombineApiUrl 自动去重 endpoint 末尾版本段（原手动判 /v1 逻辑收敛于此）
        var url = CombineApiUrl(_options.GetEndpoint(DefaultEndpoint), "/v1/audio/speech");

        return await PostBinaryAsync(url, request, null, _options, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>语音合成（TTS）。按模型自动路由，返回音频字节流</summary>
    /// <param name="input">要合成的文本内容</param>
    /// <param name="voice">音色名称。Realtime 可用 alloy/ash/ballad/coral/echo/sage/shimmer/verse/marin/cedar</param>
    /// <param name="model">TTS 模型编码。为空时依次取 AiClientOptions.Model 与 <see cref="DefaultSpeechModel"/></param>
    /// <param name="responseFormat">音频格式。Realtime 仅支持 pcm/wav（默认 WAV），其余服务商支持 mp3/wav/opus/flac/pcm</param>
    /// <param name="speed">语速倍率。0.25~4.0，默认 1.0。Realtime 模型不支持</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>音频字节流</returns>
    public virtual Task<Byte[]> SpeechAsync(String input, String voice, String? model = null, String? responseFormat = null, Double? speed = null, CancellationToken cancellationToken = default)
        => SpeechAsync(new SpeechRequest { Input = input, Voice = voice, Model = model, ResponseFormat = responseFormat, Speed = speed }, cancellationToken);

    /// <summary>流式语音合成。Realtime 模型逐段返回 PCM16 24kHz 单声道，其余模型按 SSE 返回音频分片</summary>
    /// <remarks>
    /// Realtime 模型（如 gpt-realtime-2.1-mini）通过 wss://api.openai.com/v1/realtime 实时推送 base64 PCM 分片。
    /// 非 Realtime 模型走 /v1/audio/speech 的 SSE 流：请求 stream_format=sse，响应事件 speech.audio.delta 携带
    /// base64 音频分片，speech.audio.done 表示结束。
    /// </remarks>
    /// <param name="request">语音合成请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>逐段返回音频分片</returns>
    public virtual IAsyncEnumerable<Byte[]> SpeechStreamAsync(SpeechRequest request, CancellationToken cancellationToken = default)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));
        if (String.IsNullOrWhiteSpace(request.Input)) throw new ArgumentException(L.T("Text to synthesize cannot be empty"), nameof(request));

        var model = ResolveSpeechModel(request.Model);
        request.Model = model;
        if (IsRealtimeSpeechModel(model)) return RealtimeSpeechStreamAsync(request, model, cancellationToken);

        request.StreamFormat = "sse";
        return SpeechSseStreamAsync(request, cancellationToken);
    }

    /// <summary>通过 /v1/audio/speech 的 SSE 事件流读取音频分片</summary>
    /// <param name="request">语音合成请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>音频分片序列</returns>
    private async IAsyncEnumerable<Byte[]> SpeechSseStreamAsync(SpeechRequest request, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var url = CombineApiUrl(_options.GetEndpoint(DefaultEndpoint), "/v1/audio/speech");

        using var httpResponse = await PostStreamAsync(url, request, null, _options, cancellationToken).ConfigureAwait(false);
        using var stream = await httpResponse.Content.ReadAsStreamAsync().ConfigureAwait(false);

        await foreach (var sse in SseReader.ReadAsync(stream, cancellationToken).ConfigureAwait(false))
        {
            var data = sse.Data.Trim();
            if (data.Length == 0) continue;
            if (data == "[DONE]") break;

            var dic = JsonParser.Decode(data);
            if (dic == null) continue;

            // speech.audio.delta：{"type":"speech.audio.delta","audio":"<base64>"}
            var audio = dic["audio"] as String ?? dic["delta"] as String;
            if (!audio.IsNullOrEmpty())
                yield return Convert.FromBase64String(audio!);

            if (sse.Event == "speech.audio.done" || dic["type"] as String == "speech.audio.done") break;
        }
    }

    /// <summary>判断指定模型是否支持流式语音合成。Realtime 走 WebSocket，其余模型走 /v1/audio/speech 的 SSE 事件流</summary>
    /// <param name="modelId">要判断的模型编码或 null（将使用当前客户端默认模型）</param>
    /// <returns>均返回 true，具体路由由模型名称决定</returns>
    public virtual Boolean SupportsSpeechStreaming(String? modelId) => !ResolveSpeechModel(modelId).IsNullOrEmpty();

    /// <summary>解析语音合成模型：请求指定 → 客户端默认模型 → <see cref="DefaultSpeechModel"/></summary>
    /// <param name="modelId">请求中的模型编码，可为空</param>
    /// <returns>最终使用的模型编码</returns>
    protected virtual String ResolveSpeechModel(String? modelId)
    {
        if (!modelId.IsNullOrEmpty()) return modelId!;
        if (!_options.Model.IsNullOrEmpty()) return _options.Model!;
        return DefaultSpeechModel;
    }
    #endregion

    #region 文生视频
    /// <summary>提交视频生成任务。返回任务编号用于后续轮询</summary>
    /// <param name="request">视频生成请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>任务提交响应，含 TaskId</returns>
    public virtual async Task<VideoTaskSubmitResponse> SubmitVideoGenerationAsync(VideoGenerationRequest request, CancellationToken cancellationToken = default)
    {
        var url = CombineApiUrl(_options.GetEndpoint(DefaultEndpoint), "/v1/video/generations");

        var json = await PostAsync(url, request, null, _options, cancellationToken).ConfigureAwait(false);
        return ParseVideoTaskSubmitResponse(json);
    }

    /// <summary>查询视频生成任务状态</summary>
    /// <param name="taskId">任务编号</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>任务状态响应</returns>
    public virtual async Task<VideoTaskStatusResponse> GetVideoTaskAsync(String taskId, CancellationToken cancellationToken = default)
    {
        var url = CombineApiUrl(_options.GetEndpoint(DefaultEndpoint), $"/v1/video/generations/{taskId}");

        var json = await GetAsync(url, null, _options, cancellationToken).ConfigureAwait(false);
        return ParseVideoTaskStatusResponse(json);
    }

    /// <summary>解析视频任务提交响应</summary>
    /// <param name="json">响应 JSON</param>
    /// <returns>解析后的提交响应</returns>
    protected virtual VideoTaskSubmitResponse ParseVideoTaskSubmitResponse(String json)
    {
        var dic = JsonParser.Decode(json);
        if (dic == null) return new VideoTaskSubmitResponse();

        var resp = new VideoTaskSubmitResponse
        {
            TaskId = dic["id"] as String ?? dic["task_id"] as String,
            RequestId = dic["request_id"] as String,
            Status = dic["status"] as String,
        };
        VideoResponseMetadata.Apply(dic, resp);
        return resp;
    }

    /// <summary>解析视频任务状态响应</summary>
    /// <param name="json">响应 JSON</param>
    /// <returns>解析后的状态响应</returns>
    protected virtual VideoTaskStatusResponse ParseVideoTaskStatusResponse(String json)
    {
        var dic = JsonParser.Decode(json);
        if (dic == null) return new VideoTaskStatusResponse();

        var resp = new VideoTaskStatusResponse
        {
            TaskId = dic["id"] as String ?? dic["task_id"] as String,
            RequestId = dic["request_id"] as String,
            Status = dic["status"] as String,
        };

        // OpenAI 格式：generation.url
        if (dic["generation"] is IDictionary<String, Object> gen && gen["url"] is String genUrl)
            resp.VideoUrls = [genUrl];

        // 通用格式：video_url / video_urls
        if (dic["video_url"] is String videoUrl)
            resp.VideoUrls = [videoUrl];
        else if (dic["video_urls"] is IList<Object> urls)
            resp.VideoUrls = urls.Select(u => u?.ToString() ?? "").Where(u => u.Length > 0).ToArray();

        resp.ErrorCode = dic["error_code"] as String ?? dic["code"] as String;
        resp.ErrorMessage = dic["error_message"] as String ?? dic["message"] as String;
        VideoResponseMetadata.Apply(dic, resp);
        if (resp.VideoCount == null && resp.VideoUrls is { Length: > 0 } videoUrls) resp.VideoCount = videoUrls.Length;

        return resp;
    }
    #endregion

}
