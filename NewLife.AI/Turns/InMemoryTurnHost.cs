using System.Runtime.CompilerServices;
using NewLife.AI.Models;

namespace NewLife.AI.Turns;

/// <summary>进程内的轮次宿主。包装 <see cref="ITurnRunRegistry"/> 提供订阅与取消入口，单实例有效。</summary>
/// <param name="registry">运行登记表；为空时使用进程内登记表</param>
public sealed class InMemoryTurnHost(ITurnRunRegistry? registry = null) : ITurnHost
{
    private readonly ITurnRunRegistry _registry = registry ?? new InMemoryTurnRunRegistry();

    /// <inheritdoc/>
    public TurnRun GetOrCreateRun(Int64 messageId, Int64 conversationId = 0) => _registry.GetOrCreate(messageId, conversationId);

    /// <inheritdoc/>
    public TurnRun? GetRun(Int64 messageId) => _registry.Get(messageId);

    /// <inheritdoc/>
    public async IAsyncEnumerable<ChatStreamEvent> AttachAsync(Int64 messageId, Int32 fromIndex = 0, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var run = _registry.Get(messageId);
        if (run == null) yield break;

        await foreach (var ev in run.ReadEventsAsync(fromIndex, cancellationToken).ConfigureAwait(false))
            yield return ev;
    }

    /// <inheritdoc/>
    public Boolean Cancel(Int64 messageId) => _registry.TryCancel(messageId);

    /// <inheritdoc/>
    public Boolean Remove(Int64 messageId) => _registry.Remove(messageId);
}
