using System.Runtime.CompilerServices;
using NewLife.AI.Clients;
using NewLife.AI.Handlers;
using NewLife.AI.Interfaces;
using NewLife.AI.Models;
using NewLife.Log;
using NewLife.Serialization;

namespace NewLife.ChatAI.Services;

/// <summary>网关消息流。继承 <see cref="MessageFlow"/> 核心管道，专为 API 网关路径适配。
/// <list type="bullet">
///   <item>不从数据库加载历史消息（<see cref="LoadHistoryMessages"/> 始终返回空列表）</item>
///   <item><see cref="MessageFlow.Chain"/> 由 <see cref="ChatHandlerChain.BuildFor"/> 按 <see cref="ChatFlowSource.Gateway"/> 过滤，<c>EnableGatewayDomainMode=false</c> 时仅保留 Core 级处理器（精简链，纯净转发），为 true 时保留全部处理器（完整链）</item>
///   <item>工具调用：始终透传，不装配 ToolChatClient。客户端传入的工具定义原样传给 LLM，tool_calls 原样返回由客户端执行。派生类（如 StarChatMessageFlowForGateway）可覆盖以按 AppKey 条件启用服务端工具调用</item>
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

    /// <summary>检查上下文中的网关能力开关是否启用。键缺失（Web/渠道请求，或社区版网关）时默认启用，保证既有行为不变</summary>
    /// <param name="context">对话上下文</param>
    /// <param name="key">能力键，取 EnableXxxItemKey 常量</param>
    /// <returns>true=启用；false=该密钥显式关闭</returns>
    public static Boolean IsCapabilityEnabled(IChatContext context, String key) => context[key] is not Boolean value || value;
    #endregion

    #region 字段
    private readonly ChatSetting _setting;
    #endregion

    #region 构造
    /// <summary>初始化网关消息流</summary>
    /// <param name="modelService">模型服务</param>
    /// <param name="setting">系统配置</param>
    /// <param name="tracer">追踪器</param>
    /// <param name="log">日志</param>
    /// <param name="services">服务提供者（仅用于解析 IChatFilter 链）</param>
    public MessageFlowForGateway(ModelService modelService, ChatSetting setting, ITracer? tracer, ILog? log, IServiceProvider? services = null)
        : base(modelService, null, setting, tracer, log, services)
    {
        _setting = setting;

        // 按来源和链模式从全量 Handler 集合中过滤：
        //   领域模式关闭 → 精简链（Core 级处理器：配额、用量等，纯净转发）
        //   领域模式开启 → 完整链（含知识进化、用户记忆等高级能力）
        var allHandlers = services?.GetServices<IChatHandler>() ?? [];
        Chain = ChatHandlerChain.BuildFor(allHandlers, ChatFlowSource.Gateway, setting.EnableGatewayDomainMode, setting.EnableOptionalPlugins);
    }

    #endregion

    #region 方法

    /// <summary>覆盖：网关路径不从数据库加载历史消息，直接由调用方构建完整消息列表传入</summary>
    /// <param name="conversationId">会话编号（网关场景忽略）</param>
    /// <param name="maxRounds">最大轮数（网关场景忽略）</param>
    /// <returns>空列表</returns>
    protected override IList<DbChatMessage> LoadHistoryMessages(Int64 conversationId, Int32 maxRounds) => [];

    /// <summary>网关流式对话入口。绕过数据库操作，直接使用调用方已构建好的 <paramref name="messages"/> 发起 LLM 调用。
    /// 经过 <see cref="ChatHandlerChain"/> 三段式链路（OnBefore → 模型 → OnAfter），
    /// 以及 <see cref="MessageFlow.ChatFilters"/> 过滤器链。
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

        // 薄通道复用网关上下文；message_start 由网关协议层自行构建
        await foreach (var ev in StreamWithContextAsync(flow, CreateThinRequest(flow, modelConfig, userId, conversationId), cancellationToken).ConfigureAwait(false))
        {
            if (ev.Type == "message_start") continue;
            yield return ev;
        }
    }

    /// <summary>网关非流式对话入口。走薄通道直接获取 LLM 完整响应，无 SSE 流聚合开销</summary>
    /// <remarks>OnBefore/OnAfter Handler 链完整执行；Interceptor（洋葱）Handler 不参与非流式路径</remarks>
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
            Handlers = [.. ResolveChain(flow).Handlers],
            EnableFilters = true,
            EnableTools = false,
            EnableUsageByte = false,
        };

        foreach (var kv in flow.Items)
            request.Items[kv.Key] = kv.Value;

        return request;
    }

    /// <summary>把薄通道结果组装成网关响应</summary>
    /// <param name="result">对话结果</param>
    /// <param name="modelConfig">目标模型</param>
    /// <returns>网关响应</returns>
    private static ChatResponse BuildGatewayResponse(ChatFlowResult result, ModelConfig modelConfig)
        => BuildGatewayResponse(result.Content ?? "", result.Thinking ?? "", result.Usage, result.ToolCalls, result.ServerToolCalls, result.WebCitations, modelConfig);

    /// <summary>组装网关响应。工具回合透传 tool_calls，服务端工具与引用原样回传</summary>
    /// <param name="content">正文</param>
    /// <param name="thinking">思考内容</param>
    /// <param name="usage">用量</param>
    /// <param name="toolCalls">工具调用</param>
    /// <param name="serverToolCalls">服务端工具调用 JSON</param>
    /// <param name="webCitations">网页引用 JSON</param>
    /// <param name="modelConfig">目标模型</param>
    /// <returns>网关响应</returns>
    private static ChatResponse BuildGatewayResponse(String content, String thinking, UsageDetails? usage, IList<ToolCallDto> toolCalls, String? serverToolCalls, String? webCitations, ModelConfig modelConfig)
    {
        var result = new ChatResponse { Model = modelConfig.Code, Created = DateTimeOffset.UtcNow, Usage = usage };

        // 工具回合：透传 LLM 返回的 tool_calls，finish_reason 用 tool_calls（不再硬编码 Stop 丢弃工具调用）
        var isToolRound = toolCalls.Count > 0;
        var choice = result.Add(content, thinking.IsNullOrEmpty() ? null : thinking, isToolRound ? FinishReason.ToolCalls : FinishReason.Stop);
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

    /// <summary>覆盖：网关始终不装配 ToolChatClient（纯透传模式）。
    /// 客户端传入的 tools 已通过 <see cref="CreateGatewayFlowContext"/> 写入 <c>ChatOptions.Tools</c>，
    /// 由原始 IChatClient 直接传给 LLM；tool_calls 由 LLM 返回后原样透传给客户端。
    /// 模型 Settings 配置了 TextToolProtocol 时，额外套一层文本工具协议适配（见 <see cref="TextToolProtocolChatClient"/>），
    /// 用于华为 MindIE 等不支持原生 tool_calls 的上游。
    /// 派生类（如 StarChatMessageFlowForGateway）可覆盖以按 AppKey 条件启用工具调用。</summary>
    /// <param name="rawClient">原始模型客户端</param>
    /// <param name="context">对话上下文</param>
    /// <returns>管道客户端</returns>
    protected override IChatClient BuildPipelineClient(IChatClient rawClient, IChatContext context)
    {
        // MindIE 等上游不支持原生 tool_calls：适配器必须最贴近协议层，工具循环每轮改写与字节统计都在其外层
        if (context.ModelConfig is ModelConfig model && TextToolProtocol.IsEnabled(model))
            rawClient = new TextToolProtocolChatClient(rawClient) { LeaveOpen = true };

        // ChatAI 社区版：网关始终透传，不装配 ToolChatClient
        return ChatClientPipeline.Create(rawClient, new ChatClientPipelineOptions
        {
            Filters = [.. ChatFilters],
            EnableTools = false,
            EnableUsageByte = false,
        });
    }

    /// <summary>创建网关核心。网关的管道由 <see cref="BuildPipelineClient"/> 决定，派生类可按 AppKey 启用工具</summary>
    /// <param name="rawClient">原始模型客户端</param>
    /// <param name="request">对话流请求</param>
    /// <returns>消息层核心</returns>
    /// <inheritdoc/>
    protected override ChatFlowSource ProfileSource => ChatFlowSource.Gateway;

    protected override ChatFlowCore CreateCore(IChatClient rawClient, ChatFlowRequest request)
    {
        var core = base.CreateCore(rawClient, request);
        core.PipelineFactory = BuildPipelineClient;
        return core;
    }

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
                ResponseFormat = request?.ResponseFormat,
                ParallelToolCalls = options?.ParallelToolCalls,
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

    #endregion
}
