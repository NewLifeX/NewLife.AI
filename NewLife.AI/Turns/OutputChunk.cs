namespace NewLife.AI.Turns;

/// <summary>待检查的流式输出块。只包含可见的正文或思考增量。</summary>
public sealed class OutputChunk
{
    /// <summary>事件类型。content_delta 或 thinking_delta</summary>
    public String Type { get; set; } = "content_delta";

    /// <summary>增量文本</summary>
    public String? Content { get; set; }

    /// <summary>助手消息编号，同时作为本轮编号</summary>
    public Int64 MessageId { get; set; }
}
