using System.Diagnostics;
using System.Runtime.CompilerServices;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using NewLife.AI.Turns;
using NewLife.Log;

namespace NewLife.AI.Clients;

/// <summary>步骤请求中间件。位于步骤循环与模型协议客户端之间，在每次模型调用前复制消息、执行请求整形策略、通知观察者，并记录步骤生命周期。</summary>
/// <remarks>
/// 每次调用都从本次工作消息复制发送副本，因此工具轮次可以重复执行截断、压缩与配对修复，
/// 同时不会把发送副本上的修改写回共享历史或已保存消息。
/// </remarks>
public class StepRequestChatClient : DelegatingChatClient
{
    /// <summary>步骤请求整形策略，按列表顺序执行</summary>
    public IReadOnlyList<IStepRequestPolicy> Policies { get; }

    /// <summary>请求观察者，在整形完成后、调用模型前执行。其中实现 <see cref="ITurnStepObserver"/> 的观察者同时接收步骤开始/结束通知</summary>
    public IReadOnlyList<ITurnRequestObserver> Observers { get; }

    private readonly IReadOnlyList<ITurnStepObserver> _stepObservers;

    /// <summary>初始化步骤请求中间件</summary>
    /// <param name="innerClient">内层模型协议客户端</param>
    /// <param name="policies">步骤请求整形策略</param>
    /// <param name="observers">请求观察者；实现 <see cref="ITurnStepObserver"/> 的观察者同时接收步骤生命周期通知</param>
    public StepRequestChatClient(IChatClient innerClient, IEnumerable<IStepRequestPolicy>? policies, IEnumerable<ITurnRequestObserver>? observers) : base(innerClient)
    {
        Policies = (policies?.Where(p => p != null).ToList() ?? new List<IStepRequestPolicy>()).AsReadOnly();
        Observers = (observers?.Where(o => o != null).ToList() ?? new List<ITurnRequestObserver>()).AsReadOnly();
        _stepObservers = Observers.OfType<ITurnStepObserver>().ToList().AsReadOnly();
    }

    /// <inheritdoc/>
    public override async Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
    {
        var context = CreateContext(request, false, 0);
        var stopwatch = Stopwatch.StartNew();
        NotifyStarting(context);
        try
        {
            var send = await PrepareAsync(request, context, cancellationToken).ConfigureAwait(false);
            var response = await InnerClient.GetResponseAsync(send, cancellationToken).ConfigureAwait(false);
            var stopReason = response?.Messages?.FirstOrDefault()?.FinishReason?.ToApiString();
            NotifyCompleted(context, new StepCompletion
            {
                Status = "completed",
                StopReason = stopReason.IsNullOrEmpty() ? "completed" : stopReason,
                Usage = response?.Usage,
                ElapsedMs = stopwatch.ElapsedMilliseconds,
            });
            return response!;
        }
        catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
        {
            NotifyCompleted(context, Failure("cancelled", "cancelled", ex, stopwatch, null));
            throw;
        }
        catch (Exception ex)
        {
            NotifyCompleted(context, Failure("failed", "error", ex, stopwatch, null));
            throw;
        }
    }

    /// <inheritdoc/>
    public override async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var context = CreateContext(request, true, 0);
        var stopwatch = Stopwatch.StartNew();
        NotifyStarting(context);

        ChatRequest send;
        try
        {
            send = await PrepareAsync(request, context, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
        {
            NotifyCompleted(context, Failure("cancelled", "cancelled", ex, stopwatch, null));
            throw;
        }
        catch (Exception ex)
        {
            NotifyCompleted(context, Failure("failed", "error", ex, stopwatch, null));
            throw;
        }

        IAsyncEnumerator<IChatResponse> enumerator;
        try
        {
            enumerator = InnerClient.GetStreamingResponseAsync(send, cancellationToken).GetAsyncEnumerator(cancellationToken);
        }
        catch (Exception ex)
        {
            NotifyCompleted(context, Failure("failed", "error", ex, stopwatch, null));
            throw;
        }

        UsageDetails? usage = null;
        String? stopReason = null;
        var status = "completed";
        String? errorType = null;
        String? errorMessage = null;
        var normalEnd = false;
        try
        {
            while (true)
            {
                Boolean hasNext;
                try
                {
                    hasNext = await enumerator.MoveNextAsync().ConfigureAwait(false);
                }
                catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
                {
                    status = "cancelled";
                    errorType = ex.GetType().Name;
                    errorMessage = ex.Message;
                    throw;
                }
                catch (Exception ex)
                {
                    status = "failed";
                    errorType = ex.GetType().Name;
                    errorMessage = ex.Message;
                    throw;
                }
                if (!hasNext)
                {
                    normalEnd = true;
                    break;
                }

                var chunk = enumerator.Current;
                if (chunk?.Usage != null) usage = MergeChunkUsage(usage, chunk.Usage);
                var finish = chunk?.Messages?.FirstOrDefault()?.FinishReason?.ToApiString();
                if (!finish.IsNullOrEmpty()) stopReason = finish;
                yield return chunk!;
            }
        }
        finally
        {
            // 正常读完为 completed；调用方提前释放为 cancelled；模型抛错或取消按捕获到的状态收尾
            var finalStatus = normalEnd ? "completed" : status == "completed" ? "cancelled" : status;
            NotifyCompleted(context, new StepCompletion
            {
                Status = finalStatus,
                StopReason = finalStatus switch
                {
                    "completed" => stopReason.IsNullOrEmpty() ? "completed" : stopReason,
                    "cancelled" => "cancelled",
                    _ => "error",
                },
                Usage = usage,
                ElapsedMs = stopwatch.ElapsedMilliseconds,
                ErrorType = errorType,
                ErrorMessage = errorMessage,
            });
            await enumerator.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>从请求创建本次步骤上下文。仅支持内部统一的 <see cref="ChatRequest"/></summary>
    private static StepRequestContext CreateContext(IChatRequest request, Boolean stream, Int32 stepIndex)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));
        if (request is not ChatRequest) throw new InvalidOperationException("StepRequestChatClient requires a ChatRequest from the step loop.");

        var index = request[ChatContextKeys.StepIndex]?.ToInt() ?? stepIndex;
        return new StepRequestContext
        {
            Request = request,
            OriginalRequest = request,
            IsStreaming = stream,
            StepIndex = index,
        };
    }

    /// <summary>复制请求并逐项执行策略，最后通知观察者。仅支持内部统一的 <see cref="ChatRequest"/></summary>
    /// <param name="request">本次步骤传入的请求</param>
    /// <param name="context">本次步骤上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>完成整形后的发送请求</returns>
    private async Task<ChatRequest> PrepareAsync(IChatRequest request, StepRequestContext context, CancellationToken cancellationToken)
    {
        var chatRequest = (ChatRequest)request;
        var messages = CloneMessages(chatRequest.Messages);
        var send = ChatRequest.Create(messages, chatRequest, context.IsStreaming);
        send.Items = chatRequest.Items;
        context.Request = send;

        foreach (var policy in Policies)
            await policy.ApplyAsync(context, cancellationToken).ConfigureAwait(false);

        // 策略可能替换 Request 或 Messages，重新绑定当前引用
        send = context.Request as ChatRequest ?? send;

        // 压缩、硬截断与配对修复策略可能丢失或挪动内部工具声明。发送前校验声明完整性和位置合法性；
        // 一旦被破坏，就在发送副本上回退顶层完整工具表并清理声明，保证历史工具调用始终有定义。
        EnsureToolHistoryIntegrity(chatRequest, send);

        if (Observers.Count > 0 && send.Items != null)
        {
            foreach (var observer in Observers)
                observer.Observe(send, send.Items);
        }
        return send;
    }

    /// <summary>校验发送副本中的历史内工具声明；策略破坏声明时回退为顶层完整工具表并记录回退事件</summary>
    /// <param name="original">步骤循环传入的原始请求（含完整的逻辑工具表和内部声明）</param>
    /// <param name="send">经过策略整形后的发送副本</param>
    private static void EnsureToolHistoryIntegrity(ChatRequest original, ChatRequest send)
    {
        if (!ToolHistoryHelper.HasToolAdditions(original.Messages)) return;

        var topTools = original.Tools ?? [];
        var logicalTools = ToolHistoryHelper.CollectLogicalTools(topTools, original.Messages);
        if (ToolHistoryHelper.IsValid(send.Messages, topTools, logicalTools)) return;

        // 仅修改本次发送副本，不回写共享历史：压缩等策略下次仍会从完整工作消息重新裁剪。
        ToolHistoryHelper.RemoveToolAdditions(send.Messages);
        send.Tools = logicalTools;
        send[ChatContextKeys.ToolSetUpdate] = new ToolSetUpdate
        {
            RequestedMode = ChatToolUpdateMode.InHistory,
            EffectiveMode = ChatToolUpdateMode.FullList,
            Change = ToolSetChange.Reset,
            Tools = logicalTools,
            Added = ToolHistoryHelper.GetAddedTools(topTools, logicalTools),
            FallbackReason = ToolHistoryFallbackReasons.HistoryDeclarationsLost,
        };
        send[ChatContextKeys.SendToolsTokens] = TokenEstimator.EstimateTokens(logicalTools);
    }

    private static StepCompletion Failure(String status, String stopReason, Exception ex, Stopwatch stopwatch, UsageDetails? usage) => new()
    {
        Status = status,
        StopReason = stopReason,
        Usage = usage,
        ElapsedMs = stopwatch.ElapsedMilliseconds,
        ErrorType = ex.GetType().Name,
        ErrorMessage = ex.Message,
    };

    private void NotifyStarting(StepRequestContext context)
    {
        foreach (var observer in _stepObservers)
        {
            try
            {
                observer.OnStepStarting(context);
            }
            catch (Exception ex)
            {
                XTrace.WriteLine("[StepObserver] OnStepStarting failed: {0}", ex.Message);
            }
        }
    }

    private void NotifyCompleted(StepRequestContext context, StepCompletion completion)
    {
        foreach (var observer in _stepObservers)
        {
            try
            {
                observer.OnStepCompleted(context, completion);
            }
            catch (Exception ex)
            {
                XTrace.WriteLine("[StepObserver] OnStepCompleted failed: {0}", ex.Message);
            }
        }
    }

    /// <summary>复制消息列表与每条消息对象，避免发送前的截断/压缩改写共享历史</summary>
    /// <param name="messages">工作消息列表</param>
    /// <returns>消息副本列表</returns>
    private static IList<ChatMessage> CloneMessages(IList<ChatMessage>? messages)
    {
        var list = new List<ChatMessage>(messages?.Count ?? 0);
        if (messages == null) return list;

        foreach (var message in messages)
        {
            if (message == null) continue;
            list.Add(new ChatMessage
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
                Items = message.Items == null ? [] : new Dictionary<String, Object?>(message.Items),
                Contents = message.Contents,
                ToolAdditions = message.ToolAdditions == null ? null : new List<ChatTool>(message.ToolAdditions),
            });
        }
        return list;
    }
}
