using System.ComponentModel;
using NewLife.AI.Clients;
using NewLife.AI.Clients.OpenAI;
using NewLife.Serialization;
using Xunit;

namespace XUnitTest.Clients;

/// <summary>ChatCompletionResponse 会话标题解析测试。覆盖 DeepSeek 非流式 message.title、流式 delta.title 与顶层 title</summary>
[DisplayName("ChatCompletionResponse 会话标题")]
public class ChatCompletionResponseTitleTests
{
    [Fact]
    [DisplayName("非流式 message.title 解析")]
    public void NonStream_MessageTitle()
    {
        var json = """{"id":"x","object":"chat.completion","choices":[{"index":0,"message":{"role":"assistant","content":"hi","title":"北京明天天气"},"finish_reason":"stop"}]}""";
        var resp = json.ToJsonEntity<ChatCompletionResponse>(OpenAIClientBase.DefaultJsonOptions);

        Assert.NotNull(resp);
        Assert.Equal("北京明天天气", ((ITitledChatResponse)resp!).Title);
        Assert.Equal("北京明天天气", resp!.ToChatResponse().Title);
    }

    [Fact]
    [DisplayName("流式 delta.title 解析")]
    public void Stream_DeltaTitle()
    {
        var json = """{"id":"x","object":"chat.completion.chunk","choices":[{"index":0,"delta":{"title":"北京明天天气"},"finish_reason":"stop"}]}""";
        var resp = json.ToJsonEntity<ChatCompletionResponse>(OpenAIClientBase.DefaultJsonOptions);

        Assert.NotNull(resp);
        Assert.Equal("北京明天天气", ((ITitledChatResponse)resp!).Title);
    }

    [Fact]
    [DisplayName("顶层 title 优先于嵌套标题")]
    public void TopLevelTitle_Priority()
    {
        var json = """{"title":"顶层标题","choices":[{"index":0,"delta":{"title":"嵌套标题"}}]}""";
        var resp = json.ToJsonEntity<ChatCompletionResponse>(OpenAIClientBase.DefaultJsonOptions);

        Assert.NotNull(resp);
        Assert.Equal("顶层标题", ((ITitledChatResponse)resp!).Title);
    }

    [Fact]
    [DisplayName("无标题时返回 null")]
    public void NoTitle_Null()
    {
        var json = """{"choices":[{"index":0,"delta":{"content":"hi"}}]}""";
        var resp = json.ToJsonEntity<ChatCompletionResponse>(OpenAIClientBase.DefaultJsonOptions);

        Assert.NotNull(resp);
        Assert.Null(((ITitledChatResponse)resp!).Title);
    }
}
