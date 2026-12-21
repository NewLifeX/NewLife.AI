using NewLife.AI.Clients;

namespace NewLife.AI.Tools;

/// <summary>步骤循环。表示一次请求内“模型调用 + 它要求的工具执行”的循环边界。</summary>
/// <remarks>
/// 第一版只抽出接口外壳，现有 <see cref="ToolChatClient"/> 直接实现；内部预算、审批、去重与上下文折叠暂不拆分。
/// 流式与非流式方法复用 <see cref="IChatClient"/> 的请求/响应契约，便于后续用替身测试上层事件翻译与预算逻辑。
/// </remarks>
public interface IStepLoop : IChatClient
{
    /// <summary>执行非流式步骤循环</summary>
    /// <param name="request">模型请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>最终响应</returns>
    Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default);

    /// <summary>执行流式步骤循环，直到不需要更多工具</summary>
    /// <param name="request">模型请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>响应增量序列</returns>
    IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, CancellationToken cancellationToken = default);
}
