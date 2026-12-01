namespace NewLife.AI.Tools;

/// <summary>工具结果外部化存储。把超大工具输出写入磁盘，上下文只保留指针，模型可按需回读。</summary>
/// <remarks>
/// 工具结果超过上下文预算时，<see cref="ToolChatClient"/> 通过本接口保存完整内容，
/// 只把摘要、哈希与工具调用编号回喂模型；模型需要细节时调用工具按偏移/长度回读。
/// 实现方必须按会话隔离，禁止让工具调用编号变成任意文件读取入口。
/// </remarks>
public interface IToolResultStorage
{
    /// <summary>保存完整工具结果并返回指针；保存失败时返回 null，调用方回退为普通截断。</summary>
    /// <param name="conversationId">会话编号，用于隔离不同会话的结果</param>
    /// <param name="toolCallId">工具调用编号，由模型分配</param>
    /// <param name="toolName">工具名称</param>
    /// <param name="content">完整工具结果文本</param>
    /// <returns>结果指针；失败时返回 null</returns>
    ToolResultPointer? Save(String conversationId, String toolCallId, String toolName, String content);

    /// <summary>按工具调用编号读取结果片段；不存在、越权或已过期时返回 null。</summary>
    /// <param name="conversationId">当前会话编号</param>
    /// <param name="toolCallId">工具调用编号</param>
    /// <param name="offset">起始字符偏移，负数按 0 处理</param>
    /// <param name="limit">读取字符数</param>
    /// <returns>读取结果；失败时返回 null</returns>
    ToolResultReadResult? Read(String conversationId, String toolCallId, Int32 offset, Int32 limit);
}

/// <summary>工具结果指针。保存外部化结果的最小定位信息。</summary>
public sealed class ToolResultPointer
{
    /// <summary>工具调用编号</summary>
    public String ToolCallId { get; set; } = "";

    /// <summary>工具名称</summary>
    public String ToolName { get; set; } = "";

    /// <summary>完整结果字符数</summary>
    public Int64 Size { get; set; }

    /// <summary>完整结果 SHA-256（十六进制小写）</summary>
    public String Hash { get; set; } = "";

    /// <summary>存储位置标识（相对路径或对象键），仅用于日志与排障，不直接暴露给模型</summary>
    public String Location { get; set; } = "";

    /// <summary>生成给模型看的指针文本。模型据此调用 read_tool_result 回读。</summary>
    /// <returns>指针文本</returns>
    public String ToPromptText()
        => $"[Full tool result saved: toolCallId={ToolCallId}; size={Size} chars; sha256={Hash}; read more with read_tool_result(toolCallId, offset, limit)]";
}

/// <summary>工具结果读取片段。</summary>
public sealed class ToolResultReadResult
{
    /// <summary>本次读取的文本片段</summary>
    public String Content { get; set; } = "";

    /// <summary>起始字符偏移</summary>
    public Int32 Offset { get; set; }

    /// <summary>请求的读取字符数</summary>
    public Int32 Limit { get; set; }

    /// <summary>完整结果字符数</summary>
    public Int64 Total { get; set; }

    /// <summary>是否还有后续内容</summary>
    public Boolean HasMore { get; set; }
}
