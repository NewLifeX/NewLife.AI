using NewLife.AI.Models;

namespace NewLife.AI.Channels;

/// <summary>可选的流式渠道扩展。渠道 Provider 除 IChannelProvider 外实现本接口后，可接管完整的 AI 流式响应。</summary>
/// <remarks>
/// 宿主把它拿到的同一个 <see cref="IAsyncEnumerable{ChatStreamEvent}"/> 交给 Provider。
/// 返回 <see cref="ChannelStreamResult.Handled"/> 为 true 时，表示 Provider 已消费流并负责最终输出；
/// 返回 false 时，Provider 不得枚举该流，宿主会继续走聚合后一次发送的普通回复流程。
/// 平台差异、分片节流和失败降级都由 Provider 自行处理；宿主只负责把最终文本与投递结果写入渠道消息。
/// </remarks>
public interface IChannelStreamingProvider
{
    /// <summary>流式发送回复</summary>
    /// <param name="context">渠道上下文</param>
    /// <param name="message">出站消息上下文。Target 为回复目标，Content 为空</param>
    /// <param name="stream">AI 流式事件。返回 Handled=false 时不得消费</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>流式处理结果</returns>
    Task<ChannelStreamResult> SendStreamAsync(
        ChannelContext context,
        OutboundMessage message,
        IAsyncEnumerable<ChatStreamEvent> stream,
        CancellationToken cancellationToken = default);
}

/// <summary>渠道流式回复结果</summary>
public sealed class ChannelStreamResult
{
    /// <summary>完整回复文本。返回 Handled=true 时用于渠道消息记录；即使发送失败也应尽量保留已生成文本</summary>
    public String Text { get; set; } = "";

    /// <summary>是否已接管流式回复。false=宿主按普通聚合发送；true=不再发送聚合消息</summary>
    public Boolean Handled { get; set; }

    /// <summary>流式回复是否实际发送成功</summary>
    public Boolean Success { get; set; }

    /// <summary>失败原因或平台返回信息</summary>
    public String? Message { get; set; }
}
