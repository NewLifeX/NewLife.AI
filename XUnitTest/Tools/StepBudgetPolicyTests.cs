using System;
using System.ComponentModel;
using NewLife.AI.Tools;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>步骤预算策略单元测试</summary>
[DisplayName("步骤预算策略测试")]
public class StepBudgetPolicyTests
{
    private readonly StepBudgetPolicy _policy = new();

    [Fact]
    [DisplayName("无预算时模型与工具调用都允许")]
    public void NoBudget_Allows()
    {
        Assert.False(_policy.IsModelBudgetExhausted(null, 100, TimeSpan.FromDays(1)));
        Assert.True(_policy.TryReserveToolCall(null, 100, TimeSpan.FromDays(1)));
        var empty = new RunBudget { MaxRepeatedCalls = 0, MaxConsecutiveErrorRounds = 0 };
        Assert.False(_policy.IsModelBudgetExhausted(empty, 100, TimeSpan.FromDays(1)));
        Assert.True(_policy.TryReserveToolCall(empty, 100, TimeSpan.FromDays(1)));
    }

    [Fact]
    [DisplayName("运行时长达到上限后模型与工具调用都被阻止")]
    public void DurationExhausted_BlocksBoth()
    {
        var budget = new RunBudget { MaxDuration = TimeSpan.FromSeconds(5) };
        Assert.False(_policy.IsModelBudgetExhausted(budget, 0, TimeSpan.FromSeconds(4.9)));
        Assert.True(_policy.IsModelBudgetExhausted(budget, 0, TimeSpan.FromSeconds(5)));
        Assert.True(_policy.TryReserveToolCall(budget, 0, TimeSpan.FromSeconds(4.9)));
        Assert.False(_policy.TryReserveToolCall(budget, 0, TimeSpan.FromSeconds(5)));
    }

    [Fact]
    [DisplayName("模型调用次数达到上限后阻止，未达到时允许")]
    public void MaxModelCalls_Respected()
    {
        var budget = new RunBudget { MaxModelCalls = 3 };
        Assert.False(_policy.IsModelBudgetExhausted(budget, 2, TimeSpan.Zero));
        Assert.True(_policy.IsModelBudgetExhausted(budget, 3, TimeSpan.Zero));
        Assert.True(_policy.TryReserveToolCall(budget, 99, TimeSpan.Zero));
    }

    [Fact]
    [DisplayName("工具调用总数达到上限后阻止，未达到时允许")]
    public void MaxToolCalls_Respected()
    {
        var budget = new RunBudget { MaxToolCalls = 2 };
        Assert.True(_policy.TryReserveToolCall(budget, 1, TimeSpan.Zero));
        Assert.False(_policy.TryReserveToolCall(budget, 2, TimeSpan.Zero));
        Assert.False(_policy.IsModelBudgetExhausted(budget, 99, TimeSpan.Zero));
    }
}
