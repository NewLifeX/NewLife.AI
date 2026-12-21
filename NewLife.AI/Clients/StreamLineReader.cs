namespace NewLife.AI.Clients;

/// <summary>支持取消的流式逐行读取辅助</summary>
internal static class StreamLineReader
{
    /// <summary>读取一行文本；取消时中断阻塞读取并抛出取消异常</summary>
    /// <param name="reader">文本读取器</param>
    /// <param name="stream">底层数据流（旧目标框架通过释放它唤醒阻塞读取）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>读取到的行；流结束返回 null</returns>
    public static async Task<String?> ReadLineAsync(StreamReader reader, Stream stream, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

#if NET8_0_OR_GREATER
        return await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
#else
        using var registration = cancellationToken.Register(static state =>
        {
            try { ((Stream)state!).Dispose(); }
            catch { }
        }, stream);

        try
        {
            return await reader.ReadLineAsync().ConfigureAwait(false);
        }
        catch (Exception ex) when (cancellationToken.IsCancellationRequested &&
            (ex is ObjectDisposedException || ex is IOException || ex is OperationCanceledException))
        {
            throw new OperationCanceledException(cancellationToken);
        }
#endif
    }
}
