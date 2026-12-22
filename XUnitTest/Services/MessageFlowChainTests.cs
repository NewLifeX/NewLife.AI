using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using NewLife.AI.Clients;
using NewLife.AI.Handlers;
using NewLife.AI.Models;
using NewLife.AI.Turns;
using NewLife.ChatAI;
using NewLife.ChatAI.Entity;
using NewLife.ChatAI.Handlers;
using NewLife.ChatAI.Services;
using Xunit;

namespace XUnitTest.Services;

/// <summary>MessageFlow 初始处理器链与可选插件开关测试</summary>
[DisplayName("MessageFlow 处理器链测试")]
public class MessageFlowChainTests
{
    [Fact]
    [DisplayName("关闭可选插件—即使 DI 已注册完整链也只保留必选插件")]
    public void InitialChain_OptionalDisabled_UsesMandatoryOnly()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IChatHandler, MandatoryTestHandler>();
        services.AddSingleton<IChatHandler, OptionalTestHandler>();
        services.AddSingleton(sp => new ChatHandlerChain(sp.GetServices<IChatHandler>()));
        using var provider = services.BuildServiceProvider();

        var flow = new TestFlow(provider, new ChatSetting { EnableOptionalPlugins = false });

        Assert.Equal(1, flow.Handlers.Count);
        Assert.IsType<MandatoryTestHandler>(flow.Handlers[0]);
    }

    [Fact]
    [DisplayName("关闭可选插件—保留 Web 范围的必选插件")]
    public void InitialChain_OptionalDisabled_KeepsWebScopedMandatory()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IChatHandler, ScopedMandatoryHandler>();
        using var provider = services.BuildServiceProvider();

        var flow = new TestFlow(provider, new ChatSetting { EnableOptionalPlugins = false });

        Assert.Single(flow.Handlers);
    }

    [Fact]
    [DisplayName("开启可选插件—沿用 DI 注册的完整链")]
    public void InitialChain_OptionalEnabled_UsesRegisteredChain()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IChatHandler, MandatoryTestHandler>();
        services.AddSingleton<IChatHandler, OptionalTestHandler>();
        services.AddSingleton(sp => new ChatHandlerChain(sp.GetServices<IChatHandler>()));
        using var provider = services.BuildServiceProvider();

        var flow = new TestFlow(provider, new ChatSetting());

        Assert.Equal(2, flow.Handlers.Count);
    }

    [Fact]
    [DisplayName("关闭可选插件—核心对话不依赖可选处理器")]
    public async Task ChatAsync_OptionalDisabled_CompletesWithoutOptionalHandler()
    {
        var optional = new CountingOptionalHandler();
        var services = new ServiceCollection();
        services.AddSingleton<IChatHandler>(optional);
        using var provider = services.BuildServiceProvider();
        var flow = new ChatFlowForTest(provider, new ChatSetting { EnableOptionalPlugins = false }, new FakeChatClient("ok"));

        var result = await flow.ChatAsync(new ChatFlowRequest
        {
            Model = new ModelConfig { Id = 1, Code = "test-model" },
            Messages = [new NewLife.AI.Models.ChatMessage { Role = "user", Content = "你好" }],
        });

        Assert.False(result.HasError);
        Assert.Equal("ok", result.Content);
        Assert.Equal(0, optional.Calls);
    }

    [Fact]
    [DisplayName("持久化迁出旧链—改由贡献者与完成处理器承担，用量也不再实现旧接口")]
    public void PersistMovedToContributorAndCompleted_NotInLegacyChain()
    {
        var persist = new PersistMessageHandler(new ChatSetting());

        Assert.IsAssignableFrom<ITurnContributor>(persist);
        Assert.IsAssignableFrom<ITurnCompletedHandler>(persist);
        Assert.False(persist is IChatHandler);
        Assert.Empty(ChatHandlerChain.BuildMandatory([], ChatFlowSource.Web).Handlers);
        Assert.False(new UsageRecordHandler(null) is IChatHandler);
    }

    [Fact]
    [DisplayName("完整 ChatAI DI 注册不再包含旧 IChatHandler")]
    public void FullDI_RegistersNoLegacyChatHandlers()
    {
        using var factory = new XUnitTest.Gateway.ChatAIWebAppFactory();

        Assert.Empty(factory.Services.GetServices<IChatHandler>());
    }

    private sealed class TestFlow(IServiceProvider services, ChatSetting setting) : MessageFlow(null!, null, setting, null, null, services)
    {
        public IReadOnlyList<IChatHandler> Handlers => Chain.Handlers;
    }

    private sealed class ChatFlowForTest(IServiceProvider services, ChatSetting setting, IChatClient client) : MessageFlow(null!, null, setting, null, null, services)
    {
        protected override IChatClient? CreateClient(ModelConfig model) => client;
    }

    private sealed class FakeChatClient(String content) : IChatClient
    {
        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            var response = new ChatResponse();
            response.Add(content, finishReason: FinishReason.Stop);
            return Task.FromResult<IChatResponse>(response);
        }

        public IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public void Dispose() { }
    }

    [ChatPlugin(false, Group = "Test")]
    private sealed class CountingOptionalHandler : ChatHandlerBase
    {
        public Int32 Calls { get; private set; }

        public override Task OnBefore(IChatContext context, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.CompletedTask;
        }
    }

    [ChatPlugin(true, Group = "Test")]
    private sealed class MandatoryTestHandler : ChatHandlerBase { }

    [ChatPlugin(false, Group = "Test")]
    private sealed class OptionalTestHandler : ChatHandlerBase { }

    [ChatPlugin(true, Group = "Test")]
    private sealed class ScopedMandatoryHandler : ChatHandlerBase, IChatHandlerScope
    {
        public ChatFlowSource SupportedSources => ChatFlowSource.Web;

        public ChatHandlerTier Tier => ChatHandlerTier.Core;
    }
}
