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
    public async Task TryAnswer_SwitchOff_ReturnsNull()
    {
        var setting = new TestChatSetting { EnableSuggestedQuestionCache = false };
        var handler = new SuggestedCacheHandler(setting);
        var result = await handler.TryAnswerAsync(new AnswerSourceContext
        {
            Kind = FlowKind.Stream,
            Input = "推荐问题",
        }, CancellationToken.None);

        Assert.Null(result);
    }

    [Theory]
    [InlineData(FlowKind.Regenerate)]
    [InlineData(FlowKind.RegenerateStream)]
    [InlineData(FlowKind.EditAndResendStream)]
    [DisplayName("重新生成或编辑重发—回答来源不回放缓存")]
    public async Task TryAnswer_RetryKinds_ReturnsNull(FlowKind kind)
    {
        var setting = new TestChatSetting();
        var handler = new SuggestedCacheHandler(setting);
        var result = await handler.TryAnswerAsync(new AnswerSourceContext
        {
            Kind = kind,
            Input = "推荐问题",
        }, CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    [DisplayName("总开关关闭—回写阶段直接跳过")]
    public async Task HandleAsync_SwitchOff_SkipsWriteBack()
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

        await handler.HandleAsync(new TurnCompleted { Context = context, Status = TurnStatus.Completed }, CancellationToken.None);

        Assert.Equal(before + 1, setting.CacheSwitchReads);
    }

    [Theory]
    [InlineData(TurnStatus.Running)]
    [InlineData(TurnStatus.Failed)]
    [InlineData(TurnStatus.Cancelled)]
    [DisplayName("完成处理器—非 Completed 状态不回写推荐问题缓存")]
    public async Task HandleAsync_NonCompleted_DoesNotWriteBack(TurnStatus status)
    {
        var setting = new TestChatSetting();
        var handler = new SuggestedCacheHandler(setting);
        var context = new MessageFlowContext
        {
            Kind = FlowKind.Stream,
            UserMessage = new DbChatMessage { Content = "推荐问题" },
            AssistantMessage = new DbChatMessage { ConversationId = 7 },
        };
        context.ContentBuilder.Append("partial answer");
        var before = setting.CacheSwitchReads;

        await handler.HandleAsync(new TurnCompleted { Context = context, Status = status }, CancellationToken.None);

        Assert.Equal(before, setting.CacheSwitchReads);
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

    [Fact]
    [DisplayName("完成处理器—没有上下文时直接返回")]
    public async Task HandleAsync_WithoutContext_NoOp()
    {
        var handler = new SuggestedCacheHandler(new TestChatSetting());
        await handler.HandleAsync(new TurnCompleted());
    }

    [Fact]
    [DisplayName("缓存作用域—模型和思考模式相同才匹配")]
    public void MatchesCacheScope_RequiresSameModelAndThinkingMode()
    {
        var source = new DbChatMessage { ModelName = "model-a", ThinkingMode = ThinkingMode.Think };

        Assert.True(SuggestedCacheHandler.MatchesCacheScope(new MessageFlowContext
        {
            ThinkingMode = ThinkingMode.Think,
            ModelConfig = new ModelConfig { Code = "model-a" },
        }, source));
        Assert.False(SuggestedCacheHandler.MatchesCacheScope(new MessageFlowContext
        {
            ThinkingMode = ThinkingMode.Think,
            ModelConfig = new ModelConfig { Code = "model-b" },
        }, source));
        Assert.False(SuggestedCacheHandler.MatchesCacheScope(new MessageFlowContext
        {
            ThinkingMode = ThinkingMode.Auto,
            ModelConfig = new ModelConfig { Code = "model-a" },
        }, source));
    }

    [Fact]
    [DisplayName("缓存作用域—带附件或开启联网的请求不参与缓存")]
    public void HasUncacheableInput_DetectsAttachmentsOrWebSearch()
    {
        Assert.True(SuggestedCacheHandler.HasUncacheableInput(new MessageFlowContext
        {
            UserMessage = new DbChatMessage { Content = "问题", Attachments = "[1]" },
        }));

        var web = new MessageFlowContext { UserMessage = new DbChatMessage { Content = "问题" } };
        web.Options.EnableWebSearch = true;
        Assert.True(SuggestedCacheHandler.HasUncacheableInput(web));

        var normal = new MessageFlowContext { UserMessage = new DbChatMessage { Content = "问题" } };
        Assert.False(SuggestedCacheHandler.HasUncacheableInput(normal));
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
        public NewLife.AI.Models.WebSearchMode WebSearchMode => NewLife.AI.Models.WebSearchMode.Auto;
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
