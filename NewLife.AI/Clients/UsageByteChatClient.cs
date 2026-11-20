using System.Runtime.CompilerServices;
using NewLife.AI.Models;
using NewLife.AI.Tools;

namespace NewLife.AI.Clients;

/// <summary>用量字节统计中间件。在每次真实 LLM 调用前后统计 UTF-8 字节数与估算 Token</summary>
/// <remarks>
/// <para>应放在工具循环的内层：<c>UseFilters → UseTools → UseByteCounter → 协议客户端</c>。
/// 这样工具循环每一轮的真实请求（含合并后的工具 schema）都会经过本中间件，
/// 多轮字节与估算值随 <see cref="UsageDetails"/> 累加，口径与 Token 用量一致。</para>
/// <para>流式场景下，每个携带 Usage 的 chunk 都会写入“截至当前”的累计字节；
/// 消费方取最后一个 Usage 即为整轮完整值。</para>
/// </remarks>
/// <param name="innerClient">内层客户端</param>
public sealed class UsageByteChatClient(IChatClient innerClient) : DelegatingChatClient(innerClient)
{
    /// <inheritdoc/>
    public override async Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
    {
        var response = await base.GetResponseAsync(request, cancellationToken).ConfigureAwait(false);

        if (response.Usage != null)
        {
            FillUsage(response.Usage, request, UsageByteCounter.CountMessage(response.Messages?.FirstOrDefault()?.Message));
            if (String.IsNullOrEmpty(response.Usage.FinishReason))
                response.Usage.FinishReason = response.Messages?.FirstOrDefault()?.FinishReason?.ToApiString();
        }

        return response;
    }

    /// <inheritdoc/>
    public override async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var inputBytes = UsageByteCounter.CountInput(request.Messages, request.Tools);
        var estimatedTokens = TokenEstimator.EstimateTokens(request.Messages) + TokenEstimator.EstimateTokens(request.Tools);
        var outputBytes = 0L;

        await foreach (var chunk in base.GetStreamingResponseAsync(request, cancellationToken).ConfigureAwait(false))
        {
            var choice = chunk.Messages?.FirstOrDefault();
            var delta = choice?.Delta;
            if (delta != null) outputBytes += UsageByteCounter.CountMessage(delta);

            if (chunk.Usage != null)
            {
                chunk.Usage.InputBytes = inputBytes;
                chunk.Usage.OutputBytes = outputBytes;
                chunk.Usage.EstimatedInputTokens = estimatedTokens;
                if (String.IsNullOrEmpty(chunk.Usage.FinishReason))
                    chunk.Usage.FinishReason = choice?.FinishReason?.ToApiString();
            }

            yield return chunk;
        }
    }

    private static void FillUsage(UsageDetails usage, IChatRequest request, Int64 outputBytes)
    {
        usage.InputBytes = UsageByteCounter.CountInput(request.Messages, request.Tools);
        usage.OutputBytes = outputBytes;
        usage.EstimatedInputTokens = TokenEstimator.EstimateTokens(request.Messages) + TokenEstimator.EstimateTokens(request.Tools);
    }
}
