using NewLife.AI.Clients;

namespace NewLife.AI.Turns;

/// <summary>请求观察者。在过滤器处理完最终请求、发送模型之前观察请求事实（如上下文快照采集）。</summary>
/// <remarks>观察者只读取请求并写入共享数据字典，不修改发送内容，也不参与模型调用。</remarks>
public interface ITurnRequestObserver
{
    /// <summary>观察最终请求</summary>
    /// <param name="request">经过过滤器处理后的请求</param>
    /// <param name="items">与上下文共享的数据字典</param>
    void Observe(IChatRequest request, IDictionary<String, Object?> items);
}
