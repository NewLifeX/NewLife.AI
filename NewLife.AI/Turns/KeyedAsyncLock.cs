namespace NewLife.AI.Turns;

/// <summary>按字符串键串行化的进程内异步锁。同一个键的调用依次执行，不同键互不等待。</summary>
/// <remarks>只在一个进程内有效；多实例部署仍需数据库唯一约束或分布式锁。没有等待者时自动移除锁对象。</remarks>
public sealed class KeyedAsyncLock
{
    private readonly Dictionary<String, Entry> _entries = new(StringComparer.Ordinal);

    private sealed class Entry
    {
        public SemaphoreSlim Semaphore { get; } = new(1, 1);
        public Int32 RefCount;
    }

    private sealed class Releaser(KeyedAsyncLock owner, String key, Entry entry) : IDisposable
    {
        private Int32 _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
                owner.ReleaseEntry(key, entry, true);
        }
    }

    /// <summary>获取指定键的锁，直到返回的对象被释放</summary>
    /// <param name="key">锁键</param>
    /// <param name="cancellationToken">等待取消令牌</param>
    /// <returns>释放锁的对象</returns>
    public async ValueTask<IDisposable> LockAsync(String key, CancellationToken cancellationToken = default)
    {
        if (key == null) throw new ArgumentNullException(nameof(key));

        Entry entry;
        lock (_entries)
        {
            if (!_entries.TryGetValue(key, out entry!))
            {
                entry = new Entry();
                _entries[key] = entry;
            }
            entry.RefCount++;
        }

        try
        {
            await entry.Semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            ReleaseEntry(key, entry, false);
            throw;
        }

        return new Releaser(this, key, entry);
    }

    private void ReleaseEntry(String key, Entry entry, Boolean releaseSemaphore)
    {
        if (releaseSemaphore) entry.Semaphore.Release();

        var dispose = false;
        lock (_entries)
        {
            entry.RefCount--;
            if (entry.RefCount == 0)
            {
                _entries.Remove(key);
                dispose = true;
            }
        }
        if (dispose) entry.Semaphore.Dispose();
    }
}
