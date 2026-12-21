using System.Collections.Concurrent;

namespace NewLife.AI.Turns;

/// <summary>进程内的轮次登记表。单实例有效；多实例需要分布式运行表或共享存储。</summary>
public sealed class InMemoryTurnRunRegistry : ITurnRunRegistry
{
    private readonly ConcurrentDictionary<Int64, TurnRun> _runs = new();

    /// <inheritdoc/>
    public TurnRun GetOrCreate(Int64 messageId, Int64 conversationId = 0)
        => _runs.GetOrAdd(messageId, id => new TurnRun(id, conversationId));

    /// <inheritdoc/>
    public TurnRun? Get(Int64 messageId)
        => _runs.TryGetValue(messageId, out var run) ? run : null;

    /// <inheritdoc/>
    public Boolean TryCancel(Int64 messageId)
        => Get(messageId)?.TryCancel() == true;

    /// <inheritdoc/>
    public Boolean Remove(Int64 messageId)
        => _runs.TryRemove(messageId, out _);
}
