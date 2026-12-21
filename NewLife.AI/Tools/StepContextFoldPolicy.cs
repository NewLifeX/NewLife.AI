using NewLife.AI.Models;
using NewLife.Collections;

namespace NewLife.AI.Tools;

/// <summary>默认上下文折叠策略。只折叠非最近组，保留 assistant 与 tool 的协议配对，相邻摘要合并。</summary>
public sealed class StepContextFoldPolicy : IStepContextFoldPolicy
{
    /// <inheritdoc/>
    public Boolean TryFoldConsumedToolSteps(List<ChatMessage> workMessages, Int32 maxInput, Int32 toolsTokens)
    {
        if (workMessages == null || workMessages.Count < 4) return false;

        var folded = false;
        while (true)
        {
            if (maxInput <= 0 || TokenEstimator.EstimateTokens(workMessages) + toolsTokens < maxInput * 0.6) break;

            var group = FindEarliestFoldableGroup(workMessages);
            if (group == null) break;

            var digest = BuildFoldDigest(workMessages[group.Value.Start], workMessages.GetRange(group.Value.Start + 1, group.Value.End - group.Value.Start));
            workMessages.RemoveRange(group.Value.Start, group.Value.End - group.Value.Start + 1);

            // 与紧邻的前一条折叠摘要合并（对标 LangGraph RemoveMessage：已消费步删除/合并而非堆积），
            // 避免每轮折叠都新增长摘要消息导致摘要随轮次线性膨胀
            if (group.Value.Start > 0 && IsFoldDigest(workMessages[group.Value.Start - 1]))
            {
                var prev = workMessages[group.Value.Start - 1];
                var prevText = prev.Content as String;
                prev.Content = (prevText.IsNullOrEmpty() ? "" : prevText) + "\n" + digest.Content;
            }
            else
            {
                // 首次折叠：加头部说明（仅首个折叠摘要携带，后续合并直接追加正文避免重复）并打 FoldDigest 标记供合并识别
                digest.Content = L.T("[System] The earlier tool results below were compressed into a digest (call the tools again if details are needed):") + "\n" + (digest.Content as String);
                digest.Items["FoldDigest"] = true;
                workMessages.Insert(group.Value.Start, digest);
            }
            folded = true;
        }
        return folded;
    }

    /// <summary>定位最早可折叠工具步组 [assistant(tool_calls) + 连续 tool 结果]。仅当存在至少 2 组时，
    /// 折叠除最近一组外的组（最近组为模型待回复的活跃步骤，必须保留）；无 tool 结果的组不折叠</summary>
    /// <param name="workMessages">工作消息列表</param>
    /// <returns>最早可折叠组的下标范围 [Start, End]（含 tool 结果），无可折叠组返回 null</returns>
    private static (Int32 Start, Int32 End)? FindEarliestFoldableGroup(List<ChatMessage> workMessages)
    {
        // 收集所有 assistant(tool_calls) 组 [start, end]，end 为其后连续 tool 结果的最后一条
        var groups = new List<(Int32 Start, Int32 End)>();
        for (var i = 0; i < workMessages.Count; i++)
        {
            var msg = workMessages[i];
            if (msg == null || !msg.Role.EqualIgnoreCase("assistant")) continue;
            var tcs = msg.ToolCalls;
            if (tcs == null || tcs.Count == 0) continue;

            var j = i + 1;
            while (j < workMessages.Count && workMessages[j].Role.EqualIgnoreCase("tool")) j++;
            if (j > i + 1) groups.Add((i, j - 1));
        }

        // 至少 2 组才有可折叠对象（保留最近一组完整）
        if (groups.Count < 2) return null;
        return groups[0];
    }

    /// <summary>构建工具步组的折叠摘要正文（assistant 角色文本，不带头部说明，由调用方统一加头并支持合并）。
    /// 按 tool_call_id 配对工具名，结果做头尾预览保留要点</summary>
    /// <param name="assistant">组内 assistant 消息（含 tool_calls）</param>
    /// <param name="toolMessages">组内连续的 tool 结果消息</param>
    /// <returns>折叠摘要正文消息</returns>
    private static ChatMessage BuildFoldDigest(ChatMessage assistant, List<ChatMessage> toolMessages)
    {
        var idNames = new Dictionary<String, String>();
        if (assistant.ToolCalls != null)
        {
            foreach (var tc in assistant.ToolCalls)
            {
                if (tc?.Id != null && tc.Function?.Name != null) idNames[tc.Id] = tc.Function.Name;
            }
        }

        var sb = Pool.StringBuilder.Get();
        foreach (var tm in toolMessages)
        {
            var name = tm.ToolCallId != null && idNames.TryGetValue(tm.ToolCallId, out var n) ? n : (tm.Name ?? "tool");
            // 每条工具结果保留头尾合计 300 字符，结果做头尾预览保留要点
            var brief = TruncatePreview(tm.Content as String, 300);
            if (brief.IsNullOrEmpty()) continue;
            sb.AppendLine($"- {name}: {brief}");
        }

        return new ChatMessage
        {
            Role = "assistant",
            Content = sb.Return(true),
        };
    }

    /// <summary>判断消息是否为折叠摘要（带 FoldDigest 标记的 assistant 文本），用于相邻摘要合并识别</summary>
    /// <param name="msg">消息</param>
    /// <returns>是否为折叠摘要</returns>
    private static Boolean IsFoldDigest(ChatMessage msg)
        => msg != null && msg.Role.EqualIgnoreCase("assistant")
            && (msg.ToolCalls == null || msg.ToolCalls.Count == 0)
            && msg.Items != null && msg.Items.ContainsKey("FoldDigest");

    /// <summary>文本头尾预览。超长时保留头部与尾部各半（结论性信息常在尾部），中略并标注省略字符数；
    /// 避免盲截只留头部丢失尾部结论；代理对（emoji/生僻汉字）边界安全切分（对标 OpenAI ToolOutputTrimmer 预览策略）</summary>
    /// <param name="content">原文</param>
    /// <param name="keepChars">保留字符上限（头尾合计）</param>
    /// <returns>预览文本；不超长或 keepChars≤0 时原样返回</returns>
    private static String? TruncatePreview(String? content, Int32 keepChars)
    {
        if (String.IsNullOrWhiteSpace(content)) return content;
        if (keepChars <= 0 || content!.Length <= keepChars) return content;

        var half = Math.Max(1, keepChars / 2);
        var headLen = half;
        if (Char.IsHighSurrogate(content[headLen - 1])) headLen--;
        var tailStart = content.Length - half;
        if (Char.IsLowSurrogate(content[tailStart])) tailStart++;
        // keepChars 过小导致头尾重叠时退化为纯头部截断
        if (headLen >= tailStart) return content.Substring(0, keepChars) + "...";

        var omitted = content.Length - headLen - (content.Length - tailStart);
        var omittedText = L.T("\n...(Content too long; {0} characters in the middle were omitted, original length {1} characters; narrow the range or call the tool again for the full content)...\n", omitted, content.Length);
        return content.Substring(0, headLen) + omittedText + content.Substring(tailStart);
    }
}
