#nullable enable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using NewLife.Serialization;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>工具集投影测试：所有顶层投递模式纯新增均保持旧前缀、提供者单独重排不重建已发送列表，删除或定义变化回退完整工具表，InHistory 原生追加及未获确认时降级为仅追加。</summary>
[DisplayName("工具集更新投影")]
public class ToolSetProjectorTests
{
    private static ChatTool Tool(String name, String description = "d", String? property = null)
        => new()
        {
            Type = "function",
            Function = new FunctionDefinition
            {
                Name = name,
                Description = description,
                Parameters = property == null ? null : new Dictionary<String, Object?> { ["type"] = "object", ["x"] = property },
            },
        };

    private static String[] Names(IEnumerable<ChatTool> tools) => tools.Select(t => t.Function!.Name).ToArray();

    [Fact]
    [DisplayName("初始：首步发送当前完整工具表，InHistory 声明保留并记录降级原因")]
    public void Build_Initial_ReturnsCurrentTools()
    {
        var current = new[] { Tool("alpha"), Tool("beta") };

        var full = ToolSetProjector.Build(null, current, ChatToolUpdateMode.FullList);
        Assert.Equal(ToolSetChange.Initial, full.Change);
        Assert.Equal(ChatToolUpdateMode.FullList, full.EffectiveMode);
        Assert.Equal(["alpha", "beta"], Names(full.Tools));
        Assert.Null(full.FallbackReason);

        var inHistory = ToolSetProjector.Build(null, current, ChatToolUpdateMode.InHistory);
        Assert.Equal(ToolSetChange.Initial, inHistory.Change);
        Assert.Equal(ChatToolUpdateMode.InHistory, inHistory.RequestedMode);
        Assert.Equal(ChatToolUpdateMode.AdditionOnly, inHistory.EffectiveMode);
        Assert.Equal(ToolSetProjector.InHistoryFallbackReason, inHistory.FallbackReason);
        Assert.Equal(["alpha", "beta"], Names(inHistory.Tools));
    }

    [Fact]
    [DisplayName("未变化：同内容新对象仍判定 Unchanged")]
    public void Build_Unchanged_IgnoresObjectIdentity()
    {
        var previous = new[] { Tool("alpha"), Tool("beta") };
        var current = new[] { Tool("alpha"), Tool("beta") };

        var update = ToolSetProjector.Build(previous, current, ChatToolUpdateMode.AdditionOnly);

        Assert.Equal(ToolSetChange.Unchanged, update.Change);
        Assert.Empty(update.Added);
        Assert.Empty(update.Removed);
        Assert.Empty(update.Changed);
        Assert.Empty(update.Reordered);
        Assert.Equal(["alpha", "beta"], Names(update.Tools));
    }

    [Fact]
    [DisplayName("仅追加：AdditionOnly 发送旧列表前缀加新增，旧对象引用与顺序保持不变")]
    public void Build_Append_KeepsPreviousPrefixAndAppends()
    {
        var previous = new[] { Tool("alpha"), Tool("beta") };
        var current = new[] { Tool("alpha"), Tool("beta"), Tool("gamma", "new") };

        var update = ToolSetProjector.Build(previous, current, ChatToolUpdateMode.AdditionOnly);

        Assert.Equal(ToolSetChange.Append, update.Change);
        Assert.Equal(["alpha", "beta", "gamma"], Names(update.Tools));
        Assert.Same(previous[0], update.Tools[0]);
        Assert.Same(previous[1], update.Tools[1]);
        Assert.Same(current[2], update.Added.Single());
        Assert.Equal(["gamma"], Names(update.Added));
    }

    [Fact]
    [DisplayName("仅追加：新工具在当前表中间出现也统一挪到末尾，保证旧前缀不动")]
    public void Build_Append_NewToolInMiddle_IsMovedToEnd()
    {
        var previous = new[] { Tool("alpha"), Tool("beta") };
        var current = new[] { Tool("alpha"), Tool("gamma"), Tool("beta") };

        var update = ToolSetProjector.Build(previous, current, ChatToolUpdateMode.AdditionOnly);

        Assert.Equal(ToolSetChange.Append, update.Change);
        Assert.Equal(["alpha", "beta", "gamma"], Names(update.Tools));
        Assert.Equal(["gamma"], Names(update.Added));
        Assert.Empty(update.Reordered);
    }

    [Fact]
    [DisplayName("全量模式：新工具出现在当前表中间也追加到末尾，旧前缀顺序不变")]
    public void Build_FullList_AppendsToEndKeepsPreviousPrefix()
    {
        var previous = new[] { Tool("alpha"), Tool("beta") };
        var current = new[] { Tool("alpha"), Tool("gamma"), Tool("beta") };

        var update = ToolSetProjector.Build(previous, current, ChatToolUpdateMode.FullList);

        Assert.Equal(ToolSetChange.Append, update.Change);
        Assert.Equal(ChatToolUpdateMode.FullList, update.RequestedMode);
        Assert.Equal(ChatToolUpdateMode.FullList, update.EffectiveMode);
        Assert.Equal(["alpha", "beta", "gamma"], Names(update.Tools));
        Assert.Equal(["gamma"], Names(update.Added));
        Assert.Empty(update.Reordered);
        Assert.Null(update.FallbackReason);
        Assert.Same(previous[0], update.Tools[0]);
        Assert.Same(previous[1], update.Tools[1]);
    }

    [Fact]
    [DisplayName("删除：AdditionOnly 不能只删一条，回退当前完整工具表")]
    public void Build_Removed_Resets()
    {
        var previous = new[] { Tool("alpha"), Tool("beta") };
        var current = new[] { Tool("alpha") };

        var update = ToolSetProjector.Build(previous, current, ChatToolUpdateMode.AdditionOnly);

        Assert.Equal(ToolSetChange.Reset, update.Change);
        Assert.Equal(["alpha"], Names(update.Tools));
        Assert.Equal(["beta"], update.Removed);
    }

    [Fact]
    [DisplayName("提供者仅重排旧工具：已发送列表不变，不触发 Reset")]
    public void Build_ProviderReorderedOnly_UnchangedPreservesPreviousOrder()
    {
        var previous = new[] { Tool("alpha"), Tool("beta"), Tool("gamma") };
        var current = new[] { Tool("beta"), Tool("alpha"), Tool("gamma") };

        var update = ToolSetProjector.Build(previous, current, ChatToolUpdateMode.AdditionOnly);

        Assert.Equal(ToolSetChange.Unchanged, update.Change);
        Assert.Equal(["alpha", "beta", "gamma"], Names(update.Tools));
        Assert.Empty(update.Reordered);
        Assert.Empty(update.Added);
        Assert.Empty(update.Removed);
        Assert.Empty(update.Changed);
    }

    [Fact]
    [DisplayName("追加后的下一步：提供者把新增工具放回原位，仍保持稳定追加顺序")]
    public void Build_AfterAppend_ProviderMovesAddedToolBack_PreservesStableOrder()
    {
        var initial = new[] { Tool("alpha"), Tool("beta"), Tool("gamma") };
        var providerWithDelta = new[] { Tool("alpha"), Tool("delta"), Tool("beta"), Tool("gamma") };
        var appended = ToolSetProjector.Build(initial, providerWithDelta, ChatToolUpdateMode.FullList);
        Assert.Equal(ToolSetChange.Append, appended.Change);
        Assert.Equal(["alpha", "beta", "gamma", "delta"], Names(appended.Tools));

        var next = ToolSetProjector.Build(appended.Tools, providerWithDelta, ChatToolUpdateMode.FullList);

        Assert.Equal(ToolSetChange.Unchanged, next.Change);
        Assert.Equal(["alpha", "beta", "gamma", "delta"], Names(next.Tools));
        Assert.Empty(next.Added);
        Assert.Empty(next.Reordered);
    }

    [Fact]
    [DisplayName("删除或定义变化与新增同时出现：仍按当前完整工具表重建基线")]
    public void Build_StructuralChangeWithAddition_Resets()
    {
        var previous = new[] { Tool("alpha", "v1"), Tool("beta") };
        var current = new[] { Tool("alpha", "v2"), Tool("gamma"), Tool("beta") };

        var update = ToolSetProjector.Build(previous, current, ChatToolUpdateMode.FullList);

        Assert.Equal(ToolSetChange.Reset, update.Change);
        Assert.Equal(["alpha", "gamma", "beta"], Names(update.Tools));
        Assert.Equal(["alpha"], update.Changed);
        Assert.Equal(["gamma"], Names(update.Added));
    }

    [Fact]
    [DisplayName("定义变化：同名工具改描述或参数回退完整工具表")]
    public void Build_ChangedDefinition_Resets()
    {
        var previous = new[] { Tool("alpha", "v1", "old"), Tool("beta") };
        var current = new[] { Tool("alpha", "v1", "new"), Tool("beta") };

        var update = ToolSetProjector.Build(previous, current, ChatToolUpdateMode.AdditionOnly);

        Assert.Equal(ToolSetChange.Reset, update.Change);
        Assert.Equal(["alpha"], update.Changed);
        Assert.Equal("new", ((IDictionary<String, Object?>)current[0].Function!.Parameters!)["x"]);
        Assert.Equal(ToJson(current[0]), ToJson(update.Tools[0]));
    }

    [Fact]
    [DisplayName("InHistory：当前没有原生历史内声明，纯追加降级为 AdditionOnly 并附降级原因")]
    public void Build_InHistory_DegradesToAdditionOnly()
    {
        var previous = new[] { Tool("alpha") };
        var current = new[] { Tool("alpha"), Tool("beta") };

        var update = ToolSetProjector.Build(previous, current, ChatToolUpdateMode.InHistory);

        Assert.Equal(ToolSetChange.Append, update.Change);
        Assert.Equal(ChatToolUpdateMode.InHistory, update.RequestedMode);
        Assert.Equal(ChatToolUpdateMode.AdditionOnly, update.EffectiveMode);
        Assert.Equal(ToolSetProjector.InHistoryFallbackReason, update.FallbackReason);
        Assert.Equal(["alpha", "beta"], Names(update.Tools));
    }

    [Fact]
    [DisplayName("InHistory：客户端确认支持时纯追加保持原生模式且不再降级")]
    public void Build_InHistory_NativeSupport_AppendsWithoutFallback()
    {
        var previous = new[] { Tool("alpha") };
        var current = new[] { Tool("alpha"), Tool("beta") };

        var update = ToolSetProjector.Build(previous, current, ChatToolUpdateMode.InHistory, ToolHistorySupport.Enabled);

        Assert.Equal(ToolSetChange.Append, update.Change);
        Assert.Equal(ChatToolUpdateMode.InHistory, update.RequestedMode);
        Assert.Equal(ChatToolUpdateMode.InHistory, update.EffectiveMode);
        Assert.Null(update.FallbackReason);
        Assert.Equal(["alpha", "beta"], Names(update.Tools));
        Assert.Equal(["beta"], Names(update.Added));
    }

    [Fact]
    [DisplayName("InHistory：首步与未变化在确认支持后保持原生模式")]
    public void Build_InHistory_NativeSupport_InitialAndUnchanged()
    {
        var current = new[] { Tool("alpha"), Tool("beta") };

        var initial = ToolSetProjector.Build(null, current, ChatToolUpdateMode.InHistory, ToolHistorySupport.Enabled);
        Assert.Equal(ToolSetChange.Initial, initial.Change);
        Assert.Equal(ChatToolUpdateMode.InHistory, initial.EffectiveMode);
        Assert.Null(initial.FallbackReason);

        var unchanged = ToolSetProjector.Build(current, current, ChatToolUpdateMode.InHistory, ToolHistorySupport.Enabled);
        Assert.Equal(ToolSetChange.Unchanged, unchanged.Change);
        Assert.Equal(ChatToolUpdateMode.InHistory, unchanged.EffectiveMode);
        Assert.Null(unchanged.FallbackReason);
    }

    [Fact]
    [DisplayName("InHistory：删除或同名定义变化必须回退顶层完整工具表并给出回退原因")]
    public void Build_InHistory_NativeSupport_ResetsToFullList()
    {
        var previous = new[] { Tool("alpha", "v1", "old"), Tool("beta") };
        var current = new[] { Tool("alpha", "v1", "new"), Tool("beta") };

        var changed = ToolSetProjector.Build(previous, current, ChatToolUpdateMode.InHistory, ToolHistorySupport.Enabled);
        Assert.Equal(ToolSetChange.Reset, changed.Change);
        Assert.Equal(ChatToolUpdateMode.FullList, changed.EffectiveMode);
        Assert.Equal(ToolHistoryFallbackReasons.ResetFallsBackToFullList, changed.FallbackReason);
        Assert.Equal(["alpha", "beta"], Names(changed.Tools));
        Assert.Equal(["alpha"], changed.Changed);

        var removed = ToolSetProjector.Build(previous, [Tool("alpha", "v1", "old")], ChatToolUpdateMode.InHistory, ToolHistorySupport.Enabled);
        Assert.Equal(ToolSetChange.Reset, removed.Change);
        Assert.Equal(ChatToolUpdateMode.FullList, removed.EffectiveMode);
        Assert.Equal(ToolHistoryFallbackReasons.ResetFallsBackToFullList, removed.FallbackReason);
        Assert.Equal(["beta"], removed.Removed);

    }

    [Fact]
    [DisplayName("InHistory：提供者仅重排旧工具时保持原生模式与已发送顺序")]
    public void Build_InHistory_NativeSupport_ProviderReorderedOnly_Unchanged()
    {
        var previous = new[] { Tool("alpha"), Tool("beta"), Tool("gamma") };
        var current = new[] { Tool("beta"), Tool("alpha"), Tool("gamma") };

        var update = ToolSetProjector.Build(previous, current, ChatToolUpdateMode.InHistory, ToolHistorySupport.Enabled);

        Assert.Equal(ToolSetChange.Unchanged, update.Change);
        Assert.Equal(ChatToolUpdateMode.InHistory, update.EffectiveMode);
        Assert.Equal(["alpha", "beta", "gamma"], Names(update.Tools));
        Assert.Empty(update.Reordered);
    }

    [Fact]
    [DisplayName("InHistory：客户端返回的具体降级原因必须保留")]
    public void Build_InHistory_UnsupportedReason_IsPreserved()
    {
        var previous = new[] { Tool("alpha") };
        var current = new[] { Tool("alpha"), Tool("beta") };
        var support = ToolHistorySupport.Unsupported(ToolHistoryFallbackReasons.ModelNotSupported);

        var update = ToolSetProjector.Build(previous, current, ChatToolUpdateMode.InHistory, support);

        Assert.Equal(ToolSetChange.Append, update.Change);
        Assert.Equal(ChatToolUpdateMode.AdditionOnly, update.EffectiveMode);
        Assert.Equal(ToolHistoryFallbackReasons.ModelNotSupported, update.FallbackReason);
    }

    private static String ToJson(ChatTool tool) => tool.ToJson();
}
