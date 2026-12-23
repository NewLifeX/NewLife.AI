using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using NewLife.AI.Clients;
using NewLife.AI.Clients.Anthropic;
using NewLife.AI.Clients.Bedrock;
using NewLife.AI.Clients.Gemini;
using NewLife.AI.Clients.Ollama;
using NewLife.AI.Clients.OpenAI;
using NewLife.AI.Embedding;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using NewLife.ChatAI.Filters;
using NewLife.ChatAI.Models;
using NewLife.Serialization;

namespace NewLife.ChatAI.Controllers;

/// <summary>API 网关控制器。对外提供兼容 OpenAI / Anthropic / Gemini 标准协议的统一 API</summary>
/// <remarks>
/// 根据请求中的 model 字段自动路由到对应的模型提供商，
/// 通过 Authorization: Bearer {appkey} 进行认证。
/// </remarks>
[ApiController]
public class GatewayController(GatewayService gatewayService, ModelService modelService, ChatSetting chatSetting, MessageFlowForGateway gatewayMessageFlow, IChatLocationResolver? locationResolver = null) : ControllerBase
{
    /// <summary>获取客户端 IP。IPv4-mapped IPv6 转为 IPv4，供环境锚点解析位置</summary>
    /// <returns>客户端 IP 字符串；无法获取时返回 null</returns>
    private String? GetClientIp()
    {
        var ip = HttpContext.Connection.RemoteIpAddress;
        if (ip == null) return null;
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        return ip.ToString();
    }

    #region 模型列表
    /// <summary>列出可用模型。兼容 OpenAI GET /v1/models 协议。支持可选查询参数做关键字和能力过滤</summary>
    /// <param name="key">可选。API 密钥（sk-xxx），作为 Authorization 头的替代方式。未提供时返回所有公开模型</param>
    /// <param name="keyword">可选。按关键字过滤模型 Code 或 Name（忽略大小写子串匹配）</param>
    /// <param name="capabilities">可选。逗号分隔的能力枚举（chat/thinking/function/vision/audio/speech/image/video/embedding/rerank），要求同时具备所列全部能力</param>
    /// <param name="supportThinking">可选。过滤支持思考的模型</param>
    /// <param name="supportFunction">可选。过滤支持函数调用的模型</param>
    /// <param name="supportVision">可选。过滤支持视觉的模型</param>
    /// <param name="supportAudio">可选。过滤支持音频的模型</param>
    /// <param name="supportSpeech">可选。过滤支持语音合成的模型</param>
    /// <param name="supportImage">可选。过滤支持图像生成的模型</param>
    /// <param name="supportVideo">可选。过滤支持视频生成的模型</param>
    /// <param name="supportEmbedding">可选。过滤支持嵌入向量的模型</param>
    /// <param name="supportRerank">可选。过滤支持重排序的模型</param>
    /// <param name="cancellationToken">取消令牌</param>
    [HttpGet("v1/models")]
    public IActionResult ListModelsAsync(
        [FromQuery(Name = "key")] String? key,
        [FromQuery(Name = "keyword")] String? keyword,
        [FromQuery(Name = "capabilities")] String? capabilities,
        [FromQuery(Name = "support_thinking")] Boolean? supportThinking,
        [FromQuery(Name = "support_function")] Boolean? supportFunction,
        [FromQuery(Name = "support_vision")] Boolean? supportVision,
        [FromQuery(Name = "support_audio")] Boolean? supportAudio,
        [FromQuery(Name = "support_speech")] Boolean? supportSpeech,
        [FromQuery(Name = "support_image")] Boolean? supportImage,
        [FromQuery(Name = "support_video")] Boolean? supportVideo,
        [FromQuery(Name = "support_embedding")] Boolean? supportEmbedding,
        [FromQuery(Name = "support_rerank")] Boolean? supportRerank,
        CancellationToken cancellationToken)
    {
        // 认证：Authorization 头或 x-api-key 头均为正式认证（无效则拒绝），key 查询参数为可选补充
        var authKey = GetAuthKey();
        var hasAuthHeader = !String.IsNullOrWhiteSpace(authKey);
        AppKey? appKey = null;

        if (hasAuthHeader)
        {
            appKey = gatewayService.ValidateAppKey(authKey);
            if (appKey == null)
                return Unauthorized(new { code = "INVALID_API_KEY", message = L.T("AppKey is invalid or disabled") });
        }
        else if (!key.IsNullOrEmpty())
        {
            appKey = ValidateAppKeyBySecret(key!);
        }

        // 获取模型列表：有 AppKey 时按权限过滤，否则返回所有公开模型
        var models = appKey != null
            ? modelService.GetModelsForAppKey(appKey)
            : modelService.GetAllPublicModels();

        // 应用关键字和能力过滤
        models = modelService.FilterModels(models, keyword, capabilities,
            supportThinking, supportFunction, supportVision, supportAudio,
            supportSpeech, supportImage, supportVideo, supportEmbedding, supportRerank);

        var data = models.Select(m =>
        {
            var created = m.CreateTime > DateTime.MinValue
                ? new DateTimeOffset(m.CreateTime, TimeSpan.Zero).ToUnixTimeSeconds()
                : 0L;
            var ownedBy = m.ProviderInfo?.Code ?? "system";
            return new Dictionary<String, Object?>
            {
                ["id"] = m.Code,
                ["name"] = m.Name,
                ["object"] = "model",
                ["created"] = created,
                ["owned_by"] = ownedBy,
                ["context_length"] = m.ContextLength,
                ["support_thinking"] = m.SupportThinking,
                ["support_function"] = m.SupportFunction,
                ["support_vision"] = m.SupportVision,
                ["support_audio"] = m.SupportAudio,
                ["support_image"] = m.SupportImage,
                ["support_video"] = m.SupportVideo,
            };
        }).ToList();

        var result = new Dictionary<String, Object>
        {
            ["object"] = "list",
            ["data"] = data,
        };

        return Content(JsonSerializer.Serialize(result, GatewayService.SnakeCaseOptions), "application/json");
    }

    /// <summary>获取单个模型信息。兼容 OpenAI GET /v1/models/{model} 协议</summary>
    /// <param name="model">模型编码</param>
    /// <returns>模型对象；不存在或无权访问时返回对应错误</returns>
    [HttpGet("v1/models/{model}")]
    [HttpGet("v1/models/{*model}")]
    public IActionResult GetModel(String model)
    {
        var authKey = GetAuthKey();
        AppKey? appKey = null;
        if (!String.IsNullOrWhiteSpace(authKey))
        {
            appKey = gatewayService.ValidateAppKey(authKey);
            if (appKey == null)
                return Unauthorized(new { code = "INVALID_API_KEY", message = L.T("AppKey is invalid or disabled") });
        }

        var config = modelService.ResolveAvailableModelByCode(model);
        if (config == null)
            return NotFound(new { code = "MODEL_NOT_FOUND", message = L.T("No available model found for '{0}'", model) });
        if (appKey != null && !modelService.IsModelAllowed(appKey, config))
            return StatusCode(403, new { code = "MODEL_FORBIDDEN", message = L.T("The current key is not authorized to use model '{0}'", model) });

        var created = config.CreateTime > DateTime.MinValue
            ? new DateTimeOffset(config.CreateTime, TimeSpan.Zero).ToUnixTimeSeconds()
            : 0L;
        var result = new Dictionary<String, Object?>
        {
            ["id"] = config.Code,
            ["object"] = "model",
            ["created"] = created,
            ["owned_by"] = config.ProviderInfo?.Code ?? "system",
        };
        return Content(JsonSerializer.Serialize(result, GatewayService.SnakeCaseOptions), "application/json");
    }

    /// <summary>通过密钥字符串直接校验 AppKey（用于 key 查询参数场景）</summary>
    private static AppKey? ValidateAppKeyBySecret(String secret)
    {
        if (String.IsNullOrWhiteSpace(secret)) return null;

        var appKey = AppKey.FindBySecret(secret.Trim());
        if (appKey == null || !appKey.Enable) return null;
        if (appKey.ExpireTime.Year > 2000 && appKey.ExpireTime < DateTime.Now) return null;

        return appKey;
    }
    #endregion

    #region OpenAI Chat Completions
    /// <summary>OpenAI Chat Completions 兼容接口。支持流式和非流式</summary>
    /// <param name="request">对话请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    [HttpPost("v1/chat/completions")]
    [SnakeCaseBody]
    public async Task ChatCompletionsAsync([FromBody] ChatCompletionRequest request, CancellationToken cancellationToken)
        => await ProcessChatAsync(request, GatewayProtocol.OpenAI, cancellationToken).ConfigureAwait(false);
    #endregion

    #region OpenAI Response API
    /// <summary>OpenAI Responses API 兼容接口。支持 input/instructions 与 output 数组协议</summary>
    /// <param name="request">Responses 原生请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    [HttpPost("v1/responses")]
    [SnakeCaseBody]
    public async Task ResponsesAsync([FromBody] OpenAIResponsesRequest request, CancellationToken cancellationToken)
    {
        if (request == null)
        {
            await WriteErrorAsync(400, "INVALID_REQUEST", "请求体不能为空", GatewayProtocol.OpenAIResponses).ConfigureAwait(false);
            return;
        }

        await ProcessChatAsync(request.ToChatRequest(), GatewayProtocol.OpenAIResponses, cancellationToken).ConfigureAwait(false);
    }
    #endregion

    #region Anthropic Messages API
    /// <summary>Anthropic Messages API 兼容接口。接受 Anthropic 原生格式请求（snake_case）并转换为内部统一模型</summary>
    /// <param name="request">Anthropic 原生请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <remarks>
    /// 与 OpenAI 的主要差异：system 为顶级独立字段，stop_sequences 对应 stop。
    /// 认证头 x-api-key 与 Bearer Token 均被支持，由 ValidateAppKey 统一处理。
    /// </remarks>
    [HttpPost("v1/messages")]
    [SnakeCaseBody]
    public async Task MessagesAsync([FromBody] AnthropicRequest request, CancellationToken cancellationToken)
        => await ProcessChatAsync(request, GatewayProtocol.Anthropic, cancellationToken).ConfigureAwait(false);

    /// <summary>Anthropic 令牌计数接口。兼容 POST /v1/messages/count_tokens</summary>
    /// <param name="request">Anthropic 原生请求</param>
    /// <returns>input_tokens 估算值</returns>
    [HttpPost("v1/messages/count_tokens")]
    [SnakeCaseBody]
    public IActionResult CountTokens([FromBody] AnthropicRequest request)
    {
        var appKey = gatewayService.ValidateAppKey(GetAuthKey());
        if (appKey == null)
            return Unauthorized(new { code = "INVALID_API_KEY", message = L.T("AppKey is invalid or disabled") });

        if (request == null)
            return BadRequest(new { code = "INVALID_REQUEST", message = L.T("Request body cannot be empty") });

        var chat = request.ToChatRequest();
        var tokens = TokenEstimator.EstimateTokens(chat.Messages) + TokenEstimator.EstimateTokens(((IChatRequest)request).Tools);
        var result = new Dictionary<String, Object?> { ["input_tokens"] = tokens };
        return Content(JsonSerializer.Serialize(result, GatewayService.SnakeCaseOptions), "application/json");
    }

    /// <summary>获取认证密钥。优先从 Authorization 头获取，回退到 x-api-key 头（Anthropic 协议兼容）</summary>
    /// <returns>认证字符串</returns>
    private String? GetAuthKey()
    {
        var auth = Request.Headers.Authorization.ToString();
        if (!String.IsNullOrWhiteSpace(auth)) return auth;

        // Anthropic 协议使用 x-api-key 头
        var xApiKey = Request.Headers["x-api-key"].ToString();
        if (!String.IsNullOrWhiteSpace(xApiKey)) return xApiKey;

        // Gemini 协议使用 x-goog-api-key 头或 key 查询参数
        var googleKey = Request.Headers["x-goog-api-key"].ToString();
        if (!String.IsNullOrWhiteSpace(googleKey)) return googleKey;
        if (Request.Query.TryGetValue("key", out var queryKey) && queryKey.Count > 0 && !String.IsNullOrWhiteSpace(queryKey[0]))
            return queryKey[0];

        return null;
    }
    #endregion

    #region Google Gemini API
    /// <summary>Google Gemini API 兼容接口。接受 Gemini 原生格式请求（camelCase）并转换为内部统一模型</summary>
    /// <param name="request">Gemini 原生请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <remarks>
    /// 与 OpenAI 的主要差异：contents 对应 messages，角色 model 对应 assistant，generationConfig 封装生成参数。
    /// Gemini 原生字段名为 camelCase，由 CamelCaseBodyAttribute 指示 GatewayJsonInputFormatter 使用对应选项。
    /// </remarks>
    [HttpPost("v1/gemini")]
    [CamelCaseBody]
    public async Task GeminiAsync([FromBody] GeminiRequest request, CancellationToken cancellationToken)
        => await ProcessChatAsync(request, GatewayProtocol.Gemini, cancellationToken).ConfigureAwait(false);

    /// <summary>Gemini 原生 generateContent 接口。模型编码来自 URL 路径</summary>
    /// <param name="model">模型编码，可带 models/ 前缀</param>
    /// <param name="request">Gemini 原生请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    [HttpPost("v1beta/models/{model}:generateContent")]
    [HttpPost("v1/models/{model}:generateContent")]
    [CamelCaseBody]
    public Task GeminiGenerateAsync(String model, [FromBody] GeminiRequest request, CancellationToken cancellationToken)
        => ProcessGeminiNativeAsync(model, request, false, cancellationToken);

    /// <summary>Gemini 原生 streamGenerateContent 接口。模型编码来自 URL 路径</summary>
    /// <param name="model">模型编码，可带 models/ 前缀</param>
    /// <param name="request">Gemini 原生请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    [HttpPost("v1beta/models/{model}:streamGenerateContent")]
    [HttpPost("v1/models/{model}:streamGenerateContent")]
    [CamelCaseBody]
    public Task GeminiStreamGenerateAsync(String model, [FromBody] GeminiRequest request, CancellationToken cancellationToken)
        => ProcessGeminiNativeAsync(model, request, true, cancellationToken);

    /// <summary>Gemini 原生令牌计数接口</summary>
    /// <param name="model">模型编码</param>
    /// <param name="request">Gemini 原生请求</param>
    /// <returns>totalTokens 估算值</returns>
    [HttpPost("v1beta/models/{model}:countTokens")]
    [HttpPost("v1/models/{model}:countTokens")]
    [CamelCaseBody]
    public IActionResult GeminiCountTokens(String model, [FromBody] GeminiRequest request)
    {
        var appKey = gatewayService.ValidateAppKey(GetAuthKey());
        if (appKey == null)
            return Unauthorized(new { code = "INVALID_API_KEY", message = L.T("AppKey is invalid or disabled") });
        if (request == null)
            return BadRequest(new { code = "INVALID_REQUEST", message = L.T("Request body cannot be empty") });

        request.Model = NormalizeGeminiModel(model);
        var chat = request.ToChatRequest();
        var tokens = TokenEstimator.EstimateTokens(chat.Messages) + TokenEstimator.EstimateTokens(chat.Tools);
        var result = new Dictionary<String, Object?> { ["totalTokens"] = tokens };
        return Content(JsonSerializer.Serialize(result, GatewayService.CamelCaseOptions), "application/json");
    }

    private async Task ProcessGeminiNativeAsync(String model, GeminiRequest request, Boolean stream, CancellationToken cancellationToken)
    {
        if (request == null)
        {
            await WriteErrorAsync(400, "INVALID_REQUEST", "请求体不能为空", GatewayProtocol.Gemini).ConfigureAwait(false);
            return;
        }

        request.Model = NormalizeGeminiModel(model);
        request.Stream = stream;
        await ProcessChatAsync(request, GatewayProtocol.Gemini, cancellationToken).ConfigureAwait(false);
    }

    private static String NormalizeGeminiModel(String model)
        => model.IsNullOrEmpty() ? "" : model.StartsWith("models/") ? model.Substring(7) : model;
    #endregion

    #region Ollama 原生协议（入站伪装）
    /// <summary>Ollama /api/chat 对话接口。接受 Ollama 原生格式请求（snake_case），流式输出 NDJSON</summary>
    /// <param name="request">Ollama 原生对话请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <remarks>
    /// 与 OpenAI 的差异：流式响应为 NDJSON（每行一个 JSON 对象），无 data: 前缀与 [DONE]；
    /// 消息字段为 message（非 choices[0].delta），末帧携带 done/done_reason/prompt_eval_count/eval_count。
    /// 工具透传：请求 tools 数组解析为 ChatTool 注入统一管道，由消息流执行服务端工具。
    /// </remarks>
    [HttpPost("api/chat")]
    [SnakeCaseBody]
    public async Task OllamaChatAsync([FromBody] OllamaChatRequest request, CancellationToken cancellationToken)
        => await ProcessChatAsync(request, GatewayProtocol.Ollama, cancellationToken).ConfigureAwait(false);

    /// <summary>Ollama /api/generate 生成接口。接受补全风格请求（prompt），流式输出 NDJSON response 帧</summary>
    /// <param name="request">Ollama 原生生成请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <remarks>内部将 prompt/system 包装为对话消息复用统一流程，响应按 generate 协议格式输出（response 顶级字段）</remarks>
    [HttpPost("api/generate")]
    [SnakeCaseBody]
    public async Task OllamaGenerateAsync([FromBody] OllamaGenerateRequest request, CancellationToken cancellationToken)
    {
        if (request == null)
        {
            await WriteErrorAsync(400, "INVALID_REQUEST", "请求体不能为空").ConfigureAwait(false);
            return;
        }

        // 包装为对话请求：system → system 消息，prompt → user 消息，复用统一对话流程
        var messages = new List<OllamaChatMessage>();
        if (!request.System.IsNullOrEmpty())
            messages.Add(new OllamaChatMessage { Role = "system", Content = request.System });
        var userMsg = new OllamaChatMessage { Role = "user", Content = request.Prompt };
        if (request.Images is { Length: > 0 })
            userMsg.Images = request.Images;
        messages.Add(userMsg);

        var chatReq = new OllamaChatRequest
        {
            Model = request.Model,
            Stream = request.Stream ?? true,
            Messages = messages,
            Options = request.Options,
            Format = request.Format,
            Think = request.Think,
            KeepAlive = request.KeepAlive?.ToLong(),
        };
        await ProcessChatAsync(chatReq, GatewayProtocol.OllamaGenerate, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Ollama /api/tags 模型列表。兼容 Ollama GET /api/tags 协议，按 AppKey 权限返回可用模型清单</summary>
    [HttpGet("api/tags")]
    public IActionResult OllamaTagsAsync()
    {
        if (!chatSetting.EnableGateway)
            return StatusCode(503, new { code = "GATEWAY_DISABLED", message = L.T("API gateway is closed") });

        var appKey = gatewayService.ValidateAppKey(GetAuthKey());
        if (appKey == null)
            return Unauthorized(new { code = "INVALID_API_KEY", message = L.T("AppKey is invalid or disabled") });

        var models = modelService.GetModelsForAppKey(appKey);
        var data = models.Select(m => new Dictionary<String, Object?>
        {
            ["name"] = m.Code,
            ["model"] = m.Code,
            ["modified_at"] = m.UpdateTime > DateTime.MinValue ? m.UpdateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'") : "1970-01-01T00:00:00Z",
            ["size"] = 0L,
            ["digest"] = "",
            ["details"] = new Dictionary<String, Object?>
            {
                ["format"] = "gguf",
                ["family"] = m.ProviderInfo?.Code,
                ["families"] = m.ProviderInfo != null ? new[] { m.ProviderInfo.Code } : Array.Empty<String>(),
                ["parameter_size"] = "unknown",
                ["quantization_level"] = "unknown",
            },
        }).ToList();

        return Content(JsonSerializer.Serialize(new Dictionary<String, Object> { ["models"] = data }, GatewayService.SnakeCaseOptions), "application/json");
    }

    /// <summary>Ollama /api/version 版本探测。与 Ollama 官方行为一致不做认证，供客户端启动探测</summary>
    [HttpGet("api/version")]
    public IActionResult OllamaVersionAsync() => Ok(new { version = "0.1.0" });

    /// <summary>Ollama /api/show 模型信息。返回模型元数据（details/capabilities 等）</summary>
    /// <param name="request">模型信息请求</param>
    [HttpPost("api/show")]
    [SnakeCaseBody]
    public IActionResult OllamaShowAsync([FromBody] OllamaShowRequest request)
    {
        if (!chatSetting.EnableGateway)
            return StatusCode(503, new { code = "GATEWAY_DISABLED", message = L.T("API gateway is closed") });

        var appKey = gatewayService.ValidateAppKey(GetAuthKey());
        if (appKey == null)
            return Unauthorized(new { code = "INVALID_API_KEY", message = L.T("AppKey is invalid or disabled") });

        if (request == null || request.Model.IsNullOrEmpty())
            return BadRequest(new { code = "INVALID_REQUEST", message = L.T("model cannot be empty") });

        var config = modelService.ResolveAvailableModelByCode(request.Model);
        if (config == null)
            return NotFound(new { code = "MODEL_NOT_FOUND", message = L.T("No available model found for '{0}'", request.Model) });
        if (!modelService.IsModelAllowed(appKey, config))
            return StatusCode(403, new { code = "MODEL_FORBIDDEN", message = L.T("The current key is not authorized to use model '{0}'", request.Model) });

        var capabilities = new List<String> { "completion", "chat" };
        if (config.SupportFunction) capabilities.Add("tools");
        if (config.SupportVision) capabilities.Add("vision");
        if (config.SupportThinking) capabilities.Add("reasoning");
        if (config.SupportEmbedding) capabilities.Add("embedding");

        var result = new Dictionary<String, Object?>
        {
            ["license"] = "",
            ["modelfile"] = "",
            ["parameters"] = "",
            ["template"] = "",
            ["details"] = new Dictionary<String, Object?>
            {
                ["format"] = "gguf",
                ["family"] = config.ProviderInfo?.Code,
                ["families"] = config.ProviderInfo != null ? new[] { config.ProviderInfo.Code } : Array.Empty<String>(),
                ["parameter_size"] = "unknown",
                ["quantization_level"] = "unknown",
            },
            ["model_info"] = new Dictionary<String, Object?>(),
            ["capabilities"] = capabilities,
        };
        return Content(JsonSerializer.Serialize(result, GatewayService.SnakeCaseOptions), "application/json");
    }

    /// <summary>Ollama /api/embed 嵌入接口（新版）。input 可为字符串或字符串数组，返回 embeddings 数组</summary>
    /// <param name="request">Ollama 嵌入请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    [HttpPost("api/embed")]
    [SnakeCaseBody]
    public async Task<IActionResult> OllamaEmbedAsync([FromBody] OllamaEmbedRequest request, CancellationToken cancellationToken)
    {
        if (request == null) return BadRequest(new { code = "INVALID_REQUEST", message = L.T("Request body cannot be empty") });

        var (forbid, config) = ValidateAndResolve(request.Model);
        if (forbid != null) return forbid;

        // input 支持字符串或字符串数组两种形式。System.Text.Json 绑定到 Object 时统一为 JsonElement
        IList<String> inputs;
        if (request.Input is String s)
            inputs = [s];
        else if (request.Input is JsonElement je)
        {
            if (je.ValueKind == JsonValueKind.String)
                inputs = [je.GetString() ?? ""];
            else if (je.ValueKind == JsonValueKind.Array)
                inputs = je.EnumerateArray().Select(e => e.GetString() ?? "").ToList();
            else
                return BadRequest(new { code = "INVALID_REQUEST", message = L.T("input cannot be empty") });
        }
        else
            return BadRequest(new { code = "INVALID_REQUEST", message = L.T("input cannot be empty") });

        try
        {
            using var client = modelService.CreateClient(config!);
            if (!config!.SupportEmbedding || client is not IEmbeddingClient ec)
                return BadRequest(new { code = "MODEL_UNSUPPORTED", message = L.T("Model '{0}' does not support embeddings", request.Model) });

            var resp = await ec.GenerateAsync(new EmbeddingRequest
            {
                Model = request.Model,
                Input = inputs,
                Dimensions = request.Dimensions,
            }, cancellationToken).ConfigureAwait(false);

            var embeddings = resp.Data.OrderBy(e => e.Index).Select(e => e.Embedding).ToList();
            return Ok(new Dictionary<String, Object?>
            {
                ["model"] = request.Model,
                ["embeddings"] = embeddings,
                ["total_duration"] = 0L,
                ["load_duration"] = 0L,
                ["prompt_eval_count"] = resp.Usage?.PromptTokens ?? 0,
            });
        }
        catch (Exception ex)
        {
            return StatusCode(502, new { code = "EMBEDDING_FAILED", message = ex.Message });
        }
    }

    /// <summary>Ollama /api/embeddings 嵌入接口（旧版兼容）。输入单个 prompt，返回单条 embedding</summary>
    /// <param name="request">Ollama 旧版嵌入请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    [HttpPost("api/embeddings")]
    [SnakeCaseBody]
    public async Task<IActionResult> OllamaEmbeddingsAsync([FromBody] OllamaEmbeddingsRequest request, CancellationToken cancellationToken)
    {
        if (request == null || request.Prompt.IsNullOrEmpty())
            return BadRequest(new { code = "INVALID_REQUEST", message = L.T("prompt cannot be empty") });

        var (forbid, config) = ValidateAndResolve(request.Model);
        if (forbid != null) return forbid;

        try
        {
            using var client = modelService.CreateClient(config!);
            if (!config!.SupportEmbedding || client is not IEmbeddingClient ec)
                return BadRequest(new { code = "MODEL_UNSUPPORTED", message = L.T("Model '{0}' does not support embeddings", request.Model) });

            var resp = await ec.GenerateAsync(new EmbeddingRequest
            {
                Model = request.Model,
                Input = [request.Prompt],
            }, cancellationToken).ConfigureAwait(false);

            var embedding = resp.Data.OrderBy(e => e.Index).FirstOrDefault()?.Embedding;
            return Ok(new Dictionary<String, Object?>
            {
                ["embedding"] = embedding,
            });
        }
        catch (Exception ex)
        {
            return StatusCode(502, new { code = "EMBEDDING_FAILED", message = ex.Message });
        }
    }
    #endregion

    #region 长任务保活
    /// <summary>快速返回阈值。任务在此时间内完成则走常规响应，保留原始状态码</summary>
    private static readonly TimeSpan KeepAliveDelay = TimeSpan.FromSeconds(15);

    /// <summary>保活间隔。超时未完成时每隔该时长向响应体写入一个空格</summary>
    private static readonly TimeSpan KeepAliveInterval = TimeSpan.FromSeconds(15);

    /// <summary>保活模式下的 JSON 序列化选项。与 MVC 默认一致使用 camelCase</summary>
    private static readonly JsonSerializerOptions KeepAliveJsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>等待长耗时任务并在等待期间保活连接。图像生成等非流式接口容易被反向代理按空闲超时掐断，
    /// 这里在超过 <see cref="KeepAliveDelay"/> 后先提交 200 并周期性写入空格（JSON 前导空白，不影响解析），
    /// 任务完成后再写入正文，从而避免 60 秒空闲断连。</summary>
    /// <typeparam name="T">结果类型</typeparam>
    /// <param name="work">实际工作。尚未开始等待时调用一次</param>
    /// <param name="onError">快速路径下的错误转换，保留各接口原有的状态码</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <param name="keepAliveDelay">快速返回阈值；为空使用默认 15 秒。仅供测试注入短间隔</param>
    /// <param name="keepAliveInterval">保活间隔；为空使用默认 15 秒。仅供测试注入短间隔</param>
    /// <returns>常规响应或已手写正文的空结果</returns>
    internal async Task<IActionResult> OkWithKeepAliveAsync<T>(Func<Task<T>> work, Func<Exception, IActionResult> onError, CancellationToken cancellationToken, TimeSpan? keepAliveDelay = null, TimeSpan? keepAliveInterval = null)
    {
        var delay = keepAliveDelay ?? KeepAliveDelay;
        var interval = keepAliveInterval ?? KeepAliveInterval;
        var task = work();

        // 快速完成：走常规响应，保留原有状态码与序列化行为
        if (await Task.WhenAny(task, Task.Delay(delay, cancellationToken)).ConfigureAwait(false) == task)
        {
            try
            {
                return Ok(await task.ConfigureAwait(false));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return onError(ex);
            }
        }

        // 慢请求：响应已开始提交，状态码固定为 200，后续错误以 JSON 错误体返回
        Response.StatusCode = StatusCodes.Status200OK;
        Response.ContentType = "application/json; charset=utf-8";
        Response.Headers["X-Accel-Buffering"] = "no";
        Response.Headers.CacheControl = "no-cache";
        await Response.WriteAsync(" ", cancellationToken).ConfigureAwait(false);
        await Response.Body.FlushAsync(cancellationToken).ConfigureAwait(false);

        while (!task.IsCompleted)
        {
            await Task.WhenAny(task, Task.Delay(interval, cancellationToken)).ConfigureAwait(false);
            if (task.IsCompleted) break;

            await Response.WriteAsync(" ", cancellationToken).ConfigureAwait(false);
            await Response.Body.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        Object payload;
        try
        {
            payload = (await task.ConfigureAwait(false))!;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            payload = new { error = new { code = "UPSTREAM_ERROR", message = ex.Message } };
        }

        await Response.WriteAsync(JsonSerializer.Serialize(payload, KeepAliveJsonOptions), cancellationToken).ConfigureAwait(false);
        return new EmptyResult();
    }
    #endregion

    #region 图像生成
    /// <summary>图像生成接口。按 model 字段路由到对应的图像生成服务商</summary>
    /// <param name="body">请求体，包含 model/prompt/size/n 等参数</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    [HttpPost("v1/images/generations")]
    [SnakeCaseBody]
    public async Task<IActionResult> ImageGenerationsAsync([FromBody] IDictionary<String, Object> body, CancellationToken cancellationToken)
    {
        var appKey = gatewayService.ValidateAppKey(GetAuthKey());
        if (appKey == null)
            return Unauthorized(new { code = "INVALID_API_KEY", message = L.T("AppKey is invalid or disabled") });

        // 解析请求参数
        body.TryGetValue("model", out var modelObj);
        body.TryGetValue("prompt", out var promptObj);
        var modelCode = modelObj?.ToString();
        var prompt = promptObj?.ToString();

        if (String.IsNullOrWhiteSpace(prompt))
            return BadRequest(new { code = "INVALID_REQUEST", message = L.T("prompt cannot be empty") });

        // 路由到模型
        var config = modelService.ResolveAvailableModelByCode(modelCode);
        if (config == null)
            return NotFound(new { code = "MODEL_NOT_FOUND", message = L.T("No available model found for '{0}'", modelCode) });
        if (!modelService.IsModelAllowed(appKey, config))
            return StatusCode(403, new { code = "MODEL_FORBIDDEN", message = L.T("The current key is not authorized to use model '{0}'", modelCode) });

        var size = body.TryGetValue("size", out var sizeObj) && sizeObj != null
            ? sizeObj.ToString()
            : chatSetting.DefaultImageSize;

        // 能力位校验：仅允许支持图像生成的模型通过
        if (!config!.SupportImage)
            return BadRequest(new { code = "MODEL_UNSUPPORTED", message = L.T("Model '{0}' does not support image generation", modelCode) });

        try
        {
            return await OkWithKeepAliveAsync<Object>(async () =>
            {
                using var imageClient = modelService.CreateClient(config)!;
                if (imageClient is IImageClient nativeClient)
                {
                    var imageRequest = new ImageGenerationRequest
                    {
                        Model = config.GetEffectiveModelCode(),
                        Prompt = prompt!,
                        N = body.TryGetValue("n", out var nObj) ? nObj?.ToInt() : null,
                        Size = size,
                        Quality = body.TryGetValue("quality", out var qObj) ? qObj?.ToString() : null,
                        Style = body.TryGetValue("style", out var styleObj) ? styleObj?.ToString() : null,
                        ResponseFormat = body.TryGetValue("response_format", out var rfObj) ? rfObj?.ToString() : null,
                        User = body.TryGetValue("user", out var userObj) ? userObj?.ToString() : null,
                        NegativePrompt = body.TryGetValue("negative_prompt", out var npObj) ? npObj?.ToString() : null,
                        Background = body.TryGetValue("background", out var bgObj) ? bgObj?.ToString() : null,
                        Moderation = body.TryGetValue("moderation", out var mdObj) ? mdObj?.ToString() : null,
                        OutputFormat = body.TryGetValue("output_format", out var ofObj) ? ofObj?.ToString() : null,
                        OutputCompression = body.TryGetValue("output_compression", out var ocObj) ? ocObj?.ToInt() : null,
                        SafetyFilterLevel = body.TryGetValue("safety_filter_level", out var sfObj) ? sfObj?.ToString() : null,
                        PersonGeneration = body.TryGetValue("person_generation", out var pgObj) ? pgObj?.ToString() : null,
                        Seed = body.TryGetValue("seed", out var sdObj) ? sdObj?.ToInt() : null,
                    };
                    var response = await nativeClient.TextToImageAsync(imageRequest, cancellationToken).ConfigureAwait(false);
                    return NormalizeImageGenerationResponse(response, prompt!);
                }

                // 回退：部分服务商仅支持通过聊天接口生成图像
                var fallback = await imageClient.GetResponseAsync(
                    [new AiChatMessage { Role = "user", Content = $"Generate an image: {prompt}. Size: {size}" }],
                    null,
                    cancellationToken).ConfigureAwait(false);

                return new
                {
                    created = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                    data = new[]
                    {
                        new
                        {
                            revised_prompt = prompt,
                            content = fallback.Messages?.FirstOrDefault()?.Message?.Content,
                        }
                    }
                };
            }, ex => StatusCode(502, new { code = "IMAGE_GENERATION_FAILED", message = ex.Message }), cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            return StatusCode(502, new { code = "IMAGE_GENERATION_FAILED", message = ex.Message });
        }
    }

    /// <summary>解析 JSON 文本为对象；非法 JSON 原样返回，交给上游返回可读错误而不是网关 500</summary>
    /// <param name="text">JSON 文本</param>
    /// <returns>解析后的对象；空文本返回 null</returns>
    private static Object? DecodeJsonOrText(String? text)
    {
        if (text.IsNullOrEmpty()) return null;

        try
        {
            return (Object?)JsonParser.Decode(text) ?? text;
        }
        catch
        {
            return text;
        }
    }

    /// <summary>将图像生成响应规范化为 OpenAI /v1/images/generations 结构</summary>
    /// <param name="response">各服务商图像响应</param>
    /// <param name="prompt">原始提示词</param>
    /// <returns>OpenAI 兼容响应对象</returns>
    internal static Object NormalizeImageGenerationResponse(ImageGenerationResponse? response, String prompt)
    {
        var created = response?.Created > DateTime.MinValue
            ? new DateTimeOffset(response.Created.ToUniversalTime()).ToUnixTimeSeconds()
            : DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        var data = response?.Data?.Select(item =>
        {
            var dic = new Dictionary<String, Object?>
            {
                ["url"] = item.Url,
                ["b64_json"] = item.B64Json,
                ["revised_prompt"] = item.RevisedPrompt ?? prompt,
            };
            if (!item.RaiFilteredReason.IsNullOrEmpty()) dic["rai_filtered_reason"] = item.RaiFilteredReason;
            return dic;
        }).ToList();

        if (data == null || data.Count == 0)
        {
            data =
            [
                new Dictionary<String, Object?>
                {
                    ["url"] = null,
                    ["b64_json"] = null,
                    ["revised_prompt"] = prompt,
                }
            ];
        }

        return new Dictionary<String, Object?>
        {
            ["created"] = created,
            ["data"] = data,
        };
    }
    #endregion

    #region 图像编辑
    /// <summary>图像编辑接口。解析 multipart/form-data，按 model 字段路由到对应的图像编辑服务商</summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    [HttpPost("v1/images/edits")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> ImageEditsAsync(CancellationToken cancellationToken)
    {
        var appKey = gatewayService.ValidateAppKey(GetAuthKey());
        if (appKey == null)
            return Unauthorized(new { code = "INVALID_API_KEY", message = L.T("AppKey is invalid or disabled") });

        // 从 multipart/form-data 中解析参数
        var form = await Request.ReadFormAsync(cancellationToken).ConfigureAwait(false);
        var modelCode = form["model"].FirstOrDefault();
        var prompt = form["prompt"].FirstOrDefault();
        var size = form["size"].FirstOrDefault() ?? chatSetting.DefaultImageSize;
        var imageFile = form.Files.GetFile("image");
        var maskFile = form.Files.GetFile("mask");

        if (String.IsNullOrWhiteSpace(prompt))
            return BadRequest(new { code = "INVALID_REQUEST", message = L.T("prompt cannot be empty") });

        if (imageFile == null || imageFile.Length == 0)
            return BadRequest(new { code = "INVALID_REQUEST", message = L.T("image file cannot be empty") });

        // 路由到模型
        var model = modelService.ResolveAvailableModelByCode(modelCode);
        if (model == null)
            return NotFound(new { code = "MODEL_NOT_FOUND", message = L.T("No available model found for '{0}'", modelCode) });
        if (!modelService.IsModelAllowed(appKey, model))
            return StatusCode(403, new { code = "MODEL_FORBIDDEN", message = L.T("The current key is not authorized to use model '{0}'", modelCode) });

        try
        {
            return await OkWithKeepAliveAsync<Object>(async () =>
            {
                using var editClient = modelService.CreateClient(model)!;
                if (!model.SupportImage || editClient is not IImageClient imageClient)
                    throw new NotSupportedException(L.T("Model '{0}' does not support image editing", model.Code));

                using var imageStream = imageFile.OpenReadStream();
                using var maskStream = maskFile != null && maskFile.Length > 0 ? maskFile.OpenReadStream() : null;

                var response = await imageClient.EditImageAsync(new ImageEditsRequest
                {
                    Model = model.GetEffectiveModelCode(),
                    Prompt = prompt!,
                    Size = size,
                    ImageStream = imageStream,
                    ImageFileName = String.IsNullOrWhiteSpace(imageFile.FileName) ? "image.png" : imageFile.FileName,
                    MaskStream = maskStream,
                    MaskFileName = maskFile != null && !String.IsNullOrWhiteSpace(maskFile.FileName) ? maskFile.FileName : "mask.png",
                }, cancellationToken).ConfigureAwait(false);

                return NormalizeImageEditResponse(response, prompt!);
            }, ex => ex is NotSupportedException
                ? BadRequest(new { code = "MODEL_UNSUPPORTED", message = ex.Message })
                : StatusCode(502, new { code = "IMAGE_EDIT_FAILED", message = ex.Message }), cancellationToken).ConfigureAwait(false);
        }
        catch (NotSupportedException ex)
        {
            return BadRequest(new { code = "MODEL_UNSUPPORTED", message = ex.Message });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return StatusCode(502, new { code = "IMAGE_EDIT_FAILED", message = ex.Message });
        }
    }
    #endregion

    #region 嵌入向量
    /// <summary>嵌入向量接口。兼容 OpenAI POST /v1/embeddings 协议</summary>
    /// <param name="request">嵌入请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    [HttpPost("v1/embeddings")]
    [SnakeCaseBody]
    public async Task<IActionResult> EmbeddingsAsync([FromBody] GatewayEmbeddingRequest request, CancellationToken cancellationToken)
    {
        if (request == null) return BadRequest(new { code = "INVALID_REQUEST", message = L.T("Request body cannot be empty") });

        // input 支持字符串或字符串数组（OpenAI 协议两种都要接受）
        var inputs = request.GetInputs();
        if (inputs == null || inputs.Count == 0)
            return BadRequest(new { code = "INVALID_REQUEST", message = L.T("input cannot be empty") });

        var (forbid, config) = ValidateAndResolve(request.Model);
        if (forbid != null) return forbid;

        try
        {
            using var client = modelService.CreateClient(config!);
            if (!config!.SupportEmbedding || client is not IEmbeddingClient ec)
                return BadRequest(new { code = "MODEL_UNSUPPORTED", message = L.T("Model '{0}' does not support embeddings", request.Model) });

            var resp = await ec.GenerateAsync(new EmbeddingRequest
            {
                Model = request.Model,
                Input = inputs,
                Dimensions = request.Dimensions,
                EncodingFormat = request.EncodingFormat,
                User = request.User,
            }, cancellationToken).ConfigureAwait(false);

            // 手工序列化：OpenAI 协议要求 snake_case（prompt_tokens/total_tokens），且 object 字段为必填
            var data = resp.Data.OrderBy(e => e.Index).Select(e => new Dictionary<String, Object?>
            {
                ["object"] = "embedding",
                ["index"] = e.Index,
                ["embedding"] = e.Embedding,
            }).ToList();
            var usage = new Dictionary<String, Object?>
            {
                ["prompt_tokens"] = resp.Usage?.PromptTokens ?? 0,
                ["total_tokens"] = resp.Usage?.TotalTokens ?? 0,
            };
            var result = new Dictionary<String, Object?>
            {
                ["object"] = "list",
                ["data"] = data,
                ["model"] = resp.Model ?? request.Model,
                ["usage"] = usage,
            };
            return Content(JsonSerializer.Serialize(result, GatewayService.SnakeCaseOptions), "application/json");
        }
        catch (Exception ex)
        {
            return StatusCode(502, new { code = "EMBEDDING_FAILED", message = ex.Message });
        }
    }
    #endregion

    #region 语音合成（TTS）
    /// <summary>语音合成接口。兼容 OpenAI POST /v1/audio/speech 协议，返回 audio/mpeg 流</summary>
    /// <param name="request">合成请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    [HttpPost("v1/audio/speech")]
    [SnakeCaseBody]
    public async Task<IActionResult> AudioSpeechAsync([FromBody] SpeechRequest request, CancellationToken cancellationToken)
    {
        if (request == null) return BadRequest(new { code = "INVALID_REQUEST", message = L.T("Request body cannot be empty") });
        if (String.IsNullOrEmpty(request.Input)) return BadRequest(new { code = "INVALID_REQUEST", message = L.T("input cannot be empty") });

        var (forbid, config) = ValidateAndResolve(request.Model);
        if (forbid != null) return forbid;

        try
        {
            using var client = modelService.CreateClient(config!);
            if (!config!.SupportSpeech || client is not ISpeechClient sc)
                return BadRequest(new { code = "MODEL_UNSUPPORTED", message = L.T("Model '{0}' does not support TTS", request.Model) });

            // 流式语音：stream_format=sse 时逐片返回 speech.audio.delta 事件
            if (request.StreamFormat.EqualIgnoreCase("sse"))
            {
                Response.ContentType = "text/event-stream";
                Response.Headers.Append("Cache-Control", "no-cache");
                Response.Headers.Append("X-Accel-Buffering", "no");

                await foreach (var chunk in sc.SpeechStreamAsync(request, cancellationToken).ConfigureAwait(false))
                {
                    var payload = new Dictionary<String, Object?>
                    {
                        ["type"] = "speech.audio.delta",
                        ["audio"] = Convert.ToBase64String(chunk),
                    };
                    var body = JsonSerializer.Serialize(payload, GatewayService.SnakeCaseOptions);
                    await Response.WriteAsync($"event: speech.audio.delta\ndata: {body}\n\n", Encoding.UTF8, cancellationToken).ConfigureAwait(false);
                    await Response.Body.FlushAsync(cancellationToken).ConfigureAwait(false);
                }

                var done = JsonSerializer.Serialize(new Dictionary<String, Object?> { ["type"] = "speech.audio.done" }, GatewayService.SnakeCaseOptions);
                await Response.WriteAsync($"event: speech.audio.done\ndata: {done}\n\n", Encoding.UTF8, cancellationToken).ConfigureAwait(false);
                await Response.Body.FlushAsync(cancellationToken).ConfigureAwait(false);
                return new EmptyResult();
            }

            var bytes = await sc.SpeechAsync(request, cancellationToken).ConfigureAwait(false);
            return File(bytes, ResolveAudioContentType(bytes, request.ResponseFormat));
        }
        catch (Exception ex)
        {
            return StatusCode(502, new { code = "SPEECH_FAILED", message = ex.Message });
        }
    }

    /// <summary>根据音频字节魔数推断 Content-Type。部分服务商忽略返回格式请求（如 Qwen-TTS 固定返回 wav），以实际字节为准</summary>
    /// <param name="bytes">音频字节流</param>
    /// <param name="requestedFormat">请求的格式，字节无法识别时据此兜底</param>
    /// <returns>MIME 类型</returns>
    internal static String ResolveAudioContentType(Byte[] bytes, String? requestedFormat)
    {
        if (bytes is { Length: >= 4 })
        {
            if (bytes[0] == 'R' && bytes[1] == 'I' && bytes[2] == 'F' && bytes[3] == 'F') return "audio/wav";
            if (bytes[0] == 'I' && bytes[1] == 'D' && bytes[2] == '3') return "audio/mpeg";
            // MP3 帧同步头：11 位全 1
            if (bytes[0] == 0xFF && (bytes[1] & 0xE0) == 0xE0) return "audio/mpeg";
            if (bytes[0] == 'O' && bytes[1] == 'g' && bytes[2] == 'g' && bytes[3] == 'S') return "audio/ogg";
            if (bytes[0] == 'f' && bytes[1] == 'L' && bytes[2] == 'a' && bytes[3] == 'C') return "audio/flac";
        }

        return (requestedFormat ?? "mp3") switch
        {
            "wav" => "audio/wav",
            "opus" => "audio/opus",
            "aac" => "audio/aac",
            "flac" => "audio/flac",
            "pcm" => "audio/pcm",
            _ => "audio/mpeg",
        };
    }
    #endregion

    #region 语音识别（STT）
    /// <summary>语音识别接口。兼容 OpenAI POST /v1/audio/transcriptions 协议（multipart/form-data）</summary>
    /// <param name="cancellationToken">取消令牌</param>
    [HttpPost("v1/audio/transcriptions")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> AudioTranscriptionsAsync(CancellationToken cancellationToken)
    {
        var form = await Request.ReadFormAsync(cancellationToken).ConfigureAwait(false);
        var modelCode = form["model"].FirstOrDefault();
        var file = form.Files.GetFile("file");

        if (file == null || file.Length == 0)
            return BadRequest(new { code = "INVALID_REQUEST", message = L.T("file cannot be empty") });

        var (forbid, config) = ValidateAndResolve(modelCode);
        if (forbid != null) return forbid;

        try
        {
            using var client = modelService.CreateClient(config!);
            if (!config!.SupportAudio || client is not ITranscriptionClient tc)
                return BadRequest(new { code = "MODEL_UNSUPPORTED", message = L.T("Model '{0}' does not support speech recognition", modelCode) });

            using var stream = file.OpenReadStream();
            var granularities = form["timestamp_granularities[]"];
            var req = new TranscriptionRequest
            {
                Model = modelCode,
                File = stream,
                FileName = file.FileName,
                Language = form["language"].FirstOrDefault(),
                Prompt = form["prompt"].FirstOrDefault(),
                ResponseFormat = form["response_format"].FirstOrDefault(),
                Temperature = Double.TryParse(form["temperature"].FirstOrDefault(), out var t) ? t : null,
                TimestampGranularities = granularities.Count > 0 ? granularities.ToArray() : null,
                ChunkingStrategy = DecodeJsonOrText(form["chunking_strategy"].FirstOrDefault()),
                Include = form["include[]"].Count > 0 ? form["include[]"].ToArray() : form["include"].Count > 0 ? form["include"].ToArray() : null,
            };
            var resp = await tc.TranscribeAsync(req, cancellationToken).ConfigureAwait(false);

            // 官方协议：text/srt/vtt 直接返回纯文本，json/verbose_json 返回 snake_case JSON
            var format = req.ResponseFormat;
            if (format is "text" or "srt" or "vtt")
                return Content(resp.Text ?? "", "text/plain");
            return Content(JsonSerializer.Serialize(resp, GatewayService.SnakeCaseOptions), "application/json");
        }
        catch (Exception ex)
        {
            return StatusCode(502, new { code = "TRANSCRIPTION_FAILED", message = ex.Message });
        }
    }
    #endregion

    #region 视频生成
    /// <summary>提交视频生成任务。POST /v1/video/generations，返回 task_id</summary>
    /// <param name="request">视频生成请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    [HttpPost("v1/video/generations")]
    [SnakeCaseBody]
    public async Task<IActionResult> VideoGenerationsAsync([FromBody] VideoGenerationRequest request, CancellationToken cancellationToken)
    {
        if (request == null) return BadRequest(new { code = "INVALID_REQUEST", message = L.T("Request body cannot be empty") });
        if (String.IsNullOrEmpty(request.Prompt)) return BadRequest(new { code = "INVALID_REQUEST", message = L.T("prompt cannot be empty") });

        var (forbid, config) = ValidateAndResolve(request.Model);
        if (forbid != null) return forbid;

        try
        {
            using var client = modelService.CreateClient(config!);
            if (!config!.SupportVideo || client is not IVideoClient vc)
                return BadRequest(new { code = "MODEL_UNSUPPORTED", message = L.T("Model '{0}' does not support video generation", request.Model) });

            var resp = await vc.SubmitVideoGenerationAsync(request, cancellationToken).ConfigureAwait(false);
            return Ok(resp);
        }
        catch (Exception ex)
        {
            return StatusCode(502, new { code = "VIDEO_GENERATION_FAILED", message = ex.Message });
        }
    }

    /// <summary>查询视频生成任务状态。GET /v1/video/generations/{taskId}?model=xxx</summary>
    /// <param name="taskId">任务编号</param>
    /// <param name="model">模型编码（用于定位服务商）</param>
    /// <param name="cancellationToken">取消令牌</param>
    [HttpGet("v1/video/generations/{taskId}")]
    public async Task<IActionResult> VideoTaskStatusAsync(String taskId, [FromQuery] String? model, CancellationToken cancellationToken)
    {
        if (String.IsNullOrEmpty(taskId)) return BadRequest(new { code = "INVALID_REQUEST", message = L.T("taskId cannot be empty") });

        var (forbid, config) = ValidateAndResolve(model);
        if (forbid != null) return forbid;

        try
        {
            using var client = modelService.CreateClient(config!);
            if (client is not IVideoClient vc)
                return BadRequest(new { code = "MODEL_UNSUPPORTED", message = L.T("Model '{0}' does not support video generation", model) });

            var resp = await vc.GetVideoTaskAsync(taskId, cancellationToken).ConfigureAwait(false);
            return Ok(resp);
        }
        catch (Exception ex)
        {
            return StatusCode(502, new { code = "VIDEO_TASK_FAILED", message = ex.Message });
        }
    }
    #endregion

    #region 重排序
    /// <summary>文档重排序。POST /v1/reranks（DashScope 兼容格式）</summary>
    /// <param name="request">重排请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    [HttpPost("v1/reranks")]
    [SnakeCaseBody]
    public async Task<IActionResult> RerankAsync([FromBody] GatewayRerankRequest request, CancellationToken cancellationToken)
    {
        if (request == null) return BadRequest(new { code = "INVALID_REQUEST", message = L.T("Request body cannot be empty") });

        // 兼容扁平形式与 DashScope 原生形式（input.query / input.documents + parameters）
        var query = request.Query ?? request.Input?.Query;
        var documents = request.Documents ?? request.Input?.Documents;
        if (String.IsNullOrEmpty(query)) return BadRequest(new { code = "INVALID_REQUEST", message = L.T("query cannot be empty") });
        if (documents == null || documents.Count == 0) return BadRequest(new { code = "INVALID_REQUEST", message = L.T("documents cannot be empty") });

        var (forbid, config) = ValidateAndResolve(request.Model);
        if (forbid != null) return forbid;

        try
        {
            using var client = modelService.CreateClient(config!);
            if (!config!.SupportRerank || client is not IRerankClient rc)
                return BadRequest(new { code = "MODEL_UNSUPPORTED", message = L.T("Model '{0}' does not support reranking", request.Model) });

            var resp = await rc.RerankAsync(new RerankRequest
            {
                Model = request.Model,
                Query = query!,
                Documents = documents,
                TopN = request.TopN ?? request.Parameters?.TopN,
                ReturnDocuments = request.ReturnDocuments ?? request.Parameters?.ReturnDocuments ?? true,
            }, cancellationToken).ConfigureAwait(false);

            // 按 DashScope 原生格式输出：output.results + usage.total_tokens（snake_case）
            var results = resp.Results.Select(r => new Dictionary<String, Object?>
            {
                ["index"] = r.Index,
                ["relevance_score"] = r.RelevanceScore,
                ["document"] = r.Document == null ? null : new Dictionary<String, Object?> { ["text"] = r.Document },
            }).ToList();
            var result = new Dictionary<String, Object?>
            {
                ["request_id"] = resp.RequestId,
                ["output"] = new Dictionary<String, Object?> { ["results"] = results },
                ["usage"] = new Dictionary<String, Object?> { ["total_tokens"] = resp.Usage?.TotalTokens ?? 0 },
            };
            return Content(JsonSerializer.Serialize(result, GatewayService.SnakeCaseOptions), "application/json");
        }
        catch (Exception ex)
        {
            return StatusCode(502, new { code = "RERANK_FAILED", message = ex.Message });
        }
    }
    #endregion

    #region 通用校验
    /// <summary>校验 AppKey 与模型可用性。返回 (错误响应, 模型配置)，错误响应不为空时调用方应直接 return</summary>
    /// <param name="modelCode">模型编码</param>
    /// <returns>错误响应或模型配置</returns>
    private (IActionResult? error, NewLife.ChatAI.Entity.ModelConfig? config) ValidateAndResolve(String? modelCode)
    {
        var appKey = gatewayService.ValidateAppKey(GetAuthKey());
        if (appKey == null)
            return (Unauthorized(new { code = "INVALID_API_KEY", message = L.T("AppKey is invalid or disabled") }), null);

        var config = modelService.ResolveAvailableModelByCode(modelCode);
        if (config == null)
            return (NotFound(new { code = "MODEL_NOT_FOUND", message = L.T("No available model found for '{0}'", modelCode) }), null);

        if (!modelService.IsModelAllowed(appKey, config))
            return (StatusCode(403, new { code = "MODEL_FORBIDDEN", message = L.T("The current key is not authorized to use model '{0}'", modelCode) }), null);

        return (null, config);
    }
    #endregion

    #region 辅助
    /// <summary>网关统一化：将协议专用请求转换为内部统一 ChatRequest。统一请求原样返回；各协议请求经 ToChatRequest 转换</summary>
    /// <param name="request">入站请求（可为各协议原生请求）</param>
    /// <returns>统一 ChatRequest，无法识别的类型原样返回</returns>
    private static IChatRequest NormalizeGatewayRequest(IChatRequest request)
    {
        if (request is ChatRequest) return request;
        if (request is ChatCompletionRequest cc) return cc.ToChatRequest();
        if (request is AnthropicRequest ar) return ar.ToChatRequest();
        if (request is GeminiRequest gr) return gr.ToChatRequest();
        if (request is OllamaChatRequest oc) return oc.ToChatRequest();
        // Bedrock Converse 入站：A-94 网关统一化方案补全（原未接线，过滤器链修改会被静默丢弃）；DashScope 原生请求场景罕见且无 ToChatRequest，暂不纳入
        if (request is BedrockRequest br) return br.ToChatRequest();
        return request;
    }

    /// <summary>核心对话处理逻辑。认证、模型路由、根据协议格式化流式/非流式响应，由各协议端点共用</summary>
    /// <param name="request">对话请求（可以是各协议原生请求，均实现 IChatRequest）</param>
    /// <param name="protocol">目标响应协议（OpenAI / Anthropic / Gemini）</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task ProcessChatAsync(IChatRequest request, GatewayProtocol protocol, CancellationToken cancellationToken)
    {
        // OpenAI 仅在 stream_options.include_usage=true 时输出 usage；必须在协议统一化之前读取
        var includeUsage = request is ChatCompletionRequest { StreamOptions: { } streamOptions } &&
            streamOptions.TryGetValue("include_usage", out var includeFlag) && includeFlag.ToBoolean();
        var responsesRequest = request["OpenAIResponsesRequest"] as OpenAIResponsesRequest;

        // 认证校验（支持 Authorization: Bearer 和 x-api-key 两种方式）
        var appKey = gatewayService.ValidateAppKey(GetAuthKey());
        if (appKey == null)
        {
            await WriteErrorAsync(401, "INVALID_API_KEY", "AppKey 无效或已禁用", protocol).ConfigureAwait(false);
            return;
        }

        // 网关统一化：协议专用请求（Anthropic/Gemini/Ollama 等）先转为内部统一 ChatRequest，
        // 使过滤器链与消息流工作于统一对象——协议请求的 Messages 适配器修改不再被静默丢弃（A-94 方案）
        request = NormalizeGatewayRequest(request);

        // 模型路由
        var config = modelService.ResolveAvailableModelByCode(request.Model);
        if (config == null)
        {
            await WriteErrorAsync(404, "MODEL_NOT_FOUND", $"未找到可用模型 '{request.Model}'", protocol).ConfigureAwait(false);
            return;
        }
        if (!modelService.IsModelAllowed(appKey, config))
        {
            await WriteErrorAsync(403, "MODEL_FORBIDDEN", $"当前密钥无权使用模型 '{request.Model}'", protocol).ConfigureAwait(false);
            return;
        }

        // 网关对话记录：领域模式开启时自动记录（收集流式输出内容）
        var enableRecording = chatSetting.EnableGatewayDomainMode;
        var contentBuilder = enableRecording ? new StringBuilder() : null;
        var thinkingBuilder = enableRecording ? new StringBuilder() : null;

        try
        {
            // 开启对话记录时预创建会话，确保 UsageRecord 可关联到对应会话
            if (enableRecording)
            {
                var conversation = gatewayService.CreateGatewayConversation(request, config, appKey);
                if (conversation != null)
                {
                    conversation.Insert();

                    request.ConversationId = conversation.Id.ToString();
                }
            }

            var clientIp = GetClientIp();
            var environment = new ChatEnvironment
            {
                Platform = "API",
                TimeZoneId = Request.Headers["X-Client-Timezone"].FirstOrDefault(),
                ClientIp = clientIp,
                Location = locationResolver?.Resolve(appKey.UserId, clientIp, Request.Headers["X-Client-City"].FirstOrDefault()),
            };
            var messages = gatewayService.BuildContextMessages(request, appKey, config, chatSetting.EnableGatewayDomainMode, environment: environment);
            var convId = request.ConversationId.ToLong();

            if (request.Stream)
            {
                // Ollama 协议使用 NDJSON 流式（每行一个 JSON 对象），其余协议使用 SSE
                var isOllama = protocol is GatewayProtocol.Ollama or GatewayProtocol.OllamaGenerate;
                Response.Headers.Append("Content-Type", isOllama ? "application/x-ndjson" : "text/event-stream");
                Response.Headers.Append("Cache-Control", "no-cache");
                Response.Headers.Append("Connection", "keep-alive");
                Response.Headers.Append("X-Accel-Buffering", "no");  // 告知 Nginx 等反向代理禁用响应缓冲，保证 SSE 实时推送

                // 同一流的所有块共用同一个响应 id，OpenAI 官方 SDK 要求块内 id 非空
                var responseId = $"chatcmpl-{Guid.NewGuid():N}";

                // Anthropic 使用独立编码器维护内容块索引与生命周期
                AnthropicStreamEncoder? anthropicEncoder = null;
                if (protocol == GatewayProtocol.Anthropic)
                {
                    anthropicEncoder = new AnthropicStreamEncoder($"msg_{Guid.NewGuid():N}", request.Model ?? config.Code);
                    foreach (var sseEvent in anthropicEncoder.Start())
                        await WriteSseAsync(sseEvent, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    // 输出流式开始事件（当前仅 Anthropic 需要，保留扩展点）
                    foreach (var sseEvent in GatewayService.FormatStreamStart(request.Model ?? config.Code, protocol))
                        await WriteSseAsync(sseEvent, cancellationToken).ConfigureAwait(false);
                }

                // OpenAI 首个增量块携带 role=assistant，官方 SDK 依赖该字段建立助手消息
                if (protocol == GatewayProtocol.OpenAI)
                {
                    var roleChunk = GatewayService.FormatOpenAIRoleChunk(responseId, request.Model ?? config.Code);
                    await Response.WriteAsync(roleChunk, Encoding.UTF8, cancellationToken).ConfigureAwait(false);
                    await Response.Body.FlushAsync(cancellationToken).ConfigureAwait(false);
                }

                // Responses API 使用独立的事件模型（response.created/output_text.delta/completed）
                OpenAIResponsesStreamEncoder? responsesEncoder = null;
                if (protocol == GatewayProtocol.OpenAIResponses)
                {
                    responsesEncoder = new OpenAIResponsesStreamEncoder(responseId, request.Model ?? config.Code, responsesRequest);
                    foreach (var sseEvent in responsesEncoder.Start())
                        await WriteSseAsync(sseEvent, cancellationToken).ConfigureAwait(false);
                }

                UsageDetails? lastUsage = null;
                // 记录本轮是否发出过工具调用事件，供 ConvertEventToChunk 决定 message_done 是否输出 finish_reason
                var hasToolCalls = false;
                // 最终轮真实 finish_reason，供 Anthropic 编码器输出正确的 stop_reason
                String? lastFinishReason = null;
                // 并行工具调用的 OpenAI index：按首次出现顺序分配，避免多个调用挤在 index=0
                var toolIndexes = new Dictionary<String, Int32>(StringComparer.Ordinal);
                var streamState = new GatewayStreamState();
                var usageRecorded = false;
                await foreach (var ev in gatewayMessageFlow.StreamGatewayAsync(messages, config, appKey.UserId, convId, request, cancellationToken).ConfigureAwait(false))
                {
                    // 终态只处理一次；之后继续消费（让上游完成保存等收尾），但不再写出任何帧。
                    if (!streamState.TryAccept(ev)) continue;

                    if (ev.Type == "error")
                    {
                        if (responsesEncoder != null)
                        {
                            foreach (var sseEvent in responsesEncoder.OnEvent(ev))
                                await WriteSseAsync(sseEvent, cancellationToken).ConfigureAwait(false);
                        }
                        else if (anthropicEncoder != null)
                        {
                            foreach (var sseEvent in anthropicEncoder.OnEvent(ev))
                                await WriteSseAsync(sseEvent, cancellationToken).ConfigureAwait(false);
                        }
                        else
                        {
                var errorFrame = GatewayService.FormatStreamError(protocol, ev.Code, ev.Error ?? ev.Message, retryAfterSeconds: ev.RetryAfterSeconds);
                            if (errorFrame != null)
                                await WriteSseAsync(errorFrame, cancellationToken).ConfigureAwait(false);
                        }
                        continue;
                    }

                    // 服务端已执行的内部工具事件只用于 Web 轨迹/进度，不能进入网关协议输出，也不能据此提前输出工具结束原因。
                    if (ev.IsInternal) continue;
                    // 客户端工具参数统一在 tool_call_done 的完整终态下发：start 可能只带首片分片或与 done 重复，
                    // 清空后 Responses/Anthropic 编码器与 OpenAI/Gemini/Ollama 块转换都不会重复拼接或只剩分片。
                    if (ev.Type == "tool_call_start") ev.Arguments = null;

                    if (enableRecording)
                    {
                        if (ev.Type == "content_delta")
                            contentBuilder!.Append(ev.Content);
                        else if (ev.Type == "thinking_delta")
                            thinkingBuilder!.Append(ev.Content);
                    }
                    if (ev.Usage != null) lastUsage = ev.Usage;
                    // 成功终态 usage 一旦确定就先幂等落账，再写消息终态/结束帧；写响应时取消也不会漏记，且整次请求只记一次。
                    if (ev.Type == "message_done" && !usageRecorded)
                    {
                        gatewayService.RecordUsage(appKey, config, convId, lastUsage);
                        usageRecorded = true;
                    }
                    if (ev.Type == "message_done" && !ev.FinishReason.IsNullOrEmpty())
                        // 没有待客户端执行的工具时，不把服务端工具轮的 tool_calls 结束原因透给客户端（Anthropic stop_reason 同理）
                        lastFinishReason = ev.FinishReason.EqualIgnoreCase("tool_calls") && !hasToolCalls ? "stop" : ev.FinishReason;

                    if (ev.Type == "tool_call_start" || ev.Type == "tool_call_done" || ev.Type == "tool_call_error")
                        hasToolCalls = true;
                    // 没有待客户端执行的工具时，不把服务端工具轮的 tool_calls 结束原因透给客户端（Anthropic stop_reason 同理）
                    if (ev.Type == "message_done" && !hasToolCalls && ev.FinishReason.EqualIgnoreCase("tool_calls"))
                        ev.FinishReason = "stop";

                    if (responsesEncoder != null)
                    {
                        foreach (var sseEvent in responsesEncoder.OnEvent(ev))
                            await WriteSseAsync(sseEvent, cancellationToken).ConfigureAwait(false);
                    }
                    else if (anthropicEncoder != null)
                    {
                        foreach (var sseEvent in anthropicEncoder.OnEvent(ev))
                            await WriteSseAsync(sseEvent, cancellationToken).ConfigureAwait(false);
                    }
                    else
                    {
                        // Gemini/Ollama 的工具调用必须一次性完整下发，跳过空参数 start，只输出带完整参数的 done
                        if (!GatewayService.SkipToolCallStart(protocol, ev.Type))
                        {
                            var toolIndex = 0;
                            if (!ev.ToolCallId.IsNullOrEmpty() && !toolIndexes.TryGetValue(ev.ToolCallId!, out toolIndex))
                            {
                                toolIndex = toolIndexes.Count;
                                toolIndexes[ev.ToolCallId!] = toolIndex;
                            }
                            var chunk = GatewayService.ConvertEventToChunk(ev, request.Model ?? config.Code, hasToolCalls, toolIndex);
                            if (chunk != null)
                            {
                                chunk.Id ??= responseId;
                                await WriteStreamChunkAsync(chunk, protocol, includeUsage, cancellationToken).ConfigureAwait(false);
                            }
                        }
                    }
                }

                // 只有收到成功的 message_done 才允许收尾；error、取消或没有 done 的 EOF 都不补正常终态。
                if (streamState.ShouldCompleteSuccess)
                {
                    // 结束事件由各协议编码器输出（幂等），其余协议使用通用结束标记
                    if (responsesEncoder != null)
                    {
                        foreach (var sseEvent in responsesEncoder.Complete())
                            await WriteSseAsync(sseEvent, cancellationToken).ConfigureAwait(false);
                    }
                    else if (anthropicEncoder != null)
                    {
                        foreach (var sseEvent in anthropicEncoder.Complete(lastFinishReason ?? (hasToolCalls ? "tool_calls" : null), lastUsage))
                            await WriteSseAsync(sseEvent, cancellationToken).ConfigureAwait(false);
                    }
                    else
                    {
                        // 输出流式结束标记
                        var endMarker = GatewayService.FormatStreamEnd(protocol);
                        if (endMarker != null)
                            await Response.WriteAsync(endMarker, Encoding.UTF8, cancellationToken).ConfigureAwait(false);
                    }
                    await Response.Body.FlushAsync(cancellationToken).ConfigureAwait(false);
                }

                // 收尾兜底只在成功终态且尚未落账时执行；正常路径已在 message_done 写结束帧之前落账，不会重复计费。
                if (!usageRecorded && streamState.ShouldCompleteSuccess)
                {
                    gatewayService.RecordUsage(appKey, config, convId, lastUsage);
                    usageRecorded = true;
                }
                // 网关对话记录
                if (enableRecording)
                    await gatewayService.RecordGatewayConversationAsync(request, config, appKey, contentBuilder!.ToString(), thinkingBuilder!.ToString(), lastUsage).ConfigureAwait(false);
            }
            else
            {
                // 非流式：聚合完整响应 → 写出 JSON → 用量/对话记录
                var result = await gatewayMessageFlow.CompletionGatewayAsync(messages, config, appKey.UserId, convId, request, cancellationToken).ConfigureAwait(false);
                Response.ContentType = "application/json";
                var body = protocol == GatewayProtocol.OpenAIResponses
                    ? OpenAIResponsesResponse.From(result, responsesRequest).ToJson()
                    : GatewayService.FormatResponse(result, protocol);
                // 成功 result.Usage 已确定：先落账再写响应，写响应被取消也不漏记；随后不再重复记录。
                gatewayService.RecordUsage(appKey, config, convId, result.Usage);
                await Response.WriteAsync(body, Encoding.UTF8, cancellationToken).ConfigureAwait(false);

                // 网关对话记录
                if (enableRecording)
                {
                    var thinking = result.Messages?.FirstOrDefault()?.Message?.ReasoningContent;
                    await gatewayService.RecordGatewayConversationAsync(request, config, appKey, result.Text, thinking, result.Usage).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // 客户端/宿主取消：不再补任何成功或错误收尾，由连接关闭结束流。
        }
        catch (GatewayFlowException ex)
        {
            // 非流式上游失败保留核心错误码与消息，按对应 HTTP 状态返回协议错误信封。
            await WriteErrorAsync(ex.StatusCode, ex.Code, ex.Message, protocol, ex.RetryAfterSeconds).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("限流"))
        {
            await WriteErrorAsync(429, "RATE_LIMITED", ex.Message, protocol).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            var statusCode = (Int32?)ex.StatusCode ?? 502;
            await WriteErrorAsync(statusCode, "MODEL_UNAVAILABLE", ex.Message, protocol).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // 兜底：捕获来自后端的 ApiException 等非 HttpRequestException 异常，统一返回 502
            await WriteErrorAsync(502, "MODEL_UNAVAILABLE", ex.Message, protocol).ConfigureAwait(false);
        }
    }

    /// <summary>将流式块按协议格式写入 SSE 响应</summary>
    /// <param name="chunk">内部统一流式块</param>
    /// <param name="protocol">目标协议</param>
    /// <param name="includeUsage">OpenAI 是否输出 usage 块</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task WriteStreamChunkAsync(ChatResponse chunk, GatewayProtocol protocol, Boolean includeUsage, CancellationToken cancellationToken)
    {
        foreach (var sseEvent in GatewayService.FormatStreamEvents(chunk, protocol, includeUsage))
            await WriteSseAsync(sseEvent, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>写入一条完整 SSE 事件并立即刷新</summary>
    /// <param name="sseEvent">已格式化的 SSE 文本</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task WriteSseAsync(String sseEvent, CancellationToken cancellationToken)
    {
        await Response.WriteAsync(sseEvent, Encoding.UTF8, cancellationToken).ConfigureAwait(false);
        await Response.Body.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>写入错误响应</summary>
    /// <param name="statusCode">HTTP 状态码</param>
    /// <param name="code">错误码</param>
    /// <param name="message">错误描述</param>
    /// <param name="protocol">目标协议，决定错误信封格式</param>
    /// <param name="retryAfterSeconds">上游 Retry-After 等待秒数；无则 null</param>
    private async Task WriteErrorAsync(Int32 statusCode, String code, String message, GatewayProtocol protocol = GatewayProtocol.OpenAI, Int32? retryAfterSeconds = null)
    {
        // 流式响应已开始后既不能再改状态码，也不能把裸 JSON 追加进协议流；流内错误由 error 事件处理。
        if (Response.HasStarted) return;

        Response.StatusCode = statusCode;
        Response.ContentType = "application/json";
        if (retryAfterSeconds is > 0)
            Response.Headers["Retry-After"] = retryAfterSeconds.Value.ToString(CultureInfo.InvariantCulture);

        var traceId = HttpContext.TraceIdentifier;
        var body = GatewayService.FormatError(protocol, statusCode, code, message, traceId, retryAfterSeconds);

        await Response.WriteAsync(body, Encoding.UTF8).ConfigureAwait(false);
    }

    private static Object NormalizeImageEditResponse(ImageGenerationResponse? response, String prompt)
    {
        var created = response?.Created > DateTime.MinValue
            ? new DateTimeOffset(response.Created.ToUniversalTime()).ToUnixTimeSeconds()
            : DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        var data = response?.Data?.Select(item => new
        {
            revised_prompt = item.RevisedPrompt ?? prompt,
            content = GetImageContent(item),
            url = item.Url,
            b64_json = item.B64Json,
        }).ToArray();

        return new
        {
            created,
            data = data is { Length: > 0 }
                ? data
                : new[]
                {
                    new
                    {
                        revised_prompt = prompt,
                        content = (String?)null,
                        url = (String?)null,
                        b64_json = (String?)null,
                    }
                }
        };
    }

    private static String? GetImageContent(ImageData item)
    {
        if (!String.IsNullOrWhiteSpace(item.Content)) return item.Content;
        if (!String.IsNullOrWhiteSpace(item.Url)) return item.Url;
        if (!String.IsNullOrWhiteSpace(item.B64Json)) return $"data:image/png;base64,{item.B64Json}";

        return null;
    }
    #endregion
}
