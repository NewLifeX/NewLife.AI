using System.Text;
using NewLife.Data;
using NewLife.Serialization;

namespace NewLife.ChatAI.Services;

/// <summary>模型设置（ModelConfig.Settings）的对话能力扩展项</summary>
/// <remarks>
/// 与嵌入模型的 <see cref="NewLife.AI.Models.EmbeddingModelSetting"/> 共用 Settings 字段，未知键由 <see cref="Items"/> 承载。
/// 可用设置项：
/// <list type="bullet">
///   <item><c>TextToolProtocol</c> — 文本工具协议。取值 "mindie" 表示华为 MindIE 兼容模式（该部署上 Qwen、DeepSeek 等模型都不支持原生 tool_calls，
///   历史带 tool_calls 会被 422 拒绝，工具调用只输出在正文里）；"qwen3" 为其别名。示例：{"TextToolProtocol":"mindie"}</item>
///   <item><c>SystemUpdateMode</c> — 系统更新投递方式。仅 "in-history" 表示允许把新增系统段作为历史中的 system 消息追加；
///   缺省、未知值或 "merge-at-top" 均回退为合并到首条 system。示例：{"SystemUpdateMode":"in-history"}</item>
///   <item><c>ToolUpdateMode</c> — 工具新增投递方式。仅 "addition-only" 或 "in-history" 表示声明支持增量工具声明；
///   缺省或未知值回退为当前全量工具表。示例：{"ToolUpdateMode":"addition-only"}</item>
/// </list>
/// </remarks>
internal sealed class ChatModelSetting : IExtend
{
    /// <summary>文本工具协议。null/"none" 表示不启用</summary>
    public String? TextToolProtocol { get; set; }

    /// <summary>系统更新投递方式。"in-history" 表示允许历史内追加，其余回退顶部合并</summary>
    public String? SystemUpdateMode { get; set; }

    /// <summary>工具新增投递方式。"addition-only" 或 "in-history" 表示允许增量声明，其余回退全量工具表</summary>
    public String? ToolUpdateMode { get; set; }

    /// <summary>无法识别的额外设置项，保持原样回传</summary>
    public IDictionary<String, Object?> Items { get; set; } = new Dictionary<String, Object?>();

    /// <summary>索引器。Items 被置 null 时 get 返回 null、set 自动创建，防空异常</summary>
    public Object? this[String key]
    {
        get => Items != null && Items.TryGetValue(key, out var value) ? value : null;
        set => (Items ??= new Dictionary<String, Object?>())[key] = value;
    }
}

/// <summary>文本工具协议适配工具。面向不支持 OpenAI 原生工具消息的上游，把工具交互降级为纯文本往返</summary>
/// <remarks>
/// 触发背景：华为 MindIE 等上游拒绝历史消息中的 tool_calls 字段（"Messages token length ... got 0"），
/// 且不会把模型输出的工具调用解析成原生 tool_calls。本类负责：
/// 入站把 assistant.tool_calls 改写为 &lt;tool_call&gt; 文本、tool 结果改写为 &lt;tool_response&gt; 用户消息；
/// 出站由 <see cref="Qwen3ToolCallParser"/> 把正文中的工具调用文本还原为原生 tool_calls。
/// 是否启用由模型 Settings 的 TextToolProtocol 控制，不影响其它模型。
/// </remarks>
internal static class TextToolProtocol
{
    /// <summary>Qwen3-Coder 文本工具格式</summary>
    public const String Qwen3 = "qwen3";

    /// <summary>华为 MindIE 兼容模式。按上游部署命名：同一 MindIE 上的 Qwen、DeepSeek 等模型行为一致</summary>
    public const String MindIE = "mindie";

    private const String ToolResponseStart = "<tool_response>";
    private const String ToolResponseEnd = "</tool_response>";

    /// <summary>读取模型配置的文本工具协议；未配置或无法识别返回 null</summary>
    /// <param name="model">模型配置</param>
    /// <returns>小写协议名</returns>
    public static String? GetProtocol(ModelConfig model)
    {
        if (model == null || model.Settings.IsNullOrEmpty()) return null;

        try
        {
            var setting = model.Settings.ToJsonEntity<ChatModelSetting>();
            var value = setting?.TextToolProtocol;
            return value.IsNullOrEmpty() ? null : value.Trim().ToLowerInvariant();
        }
        catch
        {
            return null;
        }
    }

    /// <summary>判断模型是否启用文本工具协议适配</summary>
    /// <param name="model">模型配置</param>
    /// <returns>是否启用</returns>
    public static Boolean IsEnabled(ModelConfig model)
    {
        var protocol = GetProtocol(model);
        return protocol == MindIE || protocol == Qwen3 || protocol == "text" || protocol == "true";
    }

    /// <summary>入站消息改写。带 ToolCalls 的 assistant 消息折叠为文本，tool 结果消息改为带 &lt;tool_response&gt; 的用户消息；
    /// 无需改写的消息原样返回（保持引用）</summary>
    /// <param name="message">原始消息</param>
    /// <returns>改写后的消息或原消息</returns>
    public static AiChatMessage RewriteMessage(AiChatMessage message)
    {
        if (message == null) return null!;

        if (message.ToolCalls is { Count: > 0 })
        {
            var sb = new StringBuilder();
            var text = GetContentText(message.Content);
            if (!text.IsNullOrEmpty()) sb.Append(text).Append('\n');
            foreach (var call in message.ToolCalls) AppendToolCall(sb, call);

            return new AiChatMessage
            {
                Role = message.Role.IsNullOrEmpty() ? "assistant" : message.Role,
                Content = sb.ToString(),
                Name = message.Name,
                ReasoningContent = message.ReasoningContent,
            };
        }

        if ("tool".EqualIgnoreCase(message.Role))
        {
            return new AiChatMessage
            {
                Role = "user",
                Content = ToolResponseStart + "\n" + GetContentText(message.Content) + "\n" + ToolResponseEnd,
            };
        }

        return message;
    }

    /// <summary>把单条工具调用追加为 Qwen3-Coder 文本格式</summary>
    /// <param name="sb">目标缓冲</param>
    /// <param name="call">工具调用</param>
    private static void AppendToolCall(StringBuilder sb, ToolCall call)
    {
        sb.Append(Qwen3ToolCallParser.StartTag).Append('\n');
        sb.Append("<function=").Append(call.Function?.Name ?? "").Append(">\n");

        var args = ParseArguments(call.Function?.Arguments);
        if (args != null)
        {
            foreach (var kv in args)
            {
                sb.Append("<parameter=").Append(kv.Key).Append(">\n");
                sb.Append(kv.Value is String str ? str : kv.Value.ToJson());
                sb.Append('\n').Append("</parameter>\n");
            }
        }

        sb.Append("</function>\n");
        sb.Append(Qwen3ToolCallParser.EndTag).Append('\n');
    }

    /// <summary>解析工具调用参数 JSON。空串或对象以外形态返回 null（不写入任何参数）</summary>
    private static IDictionary<String, Object>? ParseArguments(String? json)
    {
        if (json.IsNullOrEmpty() || json == "{}") return null;

        try
        {
            return new JsonParser(json).Decode() as IDictionary<String, Object>;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>提取消息文本。多模态内容只取文本片段，无法识别的形态回退 ToString</summary>
    /// <param name="content">消息内容</param>
    /// <returns>纯文本</returns>
    private static String GetContentText(Object? content)
    {
        if (content == null) return String.Empty;
        if (content is String str) return str;

        var contents = AiChatMessage.ParseMultimodalContent(content);
        if (contents is { Count: > 0 })
        {
            var sb = new StringBuilder();
            foreach (var item in contents)
            {
                if (item is TextContent text && !text.Text.IsNullOrEmpty())
                {
                    if (sb.Length > 0) sb.Append('\n');
                    sb.Append(text.Text);
                }
            }
            if (sb.Length > 0) return sb.ToString();
        }

        return content.ToString() ?? String.Empty;
    }
}
