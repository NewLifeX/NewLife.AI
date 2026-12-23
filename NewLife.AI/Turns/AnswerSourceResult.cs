using NewLife.AI.Models;

namespace NewLife.AI.Turns;

/// <summary>回答来源的直接结果。支持纯文本，以及缓存回放所需的思考内容、工具调用与网页引用。</summary>
public sealed class AnswerSourceResult
{
    /// <summary>最终正文</summary>
    public String? Content { get; set; }

    /// <summary>思考内容</summary>
    public String? ThinkingContent { get; set; }

    /// <summary>已保存的工具调用记录</summary>
    public List<ToolCallDto> ToolCalls { get; } = [];

    /// <summary>服务端工具调用原始 JSON</summary>
    public String? ServerToolCalls { get; set; }

    /// <summary>网页引用 JSON</summary>
    public String? WebCitations { get; set; }

    /// <summary>思考总耗时（毫秒）</summary>
    public Int32? ThinkingTime { get; set; }

    /// <summary>思考分段；缓存回放时原样恢复用户可见的分段与耗时</summary>
    public List<ThinkingSegmentDto> ThinkingSegments { get; } = [];

    /// <summary>创建只含正文的直接回答</summary>
    /// <param name="content">完整正文</param>
    /// <returns>回答来源结果</returns>
    public static AnswerSourceResult FromText(String? content) => new() { Content = content };
}
