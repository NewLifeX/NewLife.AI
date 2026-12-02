using System;
using System.ComponentModel;
using NewLife.AI.Models;
using Xunit;

namespace XUnitTest.Models;

/// <summary>ReasoningEffortHelper 测试：别名收敛与按模型能力就近降级</summary>
[DisplayName("推理强度归一化测试")]
public class ReasoningEffortHelperTests
{
    [Theory]
    [DisplayName("通用别名：minimal 收敛为 low，ultra 收敛为 max")]
    [InlineData(" Minimal ", "low")]
    [InlineData("ultra", "max")]
    [InlineData("medium", "medium")]
    [InlineData("xhigh", "xhigh")]
    [InlineData("none", "none")]
    public void Normalize_AliasOnly(String? input, String? expected)
    {
        Assert.Equal(expected, ReasoningEffortHelper.Normalize(input));
    }

    [Fact]
    [DisplayName("空输入返回 null")]
    public void Normalize_Empty_ReturnsNull()
    {
        Assert.Null(ReasoningEffortHelper.Normalize(null));
        Assert.Null(ReasoningEffortHelper.Normalize("  "));
    }

    [Theory]
    [DisplayName("按模型能力就近降级：medium 落到 high，xhigh 落到 high")]
    [InlineData("medium", "low,high,max", "high")]
    [InlineData("xhigh", "low,high,max", "high")]
    [InlineData("minimal", "low,high,max", "low")]
    [InlineData("max", "low,high,max", "max")]
    [InlineData("ultra", "low,high,max", "max")]
    public void Normalize_WithCapability_MapsToClosest(String input, String supported, String expected)
    {
        Assert.Equal(expected, ReasoningEffortHelper.Normalize(input, supported));
    }

    [Fact]
    [DisplayName("模型支持精确档位时原样返回；none 不受支持时不下发")]
    public void Normalize_WithCapability_ExactAndNone()
    {
        Assert.Equal("xhigh", ReasoningEffortHelper.Normalize("xhigh", "low,medium,high,xhigh,max"));
        Assert.Null(ReasoningEffortHelper.Normalize("none", "low,high,max"));
    }

    [Fact]
    [DisplayName("未声明能力时只做别名收敛")]
    public void Normalize_NoCapability_KeepsTier()
    {
        Assert.Equal("medium", ReasoningEffortHelper.Normalize("medium", null));
        Assert.Equal("low", ReasoningEffortHelper.Normalize("minimal", ""));
    }
}
