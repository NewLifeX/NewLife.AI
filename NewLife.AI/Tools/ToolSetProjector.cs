using System;
using System.Collections.Generic;
using System.Linq;
using NewLife.AI.Models;
using NewLife.Serialization;

namespace NewLife.AI.Tools;

/// <summary>工具集相对上一步的变化类型</summary>
public enum ToolSetChange
{
    /// <summary>首个步骤的初始工具集</summary>
    Initial = 0,

    /// <summary>与上一步完全一致</summary>
    Unchanged = 1,

    /// <summary>旧工具定义与顺序保持不变，仅在末尾追加了新增工具</summary>
    Append = 2,

    /// <summary>出现删除、重排、同名定义变化或全量模式变化，按当前完整工具表重建基线</summary>
    Reset = 3,
}

/// <summary>一次工具集更新的投影结果。Tools 是本步逻辑累计的完整有序工具表，不会只发送新增工具的裸列表。</summary>
public sealed class ToolSetUpdate
{
    /// <summary>模型设置声明的工具更新模式</summary>
    public ChatToolUpdateMode RequestedMode { get; init; }

    /// <summary>本次实际采用的模式。原生 InHistory 纯追加为 InHistory，原生 Reset 回退顶层完整工具表为 FullList；能力不支持时降级为 AdditionOnly</summary>
    public ChatToolUpdateMode EffectiveMode { get; init; }

    /// <summary>本次变化类型</summary>
    public ToolSetChange Change { get; init; }

    /// <summary>本步逻辑累计的完整有序工具表；FullList/AdditionOnly 直接作为顶层 tools 发送，InHistory 追加时顶层 tools 保持基线、新增定义写入历史；最终强制回答时为空</summary>
    public IReadOnlyList<ChatTool> Tools { get; init; } = [];

    /// <summary>相对上一步新增的工具定义</summary>
    public IReadOnlyList<ChatTool> Added { get; init; } = [];

    /// <summary>相对上一步消失的工具名</summary>
    public IReadOnlyList<String> Removed { get; init; } = [];

    /// <summary>同名但定义发生变化的工具名</summary>
    public IReadOnlyList<String> Changed { get; init; } = [];

    /// <summary>相对顺序发生变化的保留工具名</summary>
    public IReadOnlyList<String> Reordered { get; init; } = [];

    /// <summary>降级原因；未降级为空</summary>
    public String? FallbackReason { get; init; }
}

/// <summary>工具集投影。把上一步与本步的可见工具按模型声明能力投影为安全的发送列表。</summary>
/// <remarks>
/// <para>FullList：任何变化都发送当前完整工具表并重建基线。</para>
/// <para>AdditionOnly：只有旧工具的名称、顺序、完整定义逐项未变且仅在末尾出现新工具时，才发送旧表加新增工具；
/// 其余任何变化立即回退为当前完整工具表。发送的始终是累计完整工具表。</para>
/// <para>InHistory：只有协议客户端明确确认支持（<see cref="ToolHistorySupport.Supported"/>）时才保持原生 InHistory；
/// 新工具仅在末尾追加时由循环写入历史内声明并保持顶层 tools 不变，删除、重排或同名定义变化时回退顶层完整工具表并清理前史声明。
/// 其余协议、代理、未知模型等未获确认的请求降级为 AdditionOnly，并在结果中保留
/// <see cref="ToolSetUpdate.RequestedMode"/> 与明确的 <see cref="ToolSetUpdate.FallbackReason"/>，不伪造历史工具消息。</para>
/// </remarks>
public static class ToolSetProjector
{
    /// <summary>历史内工具声明尚未被当前适配器支持时的降级原因</summary>
    public const String InHistoryFallbackReason = ToolHistoryFallbackReasons.NotSupported;

    /// <summary>计算本步的工具发送列表与变化分类</summary>
    /// <param name="previous">上一步实际发送的有序工具表；首步传 null 或空集合</param>
    /// <param name="current">本步从提供者重新扫描得到的当前完整有序工具表</param>
    /// <param name="requestedMode">模型声明要求的工具更新模式</param>
    /// <param name="historySupport">协议客户端对该模型的原生历史内工具追加能力探测结果；null 表示不支持</param>
    /// <returns>投影结果；Tools 是本步逻辑累计的完整工具表，InHistory 追加时新增定义写入历史而顶层 tools 保持基线</returns>
    public static ToolSetUpdate Build(IReadOnlyList<ChatTool>? previous, IReadOnlyList<ChatTool>? current, ChatToolUpdateMode requestedMode, ToolHistorySupport? historySupport = null)
    {
        var curr = current ?? [];
        var nativeInHistory = requestedMode == ChatToolUpdateMode.InHistory && historySupport?.Supported == true;
        var effective = requestedMode;
        String? fallback = null;
        if (requestedMode == ChatToolUpdateMode.InHistory && !nativeInHistory)
        {
            effective = ChatToolUpdateMode.AdditionOnly;
            fallback = historySupport?.FallbackReason;
            if (fallback.IsNullOrEmpty()) fallback = InHistoryFallbackReason;
        }

        if (previous == null || previous.Count == 0)
        {
            return new ToolSetUpdate
            {
                RequestedMode = requestedMode,
                EffectiveMode = effective,
                Change = ToolSetChange.Initial,
                Tools = curr.ToList(),
                Added = curr.ToList(),
                FallbackReason = fallback,
            };
        }

        var prev = previous;
        var prevNames = prev.Select(NameOf).ToList();
        var currNames = curr.Select(NameOf).ToList();
        var prevByName = Index(prev);
        var currByName = Index(curr);
        var hasUnnamed = prevNames.Any(n => n.Length == 0) || currNames.Any(n => n.Length == 0);

        var removed = new List<String>();
        var changed = new List<String>();
        var reordered = new List<String>();
        var added = new List<ChatTool>();

        foreach (var tool in prev)
        {
            var name = NameOf(tool);
            if (name.Length == 0) continue;
            if (!currByName.TryGetValue(name, out var now))
                removed.Add(name);
            else if (!String.Equals(Canonical(tool), Canonical(now), StringComparison.Ordinal))
                changed.Add(name);
        }
        foreach (var tool in curr)
        {
            var name = NameOf(tool);
            if (name.Length == 0 || !prevByName.ContainsKey(name))
                added.Add(tool);
        }

        // 仅比较两边都保留的工具相对顺序；新增工具在 current 中插入的位置不影响“旧前缀未重排”的判定
        var survivorsPrev = prevNames.Where(n => n.Length > 0 && currByName.ContainsKey(n)).ToList();
        var survivorsCurr = currNames.Where(n => n.Length > 0 && prevByName.ContainsKey(n)).ToList();
        if (!survivorsPrev.SequenceEqual(survivorsCurr, StringComparer.OrdinalIgnoreCase))
        {
            for (var i = 0; i < survivorsCurr.Count; i++)
            {
                if (i >= survivorsPrev.Count || !String.Equals(survivorsCurr[i], survivorsPrev[i], StringComparison.OrdinalIgnoreCase))
                    reordered.Add(survivorsCurr[i]);
            }
        }

        var hasChange = removed.Count > 0 || changed.Count > 0 || reordered.Count > 0 || added.Count > 0 || prev.Count != curr.Count;
        if (!hasChange && !hasUnnamed)
        {
            return new ToolSetUpdate
            {
                RequestedMode = requestedMode,
                EffectiveMode = effective,
                Change = ToolSetChange.Unchanged,
                Tools = curr.ToList(),
                FallbackReason = fallback,
            };
        }

        if ((effective == ChatToolUpdateMode.AdditionOnly || effective == ChatToolUpdateMode.InHistory) && !hasUnnamed
            && removed.Count == 0 && changed.Count == 0 && reordered.Count == 0 && added.Count > 0)
        {
            // 旧前缀保持原对象顺序与定义；新增工具统一追加在末尾，保证发送列表以旧列表为精确前缀
            var appended = new List<ChatTool>(prev.Count + added.Count);
            appended.AddRange(prev);
            appended.AddRange(added);
            return new ToolSetUpdate
            {
                RequestedMode = requestedMode,
                EffectiveMode = effective,
                Change = ToolSetChange.Append,
                Tools = appended,
                Added = added,
                Removed = removed,
                Changed = changed,
                Reordered = reordered,
                FallbackReason = fallback,
            };
        }

        // 原生 InHistory 遇到删除、重排、同名定义变化或未命名工具时必须在本步回退顶层完整工具表并清理前史声明，
        // 因此本步实际投递模式是 FullList，降级原因与“不支持能力”的原因分开记录。
        if (nativeInHistory)
        {
            return new ToolSetUpdate
            {
                RequestedMode = requestedMode,
                EffectiveMode = ChatToolUpdateMode.FullList,
                Change = ToolSetChange.Reset,
                Tools = curr.ToList(),
                Added = added,
                Removed = removed,
                Changed = changed,
                Reordered = reordered,
                FallbackReason = ToolHistoryFallbackReasons.ResetFallsBackToFullList,
            };
        }

        return new ToolSetUpdate
        {
            RequestedMode = requestedMode,
            EffectiveMode = effective,
            Change = ToolSetChange.Reset,
            Tools = curr.ToList(),
            Added = added,
            Removed = removed,
            Changed = changed,
            Reordered = reordered,
            FallbackReason = fallback,
        };
    }

    private static String NameOf(ChatTool tool) => tool?.Function?.Name ?? String.Empty;

    private static String Canonical(ChatTool tool) => tool.ToJson();

    private static Dictionary<String, ChatTool> Index(IReadOnlyList<ChatTool> tools)
    {
        var map = new Dictionary<String, ChatTool>(StringComparer.OrdinalIgnoreCase);
        foreach (var tool in tools)
        {
            var name = NameOf(tool);
            if (name.Length > 0) map[name] = tool;
        }
        return map;
    }
}
