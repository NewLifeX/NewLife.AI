using System.Runtime.CompilerServices;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using NewLife.AI.Turns;

namespace NewLife.AI.Clients;

/// <summary>步骤请求中间件。位于步骤循环与模型协议客户端之间，在每次模型调用前复制消息、执行请求整形策略并通知观察者。</summary>
/// <remarks>
/// 每次调用都从本次工作消息复制发送副本，因此工具轮次可以重复执行截断、压缩与配对修复，
/// 同时不会把发送副本上的修改写回共享历史或已保存消息。
/// </remarks>
public class StepRequestChatClient : DelegatingChatClient
{
    /// <summary>步骤请求整形策略，按列表顺序执行</summary>
    public IReadOnlyList<IStepRequestPolicy> Policies { get; }

    /// <summary>请求观察者，在整形完成后、调用模型前执行</summary>
    public IReadOnlyList<ITurnRequestObserver> Observers { get; }

    /// <summary>初始化步骤请求中间件</summary>
    /// <param name="innerClient">内层模型协议客户端</param>
    /// <param name="policies">步骤请求整形策略</param>
    /// <param name="observers">请求观察者</param>
    public StepRequestChatClient(IChatClient innerClient, IEnumerable<IStepRequestPolicy>? policies, IEnumerable<ITurnRequestObserver>? observers) : base(innerClient)
    {
        Policies = (policies?.Where(p => p != null).ToList() ?? new List<IStepRequestPolicy>()).AsReadOnly();
        Observers = (observers?.Where(o => o != null).ToList() ?? new List<ITurnRequestObserver>()).AsReadOnly();
    }

    /// <inheritdoc/>
    public override async Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
    {
        var send = await PrepareAsync(request, false, 0, cancellationToken).ConfigureAwait(false);
        return await InnerClient.GetResponseAsync(send, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public override async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var send = await PrepareAsync(request, true, 0, cancellationToken).ConfigureAwait(false);
        await foreach (var chunk in InnerClient.GetStreamingResponseAsync(send, cancellationToken).ConfigureAwait(false))
            yield return chunk;
    }

    /// <summary>复制请求并逐项执行策略，最后通知观察者。仅支持内部统一的 <see cref="ChatRequest"/></summary>
    /// <param name="request">本次步骤传入的请求</param>
    /// <param name="stream">是否流式</param>
    /// <param name="stepIndex">步骤序号</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>完成整形后的发送请求</returns>
    private async Task<ChatRequest> PrepareAsync(IChatRequest request, Boolean stream, Int32 stepIndex, CancellationToken cancellationToken)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));
        if (request is not ChatRequest chatRequest) throw new InvalidOperationException("StepRequestChatClient requires a ChatRequest from the step loop.");

        var messages = CloneMessages(chatRequest.Messages);
        var send = ChatRequest.Create(messages, chatRequest, stream);
        send.Items = chatRequest.Items;

        var index = chatRequest[ChatContextKeys.StepIndex]?.ToInt() ?? stepIndex;
        var context = new StepRequestContext
        {
            Request = send,
            OriginalRequest = chatRequest,
            IsStreaming = stream,
            StepIndex = index,
        };
        foreach (var policy in Policies)
            await policy.ApplyAsync(context, cancellationToken).ConfigureAwait(false);

        // 策略可能替换 Request 或 Messages，重新绑定当前引用
        send = context.Request as ChatRequest ?? send;
        if (Observers.Count > 0 && send.Items != null)
        {
            foreach (var observer in Observers)
                observer.Observe(send, send.Items);
        }
        return send;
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
            });
        }
        return list;
    }
}
