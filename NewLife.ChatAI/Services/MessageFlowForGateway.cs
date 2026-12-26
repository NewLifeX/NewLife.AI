using System.Runtime.CompilerServices;
using System.Net.Http;
using NewLife.AI.Clients;
using NewLife.AI.Interfaces;
using NewLife.AI.Models;
using NewLife.Log;
using NewLife.Remoting;
using NewLife.Serialization;

namespace NewLife.ChatAI.Services;

/// <summary>网关消息流。继承 <see cref="MessageFlow"/> 核心管道，专为 API 网关路径适配。
/// <list type="bullet">
///   <item>不从数据库加载历史消息（<see cref="LoadHistoryMessages"/> 始终返回空列表）</item>
///   <item>按 <see cref="ChatFlowSource.Gateway"/> 构建本轮 <c>TurnProfile</c>，由窄插件位决定领域增强与持久化</item>
///   <item>默认不装配工具循环，客户端工具定义原样传给模型；派生类可按 AppKey 显式启用服务端工具</item>
/// </list>
/// </summary>
public class MessageFlowForGateway : MessageFlow
{
    #region 能力开关键
    /// <summary>记录对话能力键。GatewayController 按 AppKey.EnableRecording 注入，Handler 读取；键缺失时默认启用</summary>
    public const String EnableRecordingItemKey = "__GatewayEnableRecording";

    /// <summary>记忆注入能力键。GatewayController 按 AppKey.EnableMemory 注入</summary>
    public const String EnableMemoryItemKey = "__GatewayEnableMemory";

    /// <summary>记忆学习能力键。GatewayController 按 AppKey.EnableLearning 注入</summary>
    public const String EnableLearningItemKey = "__GatewayEnableLearning";

    /// <summary>技能注入能力键。GatewayController 按 AppKey.EnableSkill 注入</summary>
    public const String EnableSkillItemKey = "__GatewayEnableSkill";

    /// <summary>知识检索能力键。GatewayController 按 AppKey.EnableKnowledge 注入</summary>
    public const String EnableKnowledgeItemKey = "__GatewayEnableKnowledge";

    /// <summary>会话用户名键。GatewayController 解析真实用户后注入，供网关会话记录使用；
    /// 缺省时回退 AppKey.UserName，避免把密钥名称写成用户名</summary>
    public const String ConversationUserNameItemKey = "__GatewayConversationUserName";

    /// <summary>密钥绑定的项目编号。只用于本轮权限和技能范围，不代表启用了项目上下文注入。</summary>
    public const String ProjectIdItemKey = "__GatewayProjectId";

    /// <summary>检查上下文中的网关能力开关是否启用。键缺失（Web/渠道请求，或社区版网关）时默认启用，保证既有行为不变</summary>
    /// <param name="context">对话上下文</param>
    /// <param name="key">能力键，取 EnableXxxItemKey 常量</param>
    /// <returns>true=启用；false=该密钥显式关闭</returns>
    public static Boolean IsCapabilityEnabled(IChatContext context, String key) => context[key] is not Boolean value || value;
    #endregion

    #region 字段
    private readonly ChatSetting _setting;
    private readonly ILog _log;
    #endregion

    #region 构造
    /// <summary>初始化网关消息流</summary>
    /// <param name="modelService">模型服务</param>
    /// <param name="setting">系统配置</param>
    /// <param name="tracer">追踪器</param>
    /// <param name="log">日志</param>
    /// <param name="services">服务提供者，用于解析窄插件位与步骤策略</param>
    public MessageFlowForGateway(ModelService modelService, ChatSetting setting, ITracer? tracer, ILog? log, IServiceProvider? services = null)
        : base(modelService, null, setting, tracer, log, services)
    {
        _setting = setting;
        _log = log ?? Logger.Null;
    }

    #endregion

    #region 方法

    /// <summary>覆盖：网关路径不从数据库加载历史消息，直接由调用方构建完整消息列表传入</summary>
    /// <param name="conversationId">会话编号（网关场景忽略）</param>
    /// <param name="maxRounds">最大轮数（网关场景忽略）</param>
    /// <returns>空列表</returns>
    protected override IList<DbChatMessage> LoadHistoryMessages(Int64 conversationId, Int32 maxRounds) => [];

    /// <summary>网关流式对话入口。绕过数据库操作，直接使用调用方已构建好的 <paramref name="messages"/> 发起 LLM 调用。
    /// 经过本轮 <c>TurnProfile</c> 选出的门禁、贡献者、步骤循环与完成处理器。
    /// </summary>
    /// <param name="messages">完整上下文消息列表（含系统提示词）</param>
    /// <param name="modelConfig">目标模型配置</param>
    /// <param name="userId">当前用户编号（0 表示匿名）</param>
    /// <param name="conversationId">关联会话编号（0 表示无会话）</param>
    /// <param name="request">原始请求，用于提取 MaxTokens/Temperature/EnableThinking/ResponseFormat 等生成参数</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>SSE 事件流</returns>
    public virtual async IAsyncEnumerable<ChatStreamEvent> StreamGatewayAsync(IList<AiChatMessage> messages, ModelConfig modelConfig, Int32 userId, Int64 conversationId, IChatRequest? request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var flow = CreateGatewayFlowContext(messages, modelConfig, userId, conversationId, request);

        // 薄通道复用网关上下文；message_start 由网关协议层自行构建。
        // 成功终态必须等核心完成通知（含保存私有轨迹）之后再交出；先扣住 message_done，
        // 继续消费可能跟在后面的观察者事件，最后才交给协议层写结束帧。
        ChatStreamEvent? done = null;
        await foreach (var ev in StreamWithContextAsync(flow, CreateThinRequest(flow, modelConfig, userId, conversationId), cancellationToken).ConfigureAwait(false))
        {
            if (ev.Type == "message_start") continue;
            if (ev.Type == "message_done")
            {
                done = ev;
                continue;
            }
            yield return ev;
        }
        if (done != null) yield return done;
    }

    /// <summary>网关非流式对话入口。走薄通道直接获取 LLM 完整响应，无 SSE 流聚合开销</summary>
    /// <remarks>非流式路径与流式路径共用同一套轮次插件位与步骤策略</remarks>
    /// <param name="messages">完整上下文消息列表（含系统提示词）</param>
    /// <param name="modelConfig">目标模型配置</param>
    /// <param name="userId">当前用户编号（0 表示匿名）</param>
    /// <param name="conversationId">关联会话编号（0 表示无会话）</param>
    /// <param name="request">原始请求，用于提取 MaxTokens/Temperature/EnableThinking/ResponseFormat 等生成参数</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>完整响应</returns>
    public virtual async Task<ChatResponse> CompletionGatewayAsync(IList<AiChatMessage> messages, ModelConfig modelConfig, Int32 userId, Int64 conversationId, IChatRequest? request, CancellationToken cancellationToken)
    {
        var flow = CreateGatewayFlowContext(messages, modelConfig, userId, conversationId, request);
        var result = await ChatWithContextAsync(flow, CreateThinRequest(flow, modelConfig, userId, conversationId), cancellationToken).ConfigureAwait(false);

        // 服务商在无法输出 JSON 时，可能把内容替换为空白/文本却仍返回 stop（假成功）。
        // 请求声明了 json_object/json_schema 时校验一次；空或非法 JSON 重试一次，仍失败则保持重试结果并记录日志。
        if (!result.HasError && RequiresJsonOutput(flow.Options.ResponseFormat) && !IsJsonObjectOrArray(result.Content))
        {
            _log.Warn("JSON output is empty or invalid; retrying once");
            // 使用新的上下文与发送副本，避免上一轮累积的正文/工具/状态污染重试；messages 本身不被修改。
            var retryFlow = CreateGatewayFlowContext(messages, modelConfig, userId, conversationId, request);
            var retryResult = await ChatWithContextAsync(retryFlow, CreateThinRequest(retryFlow, modelConfig, userId, conversationId), cancellationToken).ConfigureAwait(false);

            // 两次调用都会被上游计费；重试成功时把首次尝试的用量并入最终结果，避免只记第二次的 Token/费用。
            if (result.Usage != null)
                retryResult.Usage = retryResult.Usage == null ? result.Usage : result.Usage.Add(retryResult.Usage);

            result = retryResult;
        }

        if (result.HasError)
        {
            if (cancellationToken.IsCancellationRequested) throw new OperationCanceledException(cancellationToken);

            // 非流式上游失败不能伪装成 HTTP 200 空回复；把错误码与消息交给协议层，由控制器按状态码输出错误信封。
            throw GatewayFlowException.FromResult(result);
        }

        return BuildGatewayResponse(result, modelConfig);
    }

    /// <summary>把网关已准备好的上下文包装成薄通道请求</summary>
    /// <param name="flow">网关上下文</param>
    /// <param name="modelConfig">目标模型</param>
    /// <param name="userId">用户编号</param>
    /// <param name="conversationId">会话编号</param>
    /// <returns>对话流请求</returns>
    private ChatFlowRequest CreateThinRequest(MessageFlowContext flow, ModelConfig modelConfig, Int32 userId, Int64 conversationId)
    {
        var request = new ChatFlowRequest
        {
            Source = ChatFlowSource.Gateway,
            UserId = userId,
            ConversationId = conversationId,
            Model = modelConfig,
            Messages = flow.ContextMessages,
            Options = flow.Options,
            ThinkingMode = flow.ThinkingMode,
            Environment = flow.Environment,
            Conversation = flow.Conversation,
            UserMessage = flow.UserMessage,
            AssistantMessage = flow.AssistantMessage,
            HistoryMessages = flow.HistoryMessages.Cast<IChatMessage>().ToList(),
            EnableTools = false,
            EnableUsageByte = false,
        };

        foreach (var kv in flow.Items)
            request.Items[kv.Key] = kv.Value;

        var profile = CreateTurnProfile(request);
        // 网关上下文已提前创建，核心不会再从薄请求合并 Items；Profile 新写入的项目和技能选择要回填到同一上下文。
        foreach (var kv in request.Items)
            flow.Items[kv.Key] = kv.Value;
        request.Profile = profile;
        request.EnableTools = profile.EnableTools;
        return request;
    }

    /// <summary>把薄通道结果组装成网关响应</summary>
    /// <param name="result">对话结果</param>
    /// <param name="modelConfig">目标模型</param>
    /// <returns>网关响应</returns>
    private static ChatResponse BuildGatewayResponse(ChatFlowResult result, ModelConfig modelConfig)
        => BuildGatewayResponse(result.Content ?? "", result.Thinking ?? "", result.Usage, result.ClientToolCalls, result.ServerToolCalls, result.WebCitations, result.FinishReason, modelConfig);

    /// <summary>组装网关响应。工具回合透传 tool_calls，服务端工具与引用原样回传</summary>
    /// <param name="content">正文</param>
    /// <param name="thinking">思考内容</param>
    /// <param name="usage">用量</param>
    /// <param name="toolCalls">工具调用</param>
    /// <param name="serverToolCalls">服务端工具调用 JSON</param>
    /// <param name="webCitations">网页引用 JSON</param>
    /// <param name="apiFinishReason">上游返回的原始完成原因</param>
    /// <param name="modelConfig">目标模型</param>
    /// <returns>网关响应</returns>
    private static ChatResponse BuildGatewayResponse(String content, String thinking, UsageDetails? usage, IList<ToolCallDto> toolCalls, String? serverToolCalls, String? webCitations, String? apiFinishReason, ModelConfig modelConfig)
    {
        var result = new ChatResponse { Model = modelConfig.Code, Created = DateTimeOffset.UtcNow, Usage = usage };

        // 优先保留上游真实 finish_reason（如 length/content_filter）；仅在上游未提供时按是否工具回合回退。
        // 非流式截断若写成 stop，客户端不会续写，Responses 也会把 incomplete 报成 completed。
        // 只有待客户端执行的工具调用才组成工具回合；服务端工具循环已执行/待审批的调用不能回传给客户端重复执行。
        var isToolRound = toolCalls.Count > 0;
        var parsed = FinishReasonHelper.Parse(apiFinishReason);
        var finishReason = parsed switch
        {
            null => isToolRound ? FinishReason.ToolCalls : FinishReason.Stop,
            // 上游可能为服务端工具轮返回 tool_calls，但本轮没有待客户端执行的调用：按普通文本结束，避免客户端误判。
            FinishReason.ToolCalls when !isToolRound => FinishReason.Stop,
            // 工具回合一模型偶发返回 stop（工具调用仍存在于正文结构）时，仍优先标记 tool_calls，避免客户端不执行工具。
            FinishReason.Stop when isToolRound => FinishReason.ToolCalls,
            _ => parsed.Value,
        };
        var choice = result.Add(content, thinking.IsNullOrEmpty() ? null : thinking, finishReason);
        if (choice?.Message != null)
        {
            if (isToolRound)
            {
                choice.Message.ToolCalls = toolCalls.Select(tc => new ToolCall
                {
                    Id = tc.Id,
                    Type = "function",
                    Function = new FunctionCall { Name = tc.Name, Arguments = tc.Arguments },
                }).ToList();
            }
            // 服务端联网工具：非流式网关原样透传 server_tool_calls 与引用
            if (!serverToolCalls.IsNullOrEmpty())
            {
                try { choice.Message.ServerToolCalls = new JsonParser(serverToolCalls).Decode(); } catch { }
            }
            if (!webCitations.IsNullOrEmpty())
            {
                try { choice.Message.Annotations = webCitations.ToJsonEntity<IList<Object>>(); } catch { }
            }
        }
        return result;
    }

    /// <summary>网关入口来源</summary>
    protected override ChatFlowSource ProfileSource => ChatFlowSource.Gateway;

    /// <summary>构建网关对话上下文</summary>
    /// <param name="messages">完整上下文消息列表</param>
    /// <param name="modelConfig">目标模型配置</param>
    /// <param name="userId">当前用户编号</param>
    /// <param name="conversationId">关联会话编号</param>
    /// <param name="request">原始请求</param>
    internal MessageFlowContext CreateGatewayFlowContext(IList<AiChatMessage> messages, ModelConfig modelConfig, Int32 userId, Int64 conversationId, IChatRequest? request)
    {
        var options = request as ChatOptions;
        var flow = new MessageFlowContext
        {
            ContextMessages = messages,
            ModelConfig = modelConfig,
            UserId = userId,
            Conversation = new Conversation { Id = conversationId, Enable = true },
            // 标记来源为 Gateway；是否持久化由领域模式（EnableGatewayDomainMode）配置决定
            Source = ChatFlowSource.Gateway,
            Environment = new ChatEnvironment { Platform = "API" },
            ThinkingMode = request?.EnableThinking switch
            {
                true => ThinkingMode.Think,
                false => ThinkingMode.Fast,
                _ => ThinkingMode.Auto,
            },
            Options = new ChatOptions
            {
                MaxTokens = request?.MaxTokens > 0 ? request!.MaxTokens : null,
                Temperature = request?.Temperature,
                TopP = options?.TopP,
                TopK = options?.TopK,
                Stop = options?.Stop,
                PresencePenalty = options?.PresencePenalty,
                FrequencyPenalty = options?.FrequencyPenalty,
                Seed = options?.Seed,
                N = options?.N,
                ResponseFormat = request?.ResponseFormat,
                ParallelToolCalls = options?.ParallelToolCalls,
                Modalities = options?.Modalities,
                Audio = options?.Audio,
                EnableWebSearch = options?.EnableWebSearch,
                ReasoningEffort = ReasoningEffortHelper.Normalize(options?.ReasoningEffort, modelConfig.ReasoningEfforts),
                // 高级透传参数：网关不解释这些字段，原样交给上游服务商
                LogitBias = options?.LogitBias,
                ServiceTier = options?.ServiceTier,
                Store = options?.Store,
                Metadata = options?.Metadata,
                PromptCacheKey = options?.PromptCacheKey,
                SafetyIdentifier = options?.SafetyIdentifier,
                Verbosity = options?.Verbosity,
                Prediction = options?.Prediction,
                WebSearchOptions = options?.WebSearchOptions,
                Model = modelConfig.GetEffectiveModelCode(),
                EnableThinking = request?.EnableThinking switch
                {
                    true => true,
                    false => false,
                    _ => modelConfig.SupportThinking ? true : null,
                },
                UserId = userId > 0 ? userId.ToString() : null,
                // 用户隔离：启用时向 LLM 服务商透传 AppKey.UserId，用于 KVCache 隔离
                User = _setting.EnableUserIsolation && userId > 0 ? userId.ToString() : null,
                ConversationId = conversationId > 0 ? conversationId.ToString() : null,
                // 透传客户端工具定义：透传模式下不装配 ToolChatClient，由原始客户端直接传给 LLM
                Tools = request?.Tools,
                ToolChoice = request?.ToolChoice,
            },
        };
        ApplyResponseStyle(flow.Options, flow.Options.UserId);
        // 复制请求扩展数据到流上下文，供下游 Handler/派生类读取（如 AppKey 工具配置）
        if (request?.Items != null)
        {
            foreach (var kv in request.Items)
                flow[kv.Key] = kv.Value;
        }
        //flow.Options.Items = flow.Items;
        return flow;
    }

    /// <summary>是否要求 JSON 输出。兼容字符串与对象形式的 response_format</summary>
    /// <param name="responseFormat">响应格式参数</param>
    /// <returns>要求 json_object 或 json_schema 时返回 true</returns>
    internal static Boolean RequiresJsonOutput(Object? responseFormat)
    {
        if (responseFormat == null) return false;

        var text = responseFormat as String ?? responseFormat.ToJson();
        return text.Contains("json_object", StringComparison.OrdinalIgnoreCase)
            || text.Contains("json_schema", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>内容是否为合法 JSON 对象或数组。空内容、纯空白与非法 JSON 均返回 false</summary>
    /// <param name="content">模型输出正文</param>
    /// <returns>可解析为对象或数组返回 true</returns>
    internal static Boolean IsJsonObjectOrArray(String? content)
    {
        if (content.IsNullOrWhiteSpace()) return false;

        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(content);
            return doc.RootElement.ValueKind is System.Text.Json.JsonValueKind.Object or System.Text.Json.JsonValueKind.Array;
        }
        catch (System.Text.Json.JsonException)
        {
            return false;
        }
    }

    #endregion
}

/// <summary>网关非流式流程失败。携带协议层可直接输出的错误码与 HTTP 状态码</summary>
public sealed class GatewayFlowException : Exception
{
    #region 上游错误码
    /// <summary>上游 401：提供商标识无效。这是网关上游凭据问题，不能当成调用方 AppKey 鉴权失败</summary>
    public const String UpstreamUnauthorized = "UPSTREAM_UNAUTHORIZED";

    /// <summary>上游 403：提供商拒绝访问</summary>
    public const String UpstreamForbidden = "UPSTREAM_FORBIDDEN";

    /// <summary>上游 429：提供商限流</summary>
    public const String UpstreamRateLimited = "UPSTREAM_RATE_LIMITED";

    /// <summary>上游 5xx：提供商服务端异常</summary>
    public const String UpstreamServerError = "UPSTREAM_SERVER_ERROR";

    /// <summary>上游 503/529：提供商服务暂时不可用</summary>
    public const String UpstreamUnavailable = "UPSTREAM_UNAVAILABLE";

    /// <summary>上游 408/504 或非调用方取消的请求超时</summary>
    public const String UpstreamTimeout = "UPSTREAM_TIMEOUT";
    #endregion

    #region 属性
    /// <summary>错误码</summary>
    public String Code { get; }

    /// <summary>建议的 HTTP 状态码</summary>
    public Int32 StatusCode { get; }

    /// <summary>上游要求的 Retry-After 等待秒数；无则 null</summary>
    public Int32? RetryAfterSeconds { get; }
    #endregion

    #region 构造
    /// <summary>使用错误码、错误消息与 HTTP 状态码初始化</summary>
    /// <param name="code">错误码</param>
    /// <param name="message">错误消息</param>
    /// <param name="statusCode">建议的 HTTP 状态码</param>
    /// <param name="retryAfterSeconds">上游 Retry-After 等待秒数；无则 null</param>
    public GatewayFlowException(String code, String? message, Int32 statusCode, Int32? retryAfterSeconds = null) : base(message ?? code)
    {
        Code = code;
        StatusCode = statusCode;
        RetryAfterSeconds = retryAfterSeconds;
    }
    #endregion

    #region 方法
    /// <summary>由非流式核心结果创建异常。错误码为空时按 CHAT_ERROR 处理</summary>
    /// <param name="result">非流式核心结果</param>
    /// <returns>网关流程异常</returns>
    public static GatewayFlowException FromResult(ChatFlowResult result)
    {
        var code = result.ErrorCode.IsNullOrEmpty() ? "CHAT_ERROR" : result.ErrorCode!;
        var message = result.ErrorMessage.IsNullOrEmpty() ? code : result.ErrorMessage!;
        return new GatewayFlowException(code, message, ResolveStatusCode(code), result.RetryAfterSeconds);
    }

    /// <summary>把流程错误码映射为 HTTP 状态码</summary>
    /// <param name="code">流程错误码</param>
    /// <returns>HTTP 状态码</returns>
    public static Int32 ResolveStatusCode(String? code)
    {
        if (code.IsNullOrEmpty()) return 502;

        return code!.ToUpperInvariant() switch
        {
            "QUOTA_EXCEEDED" => 429,
            UpstreamRateLimited => 429,
            UpstreamUnauthorized or UpstreamForbidden or UpstreamServerError => 502,
            UpstreamUnavailable => 503,
            UpstreamTimeout => 504,
            "MODEL_INVALID" or "CONTEXT_TOO_LONG" or "CONTENT_BLOCKED" or "JAILBREAK_DETECTED" => 400,
            "MODEL_UNAVAILABLE" => 503,
            "GATE_REJECTED" => 403,
            "TURN_IN_PROGRESS" => 409,
            _ => 502,
        };
    }

    /// <summary>把上游 HTTP 状态码映射为网关可辨识的上游错误码；未列入的状态返回 null，交由默认错误处理</summary>
    /// <param name="statusCode">上游 HTTP 状态码</param>
    /// <returns>上游错误码或 null</returns>
    public static String? MapUpstreamStatus(Int32 statusCode) => statusCode switch
    {
        401 => UpstreamUnauthorized,
        403 => UpstreamForbidden,
        408 or 504 => UpstreamTimeout,
        429 => UpstreamRateLimited,
        503 or 529 => UpstreamUnavailable,
        >= 500 and <= 599 => UpstreamServerError,
        _ => null,
    };

    /// <summary>从上游异常中提取可辨识的状态码并映射为网关错误码。仅对结构化异常尝试，不做脆弱的消息文本猜测</summary>
    /// <param name="ex">上游异常</param>
    /// <returns>上游错误码；非上游/非目标状态返回 null</returns>
    public static String? TryMapUpstreamException(Exception? ex)
    {
        if (ex == null) return null;

        if (ex is ApiException api) return MapUpstreamStatus(api.Code);
        if (ex is HttpRequestException http && http.StatusCode is { } status) return MapUpstreamStatus((Int32)status);
        if (ex is TimeoutException or OperationCanceledException) return UpstreamTimeout;

        return null;
    }

    /// <summary>从结构化上游异常中提取 Retry-After 秒数</summary>
    /// <param name="ex">上游异常</param>
    /// <returns>等待秒数；无则 null</returns>
    public static Int32? TryGetRetryAfterSeconds(Exception? ex)
        => ex is AiApiException { RetryAfterSeconds: { } seconds } ? seconds : null;

    /// <summary>流内错误帧的状态码。保留旧有 STREAM_ERROR→500 兼容，仅为可辨识的上游错误映射对应状态</summary>
    /// <param name="code">流内错误码</param>
    /// <returns>用于错误帧的 HTTP 语义状态码</returns>
    public static Int32 ResolveStreamStatusCode(String? code) => code?.ToUpperInvariant() switch
    {
        UpstreamRateLimited => 429,
        UpstreamUnauthorized or UpstreamForbidden or UpstreamServerError => 502,
        UpstreamUnavailable => 503,
        UpstreamTimeout => 504,
        _ => 500,
    };
    #endregion
}
