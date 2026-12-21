using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>上下文折叠策略单元测试</summary>
[DisplayName("步骤上下文折叠策略测试")]
public class StepContextFoldPolicyTests
{
    private static ChatMessage Assistant(params String[] ids)
        => new()
        {
            Role = "assistant",
            ToolCalls = ids.Select(id => new ToolCall
            {
                Id = id,
                Type = "function",
                Function = new FunctionCall { Name = "demo_tool", Arguments = "{}" },
            }).ToList(),
        };

    private static ChatMessage ToolResult(String id, String content)
        => new() { Role = "tool", ToolCallId = id, Content = content };

    [Fact]
    [DisplayName("超过阈值时折叠最早工具步并保留最近一组完整")]
    public void TryFold_FoldsEarliestAndKeepsLatest()
    {
        var messages = new List<ChatMessage>
        {
            new() { Role = "user", Content = "问题" },
            Assistant("c1"),
            ToolResult("c1", new String('甲', 600)),
            Assistant("c2"),
            ToolResult("c2", "最近结果"),
        };
        var policy = new StepContextFoldPolicy();

        var folded = policy.TryFoldConsumedToolSteps(messages, 10, 0);

        Assert.True(folded);
        Assert.Contains(messages, m => m.Items != null && m.Items.ContainsKey("FoldDigest"));
        var lastAssistant = messages.Last(m => m.ToolCalls is { Count: > 0 });
        Assert.Equal("c2", lastAssistant.ToolCalls![0].Id);
        Assert.Contains(messages, m => m.Role == "tool" && m.ToolCallId == "c2");
        Assert.DoesNotContain(messages, m => m.Role == "tool" && m.ToolCallId == "c1");
    }

    [Fact]
    [DisplayName("只有一组工具步或未超阈值时不折叠")]
    public void TryFold_NoCandidate_ReturnsFalse()
    {
        var policy = new StepContextFoldPolicy();
        var single = new List<ChatMessage> { Assistant("c1"), ToolResult("c1", "结果") };
        Assert.False(policy.TryFoldConsumedToolSteps(single, 10, 0));
        Assert.Equal(2, single.Count);

        var twoGroups = new List<ChatMessage>
        {
            Assistant("c1"), ToolResult("c1", "结果一"),
            Assistant("c2"), ToolResult("c2", "结果二"),
        };
        Assert.False(policy.TryFoldConsumedToolSteps(twoGroups, 100000, 0));
        Assert.Equal(4, twoGroups.Count);
    }
}
