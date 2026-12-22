using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using NewLife.AI.Models;
using NewLife.AI.Services;
using NewLife.AI.Turns;
using NewLife.ChatAI.Services;
using Xunit;
using XUnitTest.Gateway;

namespace XUnitTest.Services;

/// <summary>验证 AddChatAI 注册的轮次宿主可跨请求作用域共享。</summary>
[DisplayName("TurnHost 依赖注入测试")]
public class TurnHostRegistrationTests : IClassFixture<ChatAIWebAppFactory>
{
    private static Int64 _nextMessageId = 9_100_000_000;
    private readonly ChatAIWebAppFactory _factory;

    public TurnHostRegistrationTests(ChatAIWebAppFactory factory) => _factory = factory;

    [Fact]
    [DisplayName("AddChatAI 注册单例 ITurnHost，两个请求作用域可共享停止与续看")]
    public async Task AddChatAI_RegistersSharedTurnHost_AcrossScopes()
    {
        var rootHost = _factory.Services.GetRequiredService<ITurnHost>();
        Assert.IsType<CompositeTurnHost>(rootHost);
        Assert.Same(rootHost, _factory.Services.GetRequiredService<ITurnHost>());

        using var scopeA = _factory.Services.CreateScope();
        using var scopeB = _factory.Services.CreateScope();
        Assert.Same(rootHost, scopeA.ServiceProvider.GetRequiredService<ITurnHost>());
        Assert.Same(rootHost, scopeB.ServiceProvider.GetRequiredService<ITurnHost>());

        var flowA = Assert.IsType<MessageFlowForWeb>(scopeA.ServiceProvider.GetRequiredService<IMessageFlow>());
        var flowB = Assert.IsType<MessageFlowForWeb>(scopeB.ServiceProvider.GetRequiredService<IMessageFlow>());
        var messageId = Interlocked.Increment(ref _nextMessageId);
        var run = rootHost.GetOrCreateRun(messageId, 77);
        try
        {
            run.Append(ChatStreamEvent.ContentDelta("A"));
            Assert.Same(run, flowA.GetTurnRun(messageId));
            Assert.Same(run, flowB.GetTurnRun(messageId));

            await flowB.StopGenerateAsync(messageId, CancellationToken.None);
            Assert.Equal(TurnStatus.Cancelled, run.Status);

            var events = new List<ChatStreamEvent>();
            await foreach (var ev in flowB.AttachTurnAsync(messageId))
                events.Add(ev);

            var only = Assert.Single(events);
            Assert.Equal("A", only.Content);
        }
        finally
        {
            rootHost.Remove(messageId);
        }
    }
}
