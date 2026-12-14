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

    [Fact]
    [DisplayName("小窗口思考模型_默认 64K 输出封顶为半窗口并保留可用输入")]
    public void Calculate_ThinkingDefault_SmallWindow_CapsToHalfWindow()
    {
        // 32K 窗口 + 思考默认 64K：若按窗口−输出钳制，输入只剩 1K，工具 schema 都放不下
        var budget = TokenBudgetCalculator.Calculate(32_768, 0, null, 65_536);

        Assert.Equal(16_384, budget.MaxTokens);
        Assert.Equal(16_384, budget.InputBudget);
    }

    [Fact]
    [DisplayName("小窗口默认 8K 输出不受半窗口封顶影响")]
    public void Calculate_DefaultOutput_SmallWindow_Unchanged()
    {
        var budget = TokenBudgetCalculator.Calculate(32_768, 0, null, 8192);

        Assert.Equal(8192, budget.MaxTokens);
        Assert.Equal(24_576, budget.InputBudget);
    }

    [Fact]
    [DisplayName("显式请求的大输出不受半窗口封顶影响")]
    public void Calculate_RequestedBigOutput_SmallWindow_NotCappedByHalf()
    {
        var budget = TokenBudgetCalculator.Calculate(32_768, 0, 24_576, 8192);

        Assert.Equal(24_576, budget.MaxTokens);
        Assert.Equal(8192, budget.InputBudget);
    }

    [Fact]
    [DisplayName("输入优先_客户端 31K 输出请求遇到 50K 输入时输出退让到 1/8 窗口")]
    public void FitToInput_HugeOutput_HugeInput_GivesInputPriority()
    {
        // WorkBuddy 场景：窗口 32768、请求 max_tokens 31744、实际输入估算 50632
        var budget = TokenBudgetCalculator.FitToInput(32_768, 31_744, 50_632);

        Assert.Equal(4096, budget.MaxTokens);
        Assert.Equal(28_672, budget.InputBudget);
    }

    [Fact]
    [DisplayName("输入优先_输入略超时输出收缩到刚好容纳")]
    public void FitToInput_OutputShrinksToFitInput()
    {
        var budget = TokenBudgetCalculator.FitToInput(32_768, 31_744, 20_000);

        Assert.Equal(12_768, budget.MaxTokens);
        Assert.Equal(20_000, budget.InputBudget);
        Assert.Equal(32_768, budget.InputBudget + budget.MaxTokens);
    }

    [Fact]
    [DisplayName("输入优先_输入与输出本可共存时维持原输出上限")]
    public void FitToInput_Fits_KeepsOriginalOutput()
    {
        var budget = TokenBudgetCalculator.FitToInput(32_768, 8192, 1024);

        Assert.Equal(8192, budget.MaxTokens);
        Assert.Equal(24_576, budget.InputBudget);
    }

    [Fact]
    [DisplayName("输入优先_不主动设置输出时输入预算按窗口")]
    public void FitToInput_NoOutput_UsesFullWindow()
    {
        var budget = TokenBudgetCalculator.FitToInput(32_768, 0, 40_000);

        Assert.Equal(0, budget.MaxTokens);
        Assert.Equal(32_768, budget.InputBudget);
    }
}
