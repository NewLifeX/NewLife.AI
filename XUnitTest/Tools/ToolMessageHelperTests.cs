using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>工具消息配对修复测试。覆盖孤儿 tool 结果、未应答声明、重复结果与合法历史不变</summary>
[DisplayName("工具消息配对修复测试")]
public class ToolMessageHelperTests
{
    #region 辅助
    private static ChatMessage User(String content) => new() { Role = "user", Content = content };

    private static ChatMessage Assistant(String? content = null, params String[] toolCallIds)
        => new()
        {
            Role = "assistant",
            Content = content,
            ToolCalls = toolCallIds.Select(id => new ToolCall
            {
                Id = id,
                Type = "function",
                Function = new FunctionCall { Name = "tool_" + id, Arguments = "{}" },
            }).ToList(),
        };

    private static ChatMessage ToolResult(String toolCallId, String content = "result")
        => new() { Role = "tool", ToolCallId = toolCallId, Content = content };
    #endregion

    [Fact]
    [DisplayName("合法配对原样保留")]
    public void Repair_ValidPairs_Unchanged()
    {
        List<ChatMessage> messages =
        [
            new() { Role = "system", Content = "sys" },
            User("hi"),
            Assistant(null, "a"),
            ToolResult("a"),
            new() { Role = "assistant", Content = "done" },
        ];

        var repair = ToolMessageHelper.RepairToolPairs(messages);

        Assert.False(repair.Changed);
        Assert.Equal(5, messages.Count);
        Assert.Single(messages[2].ToolCalls!);
    }

    [Fact]
    [DisplayName("孤儿 tool 结果被丢弃")]
    public void Repair_OrphanTool_Dropped()
    {
        List<ChatMessage> messages =
        [
            User("hi"),
            ToolResult("orphan"),
            new() { Role = "assistant", Content = "done" },
        ];

        var repair = ToolMessageHelper.RepairToolPairs(messages);

        Assert.True(repair.Changed);
        Assert.Equal(1, repair.DroppedToolResults);
        Assert.Equal(2, messages.Count);
        Assert.DoesNotContain(messages, m => m.Role == "tool");
    }

    [Fact]
    [DisplayName("无对应结果的 tool_call 声明被移除")]
    public void Repair_MissingResult_RemovesDeclaration()
    {
        var assistant = Assistant("说明", "a", "b");
        List<ChatMessage> messages =
        [
            User("hi"),
            assistant,
            ToolResult("a"),
        ];

        var repair = ToolMessageHelper.RepairToolPairs(messages);

        Assert.Equal(1, repair.DroppedToolCalls);
        Assert.Equal(3, messages.Count);
        var call = Assert.Single(assistant.ToolCalls!);
        Assert.Equal("a", call.Id);
        Assert.Equal("说明", assistant.Content);
    }

    [Fact]
    [DisplayName("声明被清空且无正文的 assistant 整条丢弃")]
    public void Repair_DeclarationWithoutContent_Dropped()
    {
        List<ChatMessage> messages =
        [
            User("hi"),
            Assistant(null, "a"),
            User("next"),
        ];

        var repair = ToolMessageHelper.RepairToolPairs(messages);

        Assert.Equal(1, repair.DroppedMessages);
        Assert.Equal(1, repair.DroppedToolCalls);
        Assert.Equal(2, messages.Count);
        Assert.DoesNotContain(messages, m => m.ToolCalls != null);
    }

    [Fact]
    [DisplayName("重复的 tool 结果只保留第一条")]
    public void Repair_DuplicateResult_KeepsFirst()
    {
        List<ChatMessage> messages =
        [
            User("hi"),
            Assistant(null, "a"),
            ToolResult("a", "first"),
            ToolResult("a", "second"),
        ];

        var repair = ToolMessageHelper.RepairToolPairs(messages);

        Assert.Equal(1, repair.DroppedToolResults);
        var tool = Assert.Single(messages, m => m.Role == "tool");
        Assert.Equal("first", tool.Content);
    }

    [Fact]
    [DisplayName("未知 tool_call_id 的结果被丢弃，未应答声明一并清理")]
    public void Repair_UnknownToolCallId_Dropped()
    {
        var assistant = Assistant("说明", "a");
        List<ChatMessage> messages =
        [
            User("hi"),
            assistant,
            ToolResult("unknown"),
        ];

        var repair = ToolMessageHelper.RepairToolPairs(messages);

        Assert.Equal(1, repair.DroppedToolResults);
        Assert.Equal(1, repair.DroppedToolCalls);
        Assert.Equal(2, messages.Count);
        Assert.Null(assistant.ToolCalls);
        Assert.Equal("说明", assistant.Content);
    }

    [Fact]
    [DisplayName("多组工具步互不影响")]
    public void Repair_MultipleGroups_Independent()
    {
        List<ChatMessage> messages =
        [
            User("q1"),
            Assistant(null, "a1"),
            ToolResult("a1"),
            new() { Role = "assistant", Content = "a1 done" },
            User("q2"),
            Assistant(null, "a2"),
            ToolResult("a2"),
            new() { Role = "assistant", Content = "a2 done" },
        ];

        var repair = ToolMessageHelper.RepairToolPairs(messages);

        Assert.False(repair.Changed);
        Assert.Equal(8, messages.Count);
    }
}
