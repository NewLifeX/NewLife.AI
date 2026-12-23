namespace NewLife.AI.Models;

/// <summary>发送消息请求。前端发起对话/编辑/重生的统一入参</summary>
/// <param name="Content">用户消息文本（多模态场景为 JSON 编码的内容数组）</param>
/// <param name="ThinkingMode">思考模式</param>
/// <param name="AttachmentIds">附件编号列表（前端上传后返回的 Id 字符串）</param>
public record SendMessageRequest(String Content, ThinkingMode ThinkingMode, IReadOnlyList<String>? AttachmentIds)
{
    /// <summary>推理强度。由模型 ReasoningEfforts 字段定义可选值，如 high/max</summary>
    public String? ReasoningEffort { get; init; }

    /// <summary>技能编码。激活对应技能的系统提示词</summary>
    public String? SkillCode { get; init; }

    /// <summary>模型编号。当会话未绑定模型时，使用此字段指定的模型</summary>
    public Int32 ModelId { get; init; }

    /// <summary>服务端联网工具。true=本轮声明 DeepSeek 等模型的内置联网搜索/网页读取工具；false=不声明；null=按用户提问自动判断</summary>
    public Boolean? EnableWebSearch { get; init; }

    /// <summary>客户端时区。浏览器 IANA 时区（如 Asia/Shanghai），用于计算用户本地日期</summary>
    public String? ClientTimeZone { get; init; }

    /// <summary>客户端位置。用户显式提供的城市，优先于用户设置与 IP 解析</summary>
    public String? ClientLocation { get; init; }

    /// <summary>客户端 IP。由入口从连接信息写入，忽略请求体同名字段</summary>
    public String? ClientIp { get; init; }

    /// <summary>客户端请求编号。同一会话内标识一次发送，用于重复发送去重</summary>
    public String? ClientRequestId { get; init; }

    /// <summary>扩展选项。传递服务商专属参数，最终通过 ChatOptions.Items 注入管道。
    /// 支持的键（DashScope 原生协议）：
    /// EnableSearch(bool) / SearchStrategy(string) / EnableSource(bool) / ForcedSearch(bool)
    /// ThinkingBudget(int) / TopK(int) / Seed(int) / N(int)
    /// RepetitionPenalty(double) / Logprobs(bool) / TopLogprobs(int)
    /// EnableCodeInterpreter(bool) / VlHighResolutionImages(bool) / MaxPixels(int)
    /// </summary>
    public IDictionary<String, Object?>? Options { get; init; }

    /// <summary>语音合成模型编码。非空时表示 TTS 模式：服务端将文字转为音频并作为助手消息返回，不调用 AI 推理</summary>
    public String? TtsModel { get; init; }

    /// <summary>语音合成音色。TTS 模式专用</summary>
    public String? TtsVoice { get; init; }

    /// <summary>语音合成格式。mp3/wav/pcm，TTS 模式专用</summary>
    public String? TtsFormat { get; init; }

    /// <summary>语速倍率。0.5~2.0，TTS 模式专用</summary>
    public Double? TtsSpeed { get; init; }

    /// <summary>采样率。24000/16000/8000，TTS 模式专用</summary>
    public Int32? TtsSampleRate { get; init; }

    /// <summary>音量。0~100，默认 50，TTS 模式专用</summary>
    public Int32? TtsVolume { get; init; }

    /// <summary>音调。0.5~2.0，默认 1.0，TTS 模式专用</summary>
    public Double? TtsPitch { get; init; }
}

/// <summary>思考分段。按流式 thinking_done 边界切分的可见推理文本与耗时</summary>
public sealed class ThinkingSegmentDto
{
    /// <summary>该段思考文本</summary>
    public String Content { get; set; } = String.Empty;

    /// <summary>该段思考耗时（毫秒）；旧数据或未完成段为空</summary>
    public Int32? ThinkingTime { get; set; }
}

/// <summary>消息数据。向前端返回的消息 DTO，包含内容、思考、工具调用、用量统计与反馈</summary>
/// <param name="Id">消息编号</param>
/// <param name="ConversationId">会话编号</param>
/// <param name="Role">角色（user/assistant/system/tool）</param>
/// <param name="Content">消息正文</param>
/// <param name="ThinkingContent">思考内容</param>
/// <param name="ThinkingMode">思考模式</param>
/// <param name="Attachments">附件 Id 列表（JSON 字符串）</param>
/// <param name="CreateTime">创建时间</param>
public record MessageDto(Int64 Id, Int64 ConversationId, String Role, String Content, String? ThinkingContent, ThinkingMode ThinkingMode, String? Attachments, DateTime CreateTime)
{
    /// <summary>消息状态</summary>
    public MessageStatus Status { get; set; } = MessageStatus.Done;

    /// <summary>工具调用列表</summary>
    public IReadOnlyList<ToolCallDto>? ToolCalls { get; set; }

    /// <summary>服务端工具调用。DeepSeek 等返回的 server_tool_calls 原始 JSON（含 signature）</summary>
    public String? ServerToolCalls { get; set; }

    /// <summary>输入Token数</summary>
    public Int32 InputTokens { get; set; }

    /// <summary>输出Token数</summary>
    public Int32 OutputTokens { get; set; }

    /// <summary>总Token数</summary>
    public Int32 TotalTokens { get; set; }

    /// <summary>本次调用耗时（毫秒）。用于前端计算生成速度</summary>
    public Int32 ElapsedMs { get; set; }

    /// <summary>首字时间（毫秒）。流式调用从发出请求到首个可见增量的耗时；非流式为 0</summary>
    public Int32 FirstTokenMs { get; set; }

    /// <summary>反馈类型。Like=1, Dislike=2, 0=无反馈</summary>
    public Int32 FeedbackType { get; set; }

    /// <summary>反馈原因。点踩时的具体原因</summary>
    public String? FeedbackReason { get; set; }

    /// <summary>模型编码。实际使用的模型编码，如 gpt-4o</summary>
    public String? ModelName { get; set; }

    /// <summary>本次对话费用（元）</summary>
    public Decimal TotalCost { get; set; }

    /// <summary>知识引用列表。knowledge_refs 事件同款 JSON 数组 [{"id":1,"title":"xxx"}]，历史消息加载时由后端根据 ArticleIds 解析填充</summary>
    public String? KnowledgeRefs { get; set; }

    /// <summary>本轮网页引用 JSON。优先来自流式 annotations/web_citation，缺失时前端可回退 server_tool_calls</summary>
    public String? WebCitations { get; set; }

    /// <summary>思考总耗时（毫秒）；旧消息无记录为空</summary>
    public Int32? ThinkingTime { get; set; }

    /// <summary>按 thinking_done 边界保存的思考段；旧消息无记录为空，前端退化为整段 ThinkingContent</summary>
    public IReadOnlyList<ThinkingSegmentDto>? ThinkingSegments { get; set; }

    /// <summary>任务标识。任务模式续跑消息所属任务，非任务消息为空</summary>
    public String? TaskId { get; set; }

    /// <summary>运行编号。非 0 表示子代理运行写入父会话的通知消息</summary>
    public Int64 RunId { get; set; }
}
