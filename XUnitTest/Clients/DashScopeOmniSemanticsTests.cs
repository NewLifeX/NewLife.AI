#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Clients.DashScope;
using NewLife.AI.Models;
using Xunit;
using XUnitTest.Helpers;

namespace XUnitTest.Clients;

/// <summary>DashScope Omni 兼容路径语义测试：非流式聚合不得丢工具/终态，标准 Modalities 必须生效。</summary>
public class DashScopeOmniSemanticsTests
{
    private static DashScopeChatClient CreateClient(StubHttpMessageHandler handler)
    {
        var client = new DashScopeChatClient(new AiClientOptions
        {
            Endpoint = "https://stub.local",
            ApiKey = "test-key",
        });
        client.HttpClient = new HttpClient(handler);
        return client;
    }

    private static ChatRequest CreateRequest(String model, String prompt = "你好")
        => new()
        {
            Model = model,
            Messages = [new ChatMessage { Role = "user", Content = prompt }],
        };

    private static String Sse(params Object[] payloads)
        => String.Concat(payloads.Select(p => "data: " + JsonSerializer.Serialize(p) + "\n\n")) + "data: [DONE]\n\n";

    [Fact]
    [DisplayName("Omni非流式_保留流式工具调用与tool_calls终态及用量")]
    public async Task NonStream_AggregatesToolCallsFinishReasonAndUsage()
    {
        var sse = Sse(
            new
            {
                id = "omni-1",
                @object = "chat.completion.chunk",
                model = "qwen3.8-omni-flash",
                choices = new[]
                {
                    new
                    {
                        index = 0,
                        delta = new
                        {
                            role = "assistant",
                            content = "",
                            tool_calls = new[]
                            {
                                new
                                {
                                    index = 0,
                                    id = "call_1",
                                    type = "function",
                                    function = new { name = "get_weather", arguments = "{\"city\":" },
                                },
                            },
                        },
                        finish_reason = (String?)null,
                    },
                },
            },
            new
            {
                id = "omni-1",
                @object = "chat.completion.chunk",
                model = "qwen3.8-omni-flash",
                choices = new[]
                {
                    new
                    {
                        index = 0,
                        delta = new
                        {
                            tool_calls = new[]
                            {
                                new { index = 0, function = new { arguments = "\"北京\"}" } },
                            },
                        },
                        finish_reason = "tool_calls",
                    },
                },
                usage = new { prompt_tokens = 10, completion_tokens = 5, total_tokens = 15 },
            });
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Sse(sse));
        using var client = CreateClient(handler);

        var response = await client.GetResponseAsync(CreateRequest("qwen3.8-omni-flash"));

        var choice = Assert.Single(response.Messages!);
        Assert.Equal(FinishReason.ToolCalls, choice.FinishReason);
        Assert.Equal("tool_calls", choice.FinishReason?.ToApiString());
        var call = Assert.Single(choice.Message!.ToolCalls!);
        Assert.Equal("call_1", call.Id);
        Assert.Equal("get_weather", call.Function!.Name);
        Assert.Equal("""{"city":"北京"}""", call.Function.Arguments);
        Assert.Equal(15, response.Usage?.TotalTokens);
        Assert.Equal(10, response.Usage?.InputTokens);
        Assert.Equal(5, response.Usage?.OutputTokens);
    }

    [Fact]
    [DisplayName("Omni标准Modalities与Audio配置_不被私有Items默认值覆盖")]
    public async Task StandardModalitiesAndAudio_AreRespected()
    {
        var sse = Sse(new
        {
            id = "omni-2",
            @object = "chat.completion.chunk",
            model = "qwen3.5-omni-flash",
            choices = new[]
            {
                new
                {
                    index = 0,
                    delta = new { role = "assistant", content = "ok" },
                    finish_reason = "stop",
                },
            },
            usage = new { prompt_tokens = 1, completion_tokens = 1, total_tokens = 2 },
        });
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Sse(sse));
        using var client = CreateClient(handler);
        var request = CreateRequest("qwen3.5-omni-flash");
        request.Modalities = ["text", "audio"];
        request.Audio = new Dictionary<String, Object> { ["voice"] = "Cherry", ["format"] = "wav" };

        var response = await client.GetResponseAsync(request);

        Assert.Equal("ok", response.Text);
        using var doc = JsonDocument.Parse(handler.LastRequestBody!);
        var root = doc.RootElement;
        var modalities = root.GetProperty("modalities").EnumerateArray().Select(e => e.GetString()).ToArray();
        Assert.Equal(new[] { "text", "audio" }, modalities);
        Assert.Equal("Cherry", root.GetProperty("audio").GetProperty("voice").GetString());
        Assert.Equal("wav", root.GetProperty("audio").GetProperty("format").GetString());
    }
}
