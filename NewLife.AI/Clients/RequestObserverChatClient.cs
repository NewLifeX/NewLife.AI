using NewLife.AI.Turns;

namespace NewLife.AI.Clients;

/// <summary>请求观察中间件。在过滤器链处理完请求后、工具循环与模型调用前通知 <see cref="ITurnRequestObserver"/>。</summary>
public class RequestObserverChatClient : DelegatingChatClient
{
    /// <summary>请求观察者列表</summary>
    public IReadOnlyList<ITurnRequestObserver> Observers { get; }

    /// <summary>初始化请求观察中间件</summary>
    /// <param name="innerClient">内层客户端</param>
    /// <param name="observers">请求观察者列表</param>
    public RequestObserverChatClient(IChatClient innerClient, IEnumerable<ITurnRequestObserver> observers) : base(innerClient)
    {
        var list = new List<ITurnRequestObserver>();
        if (observers != null)
        {
            foreach (var observer in observers)
                if (observer != null) list.Add(observer);
        }
        Observers = list;
    }

    /// <inheritdoc/>
    public override Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
    {
        Observe(request);
        return base.GetResponseAsync(request, cancellationToken);
    }

    /// <inheritdoc/>
    public override IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
    {
        Observe(request);
        return base.GetStreamingResponseAsync(request, cancellationToken);
    }

    private void Observe(IChatRequest request)
    {
        var items = request?.Items;
        if (items == null || Observers.Count == 0) return;

        foreach (var observer in Observers)
            observer.Observe(request!, items);
    }
}
