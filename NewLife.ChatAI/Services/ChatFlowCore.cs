using System.Runtime.CompilerServices;
using System.Text;
using NewLife.AI.Clients;
using NewLife.AI.Filters;
using NewLife.AI.Handlers;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using NewLife.AI.Turns;
using NewLife.ChatAI.Handlers;
using NewLife.Log;
using NewLife.Serialization;

namespace NewLife.ChatAI.Services;

/// <summary>对话流核心。只实现两条通道：<see cref="ChatAsync"/>（非流式）与 <see cref="StreamAsync"/>（流式）。</summary>
/// <remarks>
/// <para>核心只依赖 <see cref="IChatClient"/> 与可选的窄插件位/步骤策略/工具；
/// 不查询数据库、不拼业务提示词、不做协议转换、不发渠道消息。</para>
/// <para>没有插件、步骤策略、工具时，核心仍能完成一次模型对话，这是“零插件核心”的保证。</para>
/// </remarks>
/// <param name="client">底层模型客户端</param>
/// <param name="requestPolicies">步骤请求整形策略；每个模型调用前在发送副本上依次执行</param>
/// <param name="tools">客户端层工具；仅在请求打开时使用</param>
/// <param name="toolSetting">工具循环配置</param>
/// <param name="log">日志</param>
/// <param name="outputGuards">输出守卫；在每个可见增量下发前依次检查</param>
/// <param name="turnGates">轮次门禁；在贡献者和模型调用之前依次检查</param>
/// <param name="contributors">轮次贡献者；在合并系统片段之前补充草稿</param>
/// <param name="answerSources">回答来源；在调用模型前尝试直接给出完整答案</param>
/// <param name="validators">轮次校验器；在内容生成后、持久化前补充告警或元数据</param>
/// <param name="streamObservers">轮次流观察者；在 message_done 前或整轮事件流结束后补发附加事件</param>
/// <param name="completedHandlers">轮次完成处理器；在结果落定后执行幂等副作用</param>
public class ChatFlowCore(
    IChatClient client,
    IEnumerable<IStepRequestPolicy>? requestPolicies = null,
    IEnumerable<IToolProvider>? tools = null,
    IToolSetting? toolSetting = null,
    ILog? log = null,
    IEnumerable<IOutputGuard>? outputGuards = null,
    IEnumerable<ITurnGate>? turnGates = null,
    IEnumerable<ITurnContributor>? contributors = null,
    IEnumerable<IAnswerSource>? answerSources = null,
    IEnumerable<ITurnValidator>? validators = null,
    IEnumerable<ITurnResultRewriter>? resultRewriters = null,
    IEnumerable<ITurnStreamObserver>? streamObservers = null,
    IEnumerable<ITurnRequestObserver>? requestObservers = null,
    IEnumerable<ITurnCompletedHandler>? completedHandlers = null)
{
    #region 属性

    /// <summary>底层模型客户端。核心不拥有其生命周期，由调用方负责释放</summary>
    public IChatClient Client { get; } = client ?? throw new ArgumentNullException(nameof(client));

    /// <summary>步骤请求整形策略。每个模型调用前在发送副本上依次执行</summary>
    public IList<IStepRequestPolicy> RequestPolicies { get; } = requestPolicies?.ToList() ?? [];

    /// <summary>输出守卫。在每个可见增量下发前依次检查</summary>
    public IList<IOutputGuard> OutputGuards { get; } = outputGuards?.ToList() ?? [];

    /// <summary>轮次门禁。在贡献者和模型调用之前依次检查</summary>
    public IList<ITurnGate> TurnGates { get; } = turnGates?.ToList() ?? [];

    /// <summary>轮次贡献者。在合并系统片段之前补充草稿</summary>
    public IList<ITurnContributor> Contributors { get; } = contributors?.ToList() ?? [];

    /// <summary>回答来源。在调用模型前尝试直接给出完整答案</summary>
    public IList<IAnswerSource> AnswerSources { get; } = answerSources?.ToList() ?? [];

    /// <summary>轮次校验器。在内容生成后、事后持久化前补充告警或元数据</summary>
    public IList<ITurnValidator> Validators { get; } = validators?.ToList() ?? [];

    /// <summary>轮次结果改写器。在最终正文生成后、持久化前按规则改写最终结果</summary>
    public IList<ITurnResultRewriter> ResultRewriters { get; } = resultRewriters?.ToList() ?? [];

    /// <summary>轮次流观察者。在 message_done 前或整轮事件流结束后补发附加事件</summary>
    public IList<ITurnStreamObserver> StreamObservers { get; } = streamObservers?.ToList() ?? [];

    /// <summary>请求观察者。在步骤请求整形完成后、模型调用前观察请求事实</summary>
    public IList<ITurnRequestObserver> RequestObservers { get; } = requestObservers?.ToList() ?? [];

    /// <summary>轮次完成处理器。在结果落定后执行幂等副作用</summary>
    public IList<ITurnCompletedHandler> CompletedHandlers { get; } = completedHandlers?.ToList() ?? [];

    /// <summary>客户端层工具提供者</summary>
    public IToolProvider[] ToolProviders { get; } = tools?.ToArray() ?? [];

    /// <summary>工具循环配置</summary>
    public IToolSetting? ToolSetting { get; set; } = toolSetting;

    /// <summary>工具审批提供者。为空时工具循环不启用审批</summary>
    public IToolApprovalProvider? ApprovalProvider { get; set; }

    /// <summary>工具结果外部化存储。为空时超长结果回退为头尾截断</summary>
    public IToolResultStorage? ResultStorage { get; set; }

    /// <summary>日志</summary>
    public ILog Log { get; set; } = log ?? Logger.Null;

    /// <summary>复用已有上下文。适配器已构建好历史与实体时使用，null 时从请求新建</summary>
    public MessageFlowContext? Context { get; set; }

    /// <summary>追踪器</summary>
    public ITracer? Tracer { get; set; }

    /// <summary>可选的自定义步骤循环工厂。非空时在启用工具时替代内置工具循环，用于替换实现或测试</summary>
    public Func<IChatClient, IToolProvider[], IStepLoop>? StepLoopFactory { get; set; }

    /// <summary>工具步骤循环装配后的配置回调，用于应用本轮 <see cref="TurnProfile"/> 的策略与观察者</summary>
    public Action<ToolChatClient>? ConfigureToolClient { get; set; }

    /// <summary>Token 预算解析器。非空时按预算整形上下文：滑动窗口裁剪 + 输入预算自适应</summary>
    public Func<IChatContext, ModelConfig, TokenBudget>? BudgetResolver { get; set; }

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
        ApplyRequestCapabilities(context);
        context.Profile ??= request.Profile;

        Int32? retryAfterSeconds = null;
        try
        {
            await InvokeNonStreamAsync(context, request, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            context.CancelCode ??= "CANCELED";
            context.CancelMessage ??= "请求已取消";
            // 先按调用方取消通知完成处理器，再对调用方返回错误结果；否则非流式占位永远不会落终态。
            await NotifyTurnCompletedAsync(context, cancellationToken).ConfigureAwait(false);
            // 状态判定必须先看到取消令牌与干净的 HasError，通知完成后再标记错误供调用方判断。
            context.HasError = true;
        }
        catch (Exception ex)
        {
            context.HasError = true;
            // 网关保留结构化上游异常的状态语义；Web/渠道仍用通用 CHAT_ERROR，由各自界面做可读错误解释。
            var upstreamCode = context.Source.HasFlag(ChatFlowSource.Gateway) ? GatewayFlowException.TryMapUpstreamException(ex) : null;
            retryAfterSeconds = context.Source.HasFlag(ChatFlowSource.Gateway) ? GatewayFlowException.TryGetRetryAfterSeconds(ex) : null;
            if (ex is OperationCanceledException)
            {
                context.CancelCode ??= upstreamCode ?? "CANCELED";
                context.CancelMessage ??= ex.Message;
            }
            else
            {
                context.CancelCode ??= upstreamCode ?? "CHAT_ERROR";
                context.CancelMessage ??= ex.Message;
                Log.Error("Chat generation failed: {0}", ex.Message);
            }
            await NotifyTurnCompletedAsync(context, cancellationToken).ConfigureAwait(false);
        }

        return new ChatFlowResult
        {
            Content = context.ContentBuilder.Length > 0 ? context.ContentBuilder.ToString() : context.Content,
            Thinking = context.ThinkingBuilder.Length > 0 ? context.ThinkingBuilder.ToString() : context.ThinkingContent,
            Usage = context.Usage,
            FinishReason = context.FinishReason,
            ToolCalls = context.ToolCalls,
            ClientToolCalls = context["ClientToolCallIds"] is IEnumerable<String> clientIds
                ? context.ToolCalls.Where(tc => clientIds.Contains(tc.Id, StringComparer.Ordinal)).ToList()
                : [],
            ServerToolCalls = context["ServerToolCalls"] as String,
            WebCitations = context["WebCitations"] as String,
            HasError = context.HasError,
            ErrorCode = context.CancelCode,
            ErrorMessage = context.CancelMessage,
            RetryAfterSeconds = retryAfterSeconds,
            SystemSetUpdate = context[ChatContextKeys.SystemSetUpdateResult] as SystemSetUpdate
                ?? context[ChatContextKeys.SystemSetUpdate] as SystemSetUpdate,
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
        ApplyRequestCapabilities(context);
        context.Profile ??= request.Profile;

        var model = request.Model?.Code ?? "";
        yield return ChatStreamEvent.MessageStart(request.AssistantMessageId, model, request.UserMessageId);

        var enumerator = StreamInvocationAsync(context, request, cancellationToken).GetAsyncEnumerator(cancellationToken);
        try
        {
            while (true)
            {
                Boolean moved;
                try
                {
                    moved = await enumerator.MoveNextAsync().ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    context.CancelCode ??= "CANCELED";
                    context.CancelMessage ??= "请求已取消";
                    // 门禁、贡献者、校验器等任意等待点取消都可能从这里退出；先收口终态再向上传播取消。
                    await NotifyTurnCompletedAsync(context, cancellationToken).ConfigureAwait(false);
                    throw;
                }
                catch (Exception ex)
                {
                    context.HasError = true;
                    var upstreamCode = context.Source.HasFlag(ChatFlowSource.Gateway) ? GatewayFlowException.TryMapUpstreamException(ex) : null;
                    context.CancelCode ??= upstreamCode ?? "STREAM_ERROR";
                    context.CancelMessage ??= ex.Message;
                    Log.Error("Stream generation failed: {0}", ex.Message);
                    // 核心外的意外异常同样需要保存失败状态、释放 Goal 与写入事件，不能把助手行留在进行中。
                    await NotifyTurnCompletedAsync(context, cancellationToken).ConfigureAwait(false);
                    throw;
                }

                if (!moved) break;
                yield return enumerator.Current;
            }
        }
        finally
        {
            await enumerator.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>流式核心的事件生产体；终态异常由外层 <see cref="StreamAsync"/> 统一通知完成处理器。</summary>
    private async IAsyncEnumerable<ChatStreamEvent> StreamInvocationAsync(MessageFlowContext context, ChatFlowRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var hasDone = false;
        await foreach (var ev in InvokeChainAsync(context, request, cancellationToken).ConfigureAwait(false))
        {
            if (ev.Type == "message_done") hasDone = true;
            yield return ev;
        }

        if (!hasDone && !context.HasError && !cancellationToken.IsCancellationRequested)
            yield return ChatStreamEvent.MessageDone(context.Usage, finishReason: context.FinishReason);

        // 引用校验等晚到事件在 message_done 之后下发
        if (!context.HasError && StreamObservers.Count > 0)
        {
            foreach (var observer in StreamObservers)
            {
                IAsyncEnumerator<ChatStreamEvent>? observerEvents = null;
                try
                {
                    observerEvents = observer.AfterStreamAsync(context, cancellationToken).GetAsyncEnumerator(cancellationToken);
                    while (true)
                    {
                        Boolean moved;
                        try
                        {
                            moved = await observerEvents.MoveNextAsync().ConfigureAwait(false);
                        }
                        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                        {
                            throw;
                        }
                        catch (Exception ex)
                        {
                            // 成功终态已通知并落库；补发观察者事件失败只能记录，不能把已完成轮次翻成失败。
                            Log.Error("Stream observer [{0}] failed after completion: {1}", observer.GetType().Name, ex.Message);
                            break;
                        }
                        if (!moved) break;
                        yield return observerEvents.Current;
                    }
                }
                finally
                {
                    if (observerEvents != null) await observerEvents.DisposeAsync().ConfigureAwait(false);
                }
            }
        }
    }

    #endregion

    #region 编排

    private const String CompletionNotifiedKey = "__TurnCompletedNotified";
    private const String ThinkingSegmentClosedKey = "__ThinkingSegmentClosed";

    /// <summary>按前端相同的 thinking_done 边界采集思考段，供消息展示元数据持久化。</summary>
    /// <param name="context">当前上下文</param>
    /// <param name="content">本次下发的思考增量</param>
    private static void AppendThinkingSegment(IChatContext context, String? content)
    {
        if (content.IsNullOrEmpty()) return;

        var segments = context[ChatContextKeys.ThinkingSegments] as List<ThinkingSegmentDto>;
        if (segments == null)
        {
            segments = [];
            context[ChatContextKeys.ThinkingSegments] = segments;
        }

        if (segments.Count == 0 || context[ThinkingSegmentClosedKey] is true)
        {
            segments.Add(new ThinkingSegmentDto { Content = content });
            context[ThinkingSegmentClosedKey] = false;
        }
        else
        {
            segments[^1].Content += content;
        }
    }

    /// <summary>完成当前思考段并记录耗时。</summary>
    /// <param name="context">当前上下文</param>
    /// <param name="thinkingTime">思考耗时（毫秒）</param>
    private static void CompleteThinkingSegment(IChatContext context, Int32 thinkingTime)
    {
        if (context[ChatContextKeys.ThinkingSegments] is List<ThinkingSegmentDto> { Count: > 0 } segments)
            segments[^1].ThinkingTime = thinkingTime > 0 ? thinkingTime : null;
        context[ChatContextKeys.ThinkingTime] = thinkingTime;
        context[ThinkingSegmentClosedKey] = true;
    }

    /// <summary>把回答来源携带的思考耗时与分段写入上下文；旧来源无元数据时不写。</summary>
    /// <param name="context">当前上下文</param>
    /// <param name="result">回答来源结果</param>
    private static void ApplyAnswerSourceThinking(IChatContext context, AnswerSourceResult result)
    {
        if (result.ThinkingTime is { } thinkingTime) context[ChatContextKeys.ThinkingTime] = thinkingTime;
        if (result.ThinkingSegments.Count > 0)
        {
            context[ChatContextKeys.ThinkingSegments] = result.ThinkingSegments
                .Select(e => new ThinkingSegmentDto { Content = e.Content, ThinkingTime = e.ThinkingTime })
                .ToList();
        }
    }

    /// <summary>依次执行准入检查。任一拒绝或抛异常时写入错误状态并返回 true。</summary>
    /// <param name="context">消息流上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>是否被拒绝或失败</returns>
    private async Task<Boolean> CheckTurnGatesAsync(MessageFlowContext context, CancellationToken cancellationToken)
    {
        if (TurnGates.Count == 0) return false;

        var gateContext = new TurnGateContext
        {
            UserId = context.UserId,
            ConversationId = context.Conversation?.Id ?? 0,
            Conversation = context.Conversation,
            Input = GetTurnInput(context),
        };
        foreach (var gate in TurnGates)
        {
            TurnGateResult result;
            try
            {
                result = await gate.CheckAsync(gateContext, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                context.HasError = true;
                context.CancelCode ??= "GATE_ERROR";
                context.CancelMessage ??= L.T("Turn gate failed: {0}", ex.Message);
                Log.Error("Turn gate [{0}] failed: {1}", gate.GetType().Name, ex.Message);
                return true;
            }

            if (!result.Allowed)
            {
                context.HasError = true;
                context.CancelCode ??= result.Code ?? "GATE_REJECTED";
                context.CancelMessage ??= result.Message ?? L.T("Request was rejected by a turn gate.");
                return true;
            }
        }

        return false;
    }

    /// <summary>取本轮用户输入：优先用户消息实体，其次取上下文消息中最后一条用户消息。</summary>
    /// <param name="context">消息流上下文</param>
    /// <returns>用户输入文本，可能为空</returns>
    private static String? GetTurnInput(MessageFlowContext context)
    {
        var input = context.UserMessage?.Content as String;
        if (input == null && context.ContextMessages != null)
        {
            for (var i = context.ContextMessages.Count - 1; i >= 0; i--)
            {
                var message = context.ContextMessages[i];
                if (message.Role.EqualIgnoreCase("user"))
                {
                    input = message.Content as String;
                    break;
                }
            }
        }
        return input;
    }

    /// <summary>依次询问回答来源，返回第一个非空答案；没有命中时返回空，交给模型。</summary>
    /// <param name="context">消息流上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>完整答案或空</returns>
    private async Task<AnswerSourceResult?> TryAnswerSourcesAsync(MessageFlowContext context, CancellationToken cancellationToken)
    {
        if (AnswerSources.Count == 0) return null;

        var sourceContext = new AnswerSourceContext
        {
            UserId = context.UserId,
            ConversationId = context.Conversation?.Id ?? 0,
            Input = GetTurnInput(context),
            Kind = context.Kind,
            Context = context,
        };
        foreach (var source in AnswerSources)
        {
            try
            {
                var answer = await source.TryAnswerAsync(sourceContext, cancellationToken).ConfigureAwait(false);
                if (answer != null) return answer;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                context.HasError = true;
                context.CancelCode ??= "ANSWER_SOURCE_ERROR";
                context.CancelMessage ??= L.T("Answer source {0} failed: {1}", source.GetType().Name, ex.Message);
                Log.Error("Answer source [{0}] failed: {1}", source.GetType().Name, ex.Message);
                return null;
            }
        }
        return null;
    }

    /// <summary>把回答来源结果当成可见输出：经过输出守卫，写入收集器，并补齐思考、工具调用、引用与完成事件。</summary>
    /// <param name="context">消息流上下文</param>
    /// <param name="result">回答来源返回的直接结果</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>流式事件</returns>
    private async IAsyncEnumerable<ChatStreamEvent> EmitAnswerResultAsync(MessageFlowContext context, AnswerSourceResult result, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ApplyAnswerSourceThinking(context, result);
        if (!result.ThinkingContent.IsNullOrEmpty())
        {
            var (guardedThinking, thinkingError, thinkingCancelled) = await GuardOutputAsync(context, ChatStreamEvent.ThinkingDelta(result.ThinkingContent), cancellationToken).ConfigureAwait(false);
            if (thinkingCancelled) yield break;
            if (thinkingError != null)
            {
                yield return thinkingError;
                yield break;
            }
            if (guardedThinking?.Content != null)
            {
                context.ThinkingBuilder.Append(guardedThinking.Content);
                yield return guardedThinking;
            }
        }

        if (result.ToolCalls.Count > 0)
        {
            context.ToolCalls.AddRange(result.ToolCalls);
            foreach (var tc in result.ToolCalls)
            {
                if (tc.Id.IsNullOrEmpty()) continue;

                // 回答来源回放的是服务端已保存的工具调用记录，不是待客户端执行的调用；网关不得把它们重新下发。
                var startEvt = ChatStreamEvent.ToolCallStart(tc.Id, tc.Name, tc.Arguments);
                startEvt.IsInternal = true;
                yield return startEvt;
                if (tc.Status == ToolCallStatus.Error || tc.IsError == true)
                {
                    var error = tc.Result ?? tc.LlmResult ?? String.Empty;
                    var failed = ChatStreamEvent.ToolCallError(tc.Id, error);
                    failed.Name = tc.Name;
                    failed.IsInternal = true;
                    yield return failed;
                }
                else
                {
                    var done = ChatStreamEvent.ToolCallDone(tc.Id, tc.Result);
                    done.Name = tc.Name;
                    done.IsInternal = true;
                    yield return done;
                }
            }
        }

        if (!result.ServerToolCalls.IsNullOrEmpty())
            context["ServerToolCalls"] = result.ServerToolCalls;
        if (!result.WebCitations.IsNullOrEmpty())
            context["WebCitations"] = result.WebCitations;

        if (!String.IsNullOrEmpty(result.Content))
        {
            var (guarded, guardError, guardCancelled) = await GuardOutputAsync(context, ChatStreamEvent.ContentDelta(result.Content), cancellationToken).ConfigureAwait(false);
            if (guardCancelled) yield break;
            if (guardError != null)
            {
                yield return guardError;
                yield break;
            }
            if (guarded?.Content != null) context.ContentBuilder.Append(guarded.Content);
            if (guarded != null) yield return guarded;
        }

        if (!result.WebCitations.IsNullOrEmpty())
            yield return ChatStreamEvent.WebCitationEvent(result.WebCitations!);

        if (!context.HasError && !cancellationToken.IsCancellationRequested)
            context.FinishReason ??= "stop";
    }

    /// <summary>非流式回答来源结果：直接写入上下文收集器，供统一输出守卫、改写与持久化。</summary>
    /// <param name="context">消息流上下文</param>
    /// <param name="result">回答来源返回的直接结果</param>
    private static void ApplyAnswerResult(MessageFlowContext context, AnswerSourceResult result)
    {
        ApplyAnswerSourceThinking(context, result);
        if (!result.ThinkingContent.IsNullOrEmpty())
            context.ThinkingBuilder.Append(result.ThinkingContent);
        if (result.ToolCalls.Count > 0)
            context.ToolCalls.AddRange(result.ToolCalls);
        if (!result.ServerToolCalls.IsNullOrEmpty())
            context["ServerToolCalls"] = result.ServerToolCalls;
        if (!result.WebCitations.IsNullOrEmpty())
            context["WebCitations"] = result.WebCitations;
        if (!String.IsNullOrEmpty(result.Content))
            context.ContentBuilder.Append(result.Content);
        context.FinishReason ??= "stop";
    }

    /// <summary>把本轮结果整理成 TurnOutcome 交给校验器；校验器异常只追加告警，不改变正文或轮次结果。</summary>
    /// <param name="context">消息流上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    private async Task ValidateOutcomeAsync(MessageFlowContext context, CancellationToken cancellationToken)
    {
        if (Validators.Count == 0) return;

        var outcome = BuildOutcome(context);
        foreach (var validator in Validators)
        {
            try
            {
                await validator.ValidateAsync(outcome, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                outcome.Warnings.Add(L.T("Validator {0} failed: {1}", validator.GetType().Name, ex.Message));
                Log.Error("Validator [{0}] failed: {1}", validator.GetType().Name, ex.Message);
            }
        }

        context[TurnOutcome.ContextKey] = outcome;
    }

    private static TurnOutcome BuildOutcome(MessageFlowContext context) => new()
    {
        MessageId = context.AssistantMessage?.Id ?? 0,
        ConversationId = context.Conversation?.Id ?? 0,
        Content = context.ContentBuilder.ToString(),
        ThinkingContent = context.ThinkingBuilder.Length > 0 ? context.ThinkingBuilder.ToString() : null,
        FinishReason = context.FinishReason,
        Usage = context.Usage,
        HasError = context.HasError,
    };

    /// <summary>在持久化前执行结果改写器；正文或思考内容变化时回写上下文收集器与助手消息。</summary>
    private async Task ApplyResultRewritersAsync(MessageFlowContext context, CancellationToken cancellationToken)
    {
        if (ResultRewriters.Count == 0) return;

        var outcome = context[TurnOutcome.ContextKey] as TurnOutcome ?? BuildOutcome(context);
        foreach (var rewriter in ResultRewriters)
        {
            try
            {
                await rewriter.RewriteAsync(outcome, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Log.Error("Result rewriter [{0}] failed: {1}", rewriter.GetType().Name, ex.Message);
            }
        }

        var content = outcome.Content ?? String.Empty;
        if (!String.Equals(context.ContentBuilder.ToString(), content, StringComparison.Ordinal))
        {
            context.ContentBuilder.Clear();
            context.ContentBuilder.Append(content);
        }
        if (context.AssistantMessage != null && !String.Equals(context.AssistantMessage.Content, content, StringComparison.Ordinal))
            context.AssistantMessage.Content = content;

        if (outcome.ThinkingContent != null)
        {
            if (!String.Equals(context.ThinkingBuilder.ToString(), outcome.ThinkingContent, StringComparison.Ordinal))
            {
                context.ThinkingBuilder.Clear();
                context.ThinkingBuilder.Append(outcome.ThinkingContent);
            }
            if (context.AssistantMessage != null && !String.Equals(context.AssistantMessage.ThinkingContent, outcome.ThinkingContent, StringComparison.Ordinal))
                context.AssistantMessage.ThinkingContent = outcome.ThinkingContent;
        }

        context[TurnOutcome.ContextKey] = outcome;
    }

    /// <summary>通知新式完成处理器。此时旧事后处理器已跑完（通常已保存结果）；处理器异常或取消都不影响本轮结果。</summary>
    /// <param name="context">消息流上下文</param>
    /// <param name="cancellationToken">当前调用的取消令牌，用于判断轮次最终状态</param>
    /// <returns></returns>
    private async Task NotifyTurnCompletedAsync(MessageFlowContext context, CancellationToken cancellationToken)
    {
        if (CompletedHandlers.Count == 0) return;
        if (context[CompletionNotifiedKey] is true) return;
        context[CompletionNotifiedKey] = true;

        var status = context.HasError ? TurnStatus.Failed
            : cancellationToken.IsCancellationRequested ? TurnStatus.Cancelled
            : TurnStatus.Completed;
        var errorCode = context.CancelCode;
        if (status == TurnStatus.Cancelled && (errorCode.IsNullOrEmpty() || String.Equals(errorCode, "CANCELED", StringComparison.OrdinalIgnoreCase)))
            errorCode = "CANCELLED";
        var completed = new TurnCompleted
        {
            MessageId = context.AssistantMessage?.Id ?? 0,
            ConversationId = context.Conversation?.Id ?? 0,
            Source = context.Source,
            UserId = context.UserId,
            ThinkingMode = context.ThinkingMode,
            Context = context,
            TaskId = context["TaskId"] as String,
            UserMessage = context.UserMessage,
            UserInput = GetTurnInput(context),
            Conversation = context.Conversation,
            AssistantMessage = context.AssistantMessage,
            ModelConfig = context.ModelConfig,
            Status = status,
            FinishReason = context.FinishReason,
            Content = context.ContentBuilder.ToString(),
            Usage = context.Usage,
            ErrorCode = errorCode ?? (status == TurnStatus.Cancelled ? "CANCELLED" : null),
            Outcome = context[TurnOutcome.ContextKey] as TurnOutcome,
        };

        foreach (var handler in CompletedHandlers)
        {
            try
            {
                // 完成副作用不跟随客户端连接取消，避免断线后丢用量或标题
                await handler.HandleAsync(completed, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Log.Error("Turn completed handler [{0}] failed: {1}", handler.GetType().Name, ex.Message);
            }
        }
    }

    /// <summary>对可见增量依次执行输出守卫；改写直接写回事件内容，拦截或异常返回错误事件。</summary>
    /// <param name="context">消息流上下文</param>
    /// <param name="ev">待下发的增量事件</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>检查后的事件、错误事件，以及是否因订阅取消而中断</returns>
    private async Task<(ChatStreamEvent? GuardedEvent, ChatStreamEvent? ErrorEvent, Boolean Cancelled)> GuardOutputAsync(MessageFlowContext context, ChatStreamEvent ev, CancellationToken cancellationToken)
    {
        if (OutputGuards.Count == 0 || ev.Content == null || ev.Type is not ("content_delta" or "thinking_delta"))
            return (ev, null, false);

        var chunk = new OutputChunk
        {
            Type = ev.Type,
            Content = ev.Content,
            MessageId = context.AssistantMessage?.Id ?? ev.MessageId,
        };
        foreach (var guard in OutputGuards)
        {
            OutputGuardResult result;
            try
            {
                result = await guard.CheckAsync(chunk, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return (null, null, true);
            }
            catch (Exception ex)
            {
                context.HasError = true;
                context.CancelCode ??= "OUTPUT_GUARD_ERROR";
                context.CancelMessage ??= L.T("Output guard failed: {0}", ex.Message);
                Log.Error("Output guard [{0}] failed: {1}", guard.GetType().Name, ex.Message);
                return (null, ChatStreamEvent.ErrorEvent("OUTPUT_GUARD_ERROR", context.CancelMessage, ex), false);
            }

            if (!result.Allowed)
            {
                context.HasError = true;
                context.CancelCode ??= "OUTPUT_BLOCKED";
                context.CancelMessage ??= L.T("The reply was blocked by an output guard.");
                return (null, ChatStreamEvent.ErrorEvent("OUTPUT_BLOCKED", context.CancelMessage), false);
            }
            if (result.Content != null)
            {
                chunk.Content = result.Content;
                ev.Content = result.Content;
            }
        }

        return (ev, null, false);
    }

    /// <summary>把当前上下文复制成草稿交给贡献者，全部成功后再写回；任一抛异常则保持上下文不变并写入错误状态。</summary>
    /// <param name="context">消息流上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>是否全部成功</returns>
    private async Task<Boolean> ApplyContributorsAsync(MessageFlowContext context, CancellationToken cancellationToken)
    {
        if (Contributors.Count == 0) return true;

        var draft = new TurnDraft { Context = context };
        draft.SystemSegments.AddRange(context.SystemSegments);
        if (context[ChatContextKeys.SystemInstructions] is IEnumerable<String> instructions)
            draft.InstructionSegments.AddRange(instructions);
        draft.TailSegments.AddRange(context.TailSegments);
        foreach (var tool in context.SelectedTools) draft.SelectedTools.Add(tool);

        // 进入贡献者前已有的段没有来源信息，按 legacy 序号登记；本轮新增段按贡献者类型与段序号登记稳定段名。
        var namedSections = new List<SystemPromptSection>();
        for (var i = 0; i < context.SystemSegments.Count; i++)
        {
            var text = context.SystemSegments[i];
            if (!text.IsNullOrWhiteSpace()) namedSections.Add(new SystemPromptSection($"legacy#{i}", text));
        }
        foreach (var contributor in Contributors)
        {
            var start = draft.SystemSegments.Count;
            try
            {
                await contributor.ContributeAsync(draft, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                context.HasError = true;
                context.CancelCode ??= "CONTRIBUTOR_ERROR";
                context.CancelMessage ??= L.T("Contributor {0} failed: {1}", contributor.GetType().Name, ex.Message);
                Log.Error("Contributor [{0}] failed: {1}", contributor.GetType().Name, ex.Message);
                return false;
            }
            var contributorName = contributor.GetType().Name;
            for (var i = start; i < draft.SystemSegments.Count; i++)
            {
                var text = draft.SystemSegments[i];
                if (text.IsNullOrWhiteSpace()) continue;

                namedSections.Add(new SystemPromptSection($"{contributorName}#{i - start}", text));
            }
        }

        context.SystemSegments.Clear();
        foreach (var segment in draft.SystemSegments) context.SystemSegments.Add(segment);
        context[ChatContextKeys.SystemSections] = namedSections;
        context[ChatContextKeys.SystemInstructions] = draft.InstructionSegments.ToList();
        context.TailSegments.Clear();
        foreach (var segment in draft.TailSegments) context.TailSegments.Add(segment);
        context.SelectedTools.Clear();
        foreach (var tool in draft.SelectedTools) context.SelectedTools.Add(tool);

        return true;
    }

    /// <summary>执行流式轮次：准入 → 回答来源/贡献者 → 模型或直接回答 → 校验/改写 → 完成通知。</summary>
    private async IAsyncEnumerable<ChatStreamEvent> InvokeChainAsync(MessageFlowContext context, ChatFlowRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (await CheckTurnGatesAsync(context, cancellationToken).ConfigureAwait(false))
        {
            yield return ChatStreamEvent.ErrorEvent(context.CancelCode ?? "GATE_REJECTED", context.CancelMessage ?? "请求被门禁拒绝");
            await NotifyTurnCompletedAsync(context, cancellationToken).ConfigureAwait(false);
            yield break;
        }

        var directAnswer = await ResolvePreparedAnswerAsync(context, cancellationToken).ConfigureAwait(false);
        FlushSystemSegments(context);

        if (context.HasError)
        {
            yield return ChatStreamEvent.ErrorEvent(context.CancelCode ?? "TURN_ERROR", context.CancelMessage ?? "请求处理失败");
            await NotifyTurnCompletedAsync(context, cancellationToken).ConfigureAwait(false);
            yield break;
        }

        var coreHookRun = false;
        if (directAnswer != null)
        {
            await foreach (var ev in EmitAnswerResultAsync(context, directAnswer, cancellationToken).ConfigureAwait(false))
                yield return ev;
        }
        else
        {
            await foreach (var ev in CoreStreamAsync(context, request, cancellationToken).ConfigureAwait(false))
            {
                // 知识引用等事件必须在 message_done 之前下发
                if (ev.Type == "message_done" && !coreHookRun && !context.HasError && StreamObservers.Count > 0)
                {
                    coreHookRun = true;
                    foreach (var observer in StreamObservers)
                    {
                        await foreach (var post in observer.BeforeDoneAsync(context, cancellationToken).ConfigureAwait(false))
                            yield return post;
                    }
                }
                yield return ev;
            }

        }

        // 流观察者的附加事件必须先于统一终态；直接回答来源也走同一收尾路径
        if (!coreHookRun && !context.HasError && StreamObservers.Count > 0)
        {
            foreach (var observer in StreamObservers)
            {
                await foreach (var post in observer.BeforeDoneAsync(context, cancellationToken).ConfigureAwait(false))
                    yield return post;
            }
        }

        if (!context.HasError && !cancellationToken.IsCancellationRequested)
        {
            await ValidateOutcomeAsync(context, cancellationToken).ConfigureAwait(false);
            await ApplyResultRewritersAsync(context, cancellationToken).ConfigureAwait(false);
        }

        await NotifyTurnCompletedAsync(context, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>非流式轮次：准入 → 回答来源/贡献者 → 模型或直接回答 → 校验/改写 → 完成通知。</summary>
    private async Task InvokeNonStreamAsync(MessageFlowContext context, ChatFlowRequest request, CancellationToken cancellationToken)
    {
        if (await CheckTurnGatesAsync(context, cancellationToken).ConfigureAwait(false))
        {
            await NotifyTurnCompletedAsync(context, cancellationToken).ConfigureAwait(false);
            return;
        }

        // 非流式和流式共用推荐缓存匹配规则；新消息可跳过模型正常调用
        var directAnswer = await ResolvePreparedAnswerAsync(context, cancellationToken).ConfigureAwait(false);
        FlushSystemSegments(context);

        if (!context.HasError)
        {
            if (directAnswer != null)
                ApplyAnswerResult(context, directAnswer);
            else
                await InvokeLlmDirectAsync(context, request, cancellationToken).ConfigureAwait(false);
        }

        // 非流式拿到的是完整正文，可整段经过输出守卫；改写或拦截结果与流式一致
        if (!context.HasError && !cancellationToken.IsCancellationRequested && OutputGuards.Count > 0 && context.ContentBuilder.Length > 0)
        {
            var fullText = context.ContentBuilder.ToString();
            var (guarded, guardError, _) = await GuardOutputAsync(context, ChatStreamEvent.ContentDelta(fullText), cancellationToken).ConfigureAwait(false);
            if (guardError != null)
                context.ContentBuilder.Clear();
            else if (guarded?.Content != fullText)
            {
                context.ContentBuilder.Clear();
                context.ContentBuilder.Append(guarded?.Content);
            }
        }

        if (!context.HasError && !cancellationToken.IsCancellationRequested)
        {
            await ValidateOutcomeAsync(context, cancellationToken).ConfigureAwait(false);
            await ApplyResultRewritersAsync(context, cancellationToken).ConfigureAwait(false);
        }

        await NotifyTurnCompletedAsync(context, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>先尝试回答来源，未命中且未失败时执行贡献者。</summary>
    /// <param name="context">消息流上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>直接回答或空</returns>
    private async Task<AnswerSourceResult?> ResolvePreparedAnswerAsync(MessageFlowContext context, CancellationToken cancellationToken)
    {
        AnswerSourceResult? directAnswer = null;
        if (AnswerSources.Count > 0)
            directAnswer = await TryAnswerSourcesAsync(context, cancellationToken).ConfigureAwait(false);
        if (directAnswer == null && !context.HasError)
            await ApplyContributorsAsync(context, cancellationToken).ConfigureAwait(false);
        return directAnswer;
    }

    /// <summary>流式核心。直接调用模型并把增量写入上下文收集器；短路与附加事件由窄插件位承担。</summary>
    private async IAsyncEnumerable<ChatStreamEvent> CoreStreamAsync(MessageFlowContext context, ChatFlowRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // 旧 Interceptor 兼容机制不再参与核心流；需要短路或补充事件的插件使用 IAnswerSource / ITurnStreamObserver
        var source = InvokeLlmAsync(context, request, cancellationToken);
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
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (OperationCanceledException ex)
                {
                    // 调用方未取消却收到取消异常，通常是 HttpClient 超时等内部失败，不能静默当作流结束
                    context.HasError = true;
                    Log.Error("Streaming generation cancelled by an internal timeout or downstream failure: {0}", ex.Message);
                    var upstreamCode = context.Source.HasFlag(ChatFlowSource.Gateway) ? GatewayFlowException.TryMapUpstreamException(ex) : null;
                    var retryAfter = context.Source.HasFlag(ChatFlowSource.Gateway) ? GatewayFlowException.TryGetRetryAfterSeconds(ex) : null;
                    errorEvent = ChatStreamEvent.ErrorEvent(upstreamCode ?? "STREAM_ERROR", ex.Message, ex, retryAfterSeconds: retryAfter);
                    moved = false;
                }
                catch (Exception ex)
                {
                    context.HasError = true;
                    Log.Error("Streaming generation failed: {0}", ex.Message);
                    var upstreamCode = context.Source.HasFlag(ChatFlowSource.Gateway) ? GatewayFlowException.TryMapUpstreamException(ex) : null;
                    var retryAfter = context.Source.HasFlag(ChatFlowSource.Gateway) ? GatewayFlowException.TryGetRetryAfterSeconds(ex) : null;
                    errorEvent = ChatStreamEvent.ErrorEvent(upstreamCode ?? "STREAM_ERROR", ex.Message, ex, retryAfterSeconds: retryAfter);
                    moved = false;
                }

                if (errorEvent != null)
                {
                    yield return errorEvent;
                    break;
                }
                if (!moved) break;

                var ev = enumerator.Current;
                var (guardedEvent, guardError, guardCancelled) = await GuardOutputAsync(context, ev, cancellationToken).ConfigureAwait(false);
                if (guardCancelled) break;
                if (guardError != null)
                {
                    yield return guardError;
                    break;
                }
                ev = guardedEvent!;

                switch (ev.Type)
                {
                    case "thinking_delta":
                        context.ThinkingBuilder.Append(ev.Content);
                        AppendThinkingSegment(context, ev.Content);
                        yield return ev;
                        break;
                    case "thinking_done":
                        CompleteThinkingSegment(context, ev.ThinkingTime);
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
                        context.FinishReason = "error";
                        context.CancelCode ??= ev.Code ?? "STREAM_ERROR";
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
                        // 失败调用也要保留模型侧结果，历史回放和后续修正才能知道当时错在哪里
                        UpsertToolCall(context.ToolCalls, ev.ToolCallId, ev.Name, ev.Arguments, ToolCallStatus.Error, ev.Error, context[$"ToolCallLlm/{ev.ToolCallId}"] as String);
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

        // 工具循环接管本轮时，模型工具调用由 ToolStepLoop 统一转成 ToolCallEvents（内部已执行或整轮客户端透传），
        // 不再把原始 chunk 的 tool_calls 增量当成客户端待执行工具；否则 early-start 被省略的调用（如 ask_user）会泄漏成客户端工具。
        var hasToolLoop = pipeline.FindInner<ToolChatClient>() != null;

        var model = (ModelConfig)context.ModelConfig;

        // 上下文预算：输入预算 = 窗口 − 本次输出上限（调用方指定优先，其次系统默认）。
        // 输出上限同时写回 Options.MaxTokens，供协议层作为 max_tokens 发送，避免依赖上游默认值
        var budget = ResolveBudget(context, model);
        if (budget.MaxTokens > 0) context.Options.MaxTokens = budget.MaxTokens;

        // 发送前预算整形：调用方请求的输出可能占满窗口，先按实际输入重算输出上限；
        // 仍超预算时只截断“发送副本”，不回写上下文消息（避免截断内容被持久化）
        IList<AiChatMessage> sendMessages;
        (sendMessages, budget) = FitContextToBudget(context, model, budget);

        PrepareCapture(context, budget.InputBudget);
        var req = ChatRequest.Create(sendMessages, context.Options, stream: true);
        req["IChatContext"] = context;
        req["ToolApprovalContext"] = CreateToolApprovalContext(context);
        // 供 ToolChatClient 逐轮守卫（估算+内容截断）使用；-1 表示不限制
        req["MaxInputTokens"] = budget.InputBudget;

        // 内联思考标签（<think>…</think>）拆分：部分本地模型不走 reasoning_content，思考过程混在正文里
        var inlineThink = new ThinkTagSplitter();
        var thinkSegments = new List<ThinkSegment>();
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
                        {
                            var sEvt = ChatStreamEvent.ToolCallStart(evt.ToolCallId, evt.Name, evt.Value);
                            sEvt.IsInternal = evt.IsInternal;
                            yield return sEvt;
                            break;
                        }
                        case "done":
                        {
                            if (evt.LlmResult != null) context[$"ToolCallLlm/{evt.ToolCallId}"] = evt.LlmResult;
                            // 轮次边界：上一轮未闭合的内联思考块到此结束，避免吞掉下一轮正文
                            inlineThink.Reset();
                            // done 事件补工具名：下游按名称选择渲染器，缺失名称的终态记录会被当成未知工具
                            var cEvt = ChatStreamEvent.ToolCallDone(evt.ToolCallId, evt.Value);
                            cEvt.Name = evt.Name;
                            cEvt.IsInternal = evt.IsInternal;
                            cEvt.DurationMs = evt.DurationMs;
                            yield return cEvt;
                            break;
                        }
                        case "error":
                        {
                            // 暂存到按调用编号索引的位置；错误记录稍后归并时再与用户显示文案一起写入
                            if (evt.LlmResult != null) context[$"ToolCallLlm/{evt.ToolCallId}"] = evt.LlmResult;
                            inlineThink.Reset();
                            var cEvt = ChatStreamEvent.ToolCallError(evt.ToolCallId, evt.Value ?? "");
                            cEvt.Name = evt.Name;
                            cEvt.IsInternal = evt.IsInternal;
                            cEvt.DurationMs = evt.DurationMs;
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
            {
                thinkSegments.Clear();
                inlineThink.Push(text, thinkSegments);
                foreach (var seg in thinkSegments)
                {
                    if (seg.Thinking)
                    {
                        if (thinkingStart == 0) thinkingStart = Runtime.TickCount64;
                        yield return ChatStreamEvent.ThinkingDelta(seg.Text);
                    }
                    else
                    {
                        yield return ChatStreamEvent.ContentDelta(seg.Text);
                    }
                }
            }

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
            if (!hasToolClient && !hasToolLoop && delta.ToolCalls is { Count: > 0 } calls)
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
            {
                // 终态补工具名：Gemini/Ollama 会跳过空参数 start，只能从 done 取完整调用信息
                var done = ChatStreamEvent.ToolCallDone(tc.Id, tc.Function?.Arguments);
                done.Name = tc.Function?.Name;
                yield return done;
            }
        }

        // 释放因半截标签而暂存的尾巴，避免正文/思考末尾丢失
        thinkSegments.Clear();
        inlineThink.Flush(thinkSegments);
        foreach (var seg in thinkSegments)
        {
            if (seg.Thinking)
            {
                if (thinkingStart == 0) thinkingStart = Runtime.TickCount64;
                yield return ChatStreamEvent.ThinkingDelta(seg.Text);
            }
            else
            {
                yield return ChatStreamEvent.ContentDelta(seg.Text);
            }
        }

        if (context.ThinkingBuilder.Length > 0 && thinkingStart > 0)
            yield return ChatStreamEvent.ThinkingDone((Int32)(Runtime.TickCount64 - thinkingStart));

        context.FinishReason = finishReason;

        // 服务商未返回 usage（部分本地 OpenAI 兼容网关不支持流式 include_usage）时按文本估算，
        // 标记 Estimated 让前端以 ≈ 展示；否则对话结束后看不到 Token 消耗
        if (context.Usage == null)
        {
            var inputTokens = TokenEstimator.EstimateTokens(context.ContextMessages) + EstimateRequestToolTokens(context);
            var outputTokens = TokenEstimator.EstimateTokens(context.ContentBuilder.ToString()) + TokenEstimator.EstimateTokens(context.ThinkingBuilder.ToString());
            if (inputTokens > 0 || outputTokens > 0)
            {
                context.Usage = new UsageDetails
                {
                    InputTokens = inputTokens,
                    OutputTokens = outputTokens,
                    TotalTokens = inputTokens + outputTokens,
                    Estimated = true,
                };
            }
        }

        // 上下文窗口预算触发：工具结果逐轮累积超限，中断循环并推送友好错误给前端。
        // 管道外层通常是过滤器/字节统计等委托客户端，必须向内查找 ToolChatClient，否则停止原因被静默吞掉、前端得到空回复
        if (pipeline.FindInner<ToolChatClient>() is { } tcc)
        {
            if (tcc.LastRun != null) context["ToolRun"] = tcc.LastRun;
            if (tcc.StopReason == ToolLoopStopReason.ContextLimit)
            {
                Log.Warn("Context window budget exceeded; interrupting the tool call loop");
                var limit = model.ContextLength > 0 ? (Int64?)model.ContextLength : null;
                yield return Fail(context, ChatErrorHelper.ContextTooLongCode, ChatErrorHelper.BuildContextLimitMessage(limit));
                yield break;
            }

            if (tcc.StopReason == ToolLoopStopReason.BudgetExhausted)
            {
                Log.Warn("Tool loop run budget exhausted");
                yield return Fail(context, "TOOL_BUDGET_EXHAUSTED", L.T("The run budget was exhausted before the task could finish. Narrow the task or increase the budget."));
                yield break;
            }

            if (tcc.StopReason == ToolLoopStopReason.MaxConsecutiveErrors)
            {
                Log.Warn("Tool loop stopped after repeated consecutive errors");
                yield return Fail(context, "TOOL_CONSECUTIVE_ERRORS", L.T("Tool calls failed repeatedly; the task was stopped. Check the tool configuration or try a different approach."));
                yield break;
            }

            if (tcc.StopReason == ToolLoopStopReason.WaitingForApproval)
            {
                // 不是错误：任务进入暂停态，保存检查点并等待用户审批
                context["ToolStopReason"] = nameof(ToolLoopStopReason.WaitingForApproval);
                Log.Warn("Tool loop is waiting for human approval");
                yield return ChatStreamEvent.ContentDelta("\n\n> 任务已暂停，等待人工审批。批准后会自动继续。");
                yield break;
            }

            if (tcc.StopReason == ToolLoopStopReason.Cancelled)
            {
                Log.Warn("Tool loop was cancelled");
                yield return Fail(context, "TOOL_CANCELLED", L.T("The task was cancelled before it could finish."));
                yield break;
            }
        }
    }

    /// <summary>非流式模型调用</summary>
    private async Task InvokeLlmDirectAsync(MessageFlowContext context, ChatFlowRequest request, CancellationToken cancellationToken)
    {
        using var span = Tracer?.NewSpan("ai:flow:chat", new { messages = context.ContextMessages.Count });

        var pipeline = BuildPipeline(context, request);
        if (pipeline is DelegatingChatClient delegating) delegating.LeaveOpen = true;
        using var _ = pipeline;

        var model = (ModelConfig)context.ModelConfig;

        // 预算注入：非流式路径与流式保持一致。曾缺失导致 ToolChatClient.CheckContextLimit 因 maxInput<=0
        // 整体禁用，工具结果无守卫累积 → 真实越窗 / 上游请求体超限
        var budget = ResolveBudget(context, model);
        if (budget.MaxTokens > 0) context.Options.MaxTokens = budget.MaxTokens;

        IList<AiChatMessage> sendMessages;
        (sendMessages, budget) = FitContextToBudget(context, model, budget);

        PrepareCapture(context, budget.InputBudget);
        var req = ChatRequest.Create(sendMessages, context.Options, stream: false);
        req["IChatContext"] = context;
        req["ToolApprovalContext"] = CreateToolApprovalContext(context);
        req["MaxInputTokens"] = budget.InputBudget;
        var response = ChatResponse.From(await pipeline.GetResponseAsync(req, cancellationToken).ConfigureAwait(false));

        var choice = response.Messages?.FirstOrDefault();
        var message = choice?.Message;
        // 非流式同样需要把工具循环终止原因和工作消息回写上下文，供持久化处理器区分“等待审批”与“正常完成”
        var toolRun = response.ToolRun ?? pipeline.FindInner<ToolChatClient>()?.LastRun;
        if (toolRun != null)
        {
            context["ToolRun"] = toolRun;
            if (toolRun.StopReason == ToolLoopStopReason.WaitingForApproval)
            {
                context["ToolStopReason"] = nameof(ToolLoopStopReason.WaitingForApproval);
                Log.Warn("Tool loop is waiting for human approval");
                if (context.ContentBuilder.Length == 0)
                    context.ContentBuilder.Append("\n\n> 任务已暂停，等待人工审批。批准后会自动继续。");
            }

            // 从本轮当前用户消息之后的工具工作消息还原工具调用与结果，供消息落库与恢复后的界面展示。
            // 延迟审批恢复时，原 assistant(tool_calls) 与后续工具轮次都在当前用户消息之后，需要一并纳入。
            var scanStart = sendMessages.Count;
            for (var i = sendMessages.Count - 1; i >= 0; i--)
            {
                if (!sendMessages[i].Role.EqualIgnoreCase("user")) continue;
                scanStart = i + 1;
                break;
            }
            ApplyToolCallsFromRun(context, toolRun, scanStart);
        }
        if (message != null)
        {
            if (!String.IsNullOrEmpty(message.ReasoningContent)) context.ThinkingBuilder.Append(message.ReasoningContent);
            if (message.Content is String text && !String.IsNullOrEmpty(text))
            {
                // 与流式路径一致：正文里的内联思考标签拆分到思考通道
                var splitter = new ThinkTagSplitter();
                var segments = new List<ThinkSegment>();
                splitter.Push(text, segments);
                splitter.Flush(segments);
                foreach (var seg in segments)
                {
                    if (seg.Thinking) context.ThinkingBuilder.Append(seg.Text);
                    else context.ContentBuilder.Append(seg.Text);
                }
            }

            if (message.ServerToolCalls != null)
            {
                var stcJson = message.ServerToolCalls.ToJson();
                if (!stcJson.IsNullOrEmpty() && stcJson != "[]") context["ServerToolCalls"] = stcJson;
            }
            if (message.Annotations is { Count: > 0 })
                context["WebCitations"] = message.Annotations.ToJson();

            if (message.ToolCalls is { Count: > 0 } calls)
            {
                // 非流式区分“服务端已执行”与“客户端待执行”：只有没有工具循环，或本轮明确整轮透传时，
                // 最终响应里的 tool_calls 才归客户端执行；其余都是服务端工具循环内部已执行/待审批的调用。
                var clientPending = toolRun == null || toolRun.StopReason == ToolLoopStopReason.Passthrough;
                // 部分网关/上游会省略调用编号；在过滤与回传前统一补齐，不能因空编号把客户端工具静默丢掉。
                if (clientPending) ToolCallIdHelper.Ensure(calls);
                var clientToolCallIds = clientPending ? new HashSet<String>(StringComparer.Ordinal) : null;
                foreach (var tc in calls)
                {
                    UpsertToolCall(context.ToolCalls, tc.Id, tc.Function?.Name, tc.Function?.Arguments, ToolCallStatus.Done, null, null);
                    if (clientToolCallIds != null && !tc.Id.IsNullOrEmpty()) clientToolCallIds.Add(tc.Id!);
                }
                if (clientToolCallIds is { Count: > 0 }) context["ClientToolCallIds"] = clientToolCallIds;
            }
        }

        // 写入用量。服务商未返回 usage 时按文本估算并标记 Estimated，避免统计缺失
        if (response.Usage != null)
        {
            context.Usage = response.Usage;
        }
        else
        {
            var inputTokens = TokenEstimator.EstimateTokens(context.ContextMessages) + EstimateRequestToolTokens(context);
            var outputTokens = TokenEstimator.EstimateTokens(context.ContentBuilder.ToString()) + TokenEstimator.EstimateTokens(context.ThinkingBuilder.ToString());
            if (message?.ToolCalls is { Count: > 0 } toolCalls)
            {
                foreach (var tc in toolCalls)
                {
                    var args = tc.Function?.Arguments;
                    if (!args.IsNullOrEmpty()) outputTokens += TokenEstimator.EstimateTokens(args);
                }
            }
            if (inputTokens > 0 || outputTokens > 0)
            {
                context.Usage = new UsageDetails
                {
                    InputTokens = inputTokens,
                    OutputTokens = outputTokens,
                    TotalTokens = inputTokens + outputTokens,
                    Estimated = true,
                };
            }
        }
        context.FinishReason = choice?.FinishReason?.ToApiString();
        if (toolRun != null)
        {
            switch (toolRun.StopReason)
            {
                case ToolLoopStopReason.ContextLimit:
                    Log.Warn("Context window budget exceeded; interrupting the tool call loop");
                    Fail(context, ChatErrorHelper.ContextTooLongCode,
                        ChatErrorHelper.BuildContextLimitMessage(model.ContextLength > 0 ? (Int64?)model.ContextLength : null));
                    break;
                case ToolLoopStopReason.BudgetExhausted:
                    Log.Warn("Tool loop run budget exhausted");
                    Fail(context, "TOOL_BUDGET_EXHAUSTED", L.T("The run budget was exhausted before the task could finish. Narrow the task or increase the budget."));
                    break;
                case ToolLoopStopReason.MaxConsecutiveErrors:
                    Log.Warn("Tool loop stopped after repeated consecutive errors");
                    Fail(context, "TOOL_CONSECUTIVE_ERRORS", L.T("Tool calls failed repeatedly; the task was stopped. Check the tool configuration or try a different approach."));
                    break;
                case ToolLoopStopReason.Cancelled:
                    Log.Warn("Tool loop was cancelled");
                    Fail(context, "TOOL_CANCELLED", L.T("The task was cancelled before it could finish."));
                    break;
            }
        }
        if (context.Usage != null) context.Usage.FinishReason = context.FinishReason;
    }

    /// <summary>按请求开关组装客户端管道。默认只加字节统计，保证零插件可运行。</summary>
    private IChatClient BuildPipeline(MessageFlowContext context, ChatFlowRequest request)
    {
        // 文本工具协议适配必须最贴近协议层：入站改写要在工具循环每轮发送前生效，
        // 出站解析要在 Usage 字节统计之前完成，回补用的非流式重发也不得再次触发工具循环
        var rawClient = Client;
        if (context.ModelConfig is ModelConfig model && TextToolProtocol.IsEnabled(model))
            rawClient = new TextToolProtocolChatClient(rawClient) { LeaveOpen = true };

        // 记录本轮实际注入的工具（与 AI 收到的工具集一致），并估算 schema Token。
        // 工具在 ToolChatClient 内部合并注入，发送前预算整形必须单独计入这部分
        if (request.EnableTools && ToolProviders.Length > 0 && ToolSetting != null)
        {
            var hiddenNames = context[ChatContextKeys.HiddenToolNames] is IEnumerable<String> hidden
                ? new HashSet<String>(hidden, StringComparer.OrdinalIgnoreCase)
                : null;
            var fullToolSet = context[ChatContextKeys.FullToolSet] is true;
            var selectedTools = fullToolSet ? null : context.SelectedTools;
            var sendTools = new List<ChatTool>();
            foreach (var p in ToolProviders)
                foreach (var t in p.GetTools(selectedTools))
                    if (t.Function?.Name is { } toolName && !(hiddenNames?.Contains(toolName) ?? false))
                    {
                        context.AvailableToolNames.Add(toolName);
                        sendTools.Add(t);
                    }
            if (sendTools.Count > 0) context.Items[ChatContextKeys.SendToolsTokens] = TokenEstimator.EstimateTokens(sendTools);
        }

        var options = new ChatClientPipelineOptions
        {
            ToolProviders = ToolProviders,
            ToolSetting = ToolSetting,
            SelectedTools = context[ChatContextKeys.FullToolSet] is true ? null : context.SelectedTools,
            EnableTools = request.EnableTools,
            EnableUsageByte = request.EnableUsageByte,
            ToolApprovalProvider = ApprovalProvider,
            ToolResultStorage = ResultStorage,
            RequestPolicies = [.. RequestPolicies],
            RequestObservers = [.. RequestObservers],
        };
        if (ConfigureToolClient != null || request.PendingApprovals is { Count: > 0 })
        {
            options.ConfigureToolClient = client =>
            {
                ConfigureToolClient?.Invoke(client);
                // 延迟审批恢复：把检查点里的待审批单与最终批复注入本次工具循环；
                // 恢复期间新触发的写操作继续延迟审批，不能阻塞后台作业线程等待人工确认
                if (request.PendingApprovals is { Count: > 0 } pending)
                {
                    client.PendingApprovals = [.. pending];
                    client.DeferApprovals = true;
                }
                if (request.ApprovalResponses is { Count: > 0 } responses)
                    client.ApprovalResponses = [.. responses];
                client.PriorModelCalls = request.ToolResumeModelCalls;
                client.PriorToolCalls = request.ToolResumeToolCalls;
                client.PriorElapsed = request.ToolResumeElapsed;
            };
        }
        options.StepLoopFactory = StepLoopFactory;

        return ChatClientPipeline.Create(rawClient, options);
    }

    #endregion

    #region 辅助

    /// <summary>从当前消息流上下文构造请求级审批上下文，交给工具循环与审批提供者</summary>
    /// <param name="context">消息流上下文</param>
    /// <returns>审批上下文</returns>
    private static ToolApprovalContext CreateToolApprovalContext(MessageFlowContext context)
    {
        var projectId = 0;
#if STARCHAT
        projectId = context.Conversation?.ProjectId ?? 0;
#endif
        return new ToolApprovalContext
        {
            UserId = context.UserId,
            ProjectId = projectId,
            ConversationId = context.Conversation?.Id ?? 0,
            AssistantMessageId = context.AssistantMessage?.Id ?? 0,
        };
    }

    /// <summary>从工具循环工作消息中提取本轮新增的工具调用与结果，回填到上下文收集器供持久化</summary>
    /// <param name="context">消息流上下文</param>
    /// <param name="run">工具循环运行结果</param>
    /// <param name="startIndex">本轮新增消息的起始下标</param>
    private static void ApplyToolCallsFromRun(MessageFlowContext context, ToolRunResult run, Int32 startIndex)
    {
        var messages = run.Messages;
        if (messages == null || messages.Count == 0) return;
        if (startIndex < 0) startIndex = 0;

        var results = new Dictionary<String, AiChatMessage>(StringComparer.Ordinal);
        for (var i = startIndex; i < messages.Count; i++)
        {
            var item = messages[i];
            if (item.Role.EqualIgnoreCase("tool") && !item.ToolCallId.IsNullOrEmpty())
                results[item.ToolCallId] = item;
        }

        for (var i = startIndex; i < messages.Count; i++)
        {
            var item = messages[i];
            if (!item.Role.EqualIgnoreCase("assistant") || item.ToolCalls == null) continue;

            foreach (var call in item.ToolCalls)
            {
                var name = call.Function?.Name;
                if (name.IsNullOrEmpty()) continue;

                results.TryGetValue(call.Id ?? "", out var toolMessage);
                // 尚在等待审批的调用只有模型发出的 tool_calls，没有工具结果；待恢复执行后再落终态，避免写入无法更新的 Calling 行
                if (toolMessage == null) continue;
                var content = toolMessage.Content as String;
                var isError = ToolError.IsToolError(content);
                UpsertToolCall(context.ToolCalls, call.Id, name, call.Function?.Arguments,
                    isError ? ToolCallStatus.Error : ToolCallStatus.Done,
                    content, content);
            }
        }
    }

    /// <summary>构建失败事件并标记上下文错误状态</summary>
    private static ChatStreamEvent Fail(MessageFlowContext context, String code, String message)
    {
        context.HasError = true;
        context.FinishReason = "error";
        context.CancelCode = code;
        context.CancelMessage = message;
        return ChatStreamEvent.ErrorEvent(code, message);
    }

    /// <summary>解析本次请求的输入预算与输出上限。优先使用适配器注入的预算解析器</summary>
    private TokenBudget ResolveBudget(IChatContext context, ModelConfig model)
    {
        if (BudgetResolver != null) return BudgetResolver(context, model);

        return TokenBudgetCalculator.Calculate(model.ContextLength, 0, context.Options.MaxTokens, 0);
    }

    /// <summary>准备请求快照采集。把标记写入 Options.Items，确保 ChatRequest.Create / MergeToolOptions 全程共享同一字典，
    /// 步骤请求观察者采集到的头尾、历史窗口与工具定义能回到上下文供持久化</summary>
    /// <param name="context">对话上下文</param>
    /// <param name="inputBudget">输入预算（Token）</param>
    private static void PrepareCapture(IChatContext context, Int32 inputBudget)
    {
        var items = context.Items;
        var options = context.Options;
        if (options != null && !ReferenceEquals(options.Items, items))
        {
            // 保留调用方已写入的选项项，再改为共享同一字典：过滤器/工具层/持久化层读写的是同一份装配事实
            if (options.Items != null && options.Items.Count > 0)
            {
                foreach (var item in options.Items)
                    items[item.Key] = item.Value;
            }
            options.Items = items;
        }

        items[ChatContextKeys.Capture] = true;
        items[ChatContextKeys.CurrentUserMessageId] = context.UserMessage?.Id ?? 0;
        items[ChatContextKeys.InputBudget] = inputBudget;
    }

    /// <summary>估算本轮请求的工具 schema Token。除 Options.Tools 外，还需计入 BuildPipeline 预先写入的 Provider 工具，
    /// 否则发送前整形与无 usage 兜底估算都会漏算工具占用</summary>
    /// <param name="context">对话上下文</param>
    /// <returns>工具 schema 的 Token 估算</returns>
    private static Int32 EstimateRequestToolTokens(IChatContext context)
    {
        var tokens = TokenEstimator.EstimateTokens(context.Options.Tools);
        if (context[ChatContextKeys.SendToolsTokens] is Int32 stored && stored > 0) tokens += stored;
        return tokens;
    }

    /// <summary>发送前预算整形。调用方请求的输出上限可能几乎占满窗口（把输入预算压到 MinInputTokens），
    /// 先按实际输入重算输出上限；仍超预算时截断“发送副本”，不改写上下文原消息，避免截断内容被持久化。</summary>
    /// <param name="context">对话上下文</param>
    /// <param name="model">模型配置</param>
    /// <param name="budget">原始预算</param>
    /// <returns>发送消息列表与调整后的预算</returns>
    private (IList<AiChatMessage> Messages, TokenBudget Budget) FitContextToBudget(IChatContext context, ModelConfig model, TokenBudget budget)
    {
        var messages = context.ContextMessages;
        if (budget.InputBudget <= 0) return (messages, budget);

        var toolsTokens = EstimateRequestToolTokens(context);
        var estimated = TokenEstimator.EstimateTokens(messages) + toolsTokens;
        if (estimated <= budget.InputBudget) return (messages, budget);

        // 输入优先重算输出上限；留余量吸收工具 schema 本地化/序列化与守卫估算的细微差异
        var margin = Math.Max(256, estimated / 20);
        var adjusted = TokenBudgetCalculator.FitToInput(model.ContextLength, budget.MaxTokens, estimated + margin);
        if (adjusted.MaxTokens > 0) context.Options.MaxTokens = adjusted.MaxTokens;

        if (estimated <= adjusted.InputBudget) return (messages, adjusted);

        // 截断发送副本：会话原始消息保持完整（直接截断上下文会把截断后的内容写回消息表）
        var copy = new List<AiChatMessage>(messages.Count);
        foreach (var message in messages) copy.Add(CloneMessage(message));

        var ok = TokenEstimator.TryTruncateToBudget(copy, adjusted.InputBudget - toolsTokens);
        Log.Warn("上下文超出输入预算，已按预算截断发送副本。估算 {0}（工具 {1}）> 输入预算 {2}，截断后满足={3}", estimated, toolsTokens, adjusted.InputBudget, ok);

        return (copy, adjusted);
    }

    /// <summary>浅拷贝对话消息，供预算截断使用。截断只改副本的 Content，不影响原始消息</summary>
    /// <param name="message">原始消息</param>
    /// <returns>副本</returns>
    private static AiChatMessage CloneMessage(AiChatMessage message) => new()
    {
        Role = message.Role,
        Content = message.Content,
        Name = message.Name,
        ToolCalls = message.ToolCalls,
        ToolCallId = message.ToolCallId,
        ReasoningContent = message.ReasoningContent,
        Refusal = message.Refusal,
        Annotations = message.Annotations,
        ServerToolCalls = message.ServerToolCalls,
        Items = message.Items,
        Contents = message.Contents,
    };

    /// <summary>合并流式工具调用增量。与工具循环共用 <see cref="ToolCallDeltaMerger"/>：index 优先、id 兜底、再顺序兜底。</summary>
    /// <param name="collector">累积列表</param>
    /// <param name="delta">增量工具调用</param>
    private static void MergeToolCallDelta(List<ToolCall> collector, ToolCall delta)
        => ToolCallDeltaMerger.Merge(collector, delta);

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
            Profile = request.Profile,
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

    /// <summary>解析请求增量能力：调用方显式声明优先，否则只按模型设置中的显式能力声明处理，缺省回退保守能力</summary>
    private static void ApplyRequestCapabilities(MessageFlowContext context)
        => context.Options.Capabilities ??= ChatModelCapabilities.Resolve(context.ModelConfig);

    /// <summary>合并稳定段与动态段。只有模型声明历史内能力且协议客户端明确确认支持时，才把相对上一轮新增或变化的命名段作为 system 消息追加到历史之后；
    /// 未声明或协议不支持时把当前全部有效段合并到首条 system，并记录 requested/effective/fallbackReason；动态段保留追加到末尾 user 的旧路径。</summary>
    private void FlushSystemSegments(MessageFlowContext context)
    {
        var messages = context.ContextMessages;
        if (messages == null || messages.Count == 0) return;

        if (context[ChatContextKeys.AppendOnlyPrompt] is true)
        {
            FlushAppendOnly(context, messages);
            ApplySystemInstructions(context, messages);
            return;
        }

        var capabilities = context.Options.Capabilities ?? ChatRequestCapabilities.Conservative;
        var requested = capabilities.SystemMode;
        var effective = requested;
        String? fallbackReason = null;
        if (requested == ChatSystemUpdateMode.InHistory)
        {
            var support = ResolveSystemHistorySupport(context);
            if (!support.Supported)
            {
                effective = ChatSystemUpdateMode.MergeAtTop;
                fallbackReason = support.FallbackReason ?? SystemHistoryFallbackReasons.NotSupported;
            }
        }

        var current = GetCurrentSystemSections(context);
        var systemState = SystemUpdateComposer.BuildState(current);
        var previous = LoadCommittedSystemSections(context);
        IReadOnlyList<String> updates = [];
        var fullText = String.Empty;
        Dictionary<String, String> committedState;
        if (effective == ChatSystemUpdateMode.InHistory)
        {
            // 历史内模式把本轮临时尾注（三明治/多轮提醒）与原 TailSegments 一起纳入命名段状态：
            // 先从原位置摘下临时 system，再按 runtime → 贡献者段 → tail 的稳定顺序统一投递增量。
            // 这样下一轮历史回放能逐字重建上一轮请求，缓存前缀不会在 user 消息末尾或临时 system 处断开。
            var stateSections = new List<SystemPromptSection>();
            stateSections.AddRange(TakeRuntimeSystemSections(messages));
            stateSections.AddRange(current);
            for (var i = 0; i < context.TailSegments.Count; i++)
            {
                var text = context.TailSegments[i];
                if (!text.IsNullOrWhiteSpace()) stateSections.Add(new SystemPromptSection($"tail#{i}", text));
            }

            updates = SystemUpdateComposer.BuildUpdates(previous, stateSections);
            foreach (var update in updates)
            {
                var message = new AiChatMessage { Role = "system", Content = update };
                message.Items[ChatContextKeys.SystemUpdate] = true;
                messages.Add(message);
            }
            committedState = SystemUpdateComposer.BuildState(stateSections);
        }
        else
        {
            // 模型声明了历史内能力但协议未确认时，构建历史阶段可能已回放旧的 system 更新；全部撤掉，改为本轮最新完整段合并到顶部。
            for (var i = messages.Count - 1; i >= 0; i--)
            {
                var message = messages[i];
                if (message.Role.EqualIgnoreCase("system")
                    && message.Items.TryGetValue(ChatContextKeys.SystemUpdate, out var isUpdate)
                    && isUpdate is true)
                    messages.RemoveAt(i);
            }

            fullText = String.Join("\n\n", systemState.Values);
            if (!fullText.IsNullOrEmpty())
            {
                var system = messages.FirstOrDefault(m => m.Role.EqualIgnoreCase("system"));
                if (system == null)
                    messages.Insert(0, new AiChatMessage { Role = "system", Content = fullText });
                else
                    AppendContent(system, fullText);
            }
            committedState = new(StringComparer.Ordinal);
        }

        var systemSetUpdate = new SystemSetUpdate
        {
            RequestedMode = requested,
            EffectiveMode = effective,
            FallbackReason = fallbackReason,
            Segments = systemState.Count,
            Applied = effective == ChatSystemUpdateMode.InHistory ? updates.Count > 0 : !fullText.IsNullOrEmpty(),
        };
        context[ChatContextKeys.SystemSetUpdate] = systemSetUpdate;
        context[ChatContextKeys.SystemSetUpdateResult] = systemSetUpdate;
        // 只有历史内模式才提交当前状态；回退顶部或未声明能力的轮次提交空状态，
        // 以后切换回历史内模式时本轮全部段按新增投递，避免丢失未在历史中出现过的段。
        context[ChatContextKeys.SystemSectionsState] = effective == ChatSystemUpdateMode.InHistory
            ? committedState.ToJson()
            : SystemUpdateComposer.SerializeState([]);
        if (messages.Count > 0 && messages[0].Role.EqualIgnoreCase("system"))
            messages[0].Items[ChatContextKeys.IsHead] = true;

        ApplySystemInstructions(context, messages);

        if (effective != ChatSystemUpdateMode.InHistory && context.TailSegments.Count > 0)
        {
            var tail = String.Join("\n\n", context.TailSegments);
            var user = messages.LastOrDefault(m => m.Role == "user");
            if (user == null)
                messages.Add(new AiChatMessage { Role = "system", Content = tail });
            else
                AppendContent(user, tail);
        }
    }

    /// <summary>追加式投递：稳定上下文变化时追加一份完整快照，当前轮的临时上下文每轮单独追加。
    /// 旧历史、首条 system 和工具表均不改写；两条正文都保存到助手状态，供下一轮逐字回放。</summary>
    /// <param name="context">消息流上下文</param>
    /// <param name="messages">待发送消息</param>
    private static void FlushAppendOnly(MessageFlowContext context, IList<AiChatMessage> messages)
    {
        // 旧格式转换或入口混用时可能还留着历史内 system 增量；新路径只用 user 角色提醒。
        for (var i = messages.Count - 1; i >= 0; i--)
        {
            var message = messages[i];
            if (message.Role.EqualIgnoreCase("system")
                && message.Items.TryGetValue(ChatContextKeys.SystemUpdate, out var isUpdate)
                && isUpdate is true)
                messages.RemoveAt(i);
        }

        var runtime = TakeRuntimeSystemSections(messages);
        var current = GetCurrentSystemSections(context);
        var baseline = messages.FirstOrDefault(e => e.Role.EqualIgnoreCase("system"))?.Content as String;
        var stable = String.Join("\n\n", current.Select(e => e.Text?.Trim()).Where(e => !e.IsNullOrWhiteSpace()));
        var turnParts = runtime.Select(e => e.Text).Concat(context.TailSegments)
            .Select(e => e?.Trim()).Where(e => !e.IsNullOrWhiteSpace()).ToList();
        var turn = String.Join("\n\n", turnParts);

        var previous = LoadCommittedSystemSections(context);
        var hadSnapshot = previous.TryGetValue(PromptReminder.StableStateKey, out var previousStable);
        if ((!hadSnapshot && !stable.IsNullOrWhiteSpace()) || (hadSnapshot && !String.Equals(previousStable, stable, StringComparison.Ordinal)))
        {
            messages.Add(new AiChatMessage
            {
                Role = "user",
                Content = PromptReminder.RenderSnapshot(stable, PromptReminder.Revision(stable)),
            });
        }
        if (!turn.IsNullOrWhiteSpace())
        {
            messages.Add(new AiChatMessage
            {
                Role = "user",
                Content = PromptReminder.RenderTurn(turn),
            });
        }

        var committed = new Dictionary<String, String>(StringComparer.Ordinal)
        {
            [PromptReminder.StableStateKey] = stable,
            [PromptReminder.TurnStateKey] = turn,
        };
        if (!baseline.IsNullOrEmpty()) committed[PromptReminder.BaselineStateKey] = baseline;
        context[ChatContextKeys.SystemSectionsState] = committed.ToJson();
        var result = new SystemSetUpdate
        {
            RequestedMode = ChatSystemUpdateMode.AppendReminder,
            EffectiveMode = ChatSystemUpdateMode.AppendReminder,
            Segments = current.Count,
            Applied = true,
        };
        context[ChatContextKeys.SystemSetUpdate] = result;
        context[ChatContextKeys.SystemSetUpdateResult] = result;
        if (messages.Count > 0 && messages[0].Role.EqualIgnoreCase("system"))
            messages[0].Items[ChatContextKeys.IsHead] = true;
    }

    /// <summary>把显式选择产生的受信任行为指令写入首条 system 的受控区。相同指令逐字稳定，变化时只重写这一区域，不进入普通稳定快照，也不被上下文裁剪移除。</summary>
    /// <param name="context">消息流上下文</param>
    /// <param name="messages">待发送消息</param>
    private static void ApplySystemInstructions(IChatContext context, IList<AiChatMessage> messages)
    {
        if (context[ChatContextKeys.SystemInstructions] is not IEnumerable<String> segments) return;

        var instructions = String.Join("\n\n", segments
            .Where(e => !e.IsNullOrWhiteSpace())
            .Select(e => e.Trim()));

        var system = messages.FirstOrDefault(e => e.Role.EqualIgnoreCase("system"));
        if (system == null && instructions.IsNullOrWhiteSpace()) return;
        if (system == null)
        {
            system = new AiChatMessage { Role = "system" };
            messages.Insert(0, system);
        }

        const String baseKey = "ChatContext.SystemInstructionBase";
        if (!system.Items.TryGetValue(baseKey, out var baseValue) || baseValue is not String)
            system.Items[baseKey] = system.Content as String ?? String.Empty;

        var baseline = system.Items[baseKey] as String ?? String.Empty;
        if (instructions.IsNullOrWhiteSpace())
        {
            system.Content = baseline;
            system.Items.Remove(ChatContextKeys.SystemInstructions);
            if (baseline.Length > 0) system.Items[ChatContextKeys.IsHead] = true;
            return;
        }

        system.Content = baseline.Length == 0 ? instructions : baseline + "\n\n" + instructions;
        system.Items[ChatContextKeys.SystemInstructions] = instructions;
        system.Items[ChatContextKeys.IsHead] = true;
    }

    /// <summary>摘下当前 user 之后、非历史回放标记的临时 system 消息，按原顺序登记为 runtime 命名段</summary>
    /// <param name="messages">待发送消息列表</param>
    /// <returns>按原顺序排列的 runtime 命名段</returns>
    private static List<SystemPromptSection> TakeRuntimeSystemSections(IList<AiChatMessage> messages)
    {
        var lastUser = -1;
        for (var i = messages.Count - 1; i >= 0; i--)
        {
            if (messages[i].Role.EqualIgnoreCase("user"))
            {
                lastUser = i;
                break;
            }
        }

        var texts = new List<String>();
        if (lastUser >= 0)
        {
            for (var i = messages.Count - 1; i > lastUser; i--)
            {
                var message = messages[i];
                if (!message.Role.EqualIgnoreCase("system")) continue;
                if (message.Items.TryGetValue(ChatContextKeys.SystemUpdate, out var isUpdate) && isUpdate is true) continue;

                if (message.Content is String text && !text.IsNullOrWhiteSpace()) texts.Insert(0, text);
                messages.RemoveAt(i);
            }
        }

        var list = new List<SystemPromptSection>(texts.Count);
        for (var i = 0; i < texts.Count; i++)
            list.Add(new SystemPromptSection($"runtime#{i}", texts[i]));
        return list;
    }

    /// <summary>读取本轮命名系统段；没有贡献者或旧调用直接填充 SystemSegments 时按 legacy 序号登记</summary>
    /// <param name="context">消息流上下文</param>
    /// <returns>本轮系统段列表</returns>
    private static IList<SystemPromptSection> GetCurrentSystemSections(MessageFlowContext context)
    {
        if (context[ChatContextKeys.SystemSections] is IList<SystemPromptSection> named) return named;

        var list = new List<SystemPromptSection>();
        for (var i = 0; i < context.SystemSegments.Count; i++)
        {
            var text = context.SystemSegments[i];
            if (!text.IsNullOrWhiteSpace()) list.Add(new SystemPromptSection($"legacy#{i}", text));
        }
        return list;
    }

    /// <summary>读取上一轮助手消息提交的系统段状态；无历史或没有提交记录时为空状态</summary>
    /// <param name="context">消息流上下文</param>
    /// <returns>上一轮已提交段状态</returns>
    private static Dictionary<String, String> LoadCommittedSystemSections(MessageFlowContext context)
    {
        var history = context.HistoryMessages;
        if (history != null)
        {
            for (var i = history.Count - 1; i >= 0; i--)
            {
                var message = history[i];
                if (!message.Role.EqualIgnoreCase("assistant")) continue;
                if (message.SystemSections == null) continue;

                return SystemUpdateComposer.ParseState(message.SystemSections);
            }
        }
        return new(StringComparer.Ordinal);
    }

    /// <summary>沿委托链查找协议客户端的历史内系统更新能力；未确认支持的客户端一律回退合并顶部</summary>
    /// <param name="context">消息流上下文</param>
    /// <returns>能力探测结果；未实现探测接口时返回不支持及原因</returns>
    private SystemHistorySupport ResolveSystemHistorySupport(MessageFlowContext context)
    {
        var model = context.ModelConfig as ModelConfig;
        var modelCode = model?.GetEffectiveModelCode() ?? context.ModelConfig?.Code;
        var capability = Client.FindInner<ISystemHistorySupport>();
        var support = capability?.GetSystemHistorySupport(modelCode);
        return support ?? SystemHistorySupport.Unsupported(SystemHistoryFallbackReasons.NotSupported);
    }

    private static void AppendContent(AiChatMessage message, String text)
    {
        var current = message.Content as String;
        message.Content = current.IsNullOrEmpty() ? text : current + "\n\n" + text;
    }

    #endregion
}
