using System;
using System.Collections.Generic;
using System.ComponentModel;
using NewLife.AI.Channels;
using Xunit;

namespace XUnitTest.Channels;

/// <summary>渠道扩展契约单元测试</summary>
[DisplayName("渠道扩展契约测试")]
public class ChannelContractTests
{
    [Fact]
    [DisplayName("配置说明书—必填字段缺失时返回字段级错误")]
    public void ConfigSpec_RequiredField_ReturnsError()
    {
        var spec = new ChannelConfigSpec
        {
            Fields = [new ChannelConfigField { Key = "token", Title = "令牌", Required = true }],
        };

        var result = spec.Validate(new Dictionary<String, String?>());

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Field == "token");
    }

    [Fact]
    [DisplayName("配置说明书—URL/数字/开关/下拉/JSON 校验")]
    public void ConfigSpec_ValidatesFieldTypes()
    {
        var spec = new ChannelConfigSpec
        {
            Fields =
            [
                new ChannelConfigField { Key = "url", Type = "url", Title = "地址" },
                new ChannelConfigField { Key = "count", Type = "number", Title = "数量" },
                new ChannelConfigField { Key = "enabled", Type = "switch", Title = "启用" },
                new ChannelConfigField
                {
                    Key = "mode",
                    Type = "select",
                    Title = "模式",
                    Options = [new ChannelConfigOption { Value = "a", Label = "A" }],
                },
                new ChannelConfigField { Key = "json", Type = "json", Title = "JSON" },
            ],
        };

        var result = spec.Validate(new Dictionary<String, String?>
        {
            ["url"] = "ftp://example.com",
            ["count"] = "abc",
            ["enabled"] = "yes",
            ["mode"] = "b",
            ["json"] = "{invalid",
        });

        Assert.False(result.Success);
        Assert.Equal(5, result.Errors.Count);
    }

    [Fact]
    [DisplayName("配置说明书—合法值通过并识别敏感字段")]
    public void ConfigSpec_ValidValues_AndSecretFields()
    {
        var spec = new ChannelConfigSpec
        {
            Fields =
            [
                new ChannelConfigField { Key = "endpoint", Type = "url", Title = "地址", Required = true },
                new ChannelConfigField { Key = "token", Type = "password", Title = "令牌", Secret = true },
                new ChannelConfigField { Key = "json", Type = "json", Title = "JSON" },
            ],
        };

        var result = spec.Validate(new Dictionary<String, String?>
        {
            ["endpoint"] = "https://example.com/send",
            ["token"] = "abc",
            ["json"] = "{\"a\":1}",
        });

        Assert.True(result.Success);
        Assert.Contains("token", spec.GetSecretFields());
    }

    [Fact]
    [DisplayName("类型描述—能力标记与推送判定")]
    public void Descriptor_CapabilitiesAndPushOnly()
    {
        var descriptor = new ChannelTypeDescriptor
        {
            Type = "Demo",
            Name = "演示",
            Capabilities = ChannelCapability.Text | ChannelCapability.Receive,
        };

        Assert.True(descriptor.Supports(ChannelCapability.Text));
        Assert.False(descriptor.Supports(ChannelCapability.Image));
        Assert.False(descriptor.PushOnly);

        descriptor.Capabilities = ChannelCapability.Text;
        Assert.True(descriptor.PushOnly);
    }

    [Fact]
    [DisplayName("配置上下文—按类型读取配置值")]
    public void ChannelContext_ReadsTypedValues()
    {
        var context = new ChannelContext
        {
            Config = new Dictionary<String, String?>(StringComparer.OrdinalIgnoreCase)
            {
                ["count"] = "3",
                ["enabled"] = "true",
            },
        };

        Assert.Equal(3, context.GetInt32("count"));
        Assert.True(context.GetBoolean("enabled"));
        Assert.Equal("fallback", context.GetString("missing", "fallback"));
    }
}
