using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Handlers;
using NewLife.AI.Models;
using NewLife.ChatAI;
using NewLife.ChatAI.Entity;
using NewLife.ChatAI.Services;
using Xunit;

namespace XUnitTest.Gateway;

/// <summary>网关领域模式与用户隔离行为测试</summary>
/// <remarks>
/// GW-2d：领域模式关闭走精简链（纯净转发），开启走完整链；
/// GW-2e：EnableUserIsolation 开启且用户编号有效时向服务商透传 User 字段。
/// </remarks>
[DisplayName("网关领域模式与用户隔离测试")]
public class GatewayDomainModeTests
{
    [Fact]
    [DisplayName("领域模式关闭：网关链仅保留 Core 处理器")]
    public void BuildFor_DomainOff_KeepsCoreOnly()
    {
        IChatHandler[] handlers = [new CoreHandler(), new FullHandler(), new WebHandler()];

        var chain = ChatHandlerChain.BuildFor(handlers, ChatFlowSource.Gateway, false);

        Assert.Equal(1, chain.Count);
        Assert.Contains(chain.BeforeHandlers, h => h is CoreHandler);
    }

    [Fact]
    [DisplayName("领域模式开启：网关链保留 Core 与 Full 处理器，仍剔除其他来源")]
    public void BuildFor_DomainOn_KeepsCoreAndFull()
    {
        IChatHandler[] handlers = [new CoreHandler(), new FullHandler(), new WebHandler()];

        var chain = ChatHandlerChain.BuildFor(handlers, ChatFlowSource.Gateway, true);

        Assert.Equal(2, chain.Count);
        Assert.Contains(chain.BeforeHandlers, h => h is CoreHandler);
        Assert.Contains(chain.BeforeHandlers, h => h is FullHandler);
        Assert.DoesNotContain(chain.BeforeHandlers, h => h is WebHandler);
    }

    [Fact]
    [DisplayName("用户隔离开启且用户有效时透传 User 字段")]
    public void CreateFlowContext_UserIsolationOn_PassesUser()
    {
        var flow = NewFlow(enableUserIsolation: true).CreateGatewayFlowContext([], NewModel(), 42, 0, null);

        Assert.Equal("42", flow.Options.User);
    }

    [Fact]
    [DisplayName("用户隔离关闭时不透传 User 字段")]
    public void CreateFlowContext_UserIsolationOff_NoUser()
    {
        var flow = NewFlow(enableUserIsolation: false).CreateGatewayFlowContext([], NewModel(), 42, 0, null);

        Assert.Null(flow.Options.User);
    }

    [Fact]
    [DisplayName("用户编号无效时不透传 User 字段")]
    public void CreateFlowContext_AnonymousUser_NoUser()
    {
        var flow = NewFlow(enableUserIsolation: true).CreateGatewayFlowContext([], NewModel(), 0, 0, null);

        Assert.Null(flow.Options.User);
    }

    [Fact]
    [DisplayName("网关非流式响应—思考内容写入 reasoning_content 而非 role")]
    public async Task CompletionGatewayAsync_WritesThinkingToReasoningContent()
    {
        var flow = new ThinkingFlow(new ChatSetting());
        var result = await flow.CompletionGatewayAsync([], NewModel(), 0, 0, null, CancellationToken.None);

        var message = result.Messages![0].Message!;
        Assert.Equal("正文", message.Content);
        Assert.Equal("思考内容", message.ReasoningContent);
    }

    #region 辅助
    private static MessageFlowForGateway NewFlow(Boolean enableUserIsolation)
        => new(null!, new ChatSetting { EnableUserIsolation = enableUserIsolation }, null, Logger.Null, null);

    private static ModelConfig NewModel() => new() { Code = "unit-test-model", Name = "unit-test-model" };

    /// <summary>用固定正文与思考内容替代真实 LLM 调用，验证网关非流式响应组装</summary>
    private sealed class ThinkingFlow(ChatSetting setting) : MessageFlowForGateway(null!, setting, null, Logger.Null, null)
    {
        protected override Task InvokeNonStreamAsync(IChatContext context, CancellationToken cancellationToken)
        {
            context.ContentBuilder.Append("正文");
            context.ThinkingBuilder.Append("思考内容");
            return Task.CompletedTask;
        }
    }

    private sealed class CoreHandler : ChatHandlerBase, IChatHandlerScope
    {
        public ChatFlowSource SupportedSources => ChatFlowSource.Gateway;
        public ChatHandlerTier Tier => ChatHandlerTier.Core;
    }

    private sealed class FullHandler : ChatHandlerBase, IChatHandlerScope
    {
        public ChatFlowSource SupportedSources => ChatFlowSource.Gateway;
        public ChatHandlerTier Tier => ChatHandlerTier.Full;
    }

    private sealed class WebHandler : ChatHandlerBase, IChatHandlerScope
    {
        public ChatFlowSource SupportedSources => ChatFlowSource.Web;
        public ChatHandlerTier Tier => ChatHandlerTier.Core;
    }
    #endregion
}
