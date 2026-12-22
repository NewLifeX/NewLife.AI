using System.Collections.Concurrent;

namespace NewLife.AI.Turns;

/// <summary>进程内的轮次登记表。单实例有效；多实例需要分布式运行表或共享存储。</summary>
public sealed class InMemoryTurnRunRegistry : ITurnRunRegistry
{
    private readonly ConcurrentDictionary<Int64, TurnRun> _runs = new();

    /// <inheritdoc/>
    public TurnRun GetOrCreate(Int64 messageId, Int64 conversationId = 0)
    {
        while (true)
        {
            if (_runs.TryGetValue(messageId, out var existing))
            {
                if (!existing.IsTerminal) return existing;
                var replacement = new TurnRun(messageId, conversationId);
                if (_runs.TryUpdate(messageId, replacement, existing)) return replacement;
                continue;
            }

            var created = new TurnRun(messageId, conversationId);
            if (_runs.TryAdd(messageId, created)) return created;
        }
    }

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
