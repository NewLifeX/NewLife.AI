using System;
using System.Collections.Generic;
using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using NewLife.AI.Handlers;
using NewLife.ChatAI;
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

    private sealed class TestFlow(IServiceProvider services, ChatSetting setting) : MessageFlow(null!, null, setting, null, null, services)
    {
        public IReadOnlyList<IChatHandler> Handlers => Chain.Handlers;
    }

    [ChatPlugin(true, Group = "Test")]
    private sealed class MandatoryTestHandler : ChatHandlerBase { }

    [ChatPlugin(false, Group = "Test")]
    private sealed class OptionalTestHandler : ChatHandlerBase { }
}
