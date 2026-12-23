using NewLife.AI.Models;

namespace NewLife.AI.Tools;

/// <summary>流式工具调用增量合并规则。网关默认透传与步骤工具循环共用同一套 index 优先、id 兜底、再顺序兜底的累积逻辑</summary>
/// <remarks>
/// <para>OpenAI 兼容流通常首片带 id/name，后续分片只有 index 与 arguments。只按 id 合并会把后续分片当成新调用，
/// 导致单调用参数被拆散、并行调用参数串线。本规则优先按 index 定位，其次按 id 兜底，再回退到最近的无 index 条目或最后一条。</para>
/// <para>每个调用只累积为一条记录；调用方只在整轮结束后发完整终态，不把中间分片当成完整工具调用。</para>
/// </remarks>
public static class ToolCallDeltaMerger
{
    /// <summary>合并一个流式 tool_call 增量到收集列表</summary>
    /// <param name="collector">累积列表</param>
    /// <param name="delta">增量工具调用</param>
    public static void Merge(List<ToolCall> collector, ToolCall delta)
    {
        if (collector == null || delta == null) return;

        ToolCall? existing = null;

        // 1. index 优先：后续分片通常只有 index 与 arguments。
        //    但 Anthropic/Bedrock 流式会把并行工具都标成 index=0 并携带各自 id，此时 index 相同不代表同一次调用，
        //    只有 index 相同且 id 不冲突（任一为空或相同）才按 index 合并。
        if (delta.Index != null)
            existing = collector.LastOrDefault(t => t.Index == delta.Index
                && (delta.Id.IsNullOrEmpty() || t.Id.IsNullOrEmpty() || t.Id == delta.Id));
        // 2. id 兜底：首片可能没有 index，或个别网关只在后续补 id
        if (existing == null && !String.IsNullOrEmpty(delta.Id))
            existing = collector.FirstOrDefault(t => t.Id == delta.Id);
        // 3. 首块无 Id、后续才补 Id 的网关：合并到最近的空 Id 条目（index 存在时只找 index 缺失的条目）
        if (existing == null && !String.IsNullOrEmpty(delta.Id))
            existing = collector.LastOrDefault(t => t.Id.IsNullOrEmpty() && (delta.Index == null || t.Index == null || t.Index == delta.Index));
        // 4. 顺序兜底：带 index 的续片遇到首片缺 index 的并行条目时，按“续片首次出现的顺序”依次接回
        //    尚未编号的条目。不能把原始 index 数值当成列表下标：部分网关使用 1 基或稀疏编号。
        //    该规则要求首片与后续首现顺序一致；若上游在首片缺 index 时还乱序发续片，协议本身已无法唯一还原。
        if (existing == null && delta.Index != null && String.IsNullOrEmpty(delta.Id))
            existing = collector.FirstOrDefault(t => t.Index == null);
        if (existing == null && String.IsNullOrEmpty(delta.Id) && delta.Index == null && collector.Count > 0)
            existing = collector[^1];

        if (existing == null)
        {
            // 首块可能无 Id（部分网关只发 index 或两者都不带），无 Id 也需创建条目，
            // 否则该工具调用的所有后续增量块都会因收集器为空而丢失（A-73）
            collector.Add(new ToolCall
            {
                Index = delta.Index,
                Id = delta.Id ?? String.Empty,
                Type = delta.Type,
                Function = new FunctionCall
                {
                    Name = delta.Function?.Name ?? String.Empty,
                    Arguments = delta.Function?.Arguments ?? String.Empty,
                },
            });
            return;
        }

        if (existing.Index == null && delta.Index != null)
            existing.Index = delta.Index;
        if (existing.Id.IsNullOrEmpty() && !String.IsNullOrEmpty(delta.Id))
            existing.Id = delta.Id;
        if (existing.Type.IsNullOrEmpty() && !delta.Type.IsNullOrEmpty())
            existing.Type = delta.Type;

        if (delta.Function != null)
        {
            existing.Function ??= new FunctionCall();
            if (!String.IsNullOrEmpty(delta.Function.Name))
            {
                // 有些协议（Anthropic/Bedrock 流式）每个参数分片都重复完整工具名，不能直接追加；
                // 同时兼容少数网关首块给前缀、后续给完整名或短分片的形态。
                var name = existing.Function.Name;
                var deltaName = delta.Function.Name;
                if (String.IsNullOrEmpty(name) || deltaName.StartsWith(name, StringComparison.Ordinal))
                    existing.Function.Name = deltaName;
                else if (!name.EndsWith(deltaName, StringComparison.Ordinal) && !name.Contains(deltaName, StringComparison.Ordinal))
                    existing.Function.Name = name + deltaName;
            }
            if (!String.IsNullOrEmpty(delta.Function.Arguments))
                existing.Function.Arguments += delta.Function.Arguments;
        }
    }
}
