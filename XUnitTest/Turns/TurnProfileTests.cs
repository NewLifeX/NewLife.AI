using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Tools;
using NewLife.AI.Turns;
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

    [Fact]
    [DisplayName("ApplyTo 把配置的策略全部应用到工具循环客户端")]
    public void ApplyTo_OverridesAllConfiguredStrategies()
    {
        var budget = new StepBudgetPolicy();
        var dedup = new StepDeduplicationPolicy();
        var resultFactory = new StepToolResultFactory();
        var fold = new StepContextFoldPolicy();
        var failure = new StepFailurePolicy();
        var profile = new TurnProfile
        {
            Name = "web-test",
            BudgetPolicy = budget,
            DedupPolicy = dedup,
            ToolResultFactory = resultFactory,
            ContextFoldPolicy = fold,
            FailurePolicy = failure,
        };
        using var client = new ToolChatClient(new DummyInnerClient());

        profile.ApplyTo(client);

        Assert.Same(budget, client.BudgetPolicy);
        Assert.Same(dedup, client.DedupPolicy);
        Assert.Same(resultFactory, client.ToolResultFactory);
        Assert.Same(fold, client.ContextFoldPolicy);
        Assert.Same(failure, client.FailurePolicy);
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
