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

/// <summary>UsageRecordHandler 单元测试：所有空值保护路径</summary>
[DisplayName("UsageRecordHandler 测试")]
public class UsageRecordHandlerTests
{
    #region OnBefore — 总是返回 CompletedTask

    [Fact]
    [DisplayName("OnBefore—始终立即返回")]
    public async Task OnBefore_AlwaysReturnsImmediately()
    {
        var handler = new UsageRecordHandler(null);
        await handler.OnBefore(BuildFlow(), CancellationToken.None);
    }

    #endregion

    #region OnAfter — 早返回保护

    [Fact]
    [DisplayName("OnAfter—usageService 为 null 时立即返回，无异常")]
    public async Task OnAfter_NullUsageService_ReturnsImmediately()
    {
        var handler = new UsageRecordHandler(null);
        var flow = BuildFlow();

        await handler.OnAfter(flow, CancellationToken.None);
        // 没有异常即通过
    }

    [Fact]
    [DisplayName("OnAfter—非 MessageFlowContext 时立即返回")]
    public async Task OnAfter_NotMessageFlowContext_ReturnsImmediately()
    {
        var handler = new UsageRecordHandler(null);
        // IChatContext 的 stub 实现（不是 MessageFlowContext）
        var fakeCtx = new FakeContext();

        await handler.OnAfter(fakeCtx, CancellationToken.None);
    }

    [Fact]
    [DisplayName("OnAfter—flow.Usage 为 null 时立即返回（即使有 usageService 占位）")]
    public async Task OnAfter_NullUsage_ReturnsImmediately()
    {
        // usageService 为 null，所以还是早返回；此处验证 null usage 分支的防护能力
        var handler = new UsageRecordHandler(null);
        var flow = BuildFlow();
        flow.Usage = null;

        await handler.OnAfter(flow, CancellationToken.None);
    }

    #endregion

    #region OnAfter — 来源范围

    [Fact]
    [DisplayName("网关来源—用量处理器不进入链，由网关出口统一记录")]
    public void GatewaySource_NotIncludedInChain()
    {
        var service = new CountingUsageService();
        var handler = new UsageRecordHandler(service);

        var chain = ChatHandlerChain.BuildFor([handler], ChatFlowSource.Gateway, fullChain: true);

        Assert.DoesNotContain(handler, chain.Handlers);
        Assert.Equal(0, service.Count);
    }

    [Fact]
    [DisplayName("OnAfter—Web 来源写入一次用量")]
    public async Task OnAfter_WebSource_RecordsOnce()
    {
        var service = new CountingUsageService();
        var handler = new UsageRecordHandler(service);
        var flow = BuildFlow();
        flow.Source = ChatFlowSource.Web;

        await handler.OnAfter(flow, CancellationToken.None);

        Assert.Equal(1, service.Count);
        Assert.Equal("Chat", service.LastSource);
    }

    [Fact]
    [DisplayName("OnAfter—渠道来源仍由本处理器记录")]
    public async Task OnAfter_ChannelSource_RecordsOnce()
    {
        var service = new CountingUsageService();
        var handler = new UsageRecordHandler(service);
        var flow = BuildFlow();
        flow.Source = ChatFlowSource.Channel;

        await handler.OnAfter(flow, CancellationToken.None);

        Assert.Equal(1, service.Count);
    }

    #endregion

    #region ITurnCompletedHandler — 轮次完成后写入用量

    [Fact]
    [DisplayName("新完成处理器—Web 来源写入一次用量并补齐完成原因")]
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
    [DisplayName("新完成处理器—网关来源不记录，由网关出口统一记录")]
    public async Task HandleAsync_GatewaySource_Skipped()
    {
        var service = new CountingUsageService();
        var handler = new UsageRecordHandler(service);
        await handler.HandleAsync(new TurnCompleted
        {
            Source = ChatFlowSource.Gateway,
            Usage = new UsageDetails { TotalTokens = 3 },
        });
        Assert.Equal(0, service.Count);
    }

    [Fact]
    [DisplayName("新完成处理器—没有用量或没有用量服务时直接返回")]
    public async Task HandleAsync_MissingUsageOrService_ReturnsImmediately()
    {
        var service = new CountingUsageService();
        await new UsageRecordHandler(service).HandleAsync(new TurnCompleted { Source = ChatFlowSource.Web });
        Assert.Equal(0, service.Count);
        await new UsageRecordHandler(null).HandleAsync(new TurnCompleted { Source = ChatFlowSource.Web, Usage = new UsageDetails { TotalTokens = 3 } });
    }

    #endregion

    // ── 工厂方法 ──────────────────────────────────────────────────────────

    private static MessageFlowContext BuildFlow() => new()
    {
        Conversation = new Conversation(),
        ModelConfig = new ModelConfig(),
        Usage = new UsageDetails { InputTokens = 10, OutputTokens = 20, TotalTokens = 30 },
    };

    private sealed class FakeContext : IChatContext
    {
        public FlowKind Kind { get; set; }
        public Int32 UserId { get; set; }
        public Int32 SkillId { get; set; }
        public ThinkingMode ThinkingMode { get; set; }
        public IConversation Conversation { get; set; } = null!;
        public IModelConfig ModelConfig { get; set; } = null!;
        public IChatMessage? UserMessage { get; set; }
        public IChatMessage AssistantMessage { get; set; } = null!;
        public IList<AiChatMessage> ContextMessages { get; set; } = new List<AiChatMessage>();
        public String? SystemPrompt { get; set; }
        public Action<String>? OnSystemReady { get; set; }
        public IList<String> SystemSegments { get; } = new List<String>();
        public IList<String> TailSegments { get; } = new List<String>();
        public ISet<String> SelectedTools { get; } = new HashSet<String>();
        public ISet<String> AvailableToolNames { get; } = new HashSet<String>();
        public ChatOptions Options { get; set; } = new();
        public String? FinishReason { get; set; }
        public System.Text.StringBuilder ContentBuilder { get; } = new();
        public System.Text.StringBuilder ThinkingBuilder { get; } = new();
        public List<ToolCallDto> ToolCalls { get; } = [];
        public UsageDetails? Usage { get; set; }
        public IDictionary<String, UsageDetails> SubFlowUsages { get; } = new Dictionary<String, UsageDetails>(StringComparer.OrdinalIgnoreCase);
        public Boolean HasError { get; set; }
        public ChatFlowControl FlowControl { get; set; }
        public String? CancelCode { get; set; }
        public String? CancelMessage { get; set; }
        public ChatFlowSource Source { get; set; } = ChatFlowSource.Web;
        public IDictionary<String, Object?> Items { get; } = new Dictionary<String, Object?>(StringComparer.OrdinalIgnoreCase);
        public IList<ISkill> ActivatedSkills => [];
        public Object? this[String key]
        {
            get => Items.TryGetValue(key, out var v) ? v : null;
            set => Items[key] = value;
        }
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
