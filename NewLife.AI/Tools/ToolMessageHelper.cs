using NewLife.AI.Models;

namespace NewLife.AI.Tools;

/// <summary>工具消息配对修复。保证 <c>assistant(tool_calls)</c> 与 <c>tool(result)</c> 严格配对，作为发送前的最后一道防线</summary>
/// <remarks>
/// <para>
/// OpenAI 兼容协议（DeepSeek/混元/百炼等）要求：每条 role=tool 的消息都能在紧邻的 assistant tool_calls 中找到同 id 的声明，
/// 且每个 tool_call 都要有对应结果。上下文压缩、硬截断、外部客户端裁剪历史都可能破坏该配对，
/// 腾讯云 MaaS 会直接拒绝请求（the request was rejected by an internal MaaS component）。
/// </para>
/// <para>修复策略为“丢弃不合法片段并返回统计”，不阻断请求；合法历史不做任何修改。</para>
/// </remarks>
public static class ToolMessageHelper
{
    #region 方法
    /// <summary>就地修复消息列表中的工具调用配对</summary>
    /// <remarks>
    /// 规则：
    /// <list type="number">
    /// <item>没有紧邻 <c>assistant(tool_calls)</c> 认领的 <c>tool</c> 消息（孤儿）丢弃</item>
    /// <item>同一 tool_call_id 的重复结果只保留第一条</item>
    /// <item><c>assistant.tool_calls</c> 中无 id、重复 id、无对应结果的声明丢弃</item>
    /// <item>声明被清空且无正文的 assistant 整条丢弃</item>
    /// </list>
    /// </remarks>
    /// <param name="messages">消息列表（会被就地修改，保持实例引用不变）</param>
    /// <returns>修复统计；没有不合法内容时 Changed 为 false</returns>
    public static ToolMessageRepairResult RepairToolPairs(IList<ChatMessage> messages)
    {
        var result = new ToolMessageRepairResult();
        if (messages == null || messages.Count == 0) return result;

        var output = new List<ChatMessage>(messages.Count);
        var index = 0;
        while (index < messages.Count)
        {
            var message = messages[index];
            if (message == null)
            {
                result.DroppedMessages++;
                index++;
                continue;
            }

            // 没被前面 assistant 认领的 tool 结果即孤儿（含列表首条）
            if (message.Role.EqualIgnoreCase("tool"))
            {
                result.DroppedToolResults++;
                index++;
                continue;
            }

            if (!message.Role.EqualIgnoreCase("assistant") || message.ToolCalls == null || message.ToolCalls.Count == 0)
            {
                output.Add(message);
                index++;
                continue;
            }

            // 该 assistant 之后连续的 tool 结果
            var end = index + 1;
            while (end < messages.Count && messages[end] != null && messages[end].Role.EqualIgnoreCase("tool")) end++;

            // 声明表：丢弃无 id 与重复 id 的声明
            var declared = new List<ToolCall>();
            var declaredIds = new HashSet<String>(StringComparer.Ordinal);
            foreach (var call in message.ToolCalls)
            {
                var id = call?.Id;
                if (id.IsNullOrEmpty() || !declaredIds.Add(id))
                {
                    result.DroppedToolCalls++;
                    continue;
                }
                declared.Add(call!);
            }

            // 结果按声明配对：未知 id 与重复结果丢弃
            var answered = new HashSet<String>(StringComparer.Ordinal);
            var keptTools = new List<ChatMessage>();
            for (var i = index + 1; i < end; i++)
            {
                var tool = messages[i];
                var id = tool.ToolCallId;
                if (id.IsNullOrEmpty() || !declaredIds.Contains(id) || !answered.Add(id))
                {
                    result.DroppedToolResults++;
                    continue;
                }
                keptTools.Add(tool);
            }

            // 没有结果的声明一并丢弃（上游要求每个 tool_call 必须有应答）
            var keptCalls = new List<ToolCall>(declared.Count);
            foreach (var call in declared)
            {
                if (answered.Contains(call.Id))
                    keptCalls.Add(call);
                else
                    result.DroppedToolCalls++;
            }

            // 声明清空且无正文：该 assistant 已无信息量，整条丢弃
            if (keptCalls.Count == 0 && !HasContent(message))
            {
                result.DroppedMessages++;
                index = end;
                continue;
            }

            message.ToolCalls = keptCalls.Count > 0 ? keptCalls : null;
            output.Add(message);
            output.AddRange(keptTools);
            index = end;
        }

        if (output.Count != messages.Count)
        {
            messages.Clear();
            foreach (var item in output) messages.Add(item);
        }

        return result;
    }

    /// <summary>判断消息是否携带可见正文（文本或多模态内容）</summary>
    /// <param name="message">消息</param>
    /// <returns>有正文返回 true</returns>
    private static Boolean HasContent(ChatMessage message)
    {
        if (message.Contents != null && message.Contents.Count > 0) return true;
        if (message.Content is String text) return !text.IsNullOrEmpty();
        return message.Content != null;
    }
    #endregion
}

/// <summary>工具消息配对修复统计</summary>
public struct ToolMessageRepairResult
{
    /// <summary>丢弃的消息条数。含空消息与声明清空后无正文的 assistant</summary>
    public Int32 DroppedMessages { get; set; }

    /// <summary>丢弃的 tool 结果条数。含孤儿结果与重复结果</summary>
    public Int32 DroppedToolResults { get; set; }

    /// <summary>丢弃的 tool_call 声明数。含无 id、重复 id 与无对应结果的声明</summary>
    public Int32 DroppedToolCalls { get; set; }

    /// <summary>是否发生了修复</summary>
    public Boolean Changed => DroppedMessages > 0 || DroppedToolResults > 0 || DroppedToolCalls > 0;

    /// <summary>返回统计摘要</summary>
    /// <returns>统计摘要</returns>
    public override String ToString() => $"DroppedMessages={DroppedMessages}, DroppedToolResults={DroppedToolResults}, DroppedToolCalls={DroppedToolCalls}";
}
