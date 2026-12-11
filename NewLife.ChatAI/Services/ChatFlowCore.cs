using System.Runtime.CompilerServices;
using System.Text;
using NewLife.AI.Clients;
using NewLife.AI.Filters;
using NewLife.AI.Handlers;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using NewLife.Log;
using NewLife.Serialization;

namespace NewLife.ChatAI.Services;

/// <summary>对话流核心。只实现两条通道：<see cref="ChatAsync"/>（非流式）与 <see cref="StreamAsync"/>（流式）。</summary>
/// <remarks>
/// <para>核心只依赖 <see cref="IChatClient"/> 与可选的处理器/过滤器/工具；
/// 不查询数据库、不拼业务提示词、不做协议转换、不发渠道消息。</para>
/// <para>没有处理器、过滤器、工具时，核心仍能完成一次模型对话，这是“零插件核心”的保证。</para>
/// </remarks>
/// <param name="client">底层模型客户端</param>
/// <param name="chain">消息层处理器链；为空时不跑处理器</param>
/// <param name="filters">客户端层过滤器；仅在请求打开时使用</param>
/// <param name="tools">客户端层工具；仅在请求打开时使用</param>
/// <param name="toolSetting">工具循环配置</param>
/// <param name="log">日志</param>
public class ChatFlowCore(
    IChatClient client,
    ChatHandlerChain? chain = null,
    IEnumerable<IChatFilter>? filters = null,
    IEnumerable<IToolProvider>? tools = null,
    IToolSetting? toolSetting = null,
    ILog? log = null)
{
    #region 属性

    /// <summary>底层模型客户端。核心不拥有其生命周期，由调用方负责释放</summary>
    public IChatClient Client { get; } = client ?? throw new ArgumentNullException(nameof(client));

    /// <summary>消息层处理器链</summary>
    public ChatHandlerChain Chain { get; } = chain ?? new ChatHandlerChain();

    /// <summary>客户端层过滤器</summary>
    public IList<IChatFilter> Filters { get; } = filters?.ToList() ?? [];

    /// <summary>客户端层工具提供者</summary>
    public IToolProvider[] ToolProviders { get; } = tools?.ToArray() ?? [];

    /// <summary>工具循环配置</summary>
    public IToolSetting? ToolSetting { get; set; } = toolSetting;

    /// <summary>日志</summary>
    public ILog Log { get; set; } = log ?? Logger.Null;

    /// <summary>复用已有上下文。适配器已构建好历史与实体时使用，null 时从请求新建</summary>
    public MessageFlowContext? Context { get; set; }

    /// <summary>追踪器</summary>
    public ITracer? Tracer { get; set; }

    /// <summary>工具客户端装配后的扩展回调。供适配器挂检查点、审批等钩子</summary>
    public Action<ToolChatClient, IChatContext>? ConfigureToolClient { get; set; }

    /// <summary>客户端管道工厂。非空时完全替代默认过滤器/工具/字节统计装配</summary>
    public Func<IChatClient, IChatContext, IChatClient>? PipelineFactory { get; set; }

    /// <summary>核心阶段结束、message_done 之前的流后处理。用于知识引用、证据等事件</summary>
    public Func<MessageFlowContext, CancellationToken, IAsyncEnumerable<ChatStreamEvent>>? AfterCoreStream { get; set; }

    /// <summary>整条 Handler 链结束后的流后处理。用于引用校验等晚到事件</summary>
    public Func<MessageFlowContext, CancellationToken, IAsyncEnumerable<ChatStreamEvent>>? AfterChainStream { get; set; }

    #endregion

    #region 两条通道

    /// <summary>非流式对话。核心执行 Before → 模型 → After，返回文本与用量。</summary>
    /// <param name="request">对话流请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>对话结果</returns>
    public virtual async Task<ChatFlowResult> ChatAsync(ChatFlowRequest request, CancellationToken cancellationToken = default)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));

        var context = Context ?? CreateContext(request);
        context.Kind = request.Kind ?? FlowKind.Chat;

        try
        {
            await InvokeNonStreamAsync(context, request, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            context.HasError = true;
            context.CancelCode ??= "CANCELED";
            context.CancelMessage ??= "请求已取消";
        }
        catch (Exception ex)
        {
            context.HasError = true;
            context.CancelCode ??= "CHAT_ERROR";
            context.CancelMessage ??= ex.Message;
            Log.Error("Chat generation failed: {0}", ex.Message);
        }

        return new ChatFlowResult
        {
            Content = context.ContentBuilder.Length > 0 ? context.ContentBuilder.ToString() : null,
            Thinking = context.ThinkingBuilder.Length > 0 ? context.ThinkingBuilder.ToString() : null,
            Usage = context.Usage,
            FinishReason = context.FinishReason,
            ToolCalls = context.ToolCalls,
            ServerToolCalls = context["ServerToolCalls"] as String,
            WebCitations = context["WebCitations"] as String,
            HasError = context.HasError,
            ErrorCode = context.CancelCode,
            ErrorMessage = context.CancelMessage,
        };
    }

    /// <summary>流式对话。核心执行 Before → 模型 → After，逐事件返回。</summary>
    /// <param name="request">对话流请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>流式事件序列</returns>
    public virtual async IAsyncEnumerable<ChatStreamEvent> StreamAsync(ChatFlowRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));

        var context = Context ?? CreateContext(request);
        context.Kind = request.Kind ?? FlowKind.Stream;

        var model = request.Model?.Code ?? "";
        yield return ChatStreamEvent.MessageStart(request.AssistantMessageId, model, request.UserMessageId);

        var hasDone = false;
        await foreach (var ev in InvokeChainAsync(context, request, cancellationToken).ConfigureAwait(false))
        {
            if (ev.Type == "message_done") hasDone = true;
            yield return ev;
        }

        if (!hasDone && !context.HasError && !cancellationToken.IsCancellationRequested)
            yield return ChatStreamEvent.MessageDone(context.Usage, finishReason: context.FinishReason);

        // 引用校验等晚到事件在 message_done 之后下发
        if (!context.HasError && AfterChainStream != null)
        {
            await foreach (var ev in AfterChainStream(context, cancellationToken).ConfigureAwait(false))
                yield return ev;
        }
    }

    #endregion

    #region 编排

    /// <summary>执行三段式处理器链：OnBefore（升序）→ 模型 → OnAfter（升序）。</summary>
    private async IAsyncEnumerable<ChatStreamEvent> InvokeChainAsync(MessageFlowContext context, ChatFlowRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var chain = Chain;
        var ranBefore = new HashSet<IChatHandler>();

        // 1. OnBefore
        var beforeFailed = false;
        Exception? beforeError = null;
        foreach (var handler in chain.BeforeHandlers)
        {
            var name = handler.GetType().Name.TrimSuffix("Handler");
            try
            {
                await handler.OnBefore(context, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                beforeError = ex;
                beforeFailed = true;
                context.HasError = true;
                context.FlowControl = ChatFlowControl.Cancel;
                context.CancelCode ??= "HANDLER_ERROR";
                context.CancelMessage = L.T("Handler {0} failed: {1}", name, ex.Message);
                Log.Error("Handler [{0}] OnBefore failed: {1}", name, ex.Message);
                break;
            }

            ranBefore.Add(handler);
            if (context.FlowControl != ChatFlowControl.Continue) break;
        }

        if (beforeFailed)
            yield return ChatStreamEvent.ErrorEvent(context.CancelCode ?? "HANDLER_ERROR", context.CancelMessage ?? "处理器执行失败", beforeError);

        // 2. 合并 system 片段
        FlushSystemSegments(context);

        // 3. 模型核心
        var coreHookRun = false;
        if (!beforeFailed && context.FlowControl != ChatFlowControl.Cancel)
        {
            await foreach (var ev in CoreStreamAsync(context, request, cancellationToken).ConfigureAwait(false))
            {
                // 知识引用等事件必须在 message_done 之前下发
                if (ev.Type == "message_done" && !coreHookRun && !context.HasError && AfterCoreStream != null)
                {
                    coreHookRun = true;
                    await foreach (var post in AfterCoreStream(context, cancellationToken).ConfigureAwait(false))
                        yield return post;
                }
                yield return ev;
            }

            if (!coreHookRun && !context.HasError && AfterCoreStream != null)
            {
                await foreach (var post in AfterCoreStream(context, cancellationToken).ConfigureAwait(false))
                    yield return post;
            }
        }
        else if (!beforeFailed)
        {
            context.HasError = true;
            yield return ChatStreamEvent.ErrorEvent(context.CancelCode ?? "CANCELED", context.CancelMessage ?? "请求已取消");
        }

        // 4. OnAfter
        foreach (var handler in chain.AfterHandlers)
        {
            if (handler.Capabilities.HasFlag(ChatHandlerCapabilities.Before) && !ranBefore.Contains(handler)) continue;

            var name = handler.GetType().Name.TrimSuffix("Handler");
            try
            {
                await handler.OnAfter(context, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                context.HasError = true;
                Log.Error("Handler [{0}] OnAfter failed: {1}", name, ex.Message);
            }
        }
    }

    /// <summary>非流式三段式：OnBefore → 模型 → OnAfter。</summary>
    private async Task InvokeNonStreamAsync(MessageFlowContext context, ChatFlowRequest request, CancellationToken cancellationToken)
    {
        var chain = Chain;
        var ranBefore = new HashSet<IChatHandler>();

        foreach (var handler in chain.BeforeHandlers)
        {
            var name = handler.GetType().Name.TrimSuffix("Handler");
            try
            {
                await handler.OnBefore(context, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                context.HasError = true;
                context.FlowControl = ChatFlowControl.Cancel;
                context.CancelCode ??= "HANDLER_ERROR";
                context.CancelMessage = L.T("Handler {0} failed: {1}", name, ex.Message);
                Log.Error("Handler [{0}] OnBefore failed: {1}", name, ex.Message);
                break;
            }

            ranBefore.Add(handler);
            if (context.FlowControl != ChatFlowControl.Continue) break;
        }

        FlushSystemSegments(context);

        if (context.FlowControl != ChatFlowControl.Cancel)
            await InvokeLlmDirectAsync(context, request, cancellationToken).ConfigureAwait(false);
        else
            context.HasError = true;

        foreach (var handler in chain.AfterHandlers)
        {
            if (handler.Capabilities.HasFlag(ChatHandlerCapabilities.Before) && !ranBefore.Contains(handler)) continue;

            var name = handler.GetType().Name.TrimSuffix("Handler");
            try
            {
                await handler.OnAfter(context, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                context.HasError = true;
                Log.Error("Handler [{0}] OnAfter failed: {1}", name, ex.Message);
            }
        }
    }

    /// <summary>流式核心。按 Interceptor 倒序包裹模型调用，并把增量写入上下文收集器。</summary>
    private async IAsyncEnumerable<ChatStreamEvent> CoreStreamAsync(MessageFlowContext context, ChatFlowRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ChatNextDelegate next = ct => InvokeLlmAsync(context, request, ct);

        var interceptors = Chain.Interceptors;
        for (var i = interceptors.Count - 1; i >= 0; i--)
        {
            var handler = interceptors[i];
            var captured = next;
            next = ct => handler.InvokeAsync(context, captured, ct);
        }

        var source = next(cancellationToken);
        var enumerator = source.GetAsyncEnumerator(cancellationToken);
        try
        {
            while (true)
            {
                Boolean moved;
                ChatStreamEvent? errorEvent = null;
                try
                {
                    moved = await enumerator.MoveNextAsync().ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    context.HasError = true;
                    Log.Error("Streaming generation failed: {0}", ex.Message);
                    errorEvent = ChatStreamEvent.ErrorEvent("STREAM_ERROR", ex.Message, ex);
                    moved = false;
                }

                if (errorEvent != null)
                {
                    yield return errorEvent;
                    break;
                }
                if (!moved) break;

                var ev = enumerator.Current;
                switch (ev.Type)
                {
                    case "thinking_delta":
                        context.ThinkingBuilder.Append(ev.Content);
                        yield return ev;
                        break;
                    case "content_delta":
                        context.ContentBuilder.Append(ev.Content);
                        yield return ev;
                        break;
                    case "message_done":
                        if (ev.Usage is { TotalTokens: > 0 }) context.Usage = ev.Usage;
                        yield return ev;
                        break;
                    case "error":
                        context.HasError = true;
                        yield return ev;
                        break;
                    // 工具调用按编号归并：start 与 done 是同一个调用的两个阶段，各记一行会产生
                    // 「有参数无结果」「无名称有结果」两条孤立记录，历史回放时可能取到空名空结果的那条，
                    // 卡片因此退化为「生成中」占位。统一交给 UpsertToolCall 合并到唯一一条
                    case "tool_call_start":
                        UpsertToolCall(context.ToolCalls, ev.ToolCallId, ev.Name, ev.Arguments, ToolCallStatus.Calling, null, context[$"ToolCallLlm/{ev.ToolCallId}"] as String);
                        yield return ev;
                        break;
                    case "tool_call_done":
                        UpsertToolCall(context.ToolCalls, ev.ToolCallId, ev.Name, ev.Arguments, ToolCallStatus.Done, ev.Result, context[$"ToolCallLlm/{ev.ToolCallId}"] as String);
                        yield return ev;
                        break;
                    case "tool_call_error":
                        UpsertToolCall(context.ToolCalls, ev.ToolCallId, ev.Name, ev.Arguments, ToolCallStatus.Error, ev.Error, null);
                        yield return ev;
                        break;
                    default:
                        yield return ev;
                        break;
                }

                if (context.HasError) break;
            }
        }
        finally
        {
            await enumerator.DisposeAsync().ConfigureAwait(false);
        }
    }

    #endregion

    #region 工具调用归并
    /// <summary>按调用编号归并工具调用。同一调用会先后到达 start（名称+参数）与 done/error（结果），
    /// 两条都记会产生「有参数无结果」「无名称有结果」的孤立记录，历史回放取到空记录时卡片退化为「生成中」。
    /// 因此同编号只保留一条：新值非空时覆盖旧值，结果一经写入不被后续空值抹掉，状态按 Calling → Done/Error 单向推进</summary>
    /// <param name="collector">工具调用收集器</param>
    /// <param name="toolCallId">调用编号</param>
    /// <param name="name">工具名称，可为空</param>
    /// <param name="arguments">调用参数，可为空</param>
    /// <param name="status">目标状态</param>
    /// <param name="value">结果或错误信息，可为空</param>
    /// <param name="llmResult">LLM 侧结果（历史回放用），可为空</param>
    protected static void UpsertToolCall(List<ToolCallDto> collector, String? toolCallId, String? name, String? arguments,
        ToolCallStatus status, String? value, String? llmResult)
    {
        if (toolCallId.IsNullOrEmpty()) return;

        for (var i = collector.Count - 1; i >= 0; i--)
        {
            if (collector[i].Id != toolCallId) continue;

            var orig = collector[i];
            // Calling 不倒退：先到 done 再补一条 start（乱序）时保持终态
            var newStatus = orig.Status == ToolCallStatus.Calling ? status : orig.Status;
            collector[i] = new ToolCallDto(orig.Id,
                name.IsNullOrEmpty() ? orig.Name : name,
                newStatus,
                arguments.IsNullOrEmpty() ? orig.Arguments : arguments,
                value ?? orig.Result,
                llmResult ?? orig.LlmResult,
                newStatus == ToolCallStatus.Error ? true : orig.IsError,
                orig.ContentOffset, orig.ThinkingOffset, orig.Round);
            return;
        }

        collector.Add(new ToolCallDto(toolCallId, name + "", status, arguments, value, llmResult,
            status == ToolCallStatus.Error ? true : null));
    }
    #endregion

    #region 模型调用

    /// <summary>流式模型调用</summary>
    private async IAsyncEnumerable<ChatStreamEvent> InvokeLlmAsync(MessageFlowContext context, ChatFlowRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var span = Tracer?.NewSpan("ai:flow:stream", new { messages = context.ContextMessages.Count });

        var pipeline = BuildPipeline(context, request);
        if (pipeline is DelegatingChatClient delegating) delegating.LeaveOpen = true;
        using var _ = pipeline;
        var req = ChatRequest.Create(context.ContextMessages, context.Options, stream: true);
        req["IChatContext"] = context;

        var thinkingStart = 0L;
        String? finishReason = null;
        var hasToolClient = false;
        var rawToolCalls = new List<ToolCall>();
        var emittedToolCallIds = new HashSet<String>(StringComparer.Ordinal);

        await foreach (var chunk in pipeline.GetStreamingResponseAsync(req, cancellationToken).ConfigureAwait(false))
        {
            if (chunk.Usage != null) context.Usage = chunk.Usage;

            if (chunk is ChatResponse response && response.ToolCallEvents is { Count: > 0 } events)
            {
                hasToolClient = true;
                foreach (var evt in events)
                {
                    switch (evt.Type)
                    {
                        case "start":
                            yield return ChatStreamEvent.ToolCallStart(evt.ToolCallId, evt.Name, evt.Value);
                            break;
                        case "done":
                        {
                            if (evt.LlmResult != null) context[$"ToolCallLlm/{evt.ToolCallId}"] = evt.LlmResult;
                            // done 事件补工具名：下游按名称选择渲染器，缺失名称的终态记录会被当成未知工具
                            var cEvt = ChatStreamEvent.ToolCallDone(evt.ToolCallId, evt.Value);
                            cEvt.Name = evt.Name;
                            yield return cEvt;
                            break;
                        }
                        case "error":
                        {
                            var cEvt = ChatStreamEvent.ToolCallError(evt.ToolCallId, evt.Value ?? "");
                            cEvt.Name = evt.Name;
                            yield return cEvt;
                            break;
                        }
                    }
                }
                continue;
            }

            var choice = chunk.Messages?.FirstOrDefault();
            if (choice == null) continue;

            if (choice.FinishReason != null) finishReason = choice.FinishReason.Value.ToApiString();

            var delta = choice.Delta;
            if (delta == null) continue;

            if (!String.IsNullOrEmpty(delta.ReasoningContent))
            {
                if (thinkingStart == 0) thinkingStart = Runtime.TickCount64;
                yield return ChatStreamEvent.ThinkingDelta(delta.ReasoningContent);
            }

            if (delta.Content is String text && !String.IsNullOrEmpty(text))
                yield return ChatStreamEvent.ContentDelta(text);

            // 服务端联网工具：保存原始调用链供多轮签名回传，并推送引用角标数据
            if (delta.ServerToolCalls != null)
            {
                var stcJson = delta.ServerToolCalls.ToJson();
                if (!stcJson.IsNullOrEmpty() && stcJson != "[]")
                {
                    context["ServerToolCalls"] = stcJson;
                    yield return ChatStreamEvent.ServerToolCallsEvent(stcJson);
                }
            }
            if (delta.Annotations is { Count: > 0 })
            {
                var citationJson = delta.Annotations.ToJson();
                context["WebCitations"] = citationJson;
                yield return ChatStreamEvent.WebCitationEvent(citationJson);
            }

            // 无工具循环时，累积并透传模型返回的工具调用增量
            if (!hasToolClient && delta.ToolCalls is { Count: > 0 } calls)
            {
                foreach (var tc in calls)
                {
                    MergeToolCallDelta(rawToolCalls, tc);

                    var id = tc.Id;
                    var name = tc.Function?.Name;
                    if (!id.IsNullOrEmpty() && !name.IsNullOrEmpty() && emittedToolCallIds.Add(id))
                        yield return ChatStreamEvent.ToolCallStart(id, name, tc.Function?.Arguments);
                }
            }
        }

        // 无工具循环时，把累积完成的工具调用一次性通知客户端
        if (!hasToolClient && rawToolCalls.Count > 0)
        {
            foreach (var tc in rawToolCalls)
                yield return ChatStreamEvent.ToolCallDone(tc.Id, tc.Function?.Arguments);
        }

        if (context.ThinkingBuilder.Length > 0 && thinkingStart > 0)
            yield return ChatStreamEvent.ThinkingDone((Int32)(Runtime.TickCount64 - thinkingStart));

        context.FinishReason = finishReason;
    }

    /// <summary>非流式模型调用</summary>
    private async Task InvokeLlmDirectAsync(MessageFlowContext context, ChatFlowRequest request, CancellationToken cancellationToken)
    {
        using var span = Tracer?.NewSpan("ai:flow:chat", new { messages = context.ContextMessages.Count });

        var pipeline = BuildPipeline(context, request);
        if (pipeline is DelegatingChatClient delegating) delegating.LeaveOpen = true;
        using var _ = pipeline;
        var req = ChatRequest.Create(context.ContextMessages, context.Options, stream: false);
        req["IChatContext"] = context;
        var response = ChatResponse.From(await pipeline.GetResponseAsync(req, cancellationToken).ConfigureAwait(false));

        var choice = response.Messages?.FirstOrDefault();
        var message = choice?.Message;
        if (message != null)
        {
            if (!String.IsNullOrEmpty(message.ReasoningContent)) context.ThinkingBuilder.Append(message.ReasoningContent);
            if (message.Content is String text && !String.IsNullOrEmpty(text)) context.ContentBuilder.Append(text);

            if (message.ServerToolCalls != null)
            {
                var stcJson = message.ServerToolCalls.ToJson();
                if (!stcJson.IsNullOrEmpty() && stcJson != "[]") context["ServerToolCalls"] = stcJson;
            }
            if (message.Annotations is { Count: > 0 })
                context["WebCitations"] = message.Annotations.ToJson();

            if (message.ToolCalls is { Count: > 0 } calls)
            {
                foreach (var tc in calls)
                {
                    UpsertToolCall(context.ToolCalls, tc.Id, tc.Function?.Name, tc.Function?.Arguments, ToolCallStatus.Done, null, null);
                }
            }
        }

        if (response.Usage != null) context.Usage = response.Usage;
        context.FinishReason = choice?.FinishReason?.ToApiString();
    }

    /// <summary>按请求开关组装客户端管道。默认只加字节统计，保证零插件可运行。</summary>
    private IChatClient BuildPipeline(MessageFlowContext context, ChatFlowRequest request)
    {
        if (PipelineFactory != null) return PipelineFactory(Client, context);

        var options = new ChatClientPipelineOptions
        {
            ToolProviders = ToolProviders,
            ToolSetting = ToolSetting,
            SelectedTools = context.SelectedTools,
            EnableTools = request.EnableTools,
            EnableUsageByte = request.EnableUsageByte,
        };
        if (ConfigureToolClient != null)
            options.ConfigureToolClient = tcc => ConfigureToolClient(tcc, context);

        if (request.EnableFilters)
        {
            foreach (var filter in Filters)
                options.Filters.Add(filter);
        }

        return ChatClientPipeline.Create(Client, options);
    }

    #endregion

    #region 辅助

    /// <summary>合并流式工具调用增量。相同编号的 name 取首次，arguments 按增量拼接。</summary>
    /// <param name="collector">累积列表</param>
    /// <param name="delta">增量工具调用</param>
    private static void MergeToolCallDelta(List<ToolCall> collector, ToolCall delta)
    {
        if (delta == null) return;

        var id = delta.Id;
        var existing = id.IsNullOrEmpty() ? null : collector.FirstOrDefault(e => e.Id == id);
        if (existing == null)
        {
            collector.Add(new ToolCall
            {
                Id = id,
                Type = delta.Type,
                Function = delta.Function == null ? null : new FunctionCall
                {
                    Name = delta.Function.Name,
                    Arguments = delta.Function.Arguments,
                },
            });
            return;
        }

        if (!String.IsNullOrEmpty(delta.Function?.Name))
        {
            existing.Function ??= new FunctionCall();
            existing.Function.Name = delta.Function!.Name;
        }
        if (!String.IsNullOrEmpty(delta.Function?.Arguments))
        {
            existing.Function ??= new FunctionCall();
            existing.Function.Arguments += delta.Function!.Arguments;
        }
    }

    /// <summary>从请求创建消息流上下文。只复制数据，不访问数据库。</summary>
    private static MessageFlowContext CreateContext(ChatFlowRequest request)
    {
        if (request.Model is not ModelConfig model)
            throw new ArgumentException("ChatFlowRequest.Model must be ModelConfig", nameof(request));

        var conversation = request.Conversation as Conversation
            ?? new Conversation { Id = request.ConversationId, Enable = true };
        // 助手消息由适配器决定是否预创建；核心不凭空造实体，避免纯转发场景被持久化处理器误写
        var assistant = request.AssistantMessage as DbChatMessage;

        var context = new MessageFlowContext
        {
            UserId = request.UserId,
            Conversation = conversation,
            ModelConfig = model,
            UserMessage = request.UserMessage as DbChatMessage,
            AssistantMessage = assistant!,
            HistoryMessages = request.HistoryMessages.OfType<DbChatMessage>().ToList(),
            ContextMessages = request.Messages,
            Options = request.Options,
            ThinkingMode = request.ThinkingMode,
            SkillId = request.SkillId,
            Source = request.Source,
            Environment = request.Environment,
        };

        if (request.Items != null)
        {
            foreach (var item in request.Items)
                context[item.Key] = item.Value;
        }

        return context;
    }

    /// <summary>合并稳定段与动态段。稳定段并入首条 system，动态段追加到末尾 user。</summary>
    private static void FlushSystemSegments(MessageFlowContext context)
    {
        var messages = context.ContextMessages;
        if (messages == null || messages.Count == 0) return;

        if (context.SystemSegments.Count > 0)
        {
            var head = String.Join("\n\n", context.SystemSegments);
            var system = messages.FirstOrDefault(m => m.Role == "system");
            if (system == null)
                messages.Insert(0, new AiChatMessage { Role = "system", Content = head });
            else
                AppendContent(system, head);
        }

        if (context.TailSegments.Count > 0)
        {
            var tail = String.Join("\n\n", context.TailSegments);
            var user = messages.LastOrDefault(m => m.Role == "user");
            if (user == null)
                messages.Add(new AiChatMessage { Role = "system", Content = tail });
            else
                AppendContent(user, tail);
        }
    }

    private static void AppendContent(AiChatMessage message, String text)
    {
        var current = message.Content as String;
        message.Content = current.IsNullOrEmpty() ? text : current + "\n\n" + text;
    }

    #endregion
}


