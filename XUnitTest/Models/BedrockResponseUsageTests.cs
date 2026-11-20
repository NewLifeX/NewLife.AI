using System;
using System.ComponentModel;
using NewLife.AI.Clients.Bedrock;
using NewLife.AI.Models;
using Xunit;

namespace XUnitTest.Models;

/// <summary>Bedrock 用量缓存口径测试</summary>
[DisplayName("Bedrock 用量缓存口径测试")]
public class BedrockResponseUsageTests
{
    [Fact]
    [DisplayName("缓存读写 Token 加总进输入，命中率不超过 1")]
    public void ToUsageDetails_IncludesCacheTokens()
    {
        var usage = new BedrockResponseUsage
        {
            InputTokens = 10,
            OutputTokens = 5,
            CacheReadInputTokens = 40,
            CacheWriteInputTokens = 50,
        };

        var details = usage.ToUsageDetails();

        Assert.Equal(100, details.InputTokens);
        Assert.Equal(5, details.OutputTokens);
        Assert.Equal(105, details.TotalTokens);
        Assert.Equal(40, details.CachedInputTokens);
        Assert.Equal(50, details.CacheCreationTokens);
        Assert.InRange(details.CachedInputTokens / (Double)details.InputTokens, 0, 1);
    }

    [Fact]
    [DisplayName("内部用量反序列化为 Bedrock 时拆分缓存 Token")]
    public void From_SplitsCacheTokens()
    {
        var usage = BedrockResponseUsage.From(new UsageDetails
        {
            InputTokens = 100,
            OutputTokens = 5,
            CachedInputTokens = 40,
            CacheCreationTokens = 50,
        });

        Assert.Equal(10, usage.InputTokens);
        Assert.Equal(5, usage.OutputTokens);
        Assert.Equal(40, usage.CacheReadInputTokens);
        Assert.Equal(50, usage.CacheWriteInputTokens);
    }
}
