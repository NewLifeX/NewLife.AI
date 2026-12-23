namespace NewLife.AI.Models;

/// <summary>对话流非流式结果。由消息层核心在一次 Chat 调用结束后返回。</summary>
/// <remarks>核心只负责模型对话本身；持久化、计费、渠道发送由入口适配器或插件完成。</remarks>
public class ChatFlowResult
{
    /// <summary>正文内容</summary>
    public String? Content { get; set; }

    /// <summary>思考内容</summary>
    public String? Thinking { get; set; }

    /// <summary>用量统计</summary>
    public UsageDetails? Usage { get; set; }

    /// <summary>完成原因</summary>
    public String? FinishReason { get; set; }

    /// <summary>工具调用记录</summary>
    public IList<ToolCallDto> ToolCalls { get; set; } = [];

    /// <summary>待客户端执行的工具调用。仅包含本轮需要交给客户端执行的调用；服务端工具循环已执行/待审批的调用不在其中</summary>
    public IList<ToolCallDto> ClientToolCalls { get; set; } = [];

    /// <summary>服务端工具调用原始 JSON。供网关等适配器原样透传</summary>
    public String? ServerToolCalls { get; set; }

    /// <summary>网页引用原始 JSON。供网关等适配器原样透传</summary>
    public String? WebCitations { get; set; }

    /// <summary>是否出现错误</summary>
    public Boolean HasError { get; set; }

    /// <summary>错误码</summary>
    public String? ErrorCode { get; set; }

    /// <summary>错误消息</summary>
    public String? ErrorMessage { get; set; }

    /// <summary>上游 Retry-After 等待秒数（若上游错误响应提供）；无则 null</summary>
    public Int32? RetryAfterSeconds { get; set; }

    /// <summary>本轮系统增量投递的能力契约与实际结果（requested/effective/fallbackReason）</summary>
    public SystemSetUpdate? SystemSetUpdate { get; set; }
}
