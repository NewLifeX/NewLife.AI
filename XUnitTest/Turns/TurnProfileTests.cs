using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using NewLife.AI.Agents;
using NewLife.AI.Clients;
using NewLife.AI.Handlers;
using NewLife.AI.Tools;
using NewLife.AI.Turns;
using NewLife.ChatAI;
using NewLife.Log;
using Xunit;

namespace XUnitTest.Turns;

/// <summary>TurnProfile 步骤策略配置测试</summary>
[DisplayName("TurnProfile 步骤策略测试")]
public class TurnProfileTests
{
    private sealed class DummyInnerClient : IChatClient
    {
        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public void Dispose() { }
    }

    private sealed class StubApprovalPolicy : IStepToolApprovalPolicy
    {
        public ToolApprovalTier GetToolTier(String toolName) => ToolApprovalTier.Allow;
        public Task<ToolApprovalResult> RequestApprovalAsync(String toolName, String? argumentsJson, CancellationToken cancellationToken = default)
            => Task.FromResult(ToolApprovalResult.Allow);
        public Task<ToolApprovalRequest?> CreateDeferredApprovalAsync(String toolName, String? argumentsJson, CancellationToken cancellationToken = default)
            => Task.FromResult<ToolApprovalRequest?>(null);
    }

    private sealed class ScopedHandler(ChatFlowSource sources) : ITurnCompletedHandler, ITurnCompletedSourceScope
    {
        public ChatFlowSource SupportedSources { get; } = sources;
        public ValueTask HandleAsync(TurnCompleted completed, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
    }

    private sealed class TestFlow(IServiceProvider services, ChatFlowSource source) : NewLife.ChatAI.Services.MessageFlow(null!, null, new ChatSetting(), null, Logger.Null, services)
    {
        protected override ChatFlowSource ProfileSource => source;
        public TurnProfile BuildProfile() => CreateTurnProfile(false);
    }

    [Fact]
    [DisplayName("CreateTurnProfile 按入口来源筛选带范围声明的完成处理器")]
    public void CreateTurnProfile_FiltersCompletedHandlersBySource()
    {
        var web = new ScopedHandler(ChatFlowSource.Web);
        var channel = new ScopedHandler(ChatFlowSource.Channel);
        var all = new ScopedHandler(ChatFlowSource.All);
        var services = new ServiceCollection();
        services.AddSingleton<ITurnCompletedHandler>(web);
        services.AddSingleton<ITurnCompletedHandler>(channel);
        services.AddSingleton<ITurnCompletedHandler>(all);
        using var provider = services.BuildServiceProvider();

        var gatewayProfile = new TestFlow(provider, ChatFlowSource.Gateway).BuildProfile();
        var webProfile = new TestFlow(provider, ChatFlowSource.Web).BuildProfile();

        Assert.Equal(ChatFlowSource.Gateway, gatewayProfile.Source);
        Assert.DoesNotContain(web, gatewayProfile.CompletedHandlers);
        Assert.DoesNotContain(channel, gatewayProfile.CompletedHandlers);
        Assert.Contains(all, gatewayProfile.CompletedHandlers);
        Assert.Contains(web, webProfile.CompletedHandlers);
        Assert.DoesNotContain(channel, webProfile.CompletedHandlers);
    }

    [Fact]
    [DisplayName("ApplyTo 把配置的策略全部应用到工具循环客户端")]
    public void ApplyTo_OverridesAllConfiguredStrategies()
    {
        var budget = new StepBudgetPolicy();
        var dedup = new StepDeduplicationPolicy();
        var resultFactory = new StepToolResultFactory();
        var fold = new StepContextFoldPolicy();
        var failure = new StepFailurePolicy();
        var approval = new StubApprovalPolicy();
        var profile = new TurnProfile
        {
            Name = "web-test",
            BudgetPolicy = budget,
            DedupPolicy = dedup,
            ToolResultFactory = resultFactory,
            ContextFoldPolicy = fold,
            FailurePolicy = failure,
            ApprovalPolicy = approval,
        };
        using var client = new ToolChatClient(new DummyInnerClient());

        profile.ApplyTo(client);

        Assert.Same(budget, client.BudgetPolicy);
        Assert.Same(dedup, client.DedupPolicy);
        Assert.Same(resultFactory, client.ToolResultFactory);
        Assert.Same(fold, client.ContextFoldPolicy);
        Assert.Same(failure, client.FailurePolicy);
        Assert.Same(approval, client.ApprovalPolicy);
    }

    [Fact]
    [DisplayName("ApplyTo 未配置的策略保持客户端默认值；空客户端抛参数异常")]
    public void ApplyTo_PartialAndNull()
    {
        using var client = new ToolChatClient(new DummyInnerClient());
        var defaultDedup = client.DedupPolicy;
        var budget = new StepBudgetPolicy();
        var profile = new TurnProfile { BudgetPolicy = budget };

        profile.ApplyTo(client);

        Assert.Same(budget, client.BudgetPolicy);
        Assert.Same(defaultDedup, client.DedupPolicy);
        Assert.Throws<ArgumentNullException>(() => profile.ApplyTo(null!));
    }
}
