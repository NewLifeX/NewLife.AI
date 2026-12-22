using NewLife.AI.Handlers;
using NewLife.AI.Models;

namespace NewLife.AI.Turns;

/// <summary>轮次流观察者。在模型核心完成时或整轮事件流结束后补发附加事件。</summary>
/// <remarks>用于知识引用、引用校验等依赖本轮最终上下文的流后处理；不负责改写正文或保存流程。</remarks>
public interface ITurnStreamObserver
{
    /// <summary>在模型核心的 message_done 之前补发事件；没有需要补发的内容时返回空序列</summary>
    /// <param name="context">本轮消息流上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>附加事件序列</returns>
    IAsyncEnumerable<ChatStreamEvent> BeforeDoneAsync(IChatContext context, CancellationToken cancellationToken = default);

    /// <summary>在整轮事件流结束后补发晚到事件；没有需要补发的内容时返回空序列</summary>
    /// <param name="context">本轮消息流上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>附加事件序列</returns>
    IAsyncEnumerable<ChatStreamEvent> AfterStreamAsync(IChatContext context, CancellationToken cancellationToken = default);
}
