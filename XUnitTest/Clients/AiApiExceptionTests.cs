#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Clients.OpenAI;
using NewLife.AI.Models;
using Xunit;
using XUnitTest.Helpers;

namespace XUnitTest.Clients;

/// <summary>上游 ApiException 保留 Retry-After 响应头的测试</summary>
public class AiApiExceptionTests
{
    [Fact]
    [DisplayName("OpenAI 非流式 429 响应头 Retry-After 保存到 AiApiException")]
    public async Task OpenAi_NonStream_429_RetryAfterSaved()
    {
        var response = StubHttpMessageHandler.Json("""{"error":{"message":"rate limited"}}""", HttpStatusCode.TooManyRequests);
        response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(7));
        using var client = CreateClient(new StubHttpMessageHandler(response));

        var ex = await Assert.ThrowsAsync<AiApiException>(() => client.GetResponseAsync(CreateRequest()));

        Assert.Equal(429, ex.Code);
        Assert.Equal(7, ex.RetryAfterSeconds);
        Assert.Equal(TimeSpan.FromSeconds(7), ex.RetryAfter);
    }

    [Fact]
    [DisplayName("OpenAI 流式请求前 429 响应头 Retry-After 也保存到 AiApiException")]
    public async Task OpenAi_Stream_429_RetryAfterSaved()
    {
        var response = StubHttpMessageHandler.Json("""{"error":{"message":"rate limited"}}""", HttpStatusCode.TooManyRequests);
        response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(11));
        using var client = CreateClient(new StubHttpMessageHandler(response));

        var ex = await Assert.ThrowsAsync<AiApiException>(async () =>
        {
            await foreach (var _ in client.GetStreamingResponseAsync(CreateRequest(stream: true))) { }
        });

        Assert.Equal(429, ex.Code);
        Assert.Equal(11, ex.RetryAfterSeconds);
    }

    private static OpenAIChatClient CreateClient(HttpMessageHandler handler)
    {
        var client = new OpenAIChatClient(new AiClientOptions
        {
            Endpoint = "https://stub.local",
            ApiKey = "test-key",
            Model = "gpt-4o",
            RetryCount = 0,
        });
        client.HttpClient = new HttpClient(handler);
        return client;
    }

    private static ChatRequest CreateRequest(Boolean stream = false) => new()
    {
        Model = "gpt-4o",
        Stream = stream,
        Messages = [new ChatMessage { Role = "user", Content = "hello" }],
    };
}
