using System.ComponentModel;
using NewLife.AI.Tools;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>TokenBudgetCalculator 单元测试：窗口、输出上限与输入预算的边界</summary>
[DisplayName("Token 预算计算器测试")]
public class TokenBudgetCalculatorTests
{
    [Fact]
    [DisplayName("DeepSeek 1M 窗口 + 384K 输出 → 输入预算 640K")]
    public void Calculate_DeepSeekMaxOutput_ReservesFullOutput()
    {
        var budget = TokenBudgetCalculator.Calculate(1_048_576, 393_216, 393_216, 8192);

        Assert.Equal(393_216, budget.MaxTokens);
        Assert.Equal(655_360, budget.InputBudget);
        Assert.True(budget.InputBudget + budget.MaxTokens <= 1_048_576);
    }

    [Fact]
    [DisplayName("未指定输出时使用系统默认 8K，输入预算接近窗口")]
    public void Calculate_DefaultOutput_UsesMostOfWindow()
    {
        var budget = TokenBudgetCalculator.Calculate(1_048_576, 393_216, null, 8192);

        Assert.Equal(8192, budget.MaxTokens);
        Assert.Equal(1_040_384, budget.InputBudget);
    }

    [Fact]
    [DisplayName("思考模式默认 64K 输出，输入预算相应减少")]
    public void Calculate_ThinkingDefault_Reserves64K()
    {
        var budget = TokenBudgetCalculator.Calculate(1_048_576, 393_216, null, 65_536);

        Assert.Equal(65_536, budget.MaxTokens);
        Assert.Equal(983_040, budget.InputBudget);
    }

    [Fact]
    [DisplayName("调用方输出超过模型上限时钳制")]
    public void Calculate_RequestedAboveModelLimit_Clamps()
    {
        var budget = TokenBudgetCalculator.Calculate(131_072, 16_384, 999_999, 8192);

        Assert.Equal(16_384, budget.MaxTokens);
        Assert.Equal(114_688, budget.InputBudget);
    }

    [Fact]
    [DisplayName("负窗口表示不限制输入")]
    public void Calculate_NegativeContext_UnlimitedInput()
    {
        var budget = TokenBudgetCalculator.Calculate(-1, 0, null, 8192);

        Assert.Equal(-1, budget.InputBudget);
        Assert.Equal(8192, budget.MaxTokens);
    }

    [Fact]
    [DisplayName("零窗口使用默认 128K")]
    public void Calculate_ZeroContext_UsesDefault()
    {
        var budget = TokenBudgetCalculator.Calculate(0, 0, null, 8192);

        Assert.Equal(TokenBudgetCalculator.DefaultContextLength, budget.InputBudget + budget.MaxTokens);
        Assert.Equal(8192, budget.MaxTokens);
    }

    [Fact]
    [DisplayName("不配置默认输出时不主动设置 max_tokens")]
    public void Calculate_NoDefaultOutput_LeavesMaxTokensZero()
    {
        var budget = TokenBudgetCalculator.Calculate(131_072, 0, null, 0);

        Assert.Equal(0, budget.MaxTokens);
        Assert.Equal(131_072, budget.InputBudget);
    }

    [Fact]
    [DisplayName("超大输出请求仍保留最小输入空间")]
    public void Calculate_HugeRequestedOutput_KeepsMinInput()
    {
        var budget = TokenBudgetCalculator.Calculate(4096, 0, 5000, 8192);

        Assert.Equal(3072, budget.MaxTokens);
        Assert.Equal(1024, budget.InputBudget);
        Assert.True(budget.InputBudget >= 1);
    }
}
