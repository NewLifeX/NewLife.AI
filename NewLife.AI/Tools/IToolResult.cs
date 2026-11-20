namespace NewLife.AI.Tools;

/// <summary>工具调用结果。对齐 MCP CallToolResult + Anthropic tool_result</summary>
/// <remarks>
/// 内容块列表中的每块有独立受众（<see cref="ToolAudience"/>）和类型（<see cref="ToolContentType"/>），
/// ToolChatClient 据此分流：Llm 受众 → role=tool 消息；User 受众 → SSE 事件 + DB 持久化。
/// </remarks>
public interface IToolResult
{
    /// <summary>内容块列表。每块有独立的受众和类型</summary>
    IList<ToolContent> Contents { get; }

    /// <summary>是否失败。true 时 ToolChatClient 以 error 事件发出</summary>
    Boolean IsError { get; }
}

/// <summary>可选的结构化工具结果。实现后模型侧优先使用 <see cref="Output"/> 的 JSON</summary>
/// <remarks>用独立接口而非 <see cref="IToolResult"/> 默认成员，兼容 netstandard2.0 等不支持默认接口实现的目标</remarks>
public interface IStructuredToolResult
{
    /// <summary>规范输出。可选；提供后模型侧优先使用 JSON，前端仍使用 <see cref="IToolResult.Contents"/> 中的 User 内容</summary>
    ToolOutput? Output { get; }
}
