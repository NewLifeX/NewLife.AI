using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using NewLife.AI.Agents;
using NewLife.AI.Clients;
using NewLife.AI.Handlers;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using NewLife.AI.Turns;
using NewLife.ChatAI;
using NewLife.ChatAI.Entity;
using NewLife.ChatAI.Services;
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

    private sealed class ScopedHandler(ChatFlowSource sources) : ITurnCompletedHandler, ITurnSourceScope
    {
        public ChatFlowSource SupportedSources { get; } = sources;
        public ValueTask HandleAsync(TurnCompleted completed, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
    }

    private sealed class ScopedPlugin(ChatFlowSource sources) : ITurnSourceScope, ITurnGate, ITurnContributor, IAnswerSource, IOutputGuard, ITurnValidator, ITurnResultRewriter, ITurnStreamObserver, IToolLoopObserver, ITurnRequestObserver, ITurnCompletedHandler, IStepRequestPolicy
    {
        public ChatFlowSource SupportedSources { get; } = sources;
        public ValueTask<TurnGateResult> CheckAsync(TurnGateContext context, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public ValueTask ContributeAsync(TurnDraft draft, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public ValueTask<AnswerSourceResult?> TryAnswerAsync(AnswerSourceContext context, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public ValueTask<OutputGuardResult> CheckAsync(OutputChunk chunk, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public ValueTask ValidateAsync(TurnOutcome outcome, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public ValueTask RewriteAsync(TurnOutcome outcome, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public IAsyncEnumerable<ChatStreamEvent> BeforeDoneAsync(IChatContext context, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public IAsyncEnumerable<ChatStreamEvent> AfterStreamAsync(IChatContext context, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public ValueTask OnToolStartingAsync(IChatContext? chatContext, String toolName, String? arguments, ToolCallContext context, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public ValueTask OnToolCompletedAsync(IChatContext? chatContext, String toolName, String? arguments, IToolResult result, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public ValueTask OnLoopIterationAsync(IChatContext? chatContext, ToolLoopState state, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public ValueTask OnApprovalRequiredAsync(IChatContext? chatContext, ToolRunResult run, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public void Observe(IChatRequest request, IDictionary<String, Object?> items) => throw new NotSupportedException();
        public ValueTask HandleAsync(TurnCompleted completed, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task ApplyAsync(StepRequestContext context, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class TestFlow(IServiceProvider services, ChatFlowSource source) : NewLife.ChatAI.Services.MessageFlow(null!, null, new ChatSetting(), null, Logger.Null, services)
    {
        protected override ChatFlowSource ProfileSource => source;
        public TurnProfile BuildProfile() => CreateTurnProfile(false);
        public ChatFlowCore BuildCore(IChatClient rawClient, ChatFlowRequest request) => CreateCore(rawClient, request);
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
    [DisplayName("CreateTurnProfile 按入口来源筛选全部插件位")]
    public void CreateTurnProfile_FiltersAllPluginSlotsBySource()
    {
        var web = new ScopedPlugin(ChatFlowSource.Web);
        var all = new ScopedPlugin(ChatFlowSource.All);
        var services = new ServiceCollection();
        services.AddSingleton<ITurnGate>(web);
        services.AddSingleton<ITurnGate>(all);
        services.AddSingleton<ITurnContributor>(web);
        services.AddSingleton<ITurnContributor>(all);
        services.AddSingleton<IAnswerSource>(web);
        services.AddSingleton<IAnswerSource>(all);
        services.AddSingleton<IOutputGuard>(web);
        services.AddSingleton<IOutputGuard>(all);
        services.AddSingleton<ITurnValidator>(web);
        services.AddSingleton<ITurnValidator>(all);
        services.AddSingleton<ITurnResultRewriter>(web);
        services.AddSingleton<ITurnResultRewriter>(all);
        services.AddSingleton<ITurnStreamObserver>(web);
        services.AddSingleton<ITurnStreamObserver>(all);
        services.AddSingleton<IToolLoopObserver>(web);
        services.AddSingleton<IToolLoopObserver>(all);
        services.AddSingleton<ITurnRequestObserver>(web);
        services.AddSingleton<ITurnRequestObserver>(all);
        services.AddSingleton<IStepRequestPolicy>(web);
        services.AddSingleton<IStepRequestPolicy>(all);
        services.AddSingleton<ITurnCompletedHandler>(web);
        services.AddSingleton<ITurnCompletedHandler>(all);
        using var provider = services.BuildServiceProvider();

        var gatewayProfile = new TestFlow(provider, ChatFlowSource.Gateway).BuildProfile();
        var webProfile = new TestFlow(provider, ChatFlowSource.Web).BuildProfile();

        AssertScoped(gatewayProfile.Gates, web, all, false);
        AssertScoped(gatewayProfile.Contributors, web, all, false);
        AssertScoped(gatewayProfile.AnswerSources, web, all, false);
        AssertScoped(gatewayProfile.OutputGuards, web, all, false);
        AssertScoped(gatewayProfile.Validators, web, all, false);
        AssertScoped(gatewayProfile.ResultRewriters, web, all, false);
        AssertScoped(gatewayProfile.StreamObservers, web, all, false);
        AssertScoped(gatewayProfile.ToolObservers, web, all, false);
        AssertScoped(gatewayProfile.RequestObservers, web, all, false);
        AssertScoped(gatewayProfile.RequestPolicies, web, all, false);
        AssertScoped(gatewayProfile.CompletedHandlers, web, all, false);
        AssertScoped(webProfile.Gates, web, all, true);
        AssertScoped(webProfile.Contributors, web, all, true);
        AssertScoped(webProfile.AnswerSources, web, all, true);
        AssertScoped(webProfile.OutputGuards, web, all, true);
        AssertScoped(webProfile.Validators, web, all, true);
        AssertScoped(webProfile.ResultRewriters, web, all, true);
        AssertScoped(webProfile.StreamObservers, web, all, true);
        AssertScoped(webProfile.ToolObservers, web, all, true);
        AssertScoped(webProfile.RequestObservers, web, all, true);
        AssertScoped(webProfile.RequestPolicies, web, all, true);
        AssertScoped(webProfile.CompletedHandlers, web, all, true);
    }

    [Fact]
    [DisplayName("CreateCore 优先使用 request.Profile 中的步骤策略与请求观察者")]
    public void CreateCore_PrefersRequestProfile()
    {
        var servicePolicy = new ScopedPlugin(ChatFlowSource.All);
        var serviceObserver = new ScopedPlugin(ChatFlowSource.All);
        var services = new ServiceCollection();
        services.AddSingleton<IStepRequestPolicy>(servicePolicy);
        services.AddSingleton<ITurnRequestObserver>(serviceObserver);
        using var provider = services.BuildServiceProvider();

        var flow = new TestFlow(provider, ChatFlowSource.Web);
        var requestPolicy = new ScopedPlugin(ChatFlowSource.All);
        var requestObserver = new ScopedPlugin(ChatFlowSource.All);
        var request = new ChatFlowRequest
        {
            Model = new ModelConfig { Code = "test-model" },
            Profile = new TurnProfile { Name = "request-profile" },
        };
        request.Profile.RequestPolicies.Add(requestPolicy);
        request.Profile.RequestObservers.Add(requestObserver);

        var core = flow.BuildCore(new DummyInnerClient(), request);

        Assert.Same(requestPolicy, Assert.Single(core.RequestPolicies));
        Assert.Same(requestObserver, Assert.Single(core.RequestObservers));
        Assert.DoesNotContain(servicePolicy, core.RequestPolicies);
        Assert.DoesNotContain(serviceObserver, core.RequestObservers);
    }

    private static void AssertScoped<T>(IList<T> items, T web, T all, Boolean expectWeb) where T : class
    {
        Assert.Contains(all, items);
        if (expectWeb) Assert.Contains(web, items);
        else Assert.DoesNotContain(web, items);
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
        var toolObserver = new ScopedPlugin(ChatFlowSource.Web);
        var profile = new TurnProfile
        {
            Name = "web-test",
            DeferToolApprovals = true,
            BudgetPolicy = budget,
            DedupPolicy = dedup,
            ToolResultFactory = resultFactory,
            ContextFoldPolicy = fold,
            FailurePolicy = failure,
            ApprovalPolicy = approval,
        };
        profile.ToolObservers.Add(toolObserver);
        using var client = new ToolChatClient(new DummyInnerClient());

        profile.ApplyTo(client);

        Assert.Same(budget, client.BudgetPolicy);
        Assert.Same(dedup, client.DedupPolicy);
        Assert.Same(resultFactory, client.ToolResultFactory);
        Assert.Same(fold, client.ContextFoldPolicy);
        Assert.Same(failure, client.FailurePolicy);
        Assert.Same(approval, client.ApprovalPolicy);
        Assert.True(client.DeferApprovals);
        Assert.Same(toolObserver, Assert.Single(client.ToolObservers));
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
