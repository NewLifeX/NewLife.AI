using System;
using System.ComponentModel;
using System.Threading.Tasks;
using NewLife.AI.Handlers;
using NewLife.AI.Models;
using NewLife.AI.Turns;
using NewLife.ChatAI.Entity;
using NewLife.ChatAI.Handlers;
using Xunit;

namespace XUnitTest.Handlers;

/// <summary>UsageRecordHandler 单元测试：轮次完成处理器路径与空值保护</summary>
[DisplayName("UsageRecordHandler 测试")]
public class UsageRecordHandlerTests
{
    [Fact]
    [DisplayName("用量处理器实现轮次完成处理器插件位")]
    public void Handler_ImplementsTurnCompletedHandler()
    {
        var handler = new UsageRecordHandler(null);

        Assert.IsAssignableFrom<ITurnCompletedHandler>(handler);
    }

    [Fact]
    [DisplayName("完成处理器—Web 来源写入一次用量并补齐完成原因")]
    public async Task HandleAsync_WebSource_RecordsOnce()
    {
        var service = new CountingUsageService();
        var handler = new UsageRecordHandler(service);
        var usage = new UsageDetails { InputTokens = 10, OutputTokens = 20, TotalTokens = 30 };
        var completed = new TurnCompleted
        {
            Source = ChatFlowSource.Web,
            Conversation = new Conversation(),
            ModelConfig = new ModelConfig(),
            Usage = usage,
            FinishReason = "stop",
        };

        await handler.HandleAsync(completed);

        Assert.Equal(1, service.Count);
        Assert.Equal("Chat", service.LastSource);
        Assert.Equal("stop", usage.FinishReason);
    }

    [Fact]
    [DisplayName("完成处理器—渠道来源仍由本处理器记录一次用量")]
    public async Task HandleAsync_ChannelSource_RecordsOnce()
    {
        var service = new CountingUsageService();
        var handler = new UsageRecordHandler(service);

        await handler.HandleAsync(new TurnCompleted
        {
            Source = ChatFlowSource.Channel,
            Conversation = new Conversation(),
            ModelConfig = new ModelConfig(),
            Usage = new UsageDetails { TotalTokens = 5 },
        });

        Assert.Equal(1, service.Count);
        Assert.Equal("Chat", service.LastSource);
    }

    [Fact]
    [DisplayName("来源范围—声明 Web、Channel、Schedule 与 SubAgent，网关由入口 profile 过滤")]
    public void SupportedSources_ExcludeGateway()
    {
        var handler = new UsageRecordHandler(null);

        Assert.Equal(ChatFlowSource.Web | ChatFlowSource.Channel | ChatFlowSource.Schedule | ChatFlowSource.SubAgent, handler.SupportedSources);
        Assert.False(handler.SupportedSources.HasFlag(ChatFlowSource.Gateway));
        Assert.True(handler.SupportedSources.HasFlag(ChatFlowSource.SubAgent));
    }

    [Fact]
    [DisplayName("完成处理器—没有用量或没有用量服务时直接返回")]
    public async Task HandleAsync_MissingUsageOrService_ReturnsImmediately()
    {
        var service = new CountingUsageService();
        await new UsageRecordHandler(service).HandleAsync(new TurnCompleted { Source = ChatFlowSource.Web });
        Assert.Equal(0, service.Count);
        await new UsageRecordHandler(null).HandleAsync(new TurnCompleted { Source = ChatFlowSource.Web, Usage = new UsageDetails { TotalTokens = 3 } });
    }

    /// <summary>只统计 Record 调用次数的用量服务替身</summary>
    private sealed class CountingUsageService : UsageService
    {
        public Int32 Count { get; private set; }

        public String? LastSource { get; private set; }

        public CountingUsageService() : base(new FakeChatSetting(), Logger.Null) { }

        public override UsageRecord? Record(IConversation conversation, IChatMessage? message, IAppKey? appKey, IModelConfig? model, UsageDetails usage, String source)
        {
            Count++;
            LastSource = source;
            return null;
        }
    }

    /// <summary>最小配置替身</summary>
    private sealed class FakeChatSetting : IChatSetting
    {
        public Boolean AutoGenerateTitle => true;
        public Int32 DefaultModel => 0;
        public String LightweightModel => "";
        public String EmbedModel => "";
        public String RerankModel => "";
        public Int32 DefaultContextRounds => 20;
        public Int32 DefaultMaxOutputTokens => 8192;
        public Int32 ThinkingMaxOutputTokens => 65536;
        public NewLife.AI.Models.WebSearchMode WebSearchMode => NewLife.AI.Models.WebSearchMode.Auto;
        public Int32 ToolMaxIterations => 10;
        public Int32 ToolResultMaxChars => 0;
        public Int32 SkillBudgetChars => 8000;
        public String QuerySqlAllowedOperations => "INSERT,UPDATE";
        public String SystemInstruction => "";
        public Boolean EnableUsageStats => true;
        public Boolean EnableSuggestedQuestionCache => true;
        public Boolean EnableFunctionCalling => true;
        public Boolean EnableMcp => true;
        public Boolean BackgroundGeneration => true;
        public Boolean EnableUserIsolation => false;
    }
}
