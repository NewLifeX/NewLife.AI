using System;
using System.ComponentModel;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Clients.OpenAI;
using NewLife.AI.Models;
using NewLife.Remoting;
using Xunit;
using XUnitTest.Helpers;

namespace XUnitTest.Clients;

/// <summary>服务商错误响应体到友好分类的端到端测试：真实客户端把响应体放入异常消息，解析器能还原原始错误</summary>
[DisplayName("服务商错误响应体解析测试")]
public class ProviderErrorParsingTests
{
    private static OpenAIChatClient CreateClient(StubHttpMessageHandler handler)
    {
        var client = new OpenAIChatClient(new AiClientOptions
        {
            Endpoint = "https://stub.local",
            ApiKey = "test-key",
            Model = "mimo-v2.6-pro",
        });
        client.HttpClient = new HttpClient(handler);
        return client;
    }

    private static ChatRequest CreateRequest() => new()
    {
        Model = "mimo-v2.6-pro",
        Messages = [new ChatMessage { Role = "user", Content = "只回答：好" }],
    };

    [Fact]
    [DisplayName("HTTP 400 产品未激活：响应体进入异常消息并可归类为未开通")]
    public async Task NonStream_NotActivated_BodyParsed()
    {
        const String errBody = """{"error":{"message":"The product is not activated, please confirm that you have activated products and try again after activation.","type":"invalid_request_error","param":null,"code":"invalid_parameter_error"},"request_id":"10d15c14-bee2-920a-9c0a-c8f9ff577f58"}""";
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Json(errBody, HttpStatusCode.BadRequest));
        using var client = CreateClient(handler);

        var ex = await Assert.ThrowsAsync<ApiException>(() => client.GetResponseAsync(CreateRequest()));

        var error = ChatErrorHelper.ParseProviderError(ex.Message);
        Assert.Contains("not activated", error.Message);
        Assert.Equal("10d15c14-bee2-920a-9c0a-c8f9ff577f58", error.RequestId);
        Assert.Equal(ChatErrorCategory.NotActivated, ChatErrorHelper.ClassifyCategory(error));
    }

    [Fact]
    [DisplayName("流式响应体中的 error 对象：抛异常并可归类为额度不足")]
    public async Task Stream_ErrorObject_BodyParsed()
    {
        const String body = "data: {\"error\":{\"message\":\"Insufficient balance, please recharge your account.\",\"type\":\"insufficient_quota\"}}\n\n";
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Sse(body));
        using var client = CreateClient(handler);

        var ex = await Assert.ThrowsAsync<HttpRequestException>(async () =>
        {
            await foreach (var _ in client.GetStreamingResponseAsync(CreateRequest())) { }
        });

        var error = ChatErrorHelper.ParseProviderError(ex.Message);
        Assert.Contains("Insufficient balance", error.Message);
        Assert.Equal(ChatErrorCategory.Quota, ChatErrorHelper.ClassifyCategory(error));
    }
}
