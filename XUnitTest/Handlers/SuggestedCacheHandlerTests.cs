using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Handlers;
using NewLife.AI.Turns;
using NewLife.ChatAI.Entity;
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
    [DisplayName("总开关关闭—发送新消息也不读取推荐问题缓存")]
    public async Task OnBefore_SwitchOff_DoesNotHitCache()
    {
        var setting = new TestChatSetting { EnableSuggestedQuestionCache = false };
        var handler = new SuggestedCacheHandler(setting);
        var context = new MessageFlowContext
        {
            Kind = FlowKind.Stream,
            UserMessage = new DbChatMessage { Content = "推荐问题" },
        };

        await handler.OnBefore(context, CancellationToken.None);

        Assert.Equal(ChatFlowControl.Continue, context.FlowControl);
        Assert.Null(context["SuggestedHit"]);
    }

    [Fact]
    [DisplayName("总开关关闭—即使已带上命中标记也透传模型")]
    public async Task InvokeAsync_SwitchOff_PassesThroughToNext()
    {
        var setting = new TestChatSetting { EnableSuggestedQuestionCache = false };
        var handler = new SuggestedCacheHandler(setting);
        var context = new MessageFlowContext { Kind = FlowKind.Stream };
        context["SuggestedHit"] = new SuggestedQuestion { Title = "cached", MessageId = 1 };

        var events = new List<ChatStreamEvent>();
        await foreach (var ev in handler.InvokeAsync(context, _ => NextEvents(), CancellationToken.None))
            events.Add(ev);

        var hit = Assert.Single(events);
        Assert.Equal("content_delta", hit.Type);
        Assert.Equal("from-llm", hit.Content);
    }

    [Fact]
    [DisplayName("总开关关闭—回写阶段直接跳过")]
    public async Task OnAfter_SwitchOff_SkipsWriteBack()
    {
        var setting = new TestChatSetting { EnableSuggestedQuestionCache = false };
        var handler = new SuggestedCacheHandler(setting);
        var context = new MessageFlowContext
        {
            Kind = FlowKind.Stream,
            UserMessage = new DbChatMessage { Content = "推荐问题" },
            AssistantMessage = new DbChatMessage { ConversationId = 7 },
        };
        context.ContentBuilder.Append("model answer");
        var before = setting.CacheSwitchReads;

        await handler.OnAfter(context, CancellationToken.None);

        Assert.Equal(before + 1, setting.CacheSwitchReads);
    }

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

    private static async IAsyncEnumerable<ChatStreamEvent> NextEvents()
    {
        await Task.Yield();
        yield return new ChatStreamEvent { Type = "content_delta", Content = "from-llm" };
    }

    [Fact]
    [DisplayName("完成处理器—没有上下文时直接返回")]
    public async Task HandleAsync_WithoutContext_NoOp()
    {
        var handler = new SuggestedCacheHandler(new TestChatSetting());
        await handler.HandleAsync(new TurnCompleted());
    }

    private sealed class TestChatSetting : IChatSetting
    {
        private Boolean _enableSuggestedQuestionCache = true;

        public Boolean AutoGenerateTitle => true;
        public Int32 DefaultModel => 0;
        public String LightweightModel => "";
        public String EmbedModel => "";
        public String RerankModel => "";
        public Int32 DefaultContextRounds => 40;
        public Int32 DefaultMaxOutputTokens => 8192;
        public Int32 ThinkingMaxOutputTokens => 65536;
        public Int32 ToolMaxIterations => 10;
        public Int32 ToolResultMaxChars => 80000;
        public Int32 SkillBudgetChars => 150000;
        public String QuerySqlAllowedOperations => "";
        public String SystemInstruction => "";
        public Boolean EnableUsageStats => true;
        public Boolean EnableSuggestedQuestionCache
        {
            get { CacheSwitchReads++; return _enableSuggestedQuestionCache; }
            set => _enableSuggestedQuestionCache = value;
        }
        public Int32 CacheSwitchReads { get; private set; }
        public Boolean EnableFunctionCalling => true;
        public Boolean EnableMcp => true;
        public Boolean BackgroundGeneration => true;
        public Boolean EnableUserIsolation => false;
    }
}
