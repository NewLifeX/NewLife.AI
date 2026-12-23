using System.Net;
using System.Runtime.CompilerServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using NewLife.AI.Clients;
using NewLife.AI.Clients.Anthropic;
using NewLife.AI.Clients.Gemini;
using NewLife.AI.Clients.Ollama;
using NewLife.AI.Clients.OpenAI;
using NewLife.AI.Tools;
using NewLife.Collections;
using NewLife.Cube.Entity;
using NewLife.Serialization;
using ILog = NewLife.Log.ILog;

namespace NewLife.ChatAI.Services;

/// <summary>网关响应协议格式枚举</summary>
public enum GatewayProtocol
{
    /// <summary>OpenAI Chat Completions 协议</summary>
    OpenAI,

    /// <summary>OpenAI Responses API 协议（POST /v1/responses）</summary>
    OpenAIResponses,

    /// <summary>Anthropic Messages API 协议</summary>
    Anthropic,

    /// <summary>Google Gemini API 协议</summary>
    Gemini,

    /// <summary>Ollama /api/chat 原生协议（NDJSON 流式，message 字段风格）</summary>
    Ollama,

    /// <summary>Ollama /api/generate 原生协议（NDJSON 流式，response 字段风格）</summary>
    OllamaGenerate,
}

/// <summary>网关流式事件终态状态。终态只接受一次，之后的事件不再写出，也不得再追加成功收尾。</summary>
public sealed class GatewayStreamState
{
    /// <summary>是否已进入终态（成功或失败）</summary>
    public Boolean IsTerminal { get; private set; }

    /// <summary>是否收到成功的 message_done</summary>
    public Boolean Completed { get; private set; }

    /// <summary>是否收到错误事件</summary>
    public Boolean Failed { get; private set; }

    /// <summary>是否允许执行协议成功收尾（Complete / FormatStreamEnd）</summary>
    public Boolean ShouldCompleteSuccess => Completed && !Failed;

    /// <summary>判断事件是否仍应处理。首次 error/message_done 会被接受并标记终态，之后的事件一律忽略。</summary>
    /// <param name="evt">内部流式事件</param>
    /// <returns>true 表示事件仍应写出；false 表示终态之后晚到，应丢弃</returns>
    public Boolean TryAccept(ChatStreamEvent evt)
    {
        if (IsTerminal) return false;

        if (evt.Type == "error")
        {
            IsTerminal = true;
            Failed = true;
        }
        else if (evt.Type == "message_done")
        {
            IsTerminal = true;
            Completed = true;
        }

        return true;
    }
}

/// <summary>API 网关服务。按 model 字段路由到对应的模型提供商，支持认证校验和限流重试</summary>
/// <remarks>实例化网关服务</remarks>
/// <param name="usageService">用量统计服务</param>
/// <param name="modelService">模型服务。统一负责模型可用性判断与 IChatClient 创建</param>
/// <param name="chatPolicies">步骤请求整形策略（截断、压缩、Token 兜底与配对修复）</param>
/// <param name="chatSetting">对话配置</param>
/// <param name="log">日志</param>
public class GatewayService(UsageService usageService, ModelService modelService, IEnumerable<IStepRequestPolicy>? chatPolicies, ChatSetting chatSetting, ILog log, IProviderStatusManager? providerStatus = null)
{
    #region 属性
    /// <summary>步骤请求整形策略（截断、压缩、Token 兜底与配对修复），由 DI 解析</summary>
    private readonly IReadOnlyList<IStepRequestPolicy> _chatPolicies = chatPolicies?.ToArray() ?? [];

    /// <summary>重试最大等待时间（秒）</summary>
    private const Int32 MaxRetryDelaySec = 30;

    private readonly IProviderStatusManager? _providerStatus = providerStatus;

    /// <summary>snake_case 序列化选项。用于写出符合 OpenAI / Anthropic 协议的响应体</summary>
    public static readonly JsonSerializerOptions SnakeCaseOptions;

    /// <summary>camelCase 序列化选项。用于写出符合 Gemini 协议的响应体</summary>
    public static readonly JsonSerializerOptions CamelCaseOptions;
    #endregion

    #region 构造
    static GatewayService()
    {
        var snake = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        SystemJson.Apply(snake, true);
        SnakeCaseOptions = snake;

        var camel = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        SystemJson.Apply(camel, true);
        CamelCaseOptions = camel;
    }
    #endregion

    #region 认证
    /// <summary>校验配额是否允许调用。超限时抛出 QuotaExceededException；通过时返回软警告信息（null 表示无警告）。
    /// 基类不做任何检查（ChatAI 无配额功能），由 StarChat GatewayService2 重写实现商用配额逻辑</summary>
    /// <param name="appKey">应用密钥</param>
    /// <returns>软警告信息，用于写入 X-RateLimit-Warning 响应头；null 表示无警告</returns>
    public virtual String? ValidateQuota(AppKey? appKey) => null;

    /// <summary>校验 AppKey 并返回对应实体</summary>
    /// <param name="authorization">Authorization 头的值，格式为 Bearer sk-xxx</param>
    /// <returns>有效的 AppKey 实体，无效时返回 null</returns>
    public AppKey? ValidateAppKey(String? authorization)
    {
        if (String.IsNullOrWhiteSpace(authorization)) return null;

        // 解析 Bearer Token
        var secret = authorization;
        if (secret.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            secret = secret[7..].Trim();

        if (String.IsNullOrWhiteSpace(secret)) return null;

        var appKey = FindAppKey(secret);
        if (appKey == null) return null;

        // 检查启用状态
        if (!appKey.Enable) return null;

        // 检查过期时间
        if (appKey.ExpireTime.Year > 2000 && appKey.ExpireTime < DateTime.Now) return null;

        return appKey;
    }

    /// <summary>按密钥查找应用密钥。测试可重写以隔离数据库</summary>
    /// <param name="secret">已去除 Bearer 前缀的密钥</param>
    /// <returns>应用密钥实体，不存在时返回 null</returns>
    protected internal virtual AppKey? FindAppKey(String secret) => AppKey.FindBySecret(secret);

    #endregion

    #region 消息构建
    /// <summary>为网关请求构建上下文消息列表。注入系统提示词（AppKey系统指令 + 领域模式下的用户/项目信息），过滤请求中原有系统消息。
    /// 领域模式关闭（纯净转发）时仅注入 AppKey 业务角色指令与客户端系统消息，不注入用户/项目上下文</summary>
    /// <param name="request">网关请求</param>
    /// <param name="appKey">应用密钥</param>
    /// <param name="config">模型配置</param>
    /// <param name="domainMode">是否领域模式。false=纯净转发，仅保留密钥业务角色；true=注入用户/项目信息（领域智能体）</param>
    /// <param name="includeProject">是否注入项目角色与约束</param>
    /// <param name="includeUser">是否注入用户基本信息与个性化设置</param>
    /// <param name="environment">本轮环境信息（平台/时区/位置/语言）。为空时按服务器本地时区与当前 UI 文化生成</param>
    /// <returns>上下文消息列表</returns>
    public IList<AiChatMessage> BuildContextMessages(IChatRequest request, AppKey appKey, ModelConfig config, Boolean domainMode = true, Boolean includeProject = true, Boolean includeUser = true, ChatEnvironment? environment = null)
    {
        var messages = new List<AiChatMessage>();

        // 收集请求中的客户端系统提示词
        // Content 反序列化后可能是 String、JsonElement（System.Text.Json 原生）或 IList<Object>（NewLife SystemJson）
        // 用 GetMessageText() 统一提取文本，避免 as String 在 JsonElement 场景静默返回 null
        var clientSysParts = (request.Messages ?? [])
            .Where(m => m.Role?.Equals("system", StringComparison.OrdinalIgnoreCase) == true)
            .Select(m => GetMessageText(m.Content))
            .Where(c => !String.IsNullOrWhiteSpace(c))
            .ToList();

        // 合并系统消息：优先级从高到低为 AppKey系统指令 > 领域信息 > 客户端注入
        // AppKey.SystemPrompt 置于最前，定义业务角色与场景约束，后续各层可叠加但不应覆盖
        var sysParts = new List<String>();
        if (!String.IsNullOrWhiteSpace(appKey.SystemPrompt))
            sysParts.Add(appKey.SystemPrompt.Trim());

        // 领域模式：根据接入类型选择系统消息版本（纯净转发模式跳过，避免泄露用户/项目上下文）
        // - 个人密钥（ProjectId == 0）：注入用户信息 + 个性化设置，与 Web 一致
        // - 项目密钥（ProjectId > 0）：融合"项目 + 个人"双维系统提示词
        //   （个人由 GatewayController 按请求顶层 user 字段解析、限项目成员后注入 ResolvedUserId）
        if (domainMode)
        {
#if STARCHAT
            var sysMsg = appKey.ProjectId > 0
                ? MessageFlow.BuildSystemMessageForGateway(ResolveGatewayUserId(request), appKey.ProjectId, config, includeProject: includeProject, includeUser: includeUser, environment: environment)
                : MessageFlow.BuildSystemMessageForGateway(appKey.UserId, 0, config, includeProject: includeProject, includeUser: includeUser, environment: environment);
#else
            var sysMsg = MessageFlow.BuildSystemMessage(appKey.UserId, config, environment: environment);
#endif
            if (sysMsg != null)
            {
                var sysMsgText = GetMessageText(sysMsg.Content);
                if (!String.IsNullOrWhiteSpace(sysMsgText))
                    sysParts.Add(sysMsgText);
            }
        }

        sysParts.AddRange(clientSysParts);

        if (sysParts.Count > 0)
            messages.Add(new AiChatMessage { Role = "system", Content = String.Join("\n\n", sysParts) });

        // 添加请求中的非系统对话消息
        foreach (var msg in request.Messages ?? [])
        {
            if (msg.Role?.Equals("system", StringComparison.OrdinalIgnoreCase) == true) continue;
            messages.Add(msg);
        }

        // 模型配置启用提示缓存时，给 system prompt 和首条用户消息打上 cache_control 标记
        // EnablePromptCache 已硬编码为 true，依赖 ModelConfig 的 EnablePromptCache 开关
        //if (config.EnablePromptCache)
        MessageFlow.ApplyCacheControl(messages, config);

        return messages;
    }

#if STARCHAT
    /// <summary>从请求扩展数据读取网关解析后的用户编号（GatewayController 注入，键见 StarChatMessageFlowForGateway.ResolvedUserIdItemKey）</summary>
    /// <param name="request">网关请求</param>
    /// <returns>解析后的用户编号，未注入时为 0</returns>
    private static Int32 ResolveGatewayUserId(IChatRequest? request)
        => request != null ? request[NewLife.StarChat.Services.StarChatMessageFlowForGateway.ResolvedUserIdItemKey].ToInt() : 0;
#endif
    #endregion

    #region 请求转发

    /// <summary>流式对话转发。支持上游 429 限流重试</summary>
    /// <param name="request">对话请求</param>
    /// <param name="config">模型配置</param>
    /// <param name="appKey">应用密钥（可选）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    public async IAsyncEnumerable<ChatResponse> ChatStreamAsync(IChatRequest request, ModelConfig config, AppKey? appKey, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using var rawStreamClient = modelService.CreateClient(config);
        if (rawStreamClient == null)
            throw new InvalidOperationException(L.T("Provider not found: provider type '{1}' associated with model '{0}' is not registered", config.Code, config.ProviderInfo?.Provider));

        // 应用步骤请求整形策略（纯转发不装配工具循环，只执行一次请求整形）
        using var streamClient = ChatClientPipeline.Create(rawStreamClient, new ChatClientPipelineOptions
        {
            RequestPolicies = [.. _chatPolicies],
            EnableTools = false,
            EnableUsageByte = false,
        });

        IAsyncEnumerable<IChatResponse>? stream = null;
        const Int32 maxRetry = 5;
        Exception? lastError = null;
        for (var i = 0; i <= maxRetry; i++)
        {
            try
            {
                stream = streamClient.GetStreamingResponseAsync(request, cancellationToken);
                break;
            }
            catch (HttpRequestException ex) when (Is429(ex) && i < maxRetry)
            {
                lastError = ex;
                var delay = GetRetryDelay(i);
                log?.Info("Upstream rate limited (429), retry {0}, waiting {1}ms", i + 1, delay);
                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (i < maxRetry)
            {
                // 非 429 错误（如 5xx、连接超时）：记录失败并继续重试
                lastError = ex;
                _providerStatus?.RecordFailure(config.ProviderId);
                log?.Error("Upstream error {0}, retry {1}", ex.GetType().Name, i + 1);
            }
        }

        if (stream == null)
        {
            // 重试耗尽，记录最后一次失败
            if (lastError != null)
                _providerStatus?.RecordFailure(config.ProviderId);
            throw new InvalidOperationException(L.T("Upstream service rate limited, retry attempts exhausted"));
        }

        UsageDetails? lastUsage = null;
        var usageRecorded = false;
        await foreach (var rawChunk in stream.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            var chunk = ChatResponse.From(rawChunk);
            if (chunk.Usage != null) lastUsage = chunk.Usage;
            // 终态 chunk（带 finish_reason 或 usage-only 空 choices）或任意带 usage 的块：成功 usage 已确定，
            // 先幂等落账再交出该 chunk；消费方写响应时取消也不会漏记，整次流只记一次。
            var choice = chunk.Messages?.FirstOrDefault();
            if (!usageRecorded && lastUsage != null
                && (choice?.FinishReason != null || chunk.Messages == null || chunk.Messages.Count == 0))
            {
                RecordUsage(appKey, config, request.ConversationId.ToLong(), lastUsage);
                usageRecorded = true;
            }
            yield return chunk;
        }

        // 兜底：协议未携带可用终态标记时在正常结束时补记一次；已落账不重复
        if (!usageRecorded)
            RecordUsage(appKey, config, request.ConversationId.ToLong(), lastUsage);
    }
    #endregion

    #region 协议格式化
    public static ChatResponse? ConvertEventToChunk(ChatStreamEvent evt, String? model, Boolean hasToolCalls = false)
        => ConvertEventToChunk(evt, model, hasToolCalls, 0);

    /// <summary>将 ChatStreamEvent 转换为 OpenAI 兼容的 ChatResponse 流式块</summary>
    /// <param name="evt">管道事件</param>
    /// <param name="model">模型编码</param>
    /// <param name="hasToolCalls">本轮是否已发出工具调用事件；仅在 evt 未携带 finish_reason 时作为回退依据</param>
    /// <param name="toolIndex">工具调用序号。并行调用时按编号分配，避免所有调用挤在 index=0</param>
    /// <returns>ChatResponse；不需要输出的事件返回 null</returns>
    public static ChatResponse? ConvertEventToChunk(ChatStreamEvent evt, String? model, Boolean hasToolCalls, Int32 toolIndex)
    {
        // 服务端工具循环已执行完的内部工具事件只留给 Web 轨迹/进度展示，绝不转换成网关协议工具调用。
        if (evt.IsInternal) return null;

        var chunk = new ChatResponse
        {
            Object = "chat.completion.chunk",
            Model = model,
            Created = DateTimeOffset.UtcNow,
        };

        switch (evt.Type)
        {
            case "content_delta":
                chunk.AddDelta(evt.Content);
                return chunk;
            case "thinking_delta":
                chunk.AddDelta(null, evt.Content);
                return chunk;
            case "tool_call_start":
                // 客户端待执行工具的参数统一在 tool_call_done 的完整终态里下发，中间 start 只声明 id/name，避免参数重复拼接。
                chunk.AddToolCallDelta(evt.ToolCallId, evt.Name, null, null, toolIndex);
                return chunk;
            case "tool_call_done":
                chunk.AddToolCallDelta(evt.ToolCallId, evt.Name, evt.Result, null, toolIndex);
                return chunk;
            case "tool_call_error":
                chunk.AddToolCallDelta(evt.ToolCallId, evt.Name, evt.Error, null, toolIndex);
                return chunk;
            case "server_tool_calls":
                {
                    // DeepSeek 服务端工具最终调用链（含 signature），原样放进 delta.server_tool_calls
                    var choice = chunk.AddDelta(null);
                    try { choice.Delta = new NewLife.AI.Models.ChatMessage { ServerToolCalls = new JsonParser(evt.ServerToolCalls!).Decode() }; }
                    catch { return null; }
                    return chunk;
                }
            case "web_citation":
                {
                    // 联网搜索引用，原样放进 delta.annotations
                    var choice = chunk.AddDelta(null);
                    try { choice.Delta = new NewLife.AI.Models.ChatMessage { Annotations = evt.WebCitations!.ToJsonEntity<IList<Object>>() }; }
                    catch { return null; }
                    if (choice.Delta.Annotations == null) return null;
                    return chunk;
                }
            case "message_done":
                // 优先使用 MessageFlow 携带的真实 finish_reason（LLM 最终轮返回值），
                // 彻底解决两类问题：①工具回合被后续 stop 覆盖（工具永不执行）；②服务端工具多轮循环后 finish_reason 缺失
                // 无事件值时（手动构造的 message_done）回退：工具回合输出 tool_calls，否则 stop
                var fr = evt.FinishReason ?? (hasToolCalls ? FinishReason.ToolCalls.ToApiString() : FinishReason.Stop.ToApiString());
                // 上游在服务端工具轮可能仍给 tool_calls，但本轮没有待客户端执行的工具时按普通文本收尾，避免客户端误判或重复执行。
                if (!hasToolCalls && fr.EqualIgnoreCase("tool_calls")) fr = FinishReason.Stop.ToApiString();
                chunk.AddDelta(null, finishReason: FinishReasonHelper.Parse(fr));
                if (evt.Usage != null) chunk.Usage = evt.Usage;
                return chunk;
            default:
                return null;
        }
    }

    /// <summary>协议流式块是否需要跳过工具调用开始帧。Gemini/Ollama 的函数调用必须一次性完整下发，空参数 start 会让客户端先执行一次空调用</summary>
    /// <param name="protocol">目标协议</param>
    /// <param name="eventType">内部事件类型</param>
    /// <returns>需要跳过时返回 true</returns>
    internal static Boolean SkipToolCallStart(GatewayProtocol protocol, String? eventType) =>
        eventType == "tool_call_start" && protocol is GatewayProtocol.Gemini or GatewayProtocol.Ollama or GatewayProtocol.OllamaGenerate;

    /// <summary>将流式块按协议格式转换为 SSE 事件字符串列表</summary>
    /// <param name="chunk">内部统一流式块</param>
    /// <param name="protocol">目标协议</param>
    /// <param name="includeUsage">OpenAI 协议是否输出 usage 块。仅在请求 stream_options.include_usage=true 时输出</param>
    /// <returns>SSE 事件字符串列表</returns>
    public static IList<String> FormatStreamEvents(ChatResponse chunk, GatewayProtocol protocol, Boolean includeUsage = true)
    {
        var events = new List<String>();
        switch (protocol)
        {
            case GatewayProtocol.Anthropic:
                foreach (var evt in AnthropicResponse.CreateStreamDelta(chunk))
                {
                    var json = JsonSerializer.Serialize(evt, SnakeCaseOptions);
                    events.Add($"event: {evt.EventName}\ndata: {json}\n\n");
                }
                break;
            case GatewayProtocol.Gemini:
                {
                    var geminiChunk = GeminiResponse.FromChunk(chunk);
                    events.Add($"data: {JsonSerializer.Serialize(geminiChunk, CamelCaseOptions)}\n\n");
                    break;
                }
            case GatewayProtocol.Ollama:
            case GatewayProtocol.OllamaGenerate:
                {
                    // Ollama 流式采用 NDJSON 格式：每帧一行 JSON，无 data: 前缀、无 [DONE]
                    var frame = BuildOllamaStreamFrame(chunk, protocol == GatewayProtocol.OllamaGenerate);
                    if (frame != null) events.Add(frame + "\n");
                    break;
                }
            default:
                {
                    var openaiChunk = ChatCompletionResponse.FromChunk(chunk);

                    // 官方协议在 stream_options.include_usage=true 时使用独立的 usage-only 块（choices 为空），
                    // 不把 usage 挂在 finish_reason 块上；未请求时完全不输出 usage
                    var usage = chunk.Usage;
                    openaiChunk.Usage = null;
                    if (openaiChunk.Choices is { Count: > 0 })
                        events.Add($"data: {JsonSerializer.Serialize(openaiChunk, SnakeCaseOptions)}\n\n");
                    if (includeUsage && usage != null)
                    {
                        var usageChunk = ChatCompletionResponse.FromChunk(new ChatResponse
                        {
                            Id = chunk.Id,
                            Object = "chat.completion.chunk",
                            Created = chunk.Created,
                            Model = chunk.Model,
                            Messages = [],
                            Usage = usage,
                        });
                        events.Add($"data: {JsonSerializer.Serialize(usageChunk, SnakeCaseOptions)}\n\n");
                    }
                    break;
                }
        }
        return events;
    }

    /// <summary>生成流式开始事件列表（仅 Anthropic 需要）</summary>
    /// <param name="model">模型编码</param>
    /// <param name="protocol">目标协议</param>
    /// <returns>SSE 事件字符串列表</returns>
    public static IList<String> FormatStreamStart(String model, GatewayProtocol protocol)
    {
        if (protocol != GatewayProtocol.Anthropic) return [];

        var events = new List<String>();
        foreach (var evt in AnthropicResponse.CreateStreamStart(model))
        {
            var json = JsonSerializer.Serialize(evt, SnakeCaseOptions);
            events.Add($"event: {evt.EventName}\ndata: {json}\n\n");
        }
        return events;
    }

    /// <summary>生成流式结束标记</summary>
    /// <param name="protocol">目标协议</param>
    /// <returns>SSE 结束标记字符串，不需要时返回 null</returns>
    public static String? FormatStreamEnd(GatewayProtocol protocol)
    {
        switch (protocol)
        {
            case GatewayProtocol.Anthropic:
                var stopEvt = AnthropicResponse.CreateStreamEnd();
                var stopJson = JsonSerializer.Serialize(stopEvt, SnakeCaseOptions);
                return $"event: {stopEvt.EventName}\ndata: {stopJson}\n\n";
            case GatewayProtocol.Gemini:
                return null;
            case GatewayProtocol.OpenAIResponses:
                // response.completed 由 OpenAIResponsesStreamEncoder 输出，无 [DONE]
                return null;
            case GatewayProtocol.Ollama:
            case GatewayProtocol.OllamaGenerate:
                // Ollama 的 done=true 末帧由 message_done 事件对应的流式块输出，此处无需额外结束标记
                return null;
            default:
                return "data: [DONE]\n\n";
        }
    }

    /// <summary>生成正文已流出后的流内错误帧。OpenAI/Gemini 使用 data: JSON 帧，Ollama 使用 NDJSON error 行；Responses/Anthropic 由各自编码器处理。</summary>
    /// <param name="protocol">目标协议</param>
    /// <param name="code">错误码</param>
    /// <param name="message">错误描述</param>
    /// <param name="requestId">可选请求编号</param>
    /// <param name="retryAfterSeconds">上游 Retry-After 等待秒数；无则 null</param>
    /// <returns>错误帧；由专用编码器处理的协议返回 null</returns>
    public static String? FormatStreamError(GatewayProtocol protocol, String? code, String? message, String? requestId = null, Int32? retryAfterSeconds = null)
    {
        var errorCode = code.IsNullOrEmpty() ? "STREAM_ERROR" : code;
        var errorMessage = message.IsNullOrEmpty() ? "Stream error" : message;
        var statusCode = GatewayFlowException.ResolveStreamStatusCode(errorCode);

        return protocol switch
        {
            GatewayProtocol.OpenAI or GatewayProtocol.Gemini =>
                $"data: {FormatError(protocol, statusCode, errorCode, errorMessage, requestId, retryAfterSeconds)}\n\n",
            GatewayProtocol.Ollama or GatewayProtocol.OllamaGenerate =>
                JsonSerializer.Serialize(new Dictionary<String, Object?> { ["error"] = errorMessage }, SnakeCaseOptions) + "\n",
            _ => null,
        };
    }

    /// <summary>按目标协议格式化错误响应体。同时保留旧版扁平 code/message 字段，兼容已有调用方</summary>
    /// <param name="protocol">目标协议</param>
    /// <param name="statusCode">HTTP 状态码</param>
    /// <param name="code">业务错误码</param>
    /// <param name="message">错误描述</param>
    /// <param name="requestId">请求编号，写入响应体便于排查</param>
    /// <param name="retryAfterSeconds">上游 Retry-After 等待秒数；无则 null</param>
    /// <returns>JSON 字符串</returns>
    public static String FormatError(GatewayProtocol protocol, Int32 statusCode, String code, String message, String? requestId = null, Int32? retryAfterSeconds = null)
    {
        var errorType = GetErrorType(protocol, statusCode);

        // 兼容字段：旧版网关返回 {code,message}，保留避免破坏已接入调用方
        var result = new Dictionary<String, Object?>
        {
            ["code"] = code,
            ["message"] = message,
        };
        if (!requestId.IsNullOrEmpty()) result["request_id"] = requestId;
        if (retryAfterSeconds is > 0) result["retry_after"] = retryAfterSeconds.Value;

        switch (protocol)
        {
            case GatewayProtocol.Anthropic:
                result["type"] = "error";
                result["error"] = new Dictionary<String, Object?>
                {
                    ["type"] = errorType,
                    ["message"] = message,
                };
                break;
            case GatewayProtocol.Gemini:
                result["error"] = new Dictionary<String, Object?>
                {
                    ["code"] = statusCode,
                    ["message"] = message,
                    ["status"] = errorType,
                };
                break;
            case GatewayProtocol.Ollama:
            case GatewayProtocol.OllamaGenerate:
                // Ollama 原生错误仅需 error 字符串
                result["error"] = message;
                break;
            default:
                result["error"] = new Dictionary<String, Object?>
                {
                    ["message"] = message,
                    ["type"] = errorType,
                    ["param"] = null,
                    ["code"] = code,
                };
                break;
        }

        if (retryAfterSeconds is > 0 && result["error"] is Dictionary<String, Object?> errorBody)
            errorBody["retry_after"] = retryAfterSeconds.Value;

        return JsonSerializer.Serialize(result, SnakeCaseOptions);
    }

    /// <summary>按协议与状态码映射错误类型</summary>
    /// <param name="protocol">目标协议</param>
    /// <param name="statusCode">HTTP 状态码</param>
    /// <returns>协议规定的错误类型字符串</returns>
    public static String GetErrorType(GatewayProtocol protocol, Int32 statusCode)
    {
        if (protocol == GatewayProtocol.Gemini)
            return statusCode switch
            {
                400 => "INVALID_ARGUMENT",
                401 => "UNAUTHENTICATED",
                403 => "PERMISSION_DENIED",
                404 => "NOT_FOUND",
                429 => "RESOURCE_EXHAUSTED",
                503 => "UNAVAILABLE",
                _ => "INTERNAL",
            };

        if (protocol == GatewayProtocol.Anthropic)
            return statusCode switch
            {
                400 => "invalid_request_error",
                401 => "authentication_error",
                403 => "permission_error",
                404 => "not_found_error",
                429 => "rate_limit_error",
                529 => "overloaded_error",
                _ => "api_error",
            };

        return statusCode switch
        {
            400 => "invalid_request_error",
            401 => "authentication_error",
            403 => "permission_error",
            404 => "not_found_error",
            409 => "conflict_error",
            429 => "rate_limit_error",
            _ => statusCode >= 500 ? "api_error" : "invalid_request_error",
        };
    }

    /// <summary>创建 OpenAI 流式首个增量块（携带 role=assistant）。官方 SDK 依赖首块 role 识别助手回复</summary>
    /// <param name="id">响应编号</param>
    /// <param name="model">模型编码</param>
    /// <returns>SSE 事件字符串</returns>
    public static String FormatOpenAIRoleChunk(String id, String? model)
    {
        var chunk = new ChatCompletionResponse
        {
            Id = id,
            Object = "chat.completion.chunk",
            Created = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            Model = model,
            Choices =
            [
                new CompletionChoice
                {
                    Index = 0,
                    Delta = new NewLife.AI.Models.ChatMessage { Role = "assistant" },
                }
            ],
        };
        return $"data: {JsonSerializer.Serialize(chunk, SnakeCaseOptions)}\n\n";
    }

    /// <summary>创建 OpenAI 流式 usage-only 块（choices 为空）。官方在 stream_options.include_usage=true 时于末尾单独发送</summary>
    /// <param name="id">响应编号</param>
    /// <param name="model">模型编码</param>
    /// <param name="usage">用量统计</param>
    /// <returns>SSE 事件字符串</returns>
    public static String FormatOpenAIUsageChunk(String id, String? model, UsageDetails usage)
    {
        var chunk = new ChatCompletionResponse
        {
            Id = id,
            Object = "chat.completion.chunk",
            Created = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            Model = model,
            Choices = [],
            Usage = CompletionUsage.From(usage),
        };
        return $"data: {JsonSerializer.Serialize(chunk, SnakeCaseOptions)}\n\n";
    }

    /// <summary>非流式响应序列化</summary>
    /// <param name="result">对话响应</param>
    /// <param name="protocol">目标协议</param>
    /// <returns>JSON 字符串</returns>
    public static String FormatResponse(ChatResponse result, GatewayProtocol protocol)
    {
        return protocol switch
        {
            GatewayProtocol.Anthropic => JsonSerializer.Serialize(AnthropicResponse.From(result), SnakeCaseOptions),
            GatewayProtocol.Gemini => JsonSerializer.Serialize(GeminiResponse.From(result), CamelCaseOptions),
            GatewayProtocol.OpenAIResponses => OpenAIResponsesResponse.From(result).ToJson(),
            GatewayProtocol.Ollama => JsonSerializer.Serialize(OllamaChatResponse.From(result), SnakeCaseOptions),
            GatewayProtocol.OllamaGenerate => JsonSerializer.Serialize(OllamaGenerateResponse.From(result), SnakeCaseOptions),
            _ => JsonSerializer.Serialize(ChatCompletionResponse.From(result), SnakeCaseOptions),
        };
    }
    #endregion

    #region 辅助
    /// <summary>构建 Ollama NDJSON 流式帧（chat 或 generate 风格）</summary>
    /// <param name="chunk">内部统一流式块</param>
    /// <param name="generate">是否为 generate 协议（response 顶级字段风格，区别于 chat 的 message 嵌套）</param>
    /// <returns>NDJSON 帧 JSON 字符串，无需输出时返回 null</returns>
    /// <remarks>
    /// Ollama 流式协议要点：
    /// <list type="bullet">
    /// <item>内容帧：<c>{"model","created_at","message":{"role":"assistant","content"},"done":false}</c></item>
    /// <item>思考帧：message 携带 thinking 字段（Ollama 原生思考字段）</item>
    /// <item>工具帧：message 携带 tool_calls，arguments 为对象而非字符串</item>
    /// <item>结束帧：由 message_done 事件输出 <c>{"done":true,"done_reason","prompt_eval_count","eval_count"}</c></item>
    /// </list>
    /// </remarks>
    private static String? BuildOllamaStreamFrame(ChatResponse chunk, Boolean generate)
    {
        var msg = chunk.Messages?.FirstOrDefault();
        if (msg == null) return null;

        var created = FormatOllamaTime(chunk.Created > DateTimeOffset.MinValue ? chunk.Created : DateTimeOffset.UtcNow);
        var delta = msg.Delta;

        // 结束帧：message_done 事件携带 finish_reason 且没有工具调用增量。
        // 工具调用块同样带 finish_reason，但必须先输出 message.tool_calls（done=false），否则客户端永远收不到工具参数
        if (msg.FinishReason != null && delta?.ToolCalls is not { Count: > 0 })
        {
            var frame = new Dictionary<String, Object?>
            {
                ["model"] = chunk.Model,
                ["created_at"] = created,
                ["done"] = true,
                ["done_reason"] = msg.FinishReason switch
                {
                    FinishReason.Length => "length",
                    FinishReason.ContentFilter or FinishReason.Refusal => "content_filter",
                    FinishReason.ToolCalls => "tool_calls",
                    _ => "stop",
                },
            };
            if (chunk.Usage != null)
            {
                frame["prompt_eval_count"] = chunk.Usage.InputTokens;
                frame["eval_count"] = chunk.Usage.OutputTokens;
            }
            return JsonSerializer.Serialize(frame, SnakeCaseOptions);
        }

        if (delta == null) return null;

        // 内容帧：generate 风格 response / thinking 为顶级字段
        if (generate)
        {
            var gframe = new Dictionary<String, Object?>
            {
                ["model"] = chunk.Model,
                ["created_at"] = created,
                ["done"] = false,
            };
            if (delta.Content != null) gframe["response"] = delta.Content + "";
            if (!delta.ReasoningContent.IsNullOrEmpty()) gframe["thinking"] = delta.ReasoningContent;
            if (!gframe.ContainsKey("response") && !gframe.ContainsKey("thinking")) return null;
            return JsonSerializer.Serialize(gframe, SnakeCaseOptions);
        }

        // chat 风格：内容/思考/工具调用统一放入 message 嵌套对象
        var message = new Dictionary<String, Object?>
        {
            ["role"] = "assistant",
        };
        if (delta.Content != null)
            message["content"] = delta.Content + "";
        else if (!delta.ReasoningContent.IsNullOrEmpty())
            message["thinking"] = delta.ReasoningContent;
        else if (delta.ToolCalls is { Count: > 0 })
            message["tool_calls"] = BuildOllamaToolCalls(delta.ToolCalls);
        else
            return null;

        var frame2 = new Dictionary<String, Object?>
        {
            ["model"] = chunk.Model,
            ["created_at"] = created,
            ["message"] = message,
            ["done"] = false,
        };
        return JsonSerializer.Serialize(frame2, SnakeCaseOptions);
    }

    /// <summary>构建 Ollama 工具调用数组。arguments JSON 字符串解析为对象，Ollama 协议要求 arguments 为对象</summary>
    /// <param name="toolCalls">内部工具调用列表</param>
    /// <returns>Ollama 格式工具调用数组</returns>
    private static Object BuildOllamaToolCalls(IList<ToolCall> toolCalls)
    {
        var list = new List<Object>(toolCalls.Count);
        foreach (var tc in toolCalls)
        {
            Object? args;
            var argsStr = tc.Function?.Arguments;
            if (!argsStr.IsNullOrEmpty())
                args = JsonParser.Decode(argsStr) ?? (Object)argsStr;
            else
                args = new Dictionary<String, Object?>();

            list.Add(new Dictionary<String, Object?>
            {
                ["function"] = new Dictionary<String, Object?>
                {
                    ["name"] = tc.Function?.Name,
                    ["arguments"] = args,
                },
            });
        }
        return list;
    }

    /// <summary>格式化 Ollama 时间戳。RFC3339 UTC 格式（如 2026-08-05T10:00:00.123Z），与 Ollama 官方响应一致</summary>
    /// <param name="time">时间</param>
    /// <returns>Ollama 格式时间字符串</returns>
    private static String FormatOllamaTime(DateTimeOffset time) => time.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'");

    /// <summary>从 ChatMessage.Content（Object?）中提取纯文本字符串。
    /// Content 在反序列化后可能是 String、JsonElement 或 IList 等类型，统一处理</summary>
    /// <param name="content">消息 Content 值</param>
    /// <returns>文本内容，无法提取时返回 null</returns>
    private static String? GetMessageText(Object? content) => content switch
    {
        null => null,
        String s => s,
        JsonElement je when je.ValueKind == JsonValueKind.String => je.GetString(),
        _ => content.ToString(),
    };

    /// <summary>判断异常是否为 HTTP 429 限流</summary>
    /// <param name="ex">HTTP 请求异常</param>
    /// <returns></returns>
    public static Boolean Is429(HttpRequestException ex)
    {
        // HttpRequestException.StatusCode 在 .NET 5+ 可用
        if (ex.StatusCode == HttpStatusCode.TooManyRequests) return true;

        // 兼容回退：检查异常消息中是否包含 429
        return ex.Message.Contains("429");
    }

    /// <summary>计算指数退避延迟（含随机抖动）</summary>
    /// <param name="retryIndex">重试序号（从0开始）</param>
    /// <returns>延迟毫秒数</returns>
    public static Int32 GetRetryDelay(Int32 retryIndex)
    {
        // 基础延迟：1s, 2s, 4s, 8s, 16s...
        var baseDelay = (Int32)Math.Pow(2, retryIndex) * 1000;
        if (baseDelay > MaxRetryDelaySec * 1000) baseDelay = MaxRetryDelaySec * 1000;

        // 随机抖动 0~250ms
        var jitter = Random.Shared.Next(0, 251);
        return baseDelay + jitter;
    }

    /// <summary>写入用量记录到 UsageRecord 表，并完成费用计算与配额累加</summary>
    /// <param name="appKey">应用密钥</param>
    /// <param name="model">模型配置</param>
    /// <param name="conversationId">关联会话编号</param>
    /// <param name="usage">用量统计</param>
    public virtual void RecordUsage(AppKey? appKey, ModelConfig model, Int64 conversationId, UsageDetails? usage)
        => RecordUsage(appKey, model, conversationId, usage, 0);

    /// <summary>写入用量记录到 UsageRecord 表，并完成费用计算与配额累加</summary>
    /// <param name="appKey">应用密钥</param>
    /// <param name="model">模型配置</param>
    /// <param name="conversationId">关联会话编号</param>
    /// <param name="usage">用量统计</param>
    /// <param name="userId">用量归属用户。0=按 AppKey 归属；项目密钥可传解析后的下游用户</param>
    public virtual void RecordUsage(AppKey? appKey, ModelConfig model, Int64 conversationId, UsageDetails? usage, Int32 userId)
    {
        if (usage == null || model == null) return;

        var conv = new Conversation
        {
            Id = conversationId,
            UserId = userId > 0 ? userId : appKey?.UserId ?? 0,
            AppKeyId = appKey?.Id ?? 0,
        };
        usageService.Record(conv, null, appKey, model, usage, "Gateway");
    }

    /// <summary>从 AI 消息中提取纯文本内容。支持多模态消息（Contents 列表中提取 TextContent）</summary>
    /// <param name="message">AI 对话消息</param>
    /// <returns>纯文本内容，无文本时返回 null</returns>
    public static String? ExtractTextContent(AiChatMessage? message)
    {
        if (message == null) return null;

        // 确保多模态内容已解析（Content 可能是未解析的 JSON 数组对象）
        message.ResolveContents();

        // 优先从 Contents 中提取 TextContent
        if (message.Contents is { Count: > 0 } contents)
        {
            var sb = Pool.StringBuilder.Get();
            foreach (var item in contents)
            {
                if (item is TextContent text && !String.IsNullOrEmpty(text.Text))
                {
                    if (sb.Length > 0) sb.Append('\n');
                    sb.Append(text.Text);
                }
            }
            var result = sb.Return(true);
            if (!result.IsNullOrEmpty()) return result;
        }

        // 回退到 Content 属性
        var content = message.Content;
        if (content is String str) return str;

        return content?.ToString();
    }

    /// <summary>预创建网关会话。在对话执行前插入 Conversation 骨架并返回其 Id，供后续 UsageRecord 关联。
    /// 若提取不到用户消息内容则返回 0</summary>
    /// <param name="request">对话请求</param>
    /// <param name="config">模型配置</param>
    /// <param name="appKey">应用密钥</param>
    /// <returns>会话，失败时返回 null</returns>
    public Conversation? CreateGatewayConversation(IChatRequest request, ModelConfig config, AppKey appKey)
    {
        try
        {
            var lastUserMsg = request.Messages?.LastOrDefault(m => "user".Equals(m.Role, StringComparison.OrdinalIgnoreCase));
            var userContent = ExtractTextContent(lastUserMsg);
            if (userContent.IsNullOrEmpty()) return null;

            // 用户名优先取 GatewayController 解析出的用户头/本地用户；个人密钥缺省回退密钥所有者，项目密钥无用户头时留空
            var userName = request[MessageFlowForGateway.ConversationUserNameItemKey] as String;
#if STARCHAT
            if (userName.IsNullOrEmpty() && appKey.ProjectId <= 0) userName = appKey.UserName;
#else
            if (userName.IsNullOrEmpty()) userName = appKey.UserName;
#endif

            var conversation = new Conversation
            {
#if STARCHAT
                UserId = appKey.ProjectId > 0 ? 0 : appKey.UserId,
#else
                UserId = appKey.UserId,
#endif
                UserName = userName,
                AppKeyId = appKey.Id,
                Title = userContent.Length > 50 ? userContent[..50] + "..." : userContent,
                ModelId = config.Id,
                ModelName = config.Name,
                Source = "Gateway",
                LastMessageTime = DateTime.Now,
                Enable = true,
            };
            //conversation.Insert();
            return conversation;
        }
        catch (Exception ex)
        {
            log?.Error("Failed to pre-create gateway conversation: {0}", ex.Message);
            return null;
        }
    }

    /// <summary>记录网关对话。持久化 ChatMessage，并更新预创建会话的用量统计；若未预创建则同时插入 Conversation</summary>
    /// <param name="request">对话请求</param>
    /// <param name="config">模型配置</param>
    /// <param name="appKey">应用密钥</param>
    /// <param name="responseContent">AI 回复内容</param>
    /// <param name="thinkingContent">思考过程</param>
    /// <param name="usage">Token 用量统计</param>
    public virtual async Task RecordGatewayConversationAsync(IChatRequest request, ModelConfig config, AppKey appKey, String? responseContent, String? thinkingContent, UsageDetails? usage)
    {
        try
        {
            // 提取最后一条用户消息作为对话内容（支持多模态）
            var lastUserMsg = request.Messages?.LastOrDefault(m => "user".Equals(m.Role, StringComparison.OrdinalIgnoreCase));
            var userContent = ExtractTextContent(lastUserMsg);
            if (userContent.IsNullOrEmpty()) return;

            // 提取并保存用户消息中的附件（图片、文档、音频等）
            var attachmentsJson = await SaveGatewayAttachmentsAsync(lastUserMsg).ConfigureAwait(false);

            // 用户名优先取 GatewayController 解析出的用户头/本地用户；个人密钥缺省回退密钥所有者，项目密钥无用户头时留空
            var userName = request[MessageFlowForGateway.ConversationUserNameItemKey] as String;
#if STARCHAT
            if (userName.IsNullOrEmpty() && appKey.ProjectId <= 0) userName = appKey.UserName;
#else
            if (userName.IsNullOrEmpty()) userName = appKey.UserName;
#endif

            var existingId = request.ConversationId.ToLong();

            // 复用预创建/已合并的会话；未预创建时回退到直接插入
            var conversation = Conversation.FindById(existingId);
            var isNew = conversation == null;
            if (isNew)
            {
                conversation = new Conversation
                {
#if STARCHAT
                    UserId = appKey.ProjectId > 0 ? 0 : appKey.UserId,
#else
                    UserId = appKey.UserId,
#endif
                    UserName = userName,
                    AppKeyId = appKey.Id,
                    Title = userContent.Length > 50 ? userContent[..50] + "..." : userContent,
                    ModelId = config.Id,
                    ModelName = config.Name,
                    Source = "Gateway",
                    LastMessageTime = DateTime.Now,
                    Enable = true,
                };
                conversation.Insert();
            }
            else
            {
                if (!userName.IsNullOrEmpty()) conversation.UserName = userName;
                conversation.ModelId = config.Id;
                conversation.ModelName = config.Name;
            }

            // 客户端工具循环会把同一用户消息连同 assistant/tool 历史再次发来，此时不再重复插入用户消息；
            // 用户消息若位于请求末尾（真实新消息），即使内容与上一条相同也必须插入，避免把"再说一次/继续"吞掉
            var appendUser = true;
            if (!isNew && request.Messages is { Count: > 0 } requestMessages && !ReferenceEquals(requestMessages[^1], lastUserMsg))
            {
                var recent = DbChatMessage.FindAllByConversationIdDesc(conversation.Id, 20);
                var lastUser = recent.FirstOrDefault(m => "user".Equals(m.Role, StringComparison.OrdinalIgnoreCase));
                if (lastUser != null && String.Equals(lastUser.Content, userContent, StringComparison.Ordinal))
                    appendUser = false;
            }

            if (appendUser)
            {
                var userMsg = new DbChatMessage
                {
                    ConversationId = conversation.Id,
                    Role = "user",
                    Content = userContent,
                    Attachments = attachmentsJson,
                    //InputTokens = usage?.InputTokens ?? 0,
                    Enable = true,
                };
                userMsg.Insert();
            }

            // 创建 AI 回复消息
            var hasAssistant = !responseContent.IsNullOrEmpty();
            if (hasAssistant)
            {
                var assistantMsg = new DbChatMessage
                {
                    ConversationId = conversation.Id,
                    Role = "assistant",
                    Content = responseContent,
                    ThinkingContent = thinkingContent.IsNullOrEmpty() ? null : thinkingContent,
                    ModelName = config.Code,
                    InputTokens = usage?.InputTokens ?? 0,
                    OutputTokens = usage?.OutputTokens ?? 0,
                    TotalTokens = usage?.TotalTokens ?? 0,
                    ElapsedMs = usage?.ElapsedMs ?? 0,
                    Enable = true,
                };
                OnAssistantMessageSaving(assistantMsg, config, usage);
                assistantMsg.Insert();
            }

            // 会话统计累加（合并会话需要累计历史值）
            conversation.MessageCount += (appendUser ? 1 : 0) + (hasAssistant ? 1 : 0);
            conversation.InputTokens += usage?.InputTokens ?? 0;
            conversation.OutputTokens += usage?.OutputTokens ?? 0;
            conversation.TotalTokens += usage?.TotalTokens ?? 0;
            conversation.ElapsedMs += usage?.ElapsedMs ?? 0;
            conversation.LastMessageTime = DateTime.Now;
            OnConversationSaving(conversation, config, usage);
            conversation.Update();
        }
        catch (Exception ex)
        {
            // 记录失败不影响 API 响应
            log?.Error("Failed to record gateway conversation: {0}", ex.Message);
        }
    }

    /// <summary>提取并保存网关请求用户消息中的所有二进制附件（图片、文档、音频等）为附件记录</summary>
    /// <remarks>
    /// 支持 <see cref="ImageContent"/> / <see cref="DataContent"/> / <see cref="AudioContent"/> 三种二进制内嵌类型，
    /// 以及通过 data URI 格式（<c>data:...;base64,...</c>）传输的任意媒体类型（如 PDF、DOCX）。
    /// HTTP/HTTPS URL 附件不做下载，跳过处理。
    /// </remarks>
    /// <param name="message">用户消息</param>
    /// <returns>附件 ID 列表 JSON（如 <c>[1001,1002]</c>），无附件时返回 null</returns>
    private async Task<String?> SaveGatewayAttachmentsAsync(AiChatMessage? message)
    {
        if (message == null) return null;

        message.ResolveContents();
        if (message.Contents == null || message.Contents.Count == 0) return null;

        var ids = new List<Int64>();
        foreach (var item in message.Contents)
        {
            Byte[]? bytes = null;
            var mediaType = "application/octet-stream";

            if (item is ImageContent img)
            {
                if (img.Data != null)
                {
                    bytes = img.Data;
                    mediaType = img.MediaType ?? "image/jpeg";
                }
                else if (!img.Uri.IsNullOrEmpty() && img.Uri.StartsWith("data:"))
                {
                    (bytes, mediaType) = ParseDataUri(img.Uri, "image/jpeg");
                }
                // HTTP/HTTPS URL：不做下载，跳过
                else continue;
            }
            else if (item is DataContent dc)
            {
                bytes = dc.Data;
                mediaType = dc.MediaType;
            }
            else if (item is AudioContent ac && ac.Data != null)
            {
                bytes = ac.Data;
                mediaType = ac.MediaType;
            }
            else continue;

            if (bytes == null || bytes.Length == 0) continue;

            try
            {
                var ext = GetExtensionByMediaType(mediaType);
                var fileName = $"gw_{DateTime.Now:yyyyMMddHHmmssfff}{ext}";

                var att = new Attachment
                {
                    FileName = fileName,
                    Category = "ChatAI",
                    ContentType = mediaType,
                    Size = bytes.Length,
                    Enable = true,
                    UploadTime = DateTime.Now,
                };

                using var ms = new MemoryStream(bytes);
                var saved = await att.SaveFile(ms, null, fileName).ConfigureAwait(false);
                if (saved) ids.Add(att.Id);
            }
            catch (Exception ex)
            {
                log?.Error("Failed to save gateway attachment: {0}", ex.Message);
            }
        }

        return ids.Count > 0 ? ids.ToJson() : null;
    }

    /// <summary>解析 data URI，返回字节数组和媒体类型</summary>
    /// <param name="uri">data URI，格式为 <c>data:{mediaType};base64,{base64Data}</c></param>
    /// <param name="defaultMediaType">解析失败时的默认媒体类型</param>
    /// <returns>bytes 为 null 表示解析失败</returns>
    private static (Byte[]? Bytes, String MediaType) ParseDataUri(String uri, String defaultMediaType)
    {
        var comma = uri.IndexOf(',');
        if (comma <= 0) return (null, defaultMediaType);

        var meta = uri[5..comma]; // 跨过 "data:" 前缀
        var base64 = uri[(comma + 1)..];
        var semiColon = meta.IndexOf(';');
        var mediaType = semiColon > 0 ? meta[..semiColon] : meta;
        if (mediaType.IsNullOrEmpty()) mediaType = defaultMediaType;

        try { return (Convert.FromBase64String(base64), mediaType); }
        catch { return (null, mediaType); }
    }

    /// <summary>根据 MIME 类型返回文件扩展名</summary>
    /// <param name="mediaType">MIME 类型，如 <c>image/png</c></param>
    /// <returns>文件扩展名，包含点，如 <c>.png</c></returns>
    private static String GetExtensionByMediaType(String mediaType) => mediaType switch
    {
        "image/jpeg" or "image/jpg" => ".jpg",
        "image/png" => ".png",
        "image/gif" => ".gif",
        "image/webp" => ".webp",
        "image/bmp" => ".bmp",
        "application/pdf" => ".pdf",
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document" => ".docx",
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" => ".xlsx",
        "application/vnd.openxmlformats-officedocument.presentationml.presentation" => ".pptx",
        "application/msword" => ".doc",
        "application/vnd.ms-excel" => ".xls",
        "text/markdown" or "text/x-markdown" => ".md",
        "text/plain" => ".txt",
        "text/html" => ".html",
        "text/csv" => ".csv",
        "audio/wav" or "audio/x-wav" => ".wav",
        "audio/mpeg" or "audio/mp3" => ".mp3",
        "audio/ogg" => ".ogg",
        "audio/webm" => ".webm",
        "audio/aac" => ".aac",
        "video/mp4" => ".mp4",
        "video/webm" => ".webm",
        _ when mediaType.StartsWith("image/") => ".jpg",
        _ when mediaType.StartsWith("audio/") => ".mp3",
        _ when mediaType.StartsWith("video/") => ".mp4",
        _ => ".bin",
    };

    /// <summary>保存会话前的钩子。子类可重写以设置扩展字段（如 StarChat 的 TotalCost）</summary>
    /// <param name="conversation">即将保存的会话实体</param>
    /// <param name="config">模型配置</param>
    /// <param name="usage">Token 用量统计</param>
    protected virtual void OnConversationSaving(Conversation conversation, ModelConfig config, UsageDetails? usage) { }

    /// <summary>保存助手消息前的钩子。子类可重写以设置扩展字段（如 StarChat 的 TotalCost）</summary>
    /// <param name="assistantMsg">即将保存的助手消息实体</param>
    /// <param name="config">模型配置</param>
    /// <param name="usage">Token 用量统计</param>
    protected virtual void OnAssistantMessageSaving(DbChatMessage assistantMsg, ModelConfig config, UsageDetails? usage) { }
    #endregion
}
