using System;
using System.Collections.Generic;
using System.ComponentModel;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>UsageByteCounter 与 UsageDetails 累加测试</summary>
[DisplayName("用量字节计数测试")]
public class UsageByteCounterTests
{
    [Fact]
    [DisplayName("UTF-8 字节数：英文 1 字节/字符，中文 3 字节/字符")]
    public void CountText_Utf8()
    {
        Assert.Equal(5, UsageByteCounter.CountText("hello"));
        Assert.Equal(6, UsageByteCounter.CountText("你好"));
        Assert.Equal(0, UsageByteCounter.CountText(null));
    }

    [Fact]
    [DisplayName("消息字节数包含角色、正文、思考与工具参数")]
    public void CountMessage_IncludesAllTextParts()
    {
        var message = new ChatMessage
        {
            Role = "assistant",
            Content = "hello",
            ReasoningContent = "think",
            ToolCalls =
            [
                new ToolCall
                {
                    Id = "c1",
                    Type = "function",
                    Function = new FunctionCall { Name = "search", Arguments = "{\"q\":\"x\"}" },
                }
            ],
        };

        var bytes = UsageByteCounter.CountMessage(message);

        Assert.True(bytes >= 5 + 5 + 8 + 2 + 6 + 12);
    }

    [Fact]
    [DisplayName("工具定义计入输入字节")]
    public void CountInput_IncludesToolSchema()
    {
        var messages = new List<ChatMessage> { new() { Role = "user", Content = "hi" } };
        var tools = new List<ChatTool>
        {
            new()
            {
                Type = "function",
                Function = new FunctionDefinition
                {
                    Name = "search",
                    Description = "search the web",
                    Parameters = new { type = "object" },
                },
            }
        };

        var bytes = UsageByteCounter.CountInput(messages, tools);

        Assert.True(bytes > UsageByteCounter.CountInput(messages, null));
    }

    [Fact]
    [DisplayName("UsageDetails 累加字节、估算与完成原因")]
    public void UsageDetails_AddAndMerge_BytesAndFinishReason()
    {
        var first = new UsageDetails { InputBytes = 100, OutputBytes = 20, EstimatedInputTokens = 30, FinishReason = "stop" };
        var second = new UsageDetails { InputBytes = 50, OutputBytes = 10, EstimatedInputTokens = 20 };

        var sum = first.Add(second);
        Assert.Equal(150, sum.InputBytes);
        Assert.Equal(30, sum.OutputBytes);
        Assert.Equal(50, sum.EstimatedInputTokens);
        Assert.Equal("stop", sum.FinishReason);

        // Merge 是“非零覆盖”（流式 chunk 合并），不是累加
        var merged = first.Merge(second);
        Assert.Equal(50, merged.InputBytes);
        Assert.Equal(10, merged.OutputBytes);
        Assert.Equal(20, merged.EstimatedInputTokens);
        Assert.Equal("stop", merged.FinishReason);
    }

    [Fact]
    [DisplayName("UsageDetails 多轮累加保留最早一轮首字时间")]
    public void UsageDetails_Add_KeepsEarliestFirstToken()
    {
        var first = new UsageDetails { FirstTokenMs = 320, ElapsedMs = 1000 };
        var second = new UsageDetails { FirstTokenMs = 900, ElapsedMs = 2000 };
        var third = new UsageDetails { ElapsedMs = 500 };

        var sum = first.Add(second).Add(third);
        Assert.Equal(320, sum.FirstTokenMs);
        Assert.Equal(3500, sum.ElapsedMs);

        // 首个非零值优先：前一轮没有测量时取后面轮次
        var later = new UsageDetails { ElapsedMs = 100 }.Add(second);
        Assert.Equal(900, later.FirstTokenMs);
    }
}
