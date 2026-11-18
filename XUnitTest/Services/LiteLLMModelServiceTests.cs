using System;
using System.ComponentModel;
using NewLife.ChatAI.Entity;
using NewLife.ChatAI.Services;
using NewLife.AI.Clients;
using Xunit;

namespace XUnitTest.Services;

/// <summary>LiteLLM 模型发现辅助逻辑测试</summary>
public class LiteLLMModelServiceTests
{
    [Theory]
    [DisplayName("ModelFilter_支持包含精确排除过滤")]
    [InlineData(null, "claude-sonnet", true)]
    [InlineData("", "claude-sonnet", true)]
    [InlineData("claude", "claude-sonnet", true)]
    [InlineData("claude", "gpt-6.5", false)]
    [InlineData("!claude", "claude-sonnet", false)]
    [InlineData("!claude", "gpt-6.5", true)]
    [InlineData("=claude-sonnet", "claude-sonnet", true)]
    [InlineData("=claude-sonnet", "claude-sonnet-5", false)]
    [InlineData("!claude,gpt", "gpt-6.5", true)]
    [InlineData("!claude,gpt", "claude-sonnet", false)]
    [InlineData("!claude,gpt", "deepseek-v4", false)]
    public void MatchesModelFilter_Works(String? filter, String name, Boolean expected)
    {
        Assert.Equal(expected, ModelService.MatchesModelFilter(filter, "alias", name));
    }

    [Fact]
    [DisplayName("MergeModelDetails_同模型多deployment合并且价格取首个非零")]
    public void MergeModelDetails_DedupAndMerges()
    {
        var entries = new[]
        {
            new ModelDetailEntry
            {
                ModelName = "m1",
                TeamPublicModelName = "Model One",
                LitellmParams = new ModelDetailParams { Model = "dashscope/qwen3-max" },
                ModelInfo = new ModelDetailInfo
                {
                    Mode = "chat",
                    MaxInputTokens = 1000,
                    SupportsFunctionCalling = true,
                    InputCostPerToken = 0.001,
                },
            },
            new ModelDetailEntry
            {
                ModelName = "m1",
                LitellmParams = new ModelDetailParams { Model = "dashscope/qwen3-max" },
                ModelInfo = new ModelDetailInfo
                {
                    MaxInputTokens = 2000,
                    SupportsVision = true,
                    InputCostPerToken = 0.002,
                    OutputCostPerToken = 0.004,
                    SupportsPromptCaching = true,
                },
            },
        };

        var merged = ModelService.MergeModelDetails(entries);

        var item = Assert.Single(merged);
        Assert.Equal("m1", item.ModelName);
        Assert.Equal("Model One", item.DisplayName);
        Assert.Equal("dashscope/qwen3-max", item.UpstreamModel);
        Assert.Equal(2000, item.MaxInputTokens);
        Assert.True(item.SupportsFunctionCalling);
        Assert.True(item.SupportsVision);
        Assert.True(item.SupportsPromptCaching);
        Assert.Equal(0.001, item.InputCostPerToken);
        Assert.Equal(0.004, item.OutputCostPerToken);
    }

    [Fact]
    [DisplayName("MergeModelDetails_无ModelInfo条目不抛异常")]
    public void MergeModelDetails_NoModelInfo_DoesNotThrow()
    {
        var entries = new[] { new ModelDetailEntry { ModelName = "m1" } };

        var merged = ModelService.MergeModelDetails(entries);

        var item = Assert.Single(merged);
        Assert.Equal(0, item.MaxInputTokens);
        Assert.Null(item.SupportsFunctionCalling);
    }

    [Fact]
    [DisplayName("ResolveMetadataKeys_把上游厂商前缀映射为ModelData编码")]
    public void ResolveMetadataKeys_MapsUpstreamProvider()
    {
        var provider = new ProviderConfig { Code = "LiteLLM", Provider = "LiteLLM" };
        var detail = new ModelService.ModelDetailSummary
        {
            ModelName = "alias",
            UpstreamModel = "dashscope/qwen3-max",
        };

        var (providerKey, modelKey) = ModelService.ResolveMetadataKeys(provider, detail);

        Assert.Equal("DashScope", providerKey);
        Assert.Equal("qwen3-max", modelKey);
    }

    [Theory]
    [DisplayName("SlugifyModelCode_生成URL安全编码")]
    [InlineData("Hy4", "hy4")]
    [InlineData("Tx DeepSeek-V4.1 Flash Anthropic", "tx-deepseek-v4-1-flash-anthropic")]
    [InlineData("模型", "")]
    public void SlugifyModelCode_Works(String name, String expected)
    {
        Assert.Equal(expected, ModelService.SlugifyModelCode(name));
    }
}
