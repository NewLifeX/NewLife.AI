namespace NewLife.AI.Channels;

/// <summary>渠道长连接宿主契约。由注册表按渠道配置启停长连接（如钉钉 Stream、WebSocket）</summary>
/// <remarks>
/// 与 <see cref="IChannelProvider"/> 分离：Provider 负责消息收发与回调解析，
/// Host 只负责连接生命周期，避免把长连接状态机塞进消息适配器。
/// </remarks>
public interface IChannelHost
{
    /// <summary>渠道类型。与 <see cref="ChannelTypeDescriptor.Type"/> 对应</summary>
    String ChannelType { get; }

    /// <summary>判断当前渠道是否需要建立长连接</summary>
    /// <param name="context">渠道上下文</param>
    /// <returns>true=需要启动/保持连接</returns>
    Boolean ShouldHost(ChannelContext context);

    /// <summary>启动或确保长连接</summary>
    /// <param name="context">渠道上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    Task StartAsync(ChannelContext context, CancellationToken cancellationToken = default);

    /// <summary>停止长连接</summary>
    /// <param name="context">渠道上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    Task StopAsync(ChannelContext context, CancellationToken cancellationToken = default);
}
