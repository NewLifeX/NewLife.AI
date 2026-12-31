using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using NewLife.AI.Models;
using NewLife.Remoting;
using NewLife.Serialization;

namespace NewLife.AI.Clients.OpenAI;

/// <summary>OpenAI 协议基础客户端。提供 OpenAI Chat Completions 协议通用的聊天与模型列表能力</summary>
/// <remarks>
/// 负责 OpenAI 兼容协议的核心通信逻辑：SSE 流式解析、请求构建、响应解析、Bearer 认证和模型列表查询。
/// 仅包含聊天与模型列表能力；多模态能力（图像/视频/语音/嵌入）由子类 <see cref="OpenAIChatClient"/> 按需扩展。
/// 大部分 OpenAI 兼容服务商（AzureAI、DeepSeek 等）可直接继承此类而不依赖多模态方法。
/// </remarks>
public class OpenAIClientBase : AiClientBase, IModelListClient
{
    #region 属性
    /// <summary>对话完成路径。默认 /v1/chat/completions，部分服务商需要调整</summary>
    public override String ChatPath { get; set; } = "/v1/chat/completions";

    /// <summary>默认 Json 序列化选项（蛇形命名 + 忽略 null）</summary>
    public static readonly JsonOptions DefaultJsonOptions = new()
    {
        PropertyNaming = PropertyNaming.SnakeCaseLower,
        IgnoreNullValues = true,
    };
    #endregion

    #region 构造
    /// <param name="options">连接选项（Endpoint、ApiKey、Model 等）</param>
    public OpenAIClientBase(AiClientOptions options) : base(options) => JsonOptions = DefaultJsonOptions;

    /// <summary>以 API 密钥和可选模型快速创建 OpenAI 兼容客户端</summary>
    /// <param name="apiKey">API 密钥</param>
    /// <param name="model">默认模型编码，为空时由每次请求指定</param>
    /// <param name="endpoint">API 地址覆盖；为空时使用内置默认地址</param>
    public OpenAIClientBase(String apiKey, String? model = null, String? endpoint = null)
        : this(new AiClientOptions { ApiKey = apiKey, Model = model, Endpoint = endpoint }) { }
    #endregion

    #region IChatClient
    /// <summary>非流式对话（OpenAI Chat Completions）。子类完成请求补救时重试一次</summary>
    /// <param name="request">对话请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>完整的对话响应</returns>
    protected override async Task<IChatResponse> ChatAsync(IChatRequest request, CancellationToken cancellationToken = default)
    {
        var url = BuildUrl(request);
        var body = BuildRequest(request);

        String json;
        try
        {
            json = await PostAsync(url, body, request, _options, cancellationToken).ConfigureAwait(false);
        }
        catch (ApiException ex) when (TryRecoverRequest(body, ex))
        {
            Log.Warn("[{0}] Request recovered by removing unsupported parameter; retry once: {1}", Name, ex.Message);
            json = await PostAsync(url, body, request, _options, cancellationToken).ConfigureAwait(false);
        }

        return ParseResponse(json, request);
    }

    /// <summary>流式对话（OpenAI SSE 格式）。子类完成请求补救时重试一次</summary>
    /// <param name="request">对话请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>流式响应块序列</returns>
    protected override async IAsyncEnumerable<IChatResponse> ChatStreamAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var url = BuildUrl(request);
        var body = BuildRequest(request);

        HttpResponseMessage httpResponse;
        try
        {
            httpResponse = await PostStreamAsync(url, body, request, _options, cancellationToken).ConfigureAwait(false);
        }
        catch (ApiException ex) when (TryRecoverRequest(body, ex))
        {
            Log.Warn("[{0}] Request recovered by removing unsupported parameter; retry once: {1}", Name, ex.Message);
            httpResponse = await PostStreamAsync(url, body, request, _options, cancellationToken).ConfigureAwait(false);
        }

        using var resp = httpResponse;
        using var stream = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false);

        await foreach (var sse in SseReader.ReadAsync(stream, cancellationToken).ConfigureAwait(false))
        {
            var data = sse.Data.Trim();
            if (data == "[DONE]") break;
            if (data.Length == 0) continue;

            // 流式错误：部分服务商在 data 中返回 {"error":{...}} 而非正常 chunk，识别后抛出而非静默吞掉
            EnsureNoStreamError(data, Name);

            IChatResponse? chunk = null;
            try { chunk = ParseChunk(data, request, sse.Event); }
            catch (Exception ex) { LogParseChunkError(data, ex); }
            if (chunk != null)
                yield return chunk;
        }
    }
    #endregion

    #region 模型列表
    /// <summary>构建模型列表请求地址。默认 OpenAI 兼容 /v1/models；Azure 等端点形态不同的服务商可覆盖</summary>
    protected virtual String BuildModelListUrl() => BuildApiUrl("/v1/models");

    /// <summary>获取该服务商当前可用的模型列表</summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>模型列表，服务不可用时返回 null</returns>
    public virtual async Task<ModelListResponse?> ListModelsAsync(CancellationToken cancellationToken = default)
    {
        var url = BuildModelListUrl();

        var json = await TryGetAsync(url, _options, cancellationToken).ConfigureAwait(false);
        if (json == null) return null;

        var dic = JsonParser.Decode(json);
        if (dic == null) return null;

        var response = new ModelListResponse
        {
            Object = dic["object"] as String,
        };

        if (dic["data"] is IList<Object> dataList)
        {
            var items = new List<ModelInfo>();
            foreach (var item in dataList)
            {
                if (item is not IDictionary<String, Object> d) continue;
                items.Add(new ModelInfo
                {
                    Id = d["id"] as String,
                    Name = d["name"] as String,
                    Object = d["object"] as String,
                    Created = d["created"].ToLong().ToDateTime(),
                    OwnedBy = d["owned_by"] as String,
                    ContextLength = d.TryGetValue("context_length", out var cl) ? cl.ToInt() : 0,
                    SupportThinking = d.TryGetValue("support_thinking", out var st) && st.ToBoolean(),
                    SupportFunction = d.TryGetValue("support_function", out var sfc) && sfc.ToBoolean(),
                    SupportVision = d.TryGetValue("support_vision", out var sv) && sv.ToBoolean(),
                    SupportAudio = d.TryGetValue("support_audio", out var sa) && sa.ToBoolean(),
                    SupportSpeech = d.TryGetValue("support_speech", out var sp) && sp.ToBoolean(),
                    SupportImage = d.TryGetValue("support_image", out var sig) && sig.ToBoolean(),
                    SupportVideo = d.TryGetValue("support_video", out var svg) && svg.ToBoolean(),
                    SupportEmbedding = d.TryGetValue("support_embedding", out var se) && se.ToBoolean(),
                    SupportRerank = d.TryGetValue("support_rerank", out var sr) && sr.ToBoolean(),
                    PricingMode = d.TryGetValue("pricing_mode", out var pm) ? pm as String : null,
                    InputPrice = d.TryGetValue("input_price", out var inp) ? inp.ToDecimal() : 0,
                    OutputPrice = d.TryGetValue("output_price", out var outp) ? outp.ToDecimal() : 0,
                    CachedInputPrice = d.TryGetValue("cached_input_price", out var cip) ? cip.ToDecimal() : 0,
                    CacheCreationInputPrice = d.TryGetValue("cache_creation_input_price", out var ccp) ? ccp.ToDecimal() : 0,
                    UnitPrice = d.TryGetValue("unit_price", out var up) ? up.ToDecimal() : 0,
                    Unit = d.TryGetValue("unit", out var u) ? u as String : null,
                });
            }
            response.Data = [.. items];
        }

        return response;
    }
    #endregion

    #region 辅助
    /// <summary>构建请求地址。子类可重写此方法根据请求参数动态调整路径</summary>
    /// <param name="request">对话请求</param>
    /// <returns>完整请求 URL</returns>
    protected override String BuildUrl(IChatRequest request) => BuildApiUrl(ChatPath);

    /// <summary>构建请求体。返回符合 OpenAI 格式的协议请求对象</summary>
    /// <param name="request">请求对象</param>
    /// <returns>ChatCompletionRequest 实例</returns>
    protected override Object BuildRequest(IChatRequest request) => request is ChatCompletionRequest cr ? cr : ChatCompletionRequest.FromChatRequest(request);

    /// <summary>判断是否为服务商拒绝请求参数的错误，命中时从请求体剔除该参数以便重试</summary>
    /// <remarks>默认不处理。子类可针对服务商/网关的特殊行为重写，返回 true 后调用方会重试一次</remarks>
    /// <param name="body">已构建的请求体</param>
    /// <param name="ex">服务商返回的异常</param>
    /// <returns>已调整请求体且可以安全重试时返回 true</returns>
    protected virtual Boolean TryRecoverRequest(Object body, ApiException ex) => false;

    /// <summary>解析响应 JSON</summary>
    /// <param name="json">JSON 字符串</param>
    /// <param name="request">请求对象</param>
    /// <returns>解析后的响应对象</returns>
    protected override IChatResponse ParseResponse(String json, IChatRequest request)
    {
        var resp = json.ToJsonEntity<ChatCompletionResponse>(JsonOptions) ?? new ChatCompletionResponse();
        resp.Model ??= request.Model;
        if (resp is IChatResponse rs && rs.Object.IsNullOrEmpty()) rs.Object = "chat.completion";
        return resp;
    }

    /// <summary>解析消息对象</summary>
    /// <param name="dic">字典</param>
    /// <returns>解析后的消息对象</returns>
    protected virtual ChatMessage? ParseChatMessage(IDictionary<String, Object>? dic)
    {
        if (dic == null) return null;

        var msg = new ChatMessage
        {
            Role = dic["role"] as String ?? "",
            Content = dic["content"],
            ReasoningContent = dic["reasoning_content"] as String ?? dic["reasoning"] as String,
            Annotations = dic["annotations"] as IList<Object>,
            ServerToolCalls = dic.TryGetValue("server_tool_calls", out var stc) ? stc : null,
        };

        if (dic["tool_calls"] is IList<Object> tcList)
        {
            var toolCalls = new List<ToolCall>();
            foreach (var tcItem in tcList)
            {
                if (tcItem is not IDictionary<String, Object> tcDic) continue;

                var tc = new ToolCall
                {
                    Index = tcDic["index"] is Object idxVal ? idxVal.ToInt() : null,
                    Id = tcDic["id"] as String ?? "",
                    Type = tcDic["type"] as String ?? "function",
                };

                if (tcDic["function"] is IDictionary<String, Object> fnDic)
                {
                    tc.Function = new FunctionCall
                    {
                        Name = fnDic["name"] as String ?? "",
                        Arguments = fnDic["arguments"] as String,
                    };
                }

                toolCalls.Add(tc);
            }
            msg.ToolCalls = toolCalls;
        }

        OnParseChatMessage(msg, dic);
        return msg;
    }

    /// <summary>消息解析扩展点。子类可重写此方法处理自定义响应字段</summary>
    /// <param name="msg">已完成基础解析的消息对象</param>
    /// <param name="dic">原始 JSON 字典，可读取额外字段</param>
    protected virtual void OnParseChatMessage(ChatMessage msg, IDictionary<String, Object> dic) { }

    /// <summary>设置请求头。Bearer Token + OpenAI-Organization</summary>
    /// <param name="request">HTTP 请求</param>
    /// <param name="chatRequest">对话请求，可为 null</param>
    /// <param name="options">连接选项</param>
    protected override void SetHeaders(HttpRequestMessage request, IChatRequest? chatRequest, AiClientOptions options)
    {
        if (!String.IsNullOrEmpty(options.ApiKey))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);

        if (!String.IsNullOrEmpty(options.Organization))
            request.Headers.Add("OpenAI-Organization", options.Organization);
    }

    /// <summary>将 AIContent 集合转换为 OpenAI 格式的 content 字段</summary>
    /// <param name="contents">AIContent 列表</param>
    /// <returns>字符串（单一文本）或内容数组（多模态）</returns>
    protected static Object BuildContent(IList<AIContent> contents) => ChatCompletionRequest.BuildContent(contents);

    /// <summary>根据模型 ID 命名规律推断模型能力。子类可重写以实现服务商特定的推断逻辑</summary>
    /// <remarks>
    /// 分层语义：非对话模型（embed/rerank/tts/transcribe/whisper）复用基类 <see cref="AiClientBase.InferNonChatCapabilities"/>
    /// 分词词形匹配（embed/embedding、rerank/reranker 等），命中直接返回带服务商层价的能力；
    /// 再匹配全局模型家族规则（qwen/deepseek/hunyuan/glm/gpt/doubao/minimax/kimi 等，跨服务商共享）——
    /// 家族只承载特性（思考/工具/视觉/上下文/efforts），命中后由 <see cref="ProbeProviderPricing"/> 服务商层通用价格探测补充
    /// （不直接 return，否则价格探测不可达）；均未命中再走通用启发式。任何 OpenAI 兼容服务商
    /// （腾讯/火山/硅基流动等）托管家族模型时自动获得正确能力推断，无需各自实现。
    /// 平台专属价格由 <see cref="AiClientModelAttribute"/> 精确注册（描述符优先）与部署侧模型元数据表覆盖。
    /// </remarks>
    /// <param name="modelId">模型标识</param>
    /// <returns>推断出的能力信息，无法推断时返回 null</returns>
    public override AiProviderCapabilities? InferModelCapabilities(String? modelId)
    {
        if (modelId.IsNullOrEmpty()) return null;

        // 非对话模型（服务商层价格探测，先于家族）：复用基类分词词形匹配，命中带服务商层价
        var nc = InferNonChatCapabilities(modelId,
            new AiModelPricing(InputPrice: 0.5m),   // 嵌入
            new AiModelPricing(InputPrice: 1m),     // 重排序
            new AiModelPricing(InputPrice: 0.2m),   // 语音合成
            new AiModelPricing(InputPrice: 0.2m));  // 语音识别
        if (nc != null) return nc;

        // 家族规则：只承载特性（思考/工具/视觉/上下文/efforts），价格由服务商层通用探测补充——
        // 不在此直接 return（否则下方 ProbeProviderPricing 不可达）
        var familyCaps = ModelFamilyRegistry.Match(modelId);
        if (familyCaps != null)
            return familyCaps with { Pricing = ProbeProviderPricing(modelId) };

        var thinking = false;
        var funcCall = true;
        var vision = false;
        var audio = false;
        var speech = false;
        var imageGen = false;
        var videoGen = false;
        var contextLength = 0;

        // 视觉能力：分词词形 vision / vl（qwen3-vl-plus 等）
        if (MatchModelWord(modelId, "vision", "vl"))
            vision = true;

        // 思考/推理能力：分词词形 reasoner / thinking
        if (MatchModelWord(modelId, "reasoner", "thinking"))
            thinking = true;

        // 高端系列（max/plus）通常支持思考
        if (MatchModelWord(modelId, "max", "plus"))
            thinking = true;

        // 文生图
        if (modelId.StartsWith("dall-e", StringComparison.OrdinalIgnoreCase) ||
            modelId.Contains("image-gen", StringComparison.OrdinalIgnoreCase))
        {
            imageGen = true;
            funcCall = false;
        }

        // 音频能力：gpt-4o-audio 系列（既能语音识别输入，也能语音合成输出）
        if (MatchModelWord(modelId, "audio"))
        {
            audio = true;
            speech = true;
        }

        // 文生视频：Sora 系列
        if (modelId.StartsWith("sora", StringComparison.OrdinalIgnoreCase))
        {
            videoGen = true;
            funcCall = false;
        }

        // === 上下文长度 ===
        // Claude 系列：200K
        if (modelId.StartsWith("claude", StringComparison.OrdinalIgnoreCase))
            contextLength = 200_000;
        // DeepSeek V4 系列：1M（家族已接管，此处为未注册服务商托管时的兜底）
        else if (modelId.StartsWith("deepseek-v4", StringComparison.OrdinalIgnoreCase))
            contextLength = 1_048_576;
        // DeepSeek 旧系列：64K
        else if (modelId.StartsWith("deepseek", StringComparison.OrdinalIgnoreCase))
            contextLength = 65_536;

        // === 推理强度 ===
        String? reasoningEfforts = null;
        if (thinking)
            reasoningEfforts = "high";

        // === 价格推断（服务商层通用探测）===
        return new AiProviderCapabilities(thinking, funcCall, vision, audio, speech, imageGen, videoGen, false, false, contextLength, reasoningEfforts, ProbeProviderPricing(modelId));
    }

    /// <summary>服务商层通用价格探测（元/百万Token，汇率 6.9）。对 OpenAI gpt/o 系、Claude、DeepSeek 等
    /// 未在 [AiClientModel]/模型元数据表注册的历史/新版本模型，按命名规律给出服务商层行业典型价兜底。
    /// 平台专属价由 [AiClientModel] 精确注册（描述符优先）与部署侧模型元数据表（ModelData/*.json）覆盖</summary>
    /// <param name="modelId">模型标识</param>
    /// <returns>探测到的价格，无法识别返回 null</returns>
    private static AiModelPricing? ProbeProviderPricing(String modelId)
    {
        // OpenAI gpt 系列
        if (modelId.StartsWith("gpt-4.1-mini", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(2.76m, 11.04m, 0.69m, 0);
        else if (modelId.StartsWith("gpt-4.1", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(13.8m, 55.2m, 3.45m, 0);
        else if (modelId.StartsWith("gpt-4o-mini", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(1.035m, 4.14m, 0.518m, 0);
        else if (modelId.StartsWith("gpt-4o", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(17.25m, 69m, 8.625m, 0);
        else if (modelId.StartsWith("gpt-4-turbo", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(72m, 216m, 36m, 0);
        else if (modelId.StartsWith("gpt-4", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(216m, 432m, 0, 0);
        else if (modelId.StartsWith("gpt-3.5", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(3.6m, 10.8m, 1.8m, 0);
        else if (modelId.StartsWith("gpt-5.6-terra", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(13.8m, 82.8m, 1.38m, 17.25m);
        else if (modelId.StartsWith("gpt-5.6-luna", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(1.38m, 8.28m, 0.138m, 1.725m);
        else if (modelId.StartsWith("gpt-5.6", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(34.5m, 207m, 3.45m, 43.125m);
        else if (modelId.StartsWith("gpt-5.5-pro", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(207m, 1242m, 0, 0);
        else if (modelId.StartsWith("gpt-5.5", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(34.5m, 207m, 3.45m, 0);
        else if (modelId.StartsWith("gpt-5.4-pro", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(207m, 1242m, 0, 0);
        else if (modelId.StartsWith("gpt-5.4-mini", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(5.175m, 31.05m, 0.5175m, 0);
        else if (modelId.StartsWith("gpt-5.4-nano", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(1.38m, 8.625m, 0.138m, 0);
        else if (modelId.StartsWith("gpt-5.4", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(17.25m, 103.5m, 1.725m, 0);
        else if (modelId.StartsWith("gpt-5.2-pro", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(144.9m, 1159.2m, 0, 0);
        else if (modelId.StartsWith("gpt-5.2", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(12.075m, 96.6m, 1.2075m, 0);
        else if (modelId.StartsWith("gpt-5.1", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(8.625m, 69m, 0.8625m, 0);
        else if (modelId.StartsWith("gpt-5-pro", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(103.5m, 828m, 0, 0);
        else if (modelId.StartsWith("gpt-5-mini", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(1.725m, 13.8m, 0.1725m, 0);
        else if (modelId.StartsWith("gpt-5-nano", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(0.345m, 2.76m, 0.0345m, 0);
        else if (modelId.StartsWith("gpt-5", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(8.625m, 69m, 0.8625m, 0);
        // GPT-6 系列（2026-12 短上下文标准价：6.3/6.2 Astra 8/40、6.2 Sol 2/10、Astra 10/50、6.1 Sol 2/10、6.1 Terra 1/5、Luna 0.1/0.5 USD，×6.9）
        else if (modelId.StartsWith("gpt-6.3-astra", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(55.2m, 276m, 2.76m, 69m);
        else if (modelId.StartsWith("gpt-6.2-astra", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(55.2m, 276m, 2.76m, 69m);
        else if (modelId.StartsWith("gpt-6.2-sol", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(13.8m, 69m, 0.69m, 17.25m);
        else if (modelId.StartsWith("gpt-6-astra", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(69m, 345m, 6.9m, 86.25m);
        else if (modelId.StartsWith("gpt-6.1-sol", StringComparison.OrdinalIgnoreCase) ||
                 modelId.StartsWith("gpt-6-sol", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(13.8m, 69m, 0.69m, 17.25m);
        else if (modelId.StartsWith("gpt-6.1-terra", StringComparison.OrdinalIgnoreCase) ||
                 modelId.StartsWith("gpt-6-terra", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(6.9m, 34.5m, 0.345m, 8.625m);
        else if (modelId.StartsWith("gpt-6-luna", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(0.69m, 3.45m, 0.069m, 0.8625m);
        // o 系列推理
        else if (modelId.StartsWith("o4-mini", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(7.59m, 30.36m, 1.898m, 0);
        else if (modelId.StartsWith("o3-pro", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(138m, 552m, 0, 0);
        else if (modelId.StartsWith("o3-mini", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(7.59m, 30.36m, 3.795m, 0);
        else if (modelId.StartsWith("o3", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(13.8m, 55.2m, 3.45m, 0);
        else if (modelId.StartsWith("o1-pro", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(1035m, 4140m, 0, 0);
        else if (modelId.StartsWith("o1-mini", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(7.59m, 30.36m, 3.795m, 0);
        else if (modelId.StartsWith("o1", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(103.5m, 414m, 51.75m, 0);
        // Claude 系列（非 Bedrock）
        else if (modelId.StartsWith("claude-opus-5.5", StringComparison.OrdinalIgnoreCase) ||
                 modelId.StartsWith("claude-opus-5-5", StringComparison.OrdinalIgnoreCase) ||
                 modelId.StartsWith("claude-opus-5", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(27.6m, 138m, 1.38m, 34.5m);
        else if (modelId.StartsWith("claude-sonnet-5.5", StringComparison.OrdinalIgnoreCase) ||
                 modelId.StartsWith("claude-sonnet-5-5", StringComparison.OrdinalIgnoreCase) ||
                 modelId.StartsWith("claude-sonnet-5", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(13.8m, 69m, 0.69m, 17.25m);
        else if (modelId.StartsWith("claude-haiku-5.5", StringComparison.OrdinalIgnoreCase) ||
                 modelId.StartsWith("claude-haiku-5-5", StringComparison.OrdinalIgnoreCase) ||
                 modelId.StartsWith("claude-haiku-5", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(0.69m, 3.45m, 0.069m, 0.86m);
        else if (modelId.StartsWith("claude-fable", StringComparison.OrdinalIgnoreCase) ||
                 modelId.StartsWith("claude-mythos", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(55.2m, 276m, 1.38m, 69m);
        else if (modelId.StartsWith("claude-opus", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(34.5m, 172.5m, 3.45m, 0);
        else if (modelId.StartsWith("claude-sonnet", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(20.7m, 103.5m, 2.07m, 0);
        else if (modelId.StartsWith("claude-haiku", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(6.9m, 34.5m, 0.69m, 0);
        else if (modelId.StartsWith("claude", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(20.7m, 103.5m, 2.07m, 0);
        // DeepSeek 系列（V4.1 时代：Flash 高峰 2/8、缓存命中 0.04；空闲半价由部署侧时段档位处理）
        else if (modelId.StartsWith("deepseek-v4-flash", StringComparison.OrdinalIgnoreCase) ||
                 modelId.StartsWith("deepseek-v4.1-flash", StringComparison.OrdinalIgnoreCase) ||
                 modelId.StartsWith("deepseek-v4-1-flash", StringComparison.OrdinalIgnoreCase) ||
                 modelId.StartsWith("deepseek-flash", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(2m, 8m, 0.04m, 0);
        else if (modelId.StartsWith("deepseek-chat", StringComparison.OrdinalIgnoreCase) ||
                 modelId.StartsWith("deepseek-reasoner", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(1m, 2m, 0.02m, 1m);
        else if (modelId.StartsWith("deepseek-v4-pro", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(9m, 27m, 0.3m, 0);
        else if (modelId.StartsWith("deepseek", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(1m, 2m, 0.02m, 1m);
        // Qwen 新一代旗舰（百炼官方：qwen4-max 10/30/0.5/12.5，开源版 qwen4-35b-a3b 0.4/2.4/0.02/0.5）
        else if (modelId.StartsWith("qwen4-35b-a3b", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(0.4m, 2.4m, 0.02m, 0.5m);
        else if (modelId.StartsWith("qwen4-max", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(10m, 30m, 0.5m, 12.5m);
        // Kimi K3 系列（官方 13/68、缓存 1.3、写缓存 13）
        else if (modelId.StartsWith("kimi-k3.1-pro-highspeed", StringComparison.OrdinalIgnoreCase) ||
                 modelId.StartsWith("kimi-k3-1-pro-highspeed", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(26m, 136m, 1.3m, 26m);
        else if (modelId.StartsWith("kimi-k3.1-pro", StringComparison.OrdinalIgnoreCase) ||
                 modelId.StartsWith("kimi-k3-1-pro", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(13m, 68m, 1.3m, 13m);
        else if (modelId.StartsWith("kimi-k3.2-flash", StringComparison.OrdinalIgnoreCase) ||
                 modelId.StartsWith("kimi-k3-2-flash", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(2m, 8m, 0.04m, 2m);
        else if (modelId.StartsWith("kimi-k3", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(20m, 100m, 2m, 20m);
        // 智谱 GLM-5.4 / 5.3 系列（2026-12：5.4 与 5.3 同价 8/28、缓存 2）
        else if (modelId.StartsWith("glm-5.4", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(8m, 28m, 2m, 0);
        else if (modelId.StartsWith("glm-5.3-prime", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(19.32m, 60.72m, 3.864m, 0);
        else if (modelId.StartsWith("glm-5.3-flashx", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(2m, 7m, 0.57m, 0);
        else if (modelId.StartsWith("glm-5.3-flash", StringComparison.OrdinalIgnoreCase) ||
                 modelId.StartsWith("glm-5-3-flash", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(0.8m, 2.8m, 0.23m, 0);
        else if (modelId.StartsWith("glm-5.3", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(8m, 28m, 2m, 0);
        // 腾讯 Hy4 系列（限时五折延至 2027-03-31；Hy4 当前 3/9、缓存 0.15，目录价 6/18/0.3）
        else if (modelId.StartsWith("hy4-flash", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(0.5m, 2m, 0.02m, 0);
        else if (modelId.StartsWith("hy4", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(3m, 9m, 0.15m, 0);
        // 百度 ERNIE（ERNIE-Light-DT 8/28/0.8；ERNIE 5.5 Flash 2026-12 官方公告下调至 4 折：高峰 0.8/3.2、缓存 0.08，目录价 2/8/0.2）
        else if (modelId.StartsWith("ernie-light-dt", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(8m, 28m, 0.8m, 0);
        else if (modelId.StartsWith("ernie-5.5", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(0.8m, 3.2m, 0.08m, 0);
        // 字节豆包 Seed 系列（火山方舟；Seed Evolving 自 2026-12-16 起降价至 3/15、缓存 0.15）
        else if (modelId.StartsWith("doubao-seed-evolving", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(3m, 15m, 0.15m, 0);
        else if (modelId.StartsWith("doubao-seed-2.2", StringComparison.OrdinalIgnoreCase) ||
                 modelId.StartsWith("doubao-seed-2-2", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(3m, 15m, 0.15m, 0);
        else if (modelId.StartsWith("doubao-seed-2.1", StringComparison.OrdinalIgnoreCase) ||
                 modelId.StartsWith("doubao-seed-2-1", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(6m, 30m, 1.2m, 0);
        else if (modelId.StartsWith("doubao-seed-2.0", StringComparison.OrdinalIgnoreCase) ||
                 modelId.StartsWith("doubao-seed-2-0", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(3.2m, 16m, 0.64m, 0);
        else if (modelId.StartsWith("doubao-1.5-pro-32k", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(0.8m, 2m, 0.16m, 0);
        // 讯飞星火 X2.6（限时六折延至 2027-01-31 10:00，现价 0.9/3.6、缓存 0.08；目录价 1.5/6/0.14；小参数版仍免费）
        else if (modelId.StartsWith("spark-x2.6-4b", StringComparison.OrdinalIgnoreCase) ||
                 modelId.StartsWith("spark-x2.6-1.7b", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(0, 0, 0, 0);
        else if (modelId.StartsWith("spark-x2.6", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(0.9m, 3.6m, 0.08m, 0);
        // MiniMax M4 系列（2026-12：M4 5/20、Highspeed 10/40、缓存命中 0.3/0.6）
        else if (modelId.StartsWith("minimax-m4-highspeed", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(10m, 40m, 0.6m, 0);
        else if (modelId.StartsWith("minimax-m4", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(5m, 20m, 0.3m, 0);
        // MiniMax M3 系列（M3 的 >512K 输入档按 2 倍价，探测取短档）
        else if (modelId.StartsWith("minimax-m3.1-flash", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(1m, 4m, 0.1m, 0);
        else if (modelId.StartsWith("minimax-m3", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(2.1m, 8.4m, 0.42m, 0);
        // 阶跃 Step 5 / 小米 MiMo V2.6
        else if (modelId.StartsWith("step-5", StringComparison.OrdinalIgnoreCase) ||
                 modelId.StartsWith("stepfun/step-5", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(7m, 20m, 0.7m, 0);
        else if (modelId.StartsWith("xiaomi/mimo-v2.6-pro-ultraspeed", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(30m, 60m, 0.25m, 0);
        else if (modelId.StartsWith("mimo-v2.6-pro-ultraspeed", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(30m, 60m, 0.25m, 0);
        else if (modelId.StartsWith("mimo-v2.6-pro", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(3m, 6m, 0.025m, 0);
        else if (modelId.StartsWith("mimo-v2.6-flash", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(1m, 2m, 0.02m, 0);
        // xAI Grok 4.x（官方 USD ×6.9；Grok 4.5 缓存命中 0.30，4.6/4.7 为 0.50）
        else if (modelId.StartsWith("grok-4.7", StringComparison.OrdinalIgnoreCase) ||
                 modelId.StartsWith("grok-4.6", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(13.8m, 41.4m, 3.45m, 0);
        else if (modelId.StartsWith("grok-4.5", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(13.8m, 41.4m, 2.07m, 0);
        else if (modelId.StartsWith("grok-4.3", StringComparison.OrdinalIgnoreCase) ||
                 modelId.StartsWith("grok-4.2", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(8.625m, 17.25m, 1.38m, 0);
        else if (modelId.StartsWith("grok-build", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(6.9m, 13.8m, 1.38m, 0);
        // Google Gemini 4 / Helium / 3.8 Flash（USD ×6.9；Carbon/Argon 自 2026-12-01 起为 4/0.2/20 标准价；Helium 与 Hydrogen 同价；3.8 Flash 当前仍为 2026-12-31 前体验价）
        else if (modelId.StartsWith("gemini-helium", StringComparison.OrdinalIgnoreCase) ||
                 modelId.StartsWith("gemini-4-helium", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(10.35m, 51.75m, 0.5175m, 0);
        else if (modelId.StartsWith("gemini-4-neon", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(20.7m, 103.5m, 1.035m, 0);
        else if (modelId.StartsWith("gemini-4-hydrogen", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(10.35m, 51.75m, 0.5175m, 0);
        else if (modelId.StartsWith("gemini-4-", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(27.6m, 138m, 1.38m, 0);
        else if (modelId.StartsWith("gemini-3.8-flash", StringComparison.OrdinalIgnoreCase))
            return new AiModelPricing(5.175m, 25.875m, 0.5175m, 0);

        return null;
    }

    /// <summary>根据模型 ID 推断可读显示名称。将连字符分隔的各段首字母大写，如 qwen3.7-max → Qwen3.7 Max</summary>
    /// <remarks>子类可重写以实现服务商特定格式（如品牌名全大写等）。已在 <see cref="AiClientDescriptor"/> 注册的模型优先使用 DisplayName 属性，此方法作为未注册模型的兜底推断</remarks>
    /// <param name="modelId">模型标识</param>
    /// <returns>推断出的显示名称，输入为空时返回 null</returns>
    public override String? InferModelDisplayName(String? modelId)
    {
        if (modelId.IsNullOrEmpty()) return null;

        var parts = modelId!.Split('-');
        var sb = new StringBuilder();
        for (var i = 0; i < parts.Length; i++)
        {
            if (i > 0) sb.Append(' ');
            var part = parts[i];
            if (part.Length > 0 && Char.IsLower(part[0]))
            {
                sb.Append(Char.ToUpper(part[0]));
                if (part.Length > 1) sb.Append(part, 1, part.Length - 1);
            }
            else
                sb.Append(part);
        }
        return sb.ToString();
    }
    #endregion
}
