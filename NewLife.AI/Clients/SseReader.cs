using System.Runtime.CompilerServices;
using System.Text;

namespace NewLife.AI.Clients;

/// <summary>SSE 事件。表示一条完整的 Server-Sent Events 消息，由空行分隔</summary>
public class SseEvent
{
    /// <summary>事件名称（event 字段）。仅部分协议使用，如 Anthropic 的 content_block_delta</summary>
    public String? Event { get; set; }

    /// <summary>事件编号（id 字段）</summary>
    public String? Id { get; set; }

    /// <summary>数据内容（data 字段）。多行 data 使用换行符连接</summary>
    public String Data { get; set; } = "";

    /// <summary>重连间隔毫秒（retry 字段）</summary>
    public Int32? Retry { get; set; }

    /// <inheritdoc/>
    public override String ToString() => $"{Event}: {Data}";
}

/// <summary>SSE 流读取器。按 Server-Sent Events 规范解析 event/data/id/retry，支持多行 data 与注释行</summary>
/// <remarks>
/// 与逐行判断 <c>data:</c> 的写法相比，本读取器正确处理以下细节：
/// <list type="bullet">
/// <item>多行 data 字段合并为一条消息（中间以换行连接）</item>
/// <item>以冒号开头的注释行（服务商保活 heartbeat）忽略</item>
/// <item>空行结束当前消息并派发；流结束前未遇到空行的消息也会派发</item>
/// <item>字段名与值之间的单个空格按规范去除</item>
/// </list>
/// </remarks>
public static class SseReader
{
    /// <summary>从流中逐个读取 SSE 事件</summary>
    /// <param name="stream">响应流</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>SSE 事件序列</returns>
    public static async IAsyncEnumerable<SseEvent> ReadAsync(Stream stream, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (stream == null) throw new ArgumentNullException(nameof(stream));

        using var reader = new StreamReader(stream, Encoding.UTF8);
        SseEvent? current = null;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var line = await StreamLineReader.ReadLineAsync(reader, stream, cancellationToken).ConfigureAwait(false);
            if (line == null) break;

            // 空行：派发当前消息
            if (line.Length == 0)
            {
                if (current != null)
                {
                    yield return current;
                    current = null;
                }
                continue;
            }

            // 注释行：服务商心跳，忽略
            if (line[0] == ':') continue;

            var colon = line.IndexOf(':');
            var field = colon < 0 ? line : line.Substring(0, colon);
            var value = colon < 0 ? "" : line.Substring(colon + 1);
            if (value.Length > 0 && value[0] == ' ') value = value.Substring(1);

            switch (field)
            {
                case "event":
                    current ??= new SseEvent();
                    current.Event = value;
                    break;
                case "data":
                    current ??= new SseEvent();
                    current.Data = current.Data.Length == 0 ? value : current.Data + "\n" + value;
                    break;
                case "id":
                    current ??= new SseEvent();
                    current.Id = value;
                    break;
                case "retry":
                    current ??= new SseEvent();
                    if (Int32.TryParse(value, out var retry)) current.Retry = retry;
                    break;
            }
        }

        // 流结束时未遇到空行，派发未完成消息
        if (current != null) yield return current;
    }
}
