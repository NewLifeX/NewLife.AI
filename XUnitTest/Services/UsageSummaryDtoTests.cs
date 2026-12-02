using System;
using System.ComponentModel;
using NewLife.ChatAI.Services;
using Xunit;

namespace XUnitTest.Services;

/// <summary>用量 DTO 测试：缓存命中数参与命中率计算</summary>
[DisplayName("用量统计 DTO 测试")]
public class UsageSummaryDtoTests
{
    [Fact]
    [DisplayName("摘要命中率 = 命中缓存输入 / 全部输入")]
    public void Summary_CacheHitRate()
    {
        var dto = new UsageSummaryDto(10, 20, 1000, 500, 1500, DateTime.Now, 250);

        Assert.Equal(0.25, dto.CacheHitRate, 3);
    }

    [Fact]
    [DisplayName("无输入 Token 时命中率为 0，不抛除零异常")]
    public void Summary_NoInput_ZeroRate()
    {
        var dto = new UsageSummaryDto(0, 0, 0, 0, 0, DateTime.MinValue, 0);
        Assert.Equal(0, dto.CacheHitRate);
    }

    [Fact]
    [DisplayName("按日明细同样计算命中率")]
    public void Daily_CacheHitRate()
    {
        var dto = new DailyUsageDto(DateTime.Today, 3, 800, 200, 1000, 600);
        Assert.Equal(0.75, dto.CacheHitRate, 3);
    }
}
