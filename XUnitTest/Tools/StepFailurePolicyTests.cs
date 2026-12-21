using System;
using System.Collections.Generic;
using System.ComponentModel;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>连续失败处理策略单元测试</summary>
[DisplayName("步骤失败处理策略测试")]
public class StepFailurePolicyTests
{
    private readonly StepFailurePolicy _policy = new();

    [Fact]
    [DisplayName("整轮全失败累计计数，达升级阈值注入具名提示并重置失败计数，达硬上限返回终止")]
    public void AllFailed_EscalatesAndExhausts()
    {
        var state = new StepFailureState();
        var messages = new List<ChatMessage>();
        var summaries = new List<ToolCallSummary> { new("build_excel", true, 10) };
        var budget = new RunBudget { MaxConsecutiveErrorRounds = 3 };

        Assert.False(_policy.Evaluate(summaries, messages, state, 2, budget));
        Assert.Equal(1, state.ConsecutiveFailureRounds);
        Assert.Equal(1, state.ConsecutiveErrorRounds);
        Assert.Empty(messages);

        Assert.False(_policy.Evaluate(summaries, messages, state, 2, budget));
        Assert.Equal(0, state.ConsecutiveFailureRounds);
        Assert.Equal(2, state.ConsecutiveErrorRounds);
        var notice = Assert.Single(messages);
        Assert.Equal("user", notice.Role);
        Assert.Contains("build_excel", notice.Content as String);

        Assert.True(_policy.Evaluate(summaries, messages, state, 2, budget));
        Assert.Equal(3, state.ConsecutiveErrorRounds);
    }

    [Fact]
    [DisplayName("本轮出现成功工具后连续失败计数清零")]
    public void MixedRound_ResetsCounters()
    {
        var state = new StepFailureState { ConsecutiveFailureRounds = 2, ConsecutiveErrorRounds = 2 };
        var summaries = new List<ToolCallSummary> { new("build_excel", true, 10), new("search_web", false, 5) };

        Assert.False(_policy.Evaluate(summaries, new List<ChatMessage>(), state, 2, new RunBudget { MaxConsecutiveErrorRounds = 3 }));
        Assert.Equal(0, state.ConsecutiveFailureRounds);
        Assert.Equal(0, state.ConsecutiveErrorRounds);
    }
}
