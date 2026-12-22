using NewLife.AI.Clients;
using NewLife.AI.Models;
using NewLife.Collections;
using NewLife.Log;

namespace NewLife.AI.Tools;

/// <summary>累计工具循环各轮模型调用的 Token 用量，不保存请求级状态</summary>
internal static class ToolUsageAccumulator
{
    /// <summary>累加每轮 LLM 调用的 Token 用量（N 次工具调用 = N+1 次 LLM 调用，每轮都有独立 Usage）。
    /// API 缺失 Usage 时回退基于工作消息的字符估算</summary>
    /// <param name="accumulated">既有累计值（跨轮，可为 null）</param>
    /// <param name="usage">本轮 Usage，可为 null（缺失时走回退估算）</param>
    /// <param name="workMessages">当前工作消息（回退估算依据）</param>
    /// <param name="state">本次请求的运行状态</param>
    /// <returns>累加后的新累计值（缺失时返回原值）</returns>
    public static UsageDetails? AccumulateUsage(UsageDetails? accumulated, UsageDetails? usage, List<ChatMessage> workMessages, ToolStepRunState state)
    {
        if (usage != null)
        {
            DefaultSpan.Current?.AppendTag($"Tokens: {usage.InputTokens}+{usage.OutputTokens}={usage.TotalTokens}");
            return accumulated?.Add(usage) ?? usage;
        }

        state.FallbackEstimatedTokens += TokenEstimator.EstimateTokens(workMessages);
        return accumulated;
    }

    /// <summary>累计非流式一轮调用的用量；服务商未返回 Usage 时按请求消息、输出与工具调用参数估算</summary>
    /// <param name="accumulated">此前轮次的累计用量</param>
    /// <param name="response">本轮模型响应</param>
    /// <param name="workMessages">本轮发送的工作消息</param>
    /// <param name="toolsTokens">工具定义的 Token 估算</param>
    /// <param name="state">本次运行状态</param>
    /// <returns>累计用量</returns>
    public static UsageDetails? AccumulateResponseUsage(UsageDetails? accumulated, IChatResponse response, List<ChatMessage> workMessages, Int32 toolsTokens, ToolStepRunState state)
    {
        if (response.Usage != null) return accumulated?.Add(response.Usage) ?? response.Usage;

        var msg = response.Messages?.FirstOrDefault()?.Message ?? response.Messages?.FirstOrDefault()?.Delta;
        var contentSb = Pool.StringBuilder.Get();
        contentSb.Append(response.Text);
        var reasoningSb = Pool.StringBuilder.Get();
        if (msg?.ReasoningContent is { Length: > 0 } reasoning) reasoningSb.Append(reasoning);
        List<ToolCall> toolCalls = msg?.ToolCalls?.ToList() ?? [];
        var usage = EstimateRoundUsage(workMessages, toolsTokens, contentSb, reasoningSb, toolCalls);
        contentSb.Return(true);
        reasoningSb.Return(true);
        return AccumulateUsage(accumulated, usage, workMessages, state);
    }

    /// <summary>整轮未返回 Usage 时按请求消息、工具定义与本轮输出文本估算消耗。
    /// 估算结果标记 <see cref="UsageDetails.Estimated"/>，仅供界面展示，不代表计费数据</summary>
    public static UsageDetails? EstimateRoundUsage(List<ChatMessage> workMessages, Int32 toolsTokens, System.Text.StringBuilder contentSb, System.Text.StringBuilder reasoningSb, List<ToolCall> toolCalls)
    {
        if (workMessages.Count == 0) return null;

        var input = TokenEstimator.EstimateTokens(workMessages) + toolsTokens;
        var output = TokenEstimator.EstimateTokens(contentSb.ToString()) + TokenEstimator.EstimateTokens(reasoningSb.ToString());
        foreach (var tc in toolCalls)
        {
            var args = tc.Function?.Arguments;
            if (!args.IsNullOrEmpty()) output += TokenEstimator.EstimateTokens(args);
        }

        return new UsageDetails
        {
            InputTokens = input,
            OutputTokens = output,
            TotalTokens = input + output,
            Estimated = true,
        };
    }
}
