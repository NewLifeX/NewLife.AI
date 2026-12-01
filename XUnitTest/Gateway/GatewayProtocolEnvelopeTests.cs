#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Text.Json;
using NewLife;
using NewLife.AI.Models;
using NewLife.ChatAI.Services;
using NewLife.Serialization;
using Xunit;

namespace XUnitTest.Gateway;

/// <summary>网关协议信封测试。验证错误格式、OpenAI 流式 role/usage 块与协议状态码映射</summary>
public class GatewayProtocolEnvelopeTests
{
    [Fact]
    [DisplayName("OpenAI错误信封_嵌套error与旧版扁平字段并存")]
    public void FormatError_OpenAI_HasNestedErrorAndLegacyFields()
    {
        var json = GatewayService.FormatError(GatewayProtocol.OpenAI, 401, "INVALID_API_KEY", "密钥无效", "req-1");
        var dic = JsonParser.Decode(json)!;

        Assert.Equal("INVALID_API_KEY", dic["code"] as String);
        Assert.Equal("密钥无效", dic["message"] as String);
        Assert.Equal("req-1", dic["request_id"] as String);

        var error = Assert.IsAssignableFrom<IDictionary<String, Object>>(dic["error"]);
        Assert.Equal("密钥无效", error["message"] as String);
        Assert.Equal("authentication_error", error["type"] as String);
        Assert.Equal("INVALID_API_KEY", error["code"] as String);
        Assert.Null(error["param"]);
    }

    [Fact]
    [DisplayName("Anthropic错误信封_type=error且错误类型映射")]
    public void FormatError_Anthropic_HasTypeAndNestedError()
    {
        var json = GatewayService.FormatError(GatewayProtocol.Anthropic, 429, "RATE_LIMITED", "太频繁");
        var dic = JsonParser.Decode(json)!;

        Assert.Equal("error", dic["type"] as String);
        var error = Assert.IsAssignableFrom<IDictionary<String, Object>>(dic["error"]);
        Assert.Equal("rate_limit_error", error["type"] as String);
        Assert.Equal("太频繁", error["message"] as String);
    }

    [Fact]
    [DisplayName("Gemini错误信封_error.code与status映射")]
    public void FormatError_Gemini_HasCodeAndStatus()
    {
        var json = GatewayService.FormatError(GatewayProtocol.Gemini, 404, "MODEL_NOT_FOUND", "模型不存在");
        var dic = JsonParser.Decode(json)!;

        var error = Assert.IsAssignableFrom<IDictionary<String, Object>>(dic["error"]);
        Assert.Equal(404, error["code"].ToInt());
        Assert.Equal("NOT_FOUND", error["status"] as String);
        Assert.Equal("模型不存在", error["message"] as String);
    }

    [Fact]
    [DisplayName("Gemini与Ollama流式跳过空参数工具开始帧")]
    public void SkipToolCallStart_NonDeltaProtocols()
    {
        Assert.True(GatewayService.SkipToolCallStart(GatewayProtocol.Gemini, "tool_call_start"));
        Assert.True(GatewayService.SkipToolCallStart(GatewayProtocol.Ollama, "tool_call_start"));
        Assert.False(GatewayService.SkipToolCallStart(GatewayProtocol.OpenAI, "tool_call_start"));
        Assert.False(GatewayService.SkipToolCallStart(GatewayProtocol.Anthropic, "tool_call_start"));
        Assert.False(GatewayService.SkipToolCallStart(GatewayProtocol.Gemini, "tool_call_done"));
    }

    [Fact]
    [DisplayName("Ollama错误信封_error为字符串")]
    public void FormatError_Ollama_HasStringError()
    {
        var json = GatewayService.FormatError(GatewayProtocol.Ollama, 400, "INVALID_REQUEST", "参数错误");
        var dic = JsonParser.Decode(json)!;

        Assert.Equal("参数错误", dic["error"] as String);
    }

    [Fact]
    [DisplayName("OpenAI流式首块_role=assistant且id一致")]
    public void FormatOpenAIRoleChunk_HasRoleAndId()
    {
        var sse = GatewayService.FormatOpenAIRoleChunk("chatcmpl-1", "gpt-4o");
        var json = sse.Substring("data: ".Length).Trim();
        var dic = JsonParser.Decode(json)!;

        Assert.Equal("chatcmpl-1", dic["id"] as String);
        Assert.Equal("chat.completion.chunk", dic["object"] as String);
        var choices = Assert.IsAssignableFrom<IList<Object>>(dic["choices"]);
        var choice = Assert.IsAssignableFrom<IDictionary<String, Object>>(choices[0]);
        var delta = Assert.IsAssignableFrom<IDictionary<String, Object>>(choice["delta"]);
        Assert.Equal("assistant", delta["role"] as String);
    }

    [Fact]
    [DisplayName("OpenAI流式结束_include_usage=true时分离usage块")]
    public void FormatStreamEvents_IncludeUsage_SplitsUsageChunk()
    {
        var chunk = new ChatResponse
        {
            Id = "chatcmpl-1",
            Object = "chat.completion.chunk",
            Model = "gpt-4o",
            Created = DateTimeOffset.FromUnixTimeSeconds(1700000000),
            Usage = new UsageDetails { InputTokens = 10, OutputTokens = 5, TotalTokens = 15 },
        };
        chunk.AddDelta(null, finishReason: FinishReason.Stop);

        var events = GatewayService.FormatStreamEvents(chunk, GatewayProtocol.OpenAI, includeUsage: true);

        Assert.Equal(2, events.Count);
        Assert.DoesNotContain("\"usage\"", events[0]);
        Assert.Contains("\"finish_reason\":\"stop\"", events[0]);

        var usageJson = events[1].Substring("data: ".Length).Trim();
        var usageDic = JsonParser.Decode(usageJson)!;
        var usageChoices = Assert.IsAssignableFrom<IList<Object>>(usageDic["choices"]);
        Assert.Empty(usageChoices);
        var usage = Assert.IsAssignableFrom<IDictionary<String, Object>>(usageDic["usage"]);
        Assert.Equal(10, usage["prompt_tokens"].ToInt());
        Assert.Equal(5, usage["completion_tokens"].ToInt());
    }

    [Fact]
    [DisplayName("OpenAI流式结束_未请求usage时完全省略")]
    public void FormatStreamEvents_NoIncludeUsage_OmitsUsage()
    {
        var chunk = new ChatResponse
        {
            Id = "chatcmpl-1",
            Object = "chat.completion.chunk",
            Model = "gpt-4o",
            Created = DateTimeOffset.FromUnixTimeSeconds(1700000000),
            Usage = new UsageDetails { InputTokens = 10, OutputTokens = 5, TotalTokens = 15 },
        };
        chunk.AddDelta(null, finishReason: FinishReason.Stop);

        var events = GatewayService.FormatStreamEvents(chunk, GatewayProtocol.OpenAI, includeUsage: false);

        Assert.Single(events);
        Assert.DoesNotContain("\"usage\"", events[0]);
    }
}
