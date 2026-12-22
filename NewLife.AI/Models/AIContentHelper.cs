using System.Text;

namespace NewLife.AI.Models;

/// <summary>多模态内容辅助方法。各协议请求构建共享的 data URI 解析与格式提取逻辑</summary>
internal static class AIContentHelper
{
    /// <summary>解析 data URI 为 base64 字符串。如 data:image/jpeg;base64,xxxx → xxxx；非 data URI 返回 null</summary>
    /// <param name="uri">资源地址</param>
    /// <returns>base64 内容，无法解析返回 null</returns>
    public static String? ParseDataUri(String? uri) => ParseDataUri(uri, out _);

    /// <summary>解析 data URI 的媒体类型与 base64 内容。如 data:image/jpeg;base64,xxxx → image/jpeg + xxxx；未声明媒体类型时返回 null</summary>
    /// <param name="uri">资源地址</param>
    /// <param name="mediaType">data URI 中声明的媒体类型；未声明时返回 null</param>
    /// <returns>base64 内容，无法解析返回 null</returns>
    public static String? ParseDataUri(String? uri, out String? mediaType)
    {
        mediaType = null;
        if (String.IsNullOrEmpty(uri) || !uri!.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) return null;

        var idx = uri.IndexOf(',');
        if (idx <= 0) return null;

        // data:[<mediatype>][;base64],<data>：只取分号前的媒体类型，忽略 charset/base64 等参数
        var header = uri.Substring(5, idx - 5);
        var semicolon = header.IndexOf(';');
        var mime = (semicolon >= 0 ? header.Substring(0, semicolon) : header).Trim();
        if (mime.Length > 0 && !mime.EqualIgnoreCase("base64")) mediaType = mime;

        return uri[(idx + 1)..];
    }

    /// <summary>提取消息的文本内容。类型化 Contents 优先；无文本内容或没有内容时回退 Content</summary>
    /// <param name="message">消息对象</param>
    /// <returns>拼接后的文本；没有文本返回 null</returns>
    public static String? GetText(ChatMessage? message)
    {
        if (message == null) return null;

        if (message.Contents is { Count: > 0 })
        {
            var sb = new StringBuilder();
            foreach (var item in message.Contents)
            {
                if (item is not TextContent text || String.IsNullOrEmpty(text.Text)) continue;
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(text.Text);
            }
            return sb.Length > 0 ? sb.ToString() : null;
        }

        return message.Content is String content ? content : message.Content?.ToString();
    }

    /// <summary>从媒体类型提取格式标识。如 image/jpeg → jpeg；无斜杠时原样返回；为空返回 jpeg</summary>
    /// <param name="mediaType">媒体类型</param>
    /// <returns>格式标识</returns>
    public static String GetFormat(String? mediaType)
    {
        if (String.IsNullOrEmpty(mediaType)) return "jpeg";
        var format = mediaType!;
        if (format.Contains('/')) format = format.Split('/')[^1];
        return format;
    }
}
