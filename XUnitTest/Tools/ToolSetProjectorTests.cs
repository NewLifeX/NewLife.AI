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

/// <summary>工具集投影测试：FullList 全量重建、AdditionOnly 纯追加与各种非追加变化回退、InHistory 当前降级为仅追加。</summary>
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
    [DisplayName("全量模式：新增也按当前表重建并标记 Reset")]
    public void Build_FullList_AppendIsReset()
    {
        var previous = new[] { Tool("alpha"), Tool("beta") };
        var current = new[] { Tool("alpha"), Tool("gamma"), Tool("beta") };

        var update = ToolSetProjector.Build(previous, current, ChatToolUpdateMode.FullList);

        Assert.Equal(ToolSetChange.Reset, update.Change);
        Assert.Equal(["alpha", "gamma", "beta"], Names(update.Tools));
        Assert.Equal(["gamma"], Names(update.Added));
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
    [DisplayName("重排：旧工具顺序变化回退完整工具表并记录重排")]
    public void Build_Reordered_Resets()
    {
        var previous = new[] { Tool("alpha"), Tool("beta"), Tool("gamma") };
        var current = new[] { Tool("beta"), Tool("alpha"), Tool("gamma") };

        var update = ToolSetProjector.Build(previous, current, ChatToolUpdateMode.AdditionOnly);

        Assert.Equal(ToolSetChange.Reset, update.Change);
        Assert.Equal(["beta", "alpha", "gamma"], Names(update.Tools));
        Assert.NotEmpty(update.Reordered);
        Assert.Empty(update.Added);
        Assert.Empty(update.Removed);
        Assert.Empty(update.Changed);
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

    private static String ToJson(ChatTool tool) => tool.ToJson();
}
