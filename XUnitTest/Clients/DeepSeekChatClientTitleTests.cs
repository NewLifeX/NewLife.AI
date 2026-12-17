using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Clients.OpenAI;
using NewLife.AI.Models;
using Xunit;
using XUnitTest.Helpers;

namespace XUnitTest.Clients;

/// <summary>DeepSeekChatClient 会话标题请求测试。验证 EnableTitle 扩展键只对 DeepSeek 官方客户端生效</summary>
[DisplayName("DeepSeekChatClient 会话标题请求")]
public class DeepSeekChatClientTitleTests
{
    [Theory]
    [InlineData("deepseek-flash")]
    [InlineData("DEEPSEEK-V4.1-FLASH")]
    [InlineData("DeepSeek-v4-Flash")]
    [DisplayName("EnableTitle=true 时输出 title.enabled")]
    public void BuildRequest_EnableTitle_WritesTitleObject(String model)
    {
        using var client = new DeepSeekChatClient(new AiClientOptions { ApiKey = "test" });
        var request = CreateRequest();
        request.Model = model;
        request[ChatOptions.EnableTitleKey] = true;

        var body = InvokeBuildRequest(client, request);

        Assert.True(body.TryGetValue("title", out var value));
        var title = Assert.IsAssignableFrom<IDictionary<String, Object>>(value);
        Assert.Equal(true, title["enabled"]);
    }

    [Fact]
    [DisplayName("Pro 模型不发送当前端点不支持的内联标题参数")]
    public void BuildRequest_Pro_OmitsTitle()
    {
        using var client = new DeepSeekChatClient(new AiClientOptions { ApiKey = "test", Model = "deepseek-v4-pro" });
        var request = CreateRequest();
        request.Model = "deepseek-v4-pro";
        request[ChatOptions.EnableTitleKey] = true;

        var body = InvokeBuildRequest(client, request);

        Assert.False(body.ContainsKey("title"));
    }

    [Fact]
    [DisplayName("未设置 EnableTitle 时不输出 title")]
    public void BuildRequest_NoFlag_OmitsTitle()
    {
        using var client = new DeepSeekChatClient(new AiClientOptions { ApiKey = "test", Model = "deepseek-flash" });
        var body = InvokeBuildRequest(client, CreateRequest());

        Assert.False(body.ContainsKey("title"));
    }

    [Fact]
    [DisplayName("标准 OpenAI 请求体不输出 title")]
    public void OpenAIBuildBody_NoTitle()
    {
        var body = ChatCompletionRequest.BuildBody(CreateRequest());

        Assert.False(body.ContainsKey("title"));
    }

    [Fact]
    [DisplayName("流式请求带 title 并解析 delta.title")]
    public async Task Stream_RequestTitle_ResponseTitle()
    {
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Sse(
            "data: {\"id\":\"x\",\"object\":\"chat.completion.chunk\",\"choices\":[{\"index\":0,\"delta\":{\"content\":\"hi\"},\"finish_reason\":null}]}\n\n" +
            "data: {\"id\":\"x\",\"object\":\"chat.completion.chunk\",\"choices\":[{\"index\":0,\"delta\":{\"title\":\"北京明天天气\"},\"finish_reason\":\"stop\"}]}\n\n" +
            "data: [DONE]\n\n"));
        using var client = new DeepSeekChatClient(new AiClientOptions { Endpoint = "https://stub.local", ApiKey = "test", Model = "deepseek-flash" });
        client.HttpClient = new HttpClient(handler);

        var request = CreateRequest();
        request.Stream = true;
        request[ChatOptions.EnableTitleKey] = true;

        String? title = null;
        await foreach (var chunk in client.GetStreamingResponseAsync(request, CancellationToken.None))
        {
            if (chunk is ITitledChatResponse { Title: { Length: > 0 } value }) title = value;
        }

        Assert.Contains("\"title\"", handler.LastRequestBody);
        Assert.Contains("\"enabled\":true", handler.LastRequestBody);
        Assert.Equal("北京明天天气", title);
    }

    private static ChatRequest CreateRequest() => new()
    {
        Model = "deepseek-flash",
        Messages = [new ChatMessage { Role = "user", Content = "hello" }],
    };

    private static IDictionary<String, Object> InvokeBuildRequest(DeepSeekChatClient client, IChatRequest request)
    {
        var method = typeof(DeepSeekChatClient).GetMethod("BuildRequest", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("BuildRequest not found");
        return (IDictionary<String, Object>)method.Invoke(client, [request])!;
    }
}
