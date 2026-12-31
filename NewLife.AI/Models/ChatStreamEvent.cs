using NewLife.Log;

namespace NewLife.AI.Models;

/// <summary>SSE 流式事件。用于对话流式输出的事件模型</summary>
public class ChatStreamEvent
{
    #region 属性
    /// <summary>事件类型</summary>
    public String Type { get; set; } = null!;

    /// <summary>事件序号。写入轮次运行记录时从 0 递增，供断线续看从上次已应用的位置继续；未入记录的临时事件为空</summary>
    public Int32? Seq { get; set; }

    /// <summary>消息编号。message_start 时设置</summary>
    public Int64 MessageId { get; set; }

    /// <summary>用户消息编号。message_start 时设置，供前端用真实 Id 关联当前轮用户消息（未刷新页面前前端只有本地临时 Id）</summary>
    public Int64 UserMessageId { get; set; }

    /// <summary>模型编码</summary>
    public String? Model { get; set; }

    /// <summary>文本内容。content_delta / thinking_delta 时的增量文本</summary>
    public String? Content { get; set; }

    /// <summary>思考耗时。thinking_done 时的耗时毫秒数</summary>
    public Int32 ThinkingTime { get; set; }

    /// <summary>工具调用编号</summary>
    public String? ToolCallId { get; set; }

    /// <summary>工具名称</summary>
    public String? Name { get; set; }

    /// <summary>调用参数。JSON 字符串</summary>
    public String? Arguments { get; set; }

    /// <summary>工具返回结果</summary>
    public String? Result { get; set; }

    /// <summary>工具执行耗时（毫秒）。tool_call_done / tool_call_error 时携带</summary>
    public Int64? DurationMs { get; set; }

    /// <summary>错误信息</summary>
    public String? Error { get; set; }

    /// <summary>错误码</summary>
    public String? Code { get; set; }

    /// <summary>错误描述</summary>
    public String? Message { get; set; }

    /// <summary>是否值得重试。true=稍后重试或重发可能成功；false=重试无法解决，需更换配置或输入；null=未判定。
    /// 前端据此决定是否展示重试入口；仅 Web 来源的错误事件携带，网关保持协议原样不附加</summary>
    public Boolean? Retryable { get; set; }

    /// <summary>上游 Retry-After 等待秒数（若上游错误响应提供）；仅错误事件可能有值</summary>
    public Int32? RetryAfterSeconds { get; set; }

    /// <summary>令牌用量统计</summary>
    public UsageDetails? Usage { get; set; }

    /// <summary>会话标题。首条消息自动生成标题时返回</summary>
    public String? Title { get; set; }

    /// <summary>资源 URL。TTS 分支下 message_done 时附带音频归档地址，前端收到后自动播放；扩展用于其他资源的引用</summary>
    public String? Url { get; set; }

    /// <summary>完成原因。message_done 时携带 LLM 最终轮的真实 finish_reason（stop/tool_calls/length 等），
    /// 供网关直接透传，避免客户端把工具回合误判为普通文本回合</summary>
    public String? FinishReason { get; set; }

    /// <summary>知识引用列表。knowledge_refs 事件专用，JSON 数组 [{"id":1,"title":"xxx"}]</summary>
    public String? KnowledgeRefs { get; set; }

    /// <summary>网页引用列表。web_citation 事件专用，JSON 数组 [{"url":"...","title":"...","start_index":0,"end_index":10}]</summary>
    public String? WebCitations { get; set; }

    /// <summary>服务端工具调用链。server_tool_calls 事件专用，服务商返回的原始 JSON 数组（含 signature）</summary>
    public String? ServerToolCalls { get; set; }

    /// <summary>是否服务端内部工具事件。服务端工具循环已执行完工具后产生的 tool_call_* 仅用于 Web 轨迹/进度展示，
    /// 网关协议层不得把它们当作客户端待执行工具下发，也不得据此提前输出工具结束原因</summary>
    public Boolean IsInternal { get; set; }
    #endregion

    #region 工厂方法
    /// <summary>消息开始事件</summary>
    /// <param name="messageId">消息编号</param>
    /// <param name="model">模型编码</param>
    /// <returns></returns>
    public static ChatStreamEvent MessageStart(Int64 messageId, String model) =>
        new() { Type = "message_start", MessageId = messageId, Model = model };

    /// <summary>消息开始事件。附带用户消息编号，供前端把本地临时 Id 替换为真实 Id</summary>
    /// <param name="messageId">消息编号</param>
    /// <param name="model">模型编码</param>
    /// <param name="userMessageId">用户消息编号</param>
    /// <returns></returns>
    public static ChatStreamEvent MessageStart(Int64 messageId, String model, Int64 userMessageId) =>
        new() { Type = "message_start", MessageId = messageId, Model = model, UserMessageId = userMessageId };

    /// <summary>思考增量事件</summary>
    /// <param name="content">思考内容</param>
    /// <returns></returns>
    public static ChatStreamEvent ThinkingDelta(String content) =>
        new() { Type = "thinking_delta", Content = content };

    /// <summary>思考完成事件</summary>
    /// <param name="thinkingTime">思考耗时毫秒</param>
    /// <returns></returns>
    public static ChatStreamEvent ThinkingDone(Int32 thinkingTime) =>
        new() { Type = "thinking_done", ThinkingTime = thinkingTime };

    /// <summary>内容增量事件</summary>
    /// <param name="content">内容文本</param>
    /// <returns></returns>
    public static ChatStreamEvent ContentDelta(String content) =>
        new() { Type = "content_delta", Content = content };

    /// <summary>消息完成事件</summary>
    /// <param name="usage">用量统计</param>
    /// <param name="title">标题（可选）</param>
    /// <param name="url">资源 URL（TTS 分支专用，前端自动播放）</param>
    /// <param name="finishReason">完成原因（可选）。LLM 最终轮的真实 finish_reason，供网关透传，避免客户端误判工具回合</param>
    /// <returns></returns>
    public static ChatStreamEvent MessageDone(UsageDetails? usage = null, String? title = null, String? url = null, String? finishReason = null) =>
        new() { Type = "message_done", Usage = usage, Title = title, Url = url, FinishReason = finishReason };

    /// <summary>错误事件。带异常时在 ai:StreamError 埋点上标记错误并保存异常栈，便于星尘监控定位根因</summary>
    /// <param name="code">错误码</param>
    /// <param name="message">错误描述</param>
    /// <param name="ex">异常。可为 null，仅记录消息文本</param>
    /// <param name="retryable">是否值得重试。null 表示未判定，前端按默认展示重试入口</param>
    /// <returns></returns>
    public static ChatStreamEvent ErrorEvent(String code, String message, Exception? ex = null, Boolean? retryable = null, Int32? retryAfterSeconds = null)
    {
        using var span = DefaultTracer.Instance?.NewSpan("ai:StreamError", $"[{code}]{message}");

        // 关键：标记为错误埋点。此前从不 SetError，导致星尘控制台显示"正常"且不保存异常栈，
        // 生产环境的 Learning NRE / FormatException 解析失败等错误出现一两个月都无法定位根因
        if (span != null && ex != null)
            span.SetError(ex);

        return new() { Type = "error", Code = code, Message = message, Retryable = retryable, RetryAfterSeconds = retryAfterSeconds };
    }

    /// <summary>SSE 保活心跳事件。无正式事件推送时每隔一段时间发送，防止反向代理因连接静默而断连</summary>
    /// <returns></returns>
    public static ChatStreamEvent Heartbeat() => new() { Type = "heartbeat" };

    /// <summary>知识引用事件。携带 AI 回复中引用的知识条目元数据</summary>
    /// <param name="knowledgeRefs">JSON 数组 [{"id":1,"title":"xxx"}]</param>
    /// <returns></returns>
    public static ChatStreamEvent KnowledgeRefsEvent(String knowledgeRefs) => new() { Type = "knowledge_refs", KnowledgeRefs = knowledgeRefs };

    /// <summary>网页引用事件。携带本轮联网搜索回答的 URL 引用列表</summary>
    /// <param name="webCitations">JSON 数组 [{"url":"...","title":"...","start_index":0,"end_index":10}]</param>
    /// <returns></returns>
    public static ChatStreamEvent WebCitationEvent(String webCitations) => new() { Type = "web_citation", WebCitations = webCitations };

    /// <summary>服务端工具调用链事件。携带服务商返回的 server_tool_calls 原始 JSON，供网关流式透传</summary>
    /// <param name="serverToolCalls">JSON 数组字符串</param>
    /// <returns></returns>
    public static ChatStreamEvent ServerToolCallsEvent(String serverToolCalls) => new() { Type = "server_tool_calls", ServerToolCalls = serverToolCalls };

    /// <summary>知识证据事件。携带本轮证据集编号与逐条引用元数据，供前端展示与审计。</summary>
    /// <param name="knowledgeEvidence">JSON 对象 {"evidenceSetId":"...","citations":[{"label":"S1","articleId":1,"title":"...","chunkIndex":0}]}</param>
    /// <returns></returns>
    public static ChatStreamEvent KnowledgeEvidenceEvent(String knowledgeEvidence) => new() { Type = "knowledge_evidence", KnowledgeRefs = knowledgeEvidence };

    /// <summary>引用校验事件。携带本轮证据集编号与引用完整性校验结论（是否通过、是否弃答、未知编号、问题列表）。</summary>
    /// <param name="citationVerification">JSON 对象 {"evidenceSetId":"...","passed":true,"abstained":false,"hasCitations":true,"unknownLabels":[],"issues":[]}</param>
    /// <returns></returns>
    public static ChatStreamEvent CitationVerificationEvent(String citationVerification) => new() { Type = "citation_verification", KnowledgeRefs = citationVerification };

    /// <summary>工具调用开始事件</summary>
    /// <param name="toolCallId">调用编号</param>
    /// <param name="name">工具名称</param>
    /// <param name="arguments">调用参数</param>
    /// <returns></returns>
    public static ChatStreamEvent ToolCallStart(String toolCallId, String name, String? arguments) =>
        new() { Type = "tool_call_start", ToolCallId = toolCallId, Name = name, Arguments = arguments };

    /// <summary>工具调用完成事件</summary>
    /// <param name="toolCallId">调用编号</param>
    /// <param name="result">返回结果</param>
    /// <returns></returns>
    public static ChatStreamEvent ToolCallDone(String toolCallId, String? result) =>
        new() { Type = "tool_call_done", ToolCallId = toolCallId, Result = result };

    /// <summary>工具调用失败事件</summary>
    /// <param name="toolCallId">调用编号</param>
    /// <param name="error">错误描述</param>
    /// <returns></returns>
    public static ChatStreamEvent ToolCallError(String toolCallId, String error) =>
        new() { Type = "tool_call_error", ToolCallId = toolCallId, Error = error };

    #endregion
}
