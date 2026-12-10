using NewLife.AI.Models;

namespace NewLife.AI.Clients;

/// <summary>委托式 AI 对话客户端基类。实现 IChatClient 的可组合中间件管道模式</summary>
/// <remarks>
/// 参考 MEAI 的 DelegatingChatClient 设计，所有方法默认转发给内层客户端。
/// 子类只需 override 关注的方法，即可实现日志、用量统计、重试、限流等横切关注点，
/// 而无需重新实现完整协议逻辑。
/// </remarks>
public abstract class DelegatingChatClient : IChatClient
{
    #region 属性

    /// <summary>内层客户端。所有方法的默认转发目标</summary>
    protected IChatClient InnerClient { get; }

    /// <summary>内层客户端实例。供管道外层沿委托链定位中间件（如 ToolChatClient）</summary>
    public IChatClient Inner => InnerClient;

    /// <summary>是否保留内层客户端。为 true 时 <see cref="Dispose()"/> 不释放 <see cref="InnerClient"/>，适用于只借用调用方客户端的包装器</summary>
    public Boolean LeaveOpen { get; set; }

    #endregion

    #region 构造

    /// <summary>初始化委托式客户端</summary>
    /// <param name="innerClient">内层客户端，不可为 null</param>
    protected DelegatingChatClient(IChatClient innerClient)
    {
        if (innerClient == null) throw new ArgumentNullException(nameof(innerClient));
        InnerClient = innerClient;
    }

    #endregion

    #region 方法

    /// <summary>非流式对话完成（默认转发给内层客户端）</summary>
    /// <param name="request">内部对话请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>完整的对话响应</returns>
    public virtual Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        => InnerClient.GetResponseAsync(request, cancellationToken);

    /// <summary>流式对话完成（默认转发给内层客户端）</summary>
    /// <param name="request">内部对话请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>流式响应块的异步枚举</returns>
    public virtual IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        => InnerClient.GetStreamingResponseAsync(request, cancellationToken);

    /// <summary>转发 chunk Usage 合并策略到内层客户端链上的实际协议客户端</summary>
    /// <param name="existing">当前已收集到的本轮 Usage，首个 chunk 时为 null</param>
    /// <param name="incoming">当前 chunk 携带的 Usage</param>
    /// <returns>合并后的 Usage</returns>
    public virtual UsageDetails MergeChunkUsage(UsageDetails? existing, UsageDetails incoming)
        => InnerClient is AiClientBase ab ? ab.MergeChunkUsage(existing, incoming)
         : InnerClient is DelegatingChatClient dc ? dc.MergeChunkUsage(existing, incoming)
         : incoming;

    #endregion

    #region 释放

    /// <summary>释放托管资源</summary>
    /// <param name="disposing">是否释放托管资源</param>
    protected virtual void Dispose(Boolean disposing)
    {
        if (disposing && !LeaveOpen) InnerClient?.Dispose();
    }

    /// <summary>释放资源</summary>
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    #endregion
}
