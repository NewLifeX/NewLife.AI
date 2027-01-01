using System.Runtime.CompilerServices;
using NewLife.AI.Clients.OpenAI;
using NewLife.AI.Embedding;
using NewLife.AI.Models;
using NewLife.Serialization;

namespace NewLife.AI.Clients.Gemini;

/// <summary>Google Gemini 对话客户端。实现 Gemini 原生 API 协议</summary>
/// <remarks>
/// Gemini API 与 OpenAI 的主要差异：
/// <list type="bullet">
/// <item>认证通过 URL 参数 key 传递，不使用 Authorization 请求头</item>
/// <item>请求路径包含模型名称：/v1/models/{model}:generateContent</item>
/// <item>消息结构使用 contents 数组，角色为 user/model（非 assistant）</item>
/// <item>system 指令通过独立的 systemInstruction 顶级字段传入</item>
/// <item>流式接口路径为 :streamGenerateContent?alt=sse</item>
/// </list>
/// </remarks>
/// <remarks>用连接选项初始化 Gemini 客户端</remarks>
[AiClient("Gemini", "谷歌Gemini", "https://generativelanguage.googleapis.com", Protocol = "Gemini", Description = "谷歌 Gemini 系列多模态大模型，支持超长上下文")]
// Gemini 4 系列（2026-12 在售：Carbon、Neon、Hydrogen；Helium 为 Hydrogen 后继；Argon 自 2026-12-15 起路由至 Carbon）
[AiClientModel("gemini-4-argon", "Gemini 4 Argon", Thinking = true, Vision = true, ContextLength = 1048576, InputPrice = 27.6, OutputPrice = 138, CachedInputPrice = 1.38)]
[AiClientModel("gemini-4-carbon", "Gemini 4 Carbon", Thinking = true, Vision = true, ContextLength = 1048576, InputPrice = 27.6, OutputPrice = 138, CachedInputPrice = 1.38)]
[AiClientModel("gemini-4-neon", "Gemini 4 Neon", Thinking = true, Vision = true, ContextLength = 1048576, InputPrice = 20.7, OutputPrice = 103.5, CachedInputPrice = 1.035)]
[AiClientModel("gemini-4-hydrogen", "Gemini 4 Hydrogen", Thinking = true, Vision = true, ContextLength = 1048576, InputPrice = 10.35, OutputPrice = 51.75, CachedInputPrice = 0.5175)]
[AiClientModel("gemini-helium", "Gemini Helium", Thinking = true, Vision = true, ContextLength = 1048576, InputPrice = 10.35, OutputPrice = 51.75, CachedInputPrice = 0.5175)]
[AiClientModel("gemini-3.8-flash", "Gemini 3.8 Flash", Thinking = true, Vision = true, ContextLength = 1048576, InputPrice = 5.175, OutputPrice = 25.875, CachedInputPrice = 0.5175)]
[AiClientModel("gemini-3.1-pro-preview", "Gemini 3.1 Pro", Thinking = true, Vision = true, InputPrice = 13.8, OutputPrice = 82.8, CachedInputPrice = 1.38)]
[AiClientModel("gemini-3-flash-preview", "Gemini 3 Flash", Thinking = true, Vision = true, InputPrice = 3.45, OutputPrice = 20.7, CachedInputPrice = 0.345)]
// 图像代表（历史 Gemini 2.5 由模型元数据表承载）
[AiClientModel("imagen-4.0-generate-001", "Imagen 4", ImageGeneration = true, FunctionCalling = false, InputPrice = 0.276)]
public class GeminiChatClient : AiClientBase, IImageClient, IModelListClient, IEmbeddingClient
{
    #region 属性
    /// <inheritdoc/>
    public override String Name { get; set; } = "谷歌Gemini";

    /// <summary>默认Json序列化选项</summary>
    public static readonly JsonOptions DefaultJsonOptions = new()
    {
        PropertyNaming = PropertyNaming.CamelCase,
        IgnoreNullValues = true,
    };
    #endregion

    #region 构造
    /// <param name="options">连接选项（Endpoint、ApiKey、Model 等）</param>
    public GeminiChatClient(AiClientOptions options) : base(options) => JsonOptions = DefaultJsonOptions;

    /// <summary>以 API 密钥和可选模型快速创建 Gemini 客户端</summary>
    /// <param name="apiKey">API 密钥</param>
    /// <param name="model">默认模型编码，为空时由每次请求指定</param>
    /// <param name="endpoint">API 地址覆盖；为空时使用内置默认地址</param>
    public GeminiChatClient(String apiKey, String? model = null, String? endpoint = null)
        : this(new AiClientOptions { ApiKey = apiKey, Model = model, Endpoint = endpoint }) { }
    #endregion

    #region 方法
    /// <summary>流式对话</summary>
    protected override async IAsyncEnumerable<IChatResponse> ChatStreamAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var url = BuildUrl(request);
        var body = BuildRequest(request);

        using var httpResponse = await PostStreamAsync(url, body, request, _options, cancellationToken).ConfigureAwait(false);
        using var stream = await httpResponse.Content.ReadAsStreamAsync().ConfigureAwait(false);

        await foreach (var sse in SseReader.ReadAsync(stream, cancellationToken).ConfigureAwait(false))
        {
            var data = sse.Data.Trim();
            if (data.Length == 0) continue;

            // 流式错误识别（Gemini error 对象格式 {"error":{...}}），避免静默吞掉
            EnsureNoStreamError(data, Name);

            IChatResponse? chunk = null;
            try { chunk = ParseChunk(data, request, sse.Event); }
            catch (Exception ex) { LogParseChunkError(data, ex); }
            if (chunk != null)
                yield return chunk;
        }
    }

    /// <summary>文生图。调用 Imagen 模型的 /v1beta/{model}:predict 端点</summary>
    /// <remarks>
    /// Imagen REST 端点：POST /v1beta/{model}:predict?key={apiKey}
    /// 请求体：{"instances": [{"prompt": "..."}], "parameters": {"sampleCount": N, "aspectRatio": "1:1"}}
    /// 响应体：{"predictions": [{"bytesBase64Encoded": "...", "mimeType": "image/png"}]}
    /// </remarks>
    /// <param name="request">图像生成请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>图像生成响应，失败时返回 null</returns>
    public virtual async Task<ImageGenerationResponse?> TextToImageAsync(ImageGenerationRequest request, CancellationToken cancellationToken = default)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));

        var model = request.Model ?? _options.Model ?? "imagen-4.0-generate-001";
        // A-73：CombineApiUrl 自动去重 endpoint 末尾版本段（v1beta），避免双路径
        var url = BuildApiUrl($"/v1beta/models/{model}:predict");

        var count = (request.N ?? 0) > 0 ? request.N!.Value : 1;
        var parameters = new Dictionary<String, Object?>
        {
            ["sampleCount"] = count,
            ["aspectRatio"] = MapAspectRatio(request.Size),
        };
        if (!request.NegativePrompt.IsNullOrEmpty()) parameters["negativePrompt"] = request.NegativePrompt;
        if (request.Seed != null) parameters["seed"] = request.Seed.Value;
        if (!request.PersonGeneration.IsNullOrEmpty()) parameters["personGeneration"] = request.PersonGeneration;
        if (!request.SafetyFilterLevel.IsNullOrEmpty()) parameters["safetyFilterLevel"] = request.SafetyFilterLevel;
        if (!request.OutputFormat.IsNullOrEmpty() || request.OutputCompression != null)
        {
            parameters["outputOptions"] = new Dictionary<String, Object?>
            {
                ["mimeType"] = request.OutputFormat.IsNullOrEmpty() ? null : $"image/{request.OutputFormat}",
                ["compressionQuality"] = request.OutputCompression,
            };
        }

        var body = new
        {
            instances = new[] { new { prompt = request.Prompt ?? "" } },
            parameters,
        };

        var json = await PostAsync(url, body, null, _options, cancellationToken).ConfigureAwait(false);
        return ParseImagenResponse(json, count);
    }

    /// <summary>图像编辑。Imagen 独立端点不支持图像编辑，始终抛出异常</summary>
    /// <param name="request">图像编辑请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>不支持，始终抛出 NotSupportedException</returns>
    public virtual Task<ImageGenerationResponse?> EditImageAsync(ImageEditsRequest request, CancellationToken cancellationToken = default)
        => throw new NotSupportedException(L.T("Gemini Imagen API does not support image editing (inpainting); use OpenAI or DashScope instead"));

    /// <summary>统计请求输入 Token。POST /v1beta/models/{model}:countTokens，只发送内容、系统指令与工具相关字段</summary>
    /// <param name="request">待统计的对话请求</param>
    /// <param name="model">模型编码；为空时依次取请求、客户端默认模型</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>总 Token 数</returns>
    public virtual async Task<Int32> CountTokensAsync(IChatRequest request, String? model = null, CancellationToken cancellationToken = default)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));

        var native = request as GeminiRequest ?? GeminiRequest.FromChatRequest(request);
        var modelId = !model.IsNullOrEmpty() ? model : !native.Model.IsNullOrEmpty() ? native.Model : _options.Model;
        if (modelId.IsNullOrEmpty()) throw new ArgumentException(L.T("Model cannot be empty"), nameof(request));

        var name = modelId!.StartsWith("models/") ? modelId.Substring(7) : modelId;
        var url = BuildApiUrl($"/v1beta/models/{name}:countTokens");

        var body = new Dictionary<String, Object?>
        {
            ["contents"] = native.Contents,
        };
        if (native.SystemInstruction != null) body["systemInstruction"] = native.SystemInstruction;
        if (native.Tools is { Count: > 0 }) body["tools"] = native.Tools;
        if (native.ToolConfig != null) body["toolConfig"] = native.ToolConfig;
        if (native.SafetySettings is { Count: > 0 }) body["safetySettings"] = native.SafetySettings;

        var json = await PostAsync(url, body, null, _options, cancellationToken).ConfigureAwait(false);
        var dic = JsonParser.Decode(json);
        return dic?["totalTokens"].ToInt() ?? 0;
    }

    /// <summary>获取 Gemini 账号可用的模型列表</summary>
    /// <remarks>
    /// 端点：GET /v1beta/models?key={apiKey}
    /// 响应：{"models": [{"name": "models/gemini-2.5-flash", "displayName": "...", ...}]}
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>模型列表，服务不可用时返回 null</returns>
    public virtual Task<ModelListResponse?> ListModelsAsync(CancellationToken cancellationToken = default)
        => ListModelsAsync(null, null, cancellationToken);

    /// <summary>分页获取 Gemini 模型列表</summary>
    /// <param name="pageToken">下一页令牌</param>
    /// <param name="pageSize">每页数量</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>模型列表，服务不可用时返回 null</returns>
    public virtual async Task<ModelListResponse?> ListModelsAsync(String? pageToken, Int32? pageSize, CancellationToken cancellationToken = default)
    {
        var url = BuildApiUrl("/v1beta/models");
        var query = new List<String>();
        if (pageSize != null) query.Add($"pageSize={pageSize.Value}");
        if (!pageToken.IsNullOrEmpty()) query.Add($"pageToken={Uri.EscapeDataString(pageToken!)}");
        if (query.Count > 0) url += "?" + String.Join("&", query);

        var json = await TryGetAsync(url, _options, cancellationToken).ConfigureAwait(false);
        if (json == null) return null;

        var dic = JsonParser.Decode(json);
        if (dic == null) return null;

        var response = new ModelListResponse
        {
            Object = "list",
            NextPageToken = dic.TryGetValue("nextPageToken", out var next) ? next as String : null,
        };

        if (dic["models"] is IList<Object> modelList)
        {
            var items = new List<ModelInfo>(modelList.Count);
            foreach (var m in modelList)
            {
                if (m is not IDictionary<String, Object> d) continue;

                var name = d["name"] as String ?? "";
                var id = name.StartsWith("models/") ? name.Substring(7) : name;
                var methods = d.TryGetValue("supportedGenerationMethods", out var sm) ? sm as IList<Object> : null;
                var supportsGenerate = methods == null || methods.Any(x => (x as String).EqualIgnoreCase("generateContent"));

                items.Add(new ModelInfo
                {
                    Id = id,
                    Name = d["displayName"] as String ?? id,
                    Object = "model",
                    OwnedBy = "google",
                    ContextLength = d.TryGetValue("inputTokenLimit", out var il) ? il.ToInt() : 0,
                    SupportFunction = supportsGenerate,
                });
            }
            response.Data = [.. items];
        }

        return response;
    }
    #endregion

    #region 嵌入向量
    private EmbeddingClientMetadata? _embeddingMetadata;

    /// <summary>嵌入客户端元数据</summary>
    public EmbeddingClientMetadata Metadata => _embeddingMetadata ??=
        new EmbeddingClientMetadata(Name, _options.GetEndpoint(DefaultEndpoint), _options.Model);

    /// <summary>生成嵌入向量。单条走 :embedContent，多条走 :batchEmbedContents</summary>
    /// <param name="request">嵌入请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>嵌入响应</returns>
    public virtual async Task<EmbeddingResponse> GenerateAsync(EmbeddingRequest request, CancellationToken cancellationToken = default)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));
        if (request.Input == null || request.Input.Count == 0) throw new ArgumentException(L.T("Input cannot be empty"), nameof(request));

        var model = request.Model ?? _options.Model ?? "text-embedding-004";
        var name = model.StartsWith("models/") ? model : $"models/{model}";

        if (request.Input.Count == 1)
        {
            var body = new Dictionary<String, Object?>
            {
                ["model"] = name,
                ["content"] = new Dictionary<String, Object?>
                {
                    ["parts"] = new[] { new Dictionary<String, Object?> { ["text"] = request.Input[0] } },
                },
            };
            if (request.Dimensions != null) body["outputDimensionality"] = request.Dimensions.Value;

            var json = await PostAsync(BuildApiUrl($"/v1beta/{name}:embedContent"), body, null, _options, cancellationToken).ConfigureAwait(false);
            return ParseEmbeddingResponse(json, model);
        }
        else
        {
            var requests = request.Input.Select(text => new Dictionary<String, Object?>
            {
                ["model"] = name,
                ["content"] = new Dictionary<String, Object?>
                {
                    ["parts"] = new[] { new Dictionary<String, Object?> { ["text"] = text } },
                },
                ["outputDimensionality"] = request.Dimensions,
            }).ToList();
            var body = new Dictionary<String, Object?> { ["requests"] = requests };

            var json = await PostAsync(BuildApiUrl($"/v1beta/{name}:batchEmbedContents"), body, null, _options, cancellationToken).ConfigureAwait(false);
            return ParseEmbeddingResponse(json, model);
        }
    }

    /// <summary>解析 Gemini 嵌入响应</summary>
    /// <param name="json">响应 JSON</param>
    /// <param name="model">模型编码</param>
    /// <param name="count">输入条数</param>
    /// <returns>嵌入响应</returns>
    private static EmbeddingResponse ParseEmbeddingResponse(String json, String model)
    {
        var dic = JsonParser.Decode(json) ?? throw new InvalidOperationException(L.T("Unable to parse embedding API response"));
        var items = new List<EmbeddingItem>();

        if (dic.TryGetValue("embedding", out var embedding) && embedding is IDictionary<String, Object> single)
            items.Add(BuildEmbeddingItem(single, 0));
        else if (dic.TryGetValue("embeddings", out var embeddings) && embeddings is IList<Object> list)
        {
            for (var i = 0; i < list.Count; i++)
            {
                if (list[i] is IDictionary<String, Object> item)
                    items.Add(BuildEmbeddingItem(item, i));
            }
        }

        return new EmbeddingResponse
        {
            Model = model,
            Data = items,
            Usage = new EmbeddingUsage { PromptTokens = 0, TotalTokens = 0 },
        };
    }

    private static EmbeddingItem BuildEmbeddingItem(IDictionary<String, Object> dic, Int32 index)
    {
        var item = new EmbeddingItem { Index = index };
        if (dic.TryGetValue("values", out var values) && values is IList<Object> list)
        {
            var vector = new Single[list.Count];
            for (var i = 0; i < list.Count; i++)
                vector[i] = (Single)list[i].ToDouble();
            item.Embedding = vector;
        }
        return item;
    }
    #endregion

    #region 辅助
    /// <summary>构建请求地址。子类可重写此方法根据请求参数动态调整路径（如不同模型使用不同端点）</summary>
    protected override String BuildUrl(IChatRequest request)
    {
        // A-73：CombineApiUrl 自动去重 endpoint 末尾版本段（v1/v1beta）
        if (request.Stream)
            return BuildApiUrl($"/v1beta/models/{request.Model}:streamGenerateContent?alt=sse");
        else
            return BuildApiUrl($"/v1beta/models/{request.Model}:generateContent");
    }

    /// <summary>设置 Gemini 认证请求头。官方推荐 x-goog-api-key，避免密钥出现在 URL 与访问日志中</summary>
    /// <param name="request">HTTP 请求</param>
    /// <param name="chatRequest">对话请求</param>
    /// <param name="options">连接选项</param>
    protected override void SetHeaders(HttpRequestMessage request, IChatRequest? chatRequest, AiClientOptions options)
    {
        if (!options.ApiKey.IsNullOrEmpty())
            request.Headers.Add("x-goog-api-key", options.ApiKey);
    }

    /// <summary>构建 Gemini 请求体</summary>
    protected override Object BuildRequest(IChatRequest request) => request is GeminiRequest gr ? gr : GeminiRequest.FromChatRequest(request);

    /// <summary>解析 Gemini 非流式响应</summary>
    protected override IChatResponse ParseResponse(String data, IChatRequest request)
    {
        // 流式/非流式错误对象统一识别（Gemini 部分拦截场景以 HTTP 200 + {"error":{...}} 返回），避免静默吞掉
        EnsureNoStreamError(data, Name);

        var resp = data.ToJsonEntity<GeminiResponse>(JsonOptions) ?? new GeminiResponse();
        resp.Model ??= request.Model;
        if (resp is IChatResponse rs && rs.Object.IsNullOrEmpty()) rs.Object = "chat.completion";
        return resp;
    }

    /// <summary>解析 Gemini 流式 SSE 单行 chunk</summary>
    protected override IChatResponse? ParseChunk(String data, IChatRequest request, String? lastEvent)
    {
        var resp = data.ToJsonEntity<GeminiResponse>(JsonOptions);
        if (resp != null) resp.Model ??= request.Model;
        if (resp is IChatResponse rs && rs.Object.IsNullOrEmpty()) rs.Object = "chat.completion.chunk";
        return resp;
    }

    /// <summary>解析 Imagen :predict 响应体</summary>
    /// <param name="json">响应 JSON</param>
    /// <param name="expectedCount">请求生成的图片数量</param>
    /// <returns>图像生成响应，解析失败时返回 null</returns>
    private static ImageGenerationResponse? ParseImagenResponse(String json, Int32 expectedCount)
    {
        var dic = JsonParser.Decode(json);
        if (dic == null) return null;

        var resp = new ImageGenerationResponse { Created = DateTime.UtcNow };

        if (dic["predictions"] is not IList<Object> preds) return resp;

        var items = new List<ImageData>(preds.Count);
        foreach (var pred in preds)
        {
            if (pred is not IDictionary<String, Object> d) continue;
            var b64 = d["bytesBase64Encoded"] as String;
            var mime = d["mimeType"] as String ?? "image/png";
            items.Add(new ImageData
            {
                B64Json = b64,
                Url = b64 != null ? $"data:{mime};base64,{b64}" : null,
                RaiFilteredReason = d.TryGetValue("raiFilteredReason", out var reason) ? reason as String : null,
            });
        }
        resp.Data = [.. items];
        return resp;
    }

    /// <summary>将 OpenAI 尺寸（1024x1024 / 1792*1024）映射为 Imagen 支持的宽高比</summary>
    /// <param name="size">尺寸字符串，可为已带冒号的宽高比</param>
    /// <returns>Imagen aspectRatio，如 1:1/16:9/9:16</returns>
    private static String MapAspectRatio(String? size)
    {
        if (size.IsNullOrEmpty()) return "1:1";
        if (size!.IndexOf(':') >= 0) return size;

        var parts = size.Split(['x', 'X', '*'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2 || !Int32.TryParse(parts[0], out var width) || !Int32.TryParse(parts[1], out var height) || width <= 0 || height <= 0)
            return "1:1";

        var ratio = (Double)width / height;
        if (ratio > 1.5) return "16:9";
        if (ratio > 1.1) return "4:3";
        if (ratio < 0.67) return "9:16";
        if (ratio < 0.9) return "3:4";
        return "1:1";
    }

    #endregion
}
