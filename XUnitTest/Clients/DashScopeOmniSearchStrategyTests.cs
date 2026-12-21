#nullable enable
using System;
using System.ComponentModel;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Clients.DashScope;
using NewLife.AI.Models;
using Xunit;
using XUnitTest.Helpers;

namespace XUnitTest.Clients;

/// <summary>DashScope Omni 联网搜索策略测试。通过 StubHttpMessageHandler 验证请求体，无需真实 API Key</summary>
public class DashScopeOmniSearchStrategyTests
{
    private const String Sse = "data: {\"id\":\"1\",\"object\":\"chat.completion.chunk\",\"choices\":[{\"index\":0,\"delta\":{\"role\":\"assistant\",\"content\":\"ok\"},\"finish_reason\":\"stop\"}]}\n\ndata: [DONE]\n\n";

    /// <summary>创建指向 stub 地址的 DashScope 客户端</summary>
    /// <param name="handler">模拟 HTTP 处理器</param>
    /// <returns>DashScope 客户端</returns>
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

    /// <summary>创建简单的 Omni 请求</summary>
    /// <param name="model">模型标识</param>
    /// <param name="enableSearch">是否显式开启联网搜索</param>
    /// <returns>统一聊天请求</returns>
    private static ChatRequest CreateRequest(String model, Boolean enableSearch)
    {
        var request = new ChatRequest
        {
            Model = model,
            Messages = [new ChatMessage { Role = "user", Content = "你好" }],
            MaxTokens = 100,
        };
        if (enableSearch) request["EnableSearch"] = true;
        return request;
    }

    [Theory]
    [DisplayName("Omni开启联网搜索_未指定策略_默认使用agent")]
    [InlineData("qwen3.5-omni-plus")]
    [InlineData("qwen3.5-omni-flash")]
    [InlineData("qwen3.8-omni-flash")]
    public async Task Omni_EnableSearch_DefaultsAgentStrategy(String model)
    {
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Sse(Sse));
        using var client = CreateClient(handler);

        var response = await client.GetResponseAsync(CreateRequest(model, true));

        Assert.NotNull(response);
        using var doc = JsonDocument.Parse(handler.LastRequestBody!);
        var root = doc.RootElement;
        Assert.True(root.GetProperty("enable_search").GetBoolean());
        Assert.Equal("agent", root.GetProperty("search_options").GetProperty("search_strategy").GetString());
    }

    [Fact]
    [DisplayName("Omni自动检测联网意图_同样补齐agent策略")]
    public async Task Omni_AutoSearchIntent_DefaultsAgentStrategy()
    {
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Sse(Sse));
        using var client = CreateClient(handler);
        var request = new ChatRequest
        {
            Model = "qwen3.5-omni-plus",
            Messages = [new ChatMessage { Role = "user", Content = "搜索今天的新闻" }],
            MaxTokens = 100,
        };

        var response = await client.GetResponseAsync(request);

        Assert.NotNull(response);
        using var doc = JsonDocument.Parse(handler.LastRequestBody!);
        var root = doc.RootElement;
        Assert.True(root.GetProperty("enable_search").GetBoolean());
        Assert.Equal("agent", root.GetProperty("search_options").GetProperty("search_strategy").GetString());
    }

    [Theory]
    [DisplayName("Omni未开启联网搜索_不附加搜索策略")]
    [InlineData("qwen3.5-omni-plus")]
    [InlineData("qwen3.8-omni-flash")]
    public async Task Omni_SearchDisabled_NoSearchOptions(String model)
    {
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Sse(Sse));
        using var client = CreateClient(handler);

        var response = await client.GetResponseAsync(CreateRequest(model, false));

        Assert.NotNull(response);
        using var doc = JsonDocument.Parse(handler.LastRequestBody!);
        Assert.False(doc.RootElement.TryGetProperty("enable_search", out _));
        Assert.False(doc.RootElement.TryGetProperty("search_options", out _));
    }

    [Fact]
    [DisplayName("Omni显式指定搜索策略_保留调用方设置")]
    public async Task Omni_ExplicitStrategy_Respected()
    {
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Sse(Sse));
        using var client = CreateClient(handler);

        var request = CreateRequest("qwen3.5-omni-plus", true);
        request["SearchStrategy"] = "agent_max";
        var response = await client.GetResponseAsync(request);

        Assert.NotNull(response);
        using var doc = JsonDocument.Parse(handler.LastRequestBody!);
        Assert.Equal("agent_max", doc.RootElement.GetProperty("search_options").GetProperty("search_strategy").GetString());
    }
}
