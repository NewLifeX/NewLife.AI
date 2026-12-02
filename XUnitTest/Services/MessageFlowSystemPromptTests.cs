using System;
using System.ComponentModel;
using NewLife.ChatAI.Services;
using Xunit;

namespace XUnitTest.Services;

/// <summary>系统提示词稳定性测试：首轮与多轮的 system 前缀必须完全一致，否则无法命中前缀缓存</summary>
[DisplayName("系统提示词前缀稳定性测试")]
public class MessageFlowSystemPromptTests
{
    [Fact]
    [DisplayName("历史条数不影响 system 内容，保证前缀缓存命中")]
    public void BuildSystemMessage_StableAcrossTurns()
    {
        var first = MessageFlow.BuildSystemMessage(0, null, 0);
        var later = MessageFlow.BuildSystemMessage(0, null, 8);

        Assert.NotNull(first);
        Assert.NotNull(later);
        Assert.Equal(first!.Content as String, later!.Content as String);
    }

    [Fact]
    [DisplayName("单轮场景也注入多轮优先级提示")]
    public void BuildSystemMessage_ContainsMultiTurnPriority()
    {
        var msg = MessageFlow.BuildSystemMessage(0, null, 0);

        Assert.NotNull(msg);
        Assert.Contains("最新消息", msg!.Content as String);
    }
}
