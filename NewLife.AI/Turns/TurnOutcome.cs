using NewLife.AI.Models;

namespace NewLife.AI.Turns;

/// <summary>一轮生成的最终结果视图。供校验器补充告警或元数据，也供宿主保存前检查。</summary>
public sealed class TurnOutcome
{
    /// <summary>上下文中保存本轮结果对象的键名</summary>
    public const String ContextKey = "TurnOutcome";

    /// <summary>助手消息编号，同时作为本轮编号</summary>
    public Int64 MessageId { get; set; }

    /// <summary>会话编号</summary>
    public Int64 ConversationId { get; set; }

    /// <summary>最终正文</summary>
    public String Content { get; set; } = String.Empty;

    /// <summary>最终思考内容</summary>
    public String? ThinkingContent { get; set; }

    /// <summary>完成原因</summary>
    public String? FinishReason { get; set; }

    /// <summary>用量统计</summary>
    public UsageDetails? Usage { get; set; }

    /// <summary>本轮是否出错</summary>
    public Boolean HasError { get; set; }

    /// <summary>校验告警。只记录，不修改正文</summary>
    public List<String> Warnings { get; } = [];

    /// <summary>校验元数据。交给后续处理器或宿主使用</summary>
    public IDictionary<String, Object?> Items { get; } = new Dictionary<String, Object?>(StringComparer.OrdinalIgnoreCase);
}
