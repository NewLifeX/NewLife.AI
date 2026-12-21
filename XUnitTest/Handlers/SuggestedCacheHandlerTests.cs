using System;
using System.ComponentModel;
using NewLife.AI.Handlers;
using NewLife.ChatAI.Handlers;
using Xunit;

namespace XUnitTest.Handlers;

/// <summary>推荐问题缓存入口判断测试。重新生成和编辑重发不得回放上一次失败回复。</summary>
[DisplayName("推荐问题缓存入口测试")]
public class SuggestedCacheHandlerTests
{
    [Fact]
    [DisplayName("发送新消息—允许命中推荐问题缓存")]
    public void CanReuseCachedReply_Stream_True()
        => Assert.True(SuggestedCacheHandler.CanReuseCachedReply(FlowKind.Stream));

    [Theory]
    [InlineData(FlowKind.Regenerate)]
    [InlineData(FlowKind.RegenerateStream)]
    [InlineData(FlowKind.EditAndResendStream)]
    [DisplayName("重新生成或编辑重发—必须绕过缓存重新调用模型")]
    public void CanReuseCachedReply_RetryKinds_False(FlowKind kind)
        => Assert.False(SuggestedCacheHandler.CanReuseCachedReply(kind));

    [Fact]
    [DisplayName("缓存回放—从服务端工具调用中恢复网页来源并去重")]
    public void ExtractWebCitations_FromServerToolCalls()
    {
        const String json = """
            [
              {"index":0,"calls":[
                {"index":0,"sources":[{"url":"https://example.com/news","title":"Example News"}]},
                {"index":1,"page":{"url":"https://example.com/guide","title":"Guide"}},
                {"index":2,"sources":[{"url":"https://example.com/news","title":"Duplicate"}]}
              ]}
            ]
            """;

        var result = SuggestedCacheHandler.ExtractWebCitations(json);

        Assert.Contains("https://example.com/news", result);
        Assert.Contains("Example News", result);
        Assert.Contains("https://example.com/guide", result);
        Assert.Equal(1, result.Split("https://example.com/news").Length - 1);
    }
}
