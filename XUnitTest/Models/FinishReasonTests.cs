using System.ComponentModel;
using NewLife.AI.Models;
using Xunit;

namespace XUnitTest.Models;

/// <summary>FinishReason 测试：拒答原因的协议字符串往返</summary>
[DisplayName("完成原因测试")]
public class FinishReasonTests
{
    [Fact]
    [DisplayName("refusal 往返映射为 Refusal")]
    public void Refusal_RoundTrip()
    {
        Assert.Equal("refusal", FinishReason.Refusal.ToApiString());
        Assert.Equal(FinishReason.Refusal, FinishReasonHelper.Parse("refusal"));
    }

    [Fact]
    [DisplayName("既有取值保持不变")]
    public void ExistingValues_Unchanged()
    {
        Assert.Equal("stop", FinishReason.Stop.ToApiString());
        Assert.Equal("length", FinishReason.Length.ToApiString());
        Assert.Equal("tool_calls", FinishReason.ToolCalls.ToApiString());
        Assert.Equal("content_filter", FinishReason.ContentFilter.ToApiString());
        Assert.Null(FinishReasonHelper.Parse("unknown"));
    }
}
