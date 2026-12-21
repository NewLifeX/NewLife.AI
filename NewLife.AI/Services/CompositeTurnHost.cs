using System.Runtime.CompilerServices;
using NewLife.AI.Models;
using NewLife.AI.Turns;

namespace NewLife.AI.Services;

/// <summary>前台与后台任务组合的轮次宿主。前台记录来自 <see cref="ITurnHost"/>，后台记录来自 <see cref="BackgroundGenerationService"/>。</summary>
/// <param name="foreground">前台轮次宿主</param>
/// <param name="background">后台生成服务</param>
public sealed class CompositeTurnHost(ITurnHost foreground, BackgroundGenerationService background) : ITurnHost
{
    /// <inheritdoc/>
    public TurnRun GetOrCreateRun(Int64 messageId, Int64 conversationId = 0) => foreground.GetOrCreateRun(messageId, conversationId);

    /// <inheritdoc/>
    public TurnRun? GetRun(Int64 messageId) => foreground.GetRun(messageId) ?? background.GetRun(messageId);

    /// <inheritdoc/>
    public async IAsyncEnumerable<ChatStreamEvent> AttachAsync(Int64 messageId, Int32 fromIndex = 0, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (foreground.GetRun(messageId) != null)
        {
            await foreach (var ev in foreground.AttachAsync(messageId, fromIndex, cancellationToken).ConfigureAwait(false))
                yield return ev;
            yield break;
        }

        var bgRun = background.GetRun(messageId);
        if (bgRun == null) yield break;

        await foreach (var ev in bgRun.ReadEventsAsync(fromIndex, cancellationToken).ConfigureAwait(false))
            yield return ev;
    }

    /// <inheritdoc/>
    public Boolean Cancel(Int64 messageId)
    {
        if (foreground.Cancel(messageId)) return true;
        if (background.GetRun(messageId) == null) return false;
        background.Stop(messageId);
        return true;
    }

    /// <inheritdoc/>
    public Boolean Remove(Int64 messageId) => foreground.Remove(messageId);
}
