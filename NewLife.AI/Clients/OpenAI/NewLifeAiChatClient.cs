using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using NewLife.AI.Clients.Anthropic;
using NewLife.AI.Clients.Gemini;
using NewLife.AI.Models;
using NewLife.Remoting;
using NewLife.Serialization;

namespace NewLife.AI.Clients.OpenAI;

/// <summary>新生命 AI 对话客户端。新生命团队的统一 AI 网关，兼容 OpenAI / Anthropic / Gemini 协议</summary>
/// <remarks>
/// 星语（StarChat）网关，支持多模型路由、负载均衡和流量控制。
/// 除 /v1/chat/completions 外还提供 /v1/responses、/v1/messages、/v1/gemini、
/// /v1/images/generations、/v1/images/edits 全部端点。
/// 接入地址：https://ai.newlifex.com
/// </remarks>
/// <remarks>用连接选项初始化新生命 AI 客户端</remarks>
/// <param name="options">连接选项（Endpoint、ApiKey、Model 等）</param>
[AiClient("NewLifeAI", "新生命AI", "https://ai.newlifex.com", Description = "新生命团队星语 AI 网关，统一对接多种大模型")]
[AiClientModel("qwen3.6-flash", "Qwen3.6 Flash", Thinking = true)]
public class NewLifeAIChatClient(AiClientOptions options) : OpenAIChatClient(options), IRerankClient
{
    #region 属性
    /// <inheritdoc/>
    public override String Name { get; set; } = "新生命AI";
    #endregion

    #region 构造
    /// <summary>以 API 密钥和可选模型快速创建新生命 AI 客户端</summary>
    /// <param name="apiKey">API 密钥</param>
    /// <param name="model">默认模型编码，为空时由每次请求指定</param>
    /// <param name="endpoint">API 地址覆盖；为空时使用内置默认地址</param>
    public NewLifeAIChatClient(String apiKey, String? model = null, String? endpoint = null)
        : this(new AiClientOptions { ApiKey = apiKey, Model = model, Endpoint = endpoint }) { }
    #endregion

    #region OpenAI Responses API（/v1/responses）
    /// <summary>OpenAI Responses API 非流式。使用 input/instructions 与 output 数组协议</summary>
    /// <param name="request">对话请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>对话响应</returns>
    public virtual async Task<IChatResponse> ResponsesAsync(IChatRequest request, CancellationToken cancellationToken = default)
    {
        request.Stream = false;
        var body = OpenAIResponsesRequest.FromChatRequest(request);
        var url = BuildApiUrl("/v1/responses");

        var responseText = await PostAsync(url, body, request, _options, cancellationToken).ConfigureAwait(false);
        var resp = responseText.ToJsonEntity<OpenAIResponsesResponse>(JsonOptions) ?? new OpenAIResponsesResponse();
        if (resp.Model.IsNullOrEmpty()) resp.Model = request.Model;
        return resp.ToChatResponse();
    }

    /// <summary>OpenAI Responses API 流式。解析 response.* 事件并转换为统一增量块</summary>
    /// <param name="request">对话请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>流式响应块序列</returns>
    public virtual async IAsyncEnumerable<IChatResponse> ResponsesStreamAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        request.Stream = true;
        var body = OpenAIResponsesRequest.FromChatRequest(request);
        var url = BuildApiUrl("/v1/responses");

        using var httpResponse = await PostStreamAsync(url, body, request, _options, cancellationToken).ConfigureAwait(false);
        using var stream = await httpResponse.Content.ReadAsStreamAsync().ConfigureAwait(false);

        var hasToolCalls = false;
        await foreach (var sse in SseReader.ReadAsync(stream, cancellationToken).ConfigureAwait(false))
        {
            var data = sse.Data.Trim();
            if (data.Length == 0) continue;

            var dic = JsonParser.Decode(data);
            if (dic == null) continue;
            var type = sse.Event ?? dic["type"] as String;

            switch (type)
            {
                case "response.output_text.delta":
                    {
                        var delta = dic["delta"] as String;
                        if (!delta.IsNullOrEmpty())
                        {
                            var chunk = new ChatResponse { Object = "chat.completion.chunk", Model = request.Model };
                            chunk.AddDelta(delta);
                            yield return chunk;
                        }
                        break;
                    }
                case "response.reasoning_summary_text.delta":
                    {
                        var delta = dic["delta"] as String;
                        if (!delta.IsNullOrEmpty())
                        {
                            var chunk = new ChatResponse { Object = "chat.completion.chunk", Model = request.Model };
                            chunk.AddDelta(null, delta);
                            yield return chunk;
                        }
                        break;
                    }
                case "response.output_item.done":
                    {
                        // function_call 项在完成时才携带完整 arguments；转成统一工具调用增量块，供 ToolChatClient 执行
                        if (dic["item"] is IDictionary<String, Object> item && (item["type"] as String).EqualIgnoreCase("function_call"))
                        {
                            var callId = item["call_id"] as String ?? item["id"] as String ?? "";
                            var name = item["name"] as String ?? "";
                            var arguments = item["arguments"] as String ?? "{}";

                            var chunk = new ChatResponse { Object = "chat.completion.chunk", Model = request.Model };
                            chunk.AddToolCallDelta(callId, name, arguments);
                            hasToolCalls = true;
                            yield return chunk;
                        }
                        break;
                    }
                case "response.completed":
                case "response.incomplete":
                    {
                        var chunk = new ChatResponse { Object = "chat.completion.chunk", Model = request.Model };
                        var usage = GetResponsesUsage(dic);
                        var incompleteReason = type == "response.incomplete" && dic["response"] is IDictionary<String, Object> respDic2 &&
                            respDic2["incomplete_details"] is IDictionary<String, Object> details2 && details2["reason"] is String reason2
                            ? reason2
                            : null;
                        var finish = hasToolCalls
                            ? FinishReason.ToolCalls
                            : incompleteReason.EqualIgnoreCase("content_filter")
                                ? FinishReason.ContentFilter
                                : type == "response.incomplete" ? FinishReason.Length : FinishReason.Stop;
                        chunk.AddDelta(null, finishReason: finish);
                        chunk.Usage = usage;
                        yield return chunk;
                        yield break;
                    }
                case "response.failed":
                case "error":
                    {
                        var message = dic.TryGetValue("message", out var mv) ? mv as String : null;
                        if (message.IsNullOrEmpty() && dic.TryGetValue("response", out var rv) && rv is IDictionary<String, Object> respDic &&
                            respDic.TryGetValue("error", out var ev) && ev is IDictionary<String, Object> err)
                            message = err.TryGetValue("message", out var em) ? em as String : null;
                        throw new HttpRequestException(L.T("[{0}] Responses error {1}", Name, message ?? data));
                    }
            }
        }
    }

    /// <summary>从 response.completed 事件中提取用量</summary>
    /// <param name="dic">事件字典</param>
    /// <returns>用量统计，未提供时返回 null</returns>
    private static UsageDetails? GetResponsesUsage(IDictionary<String, Object> dic)
    {
        if (dic["response"] is not IDictionary<String, Object> resp) return null;
        if (resp["usage"] is not IDictionary<String, Object> usage) return null;

        // 与 CompletionUsage.ResolveCachedTokens 口径对齐：Responses 用 input_tokens_details，
        // 同时兼容 Chat 字段、旧 DeepSeek prompt_cache_hit_tokens 与顶层 cached_tokens。
        var inputDetails = usage.TryGetValue("input_tokens_details", out var ind) && ind is IDictionary<String, Object> inputDic
            ? inputDic
            : usage.TryGetValue("prompt_tokens_details", out var pnd) && pnd is IDictionary<String, Object> promptDic ? promptDic : null;
        var outputDetails = usage.TryGetValue("output_tokens_details", out var outd) && outd is IDictionary<String, Object> outputDic
            ? outputDic
            : usage.TryGetValue("completion_tokens_details", out var cnd) && cnd is IDictionary<String, Object> completionDic ? completionDic : null;
        var cached = inputDetails != null && inputDetails.TryGetValue("cached_tokens", out var ct) ? ct.ToInt() : 0;
        if (cached <= 0 && usage.TryGetValue("prompt_cache_hit_tokens", out var hit)) cached = hit.ToInt();
        if (cached <= 0 && usage.TryGetValue("cached_tokens", out var topCached)) cached = topCached.ToInt();

        return new UsageDetails
        {
            InputTokens = usage.TryGetValue("input_tokens", out var it) ? it.ToInt() : 0,
            OutputTokens = usage.TryGetValue("output_tokens", out var ot) ? ot.ToInt() : 0,
            TotalTokens = usage.TryGetValue("total_tokens", out var tt) ? tt.ToInt() : 0,
            CachedInputTokens = cached,
            CacheCreationTokens = inputDetails != null && inputDetails.TryGetValue("cache_creation_input_tokens", out var cc) ? cc.ToInt() : 0,
            ReasoningTokens = outputDetails != null && outputDetails.TryGetValue("reasoning_tokens", out var rt) ? rt.ToInt() : 0,
        };
    }
    #endregion

    #region Anthropic Messages API（/v1/messages）
    /// <summary>Anthropic Messages API 非流式。路径 /v1/messages，兼容 claude 风格客户端</summary>
    /// <param name="request">对话请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>对话响应</returns>
    public virtual async Task<IChatResponse> MessagesAsync(IChatRequest request, CancellationToken cancellationToken = default)
    {
        request.Stream = false;
        var body = request is AnthropicRequest ar ? ar : AnthropicRequest.FromChatRequest(request);
        var url = BuildApiUrl("/v1/messages");

        var responseText = await PostAsync(url, body, request, _options, cancellationToken).ConfigureAwait(false);
        var resp = responseText.ToJsonEntity<AnthropicResponse>(JsonOptions)!;
        resp.Model ??= request.Model;
        return resp;
    }

    /// <summary>Anthropic Messages API 流式。路径 /v1/messages</summary>
    /// <param name="request">对话请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>流式响应块序列</returns>
    public virtual async IAsyncEnumerable<IChatResponse> MessagesStreamAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        request.Stream = true;
        var body = request is AnthropicRequest ar ? ar : AnthropicRequest.FromChatRequest(request);
        var url = BuildApiUrl("/v1/messages");

        using var httpResponse = await PostStreamAsync(url, body, request, _options, cancellationToken).ConfigureAwait(false);
        using var stream = await httpResponse.Content.ReadAsStreamAsync().ConfigureAwait(false);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        // content_block index → tool_use，供 input_json_delta 找回工具编号与名称
        var toolBlocks = new Dictionary<Int32, ToolCall>();

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var line = await StreamLineReader.ReadLineAsync(reader, stream, cancellationToken).ConfigureAwait(false);
            if (line == null) break;

            if (!line.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) continue;

            var data = line.Substring(5).Trim();
            if (data == "[DONE]") break;
            if (data.Length == 0) continue;

            // 流式错误识别，避免静默吞掉
            EnsureNoStreamError(data, Name);

            IChatResponse? chunk = null;
            try { chunk = data.ToJsonEntity<AnthropicStreamEvent>(JsonOptions)?.ToChunkResponse(request.Model, toolBlocks); }
            catch (Exception ex) { LogParseChunkError(data, ex); }
            if (chunk != null) yield return chunk;
        }
    }
    #endregion

    #region Google Gemini API（/v1/gemini）
    /// <summary>Google Gemini API 非流式。路径 /v1/gemini，兼容 Gemini 风格客户端</summary>
    /// <param name="request">对话请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>对话响应</returns>
    public virtual async Task<IChatResponse> GeminiAsync(IChatRequest request, CancellationToken cancellationToken = default)
    {
        request.Stream = false;
        var body = request is GeminiRequest gr ? gr : GeminiRequest.FromChatRequest(request);
        // Gemini 协议使用 camelCase（如 systemInstruction/generationConfig），必须用 Gemini 专用 JsonOptions 序列化，
        // 不能使用父类的 SnakeCaseLower JsonOptions，否则字段名不匹配导致网关解析失败
        var bodyJson = JsonHost.Write(body, GeminiChatClient.DefaultJsonOptions)!;
        var url = BuildApiUrl("/v1/gemini");

        var responseText = await PostAsync(url, bodyJson, request, _options, cancellationToken).ConfigureAwait(false);
        // 同理，Gemini 响应字段（candidates/finishReason/usageMetadata）也是 camelCase，需用 Gemini JsonOptions 反序列化
        var resp = responseText.ToJsonEntity<GeminiResponse>(GeminiChatClient.DefaultJsonOptions)!;
        resp.Model ??= request.Model;
        return resp;
    }

    /// <summary>Google Gemini API 流式。路径 /v1/gemini</summary>
    /// <param name="request">对话请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>流式响应块序列</returns>
    public virtual async IAsyncEnumerable<IChatResponse> GeminiStreamAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        request.Stream = true;
        var body = request is GeminiRequest gr ? gr : GeminiRequest.FromChatRequest(request);
        // Gemini 协议使用 camelCase，必须用 Gemini 专用 JsonOptions 序列化，避免 snake_case 与网关期望格式不匹配
        var bodyJson = JsonHost.Write(body, GeminiChatClient.DefaultJsonOptions)!;
        var url = BuildApiUrl("/v1/gemini");

        using var httpResponse = await PostStreamAsync(url, bodyJson, request, _options, cancellationToken).ConfigureAwait(false);
        using var stream = await httpResponse.Content.ReadAsStreamAsync().ConfigureAwait(false);
        using var reader = new StreamReader(stream, Encoding.UTF8);

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var line = await StreamLineReader.ReadLineAsync(reader, stream, cancellationToken).ConfigureAwait(false);
            if (line == null) break;

            if (!line.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) continue;

            var data = line.Substring(5).Trim();
            if (data == "[DONE]") break;
            if (data.Length == 0) continue;

            // 流式错误识别，避免静默吞掉
            EnsureNoStreamError(data, Name);

            IChatResponse? chunk = null;
            try
            {
                // Gemini 流式块字段（candidates/finishReason）为 camelCase，用 Gemini JsonOptions 反序列化
                var resp = data.ToJsonEntity<GeminiResponse>(GeminiChatClient.DefaultJsonOptions);
                if (resp != null) { resp.Model ??= request.Model; chunk = resp; }
            }
            catch (Exception ex) { LogParseChunkError(data, ex); }
            if (chunk != null) yield return chunk;
        }
    }
    #endregion

    #region 图像生成（/v1/images/generations）
    /// <summary>图像生成。POST /v1/images/generations</summary>
    /// <param name="request">图像生成请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>图像生成响应</returns>
    public virtual Task<ImageGenerationResponse?> ImageGenerationsAsync(ImageGenerationRequest request, CancellationToken cancellationToken = default)
        => TextToImageAsync(request, cancellationToken);

    /// <summary>图像生成（简便重载）。POST /v1/images/generations</summary>
    /// <param name="prompt">图像描述提示词</param>
    /// <param name="model">模型名称，为 null 时使用默认</param>
    /// <param name="size">图像尺寸，如 "1024*1024"，为 null 时使用服务端默认</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>图像生成响应</returns>
    public virtual Task<ImageGenerationResponse?> ImageGenerationsAsync(String prompt, String? model = null, String? size = null, CancellationToken cancellationToken = default)
        => TextToImageAsync(new ImageGenerationRequest { Prompt = prompt, Model = model, Size = size }, cancellationToken);
    #endregion

    #region 图像编辑（/v1/images/edits）
    /// <summary>图像编辑。POST /v1/images/edits，multipart/form-data 格式</summary>
    /// <param name="request">图像编辑请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>图像生成响应</returns>
    public virtual async Task<ImageGenerationResponse?> ImageEditsAsync(ImageEditsRequest request, CancellationToken cancellationToken = default)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));
        if (String.IsNullOrWhiteSpace(request.Prompt)) throw new ArgumentNullException(nameof(request));

        var url = BuildApiUrl("/v1/images/edits");

        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(request.Prompt), "prompt");
        if (!String.IsNullOrEmpty(request.Model)) form.Add(new StringContent(request.Model), "model");
        if (!String.IsNullOrEmpty(request.Size)) form.Add(new StringContent(request.Size), "size");

        var imageContent = new StreamContent(request.ImageStream);
        imageContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(imageContent, "image", request.ImageFileName);

        if (request.MaskStream != null)
        {
            var maskContent = new StreamContent(request.MaskStream);
            maskContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            form.Add(maskContent, "mask", request.MaskFileName ?? "mask.png");
        }

        using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = form };
        SetHeaders(req, null, _options);

        using var resp = await HttpClient.SendAsync(req, cancellationToken).ConfigureAwait(false);
        var json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);

        if (!resp.IsSuccessStatusCode)
            throw new ApiException((Int32)resp.StatusCode, json);

        return json.ToJsonEntity<ImageGenerationResponse>(JsonOptions);
    }

    /// <summary>图像编辑（分参数重载）。POST /v1/images/edits，multipart/form-data 格式</summary>
    /// <param name="imageStream">原始图像流（PNG 格式）</param>
    /// <param name="imageFileName">图像文件名</param>
    /// <param name="prompt">编辑提示词</param>
    /// <param name="model">模型名称，为 null 时使用默认</param>
    /// <param name="size">输出尺寸，为 null 时使用服务端默认</param>
    /// <param name="maskStream">蒙版图像流（可选，PNG 格式，透明区域为编辑区域）</param>
    /// <param name="maskFileName">蒙版文件名</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>图像生成响应</returns>
    public virtual Task<ImageGenerationResponse?> ImageEditsAsync(Stream imageStream, String imageFileName, String prompt, String? model, String? size, Stream? maskStream, String? maskFileName, CancellationToken cancellationToken = default)
        => ImageEditsAsync(new ImageEditsRequest { ImageStream = imageStream, ImageFileName = imageFileName, Prompt = prompt, Model = model, Size = size, MaskStream = maskStream, MaskFileName = maskFileName }, cancellationToken);
    #endregion

    #region 视频生成（/v1/video/generations）
    /// <summary>视频生成（简便重载）。提交异步任务并返回任务编号</summary>
    /// <param name="prompt">视频描述提示词</param>
    /// <param name="model">模型名称，为 null 时使用默认</param>
    /// <param name="size">视频尺寸，如 "1280*720"，为 null 时使用默认</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>任务提交响应</returns>
    public virtual Task<VideoTaskSubmitResponse> VideoGenerationsAsync(String prompt, String? model = null, String? size = null, CancellationToken cancellationToken = default)
        => SubmitVideoGenerationAsync(new VideoGenerationRequest { Prompt = prompt, Model = model, Size = size }, cancellationToken);
    #endregion

    #region 重排序（/v1/reranks）
    /// <summary>文档重排序。POST /v1/reranks，OpenAI 兼容格式（与 DashScope 兼容模式相同）</summary>
    /// <param name="request">重排请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>重排响应</returns>
    public virtual async Task<RerankResponse> RerankAsync(RerankRequest request, CancellationToken cancellationToken = default)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));
        if (String.IsNullOrEmpty(request.Query)) throw new ArgumentException(L.T("Query cannot be empty"), nameof(request));

        var url = BuildApiUrl("/v1/reranks");

        var dic = new Dictionary<String, Object>
        {
            ["model"] = request.Model ?? _options.Model ?? "gte-rerank",
            ["query"] = request.Query,
            ["documents"] = request.Documents,
            ["return_documents"] = request.ReturnDocuments,
        };
        if (request.TopN.HasValue) dic["top_n"] = request.TopN.Value;

        var json = await PostAsync(url, dic, null, _options, cancellationToken).ConfigureAwait(false);
        return ParseRerankResponse(json);
    }

    /// <summary>解析 /v1/reranks 响应（OpenAI 兼容格式）</summary>
    /// <param name="json">响应 JSON</param>
    /// <returns>重排响应</returns>
    protected virtual RerankResponse ParseRerankResponse(String json)
    {
        var dic = JsonParser.Decode(json);
        var resp = new RerankResponse();
        if (dic == null) return resp;

        resp.RequestId = dic["request_id"] as String ?? dic["id"] as String;
        if (dic["results"] is IList<Object> list)
        {
            foreach (var item in list)
            {
                if (item is not IDictionary<String, Object> d) continue;
                var r = new RerankResult
                {
                    Index = d.TryGetValue("index", out var idx) ? idx.ToInt() : 0,
                    RelevanceScore = d.TryGetValue("relevance_score", out var sc) ? sc.ToDouble() : 0,
                };
                if (d.TryGetValue("document", out var doc))
                {
                    r.Document = doc switch
                    {
                        String s => s,
                        IDictionary<String, Object> dd when dd.TryGetValue("text", out var tx) => tx as String,
                        _ => null,
                    };
                }
                resp.Results.Add(r);
            }
        }

        if (dic["usage"] is IDictionary<String, Object> usage)
        {
            resp.Usage = new RerankUsage
            {
                TotalTokens = usage.TryGetValue("total_tokens", out var tt) ? tt.ToInt() : 0,
            };
        }

        return resp;
    }
    #endregion

    #region 辅助
    /// <summary>以指定路径发起非流式对话请求</summary>
    protected async Task<IChatResponse> ChatViaPathAsync(IChatRequest request, String path, CancellationToken cancellationToken)
    {
        request.Stream = false;
        var body = BuildRequest(request);
        var url = BuildApiUrl(path);

        var responseText = await PostAsync(url, body, request, _options, cancellationToken).ConfigureAwait(false);
        return ParseResponse(responseText, request);
    }

    /// <summary>以指定路径发起流式对话请求</summary>
    protected async IAsyncEnumerable<IChatResponse> ChatStreamViaPathAsync(IChatRequest request, String path, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        request.Stream = true;
        var body = BuildRequest(request);
        var url = BuildApiUrl(path);

        using var httpResponse = await PostStreamAsync(url, body, request, _options, cancellationToken).ConfigureAwait(false);
        using var stream = await httpResponse.Content.ReadAsStreamAsync().ConfigureAwait(false);
        using var reader = new StreamReader(stream, Encoding.UTF8);

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var line = await StreamLineReader.ReadLineAsync(reader, stream, cancellationToken).ConfigureAwait(false);
            if (line == null) break;

            // 兼容 data: 与 data: （部分服务商省略空格）
            if (!line.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) continue;

            var data = line.Substring(5).Trim();
            if (data == "[DONE]") break;
            if (data.Length == 0) continue;

            IChatResponse? chunk = null;
            try { chunk = ParseResponse(data, request); }
            catch (Exception ex) { LogParseChunkError(data, ex); }
            if (chunk != null) yield return chunk;
        }
    }
    #endregion
}
