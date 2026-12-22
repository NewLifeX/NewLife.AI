using System;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Handlers;
using NewLife.AI.Interfaces;
using NewLife.AI.Models;
using NewLife.AI.Turns;
using NewLife.ChatAI;
using NewLife.ChatAI.Entity;
using NewLife.ChatAI.Handlers;
using NewLife.ChatAI.Services;
using Xunit;

namespace XUnitTest.Services;

/// <summary>MessageFlow 错误事件与持久化串联测试：规则兜底 → DeferredError → 半截正文 + 错误块</summary>
[DisplayName("MessageFlow 错误处理测试")]
public class MessageFlowErrorTests
{
    [Fact]
    [DisplayName("Web 来源：服务商报错转成友好错误块并写入 DeferredError")]
    public async Task BuildErrorEvent_Web_ProducesFriendlyBlock()
    {
        var flow = BuildFlow(ChatFlowSource.Web);
        var raw = "{\"error\":{\"message\":\"The product is not activated, please confirm that you have activated products.\",\"type\":\"invalid_request_error\"},\"request_id\":\"rid-1\"}";
        var testFlow = new TestFlow(null);

        var ev = await testFlow.BuildAsync(flow, "STREAM_ERROR", raw, CancellationToken.None);

        Assert.Equal("PROVIDER_NOT_ACTIVATED", ev.Code);
        Assert.Equal(raw, ev.Error);
        Assert.Contains("<details>", ev.Message);
        Assert.Contains("The product is not activated", ev.Message);
        Assert.True(flow.HasError);
        Assert.Equal("error", flow.FinishReason);
        Assert.Same(ev, flow.DeferredError);
    }

    [Fact]
    [DisplayName("网关来源：保持原始错误透传，不生成界面文案")]
    public async Task BuildErrorEvent_Gateway_KeepsRawError()
    {
        var flow = BuildFlow(ChatFlowSource.Gateway);
        var raw = "{\"error\":{\"message\":\"invalid api key\"}}";
        var testFlow = new TestFlow(new FakeExplainer());

        var ev = await testFlow.BuildAsync(flow, "STREAM_ERROR", raw, CancellationToken.None);

        Assert.Equal("STREAM_ERROR", ev.Code);
        Assert.Equal(raw, ev.Message);
        Assert.Null(flow.DeferredError);
        Assert.False(flow.HasError);
    }

    [Fact]
    [DisplayName("渠道来源：使用纯文本错误块，不含 HTML 折叠")]
    public async Task BuildErrorEvent_Channel_UsesPlainText()
    {
        var flow = BuildFlow(ChatFlowSource.Channel);
        var raw = "{\"error\":{\"message\":\"insufficient balance\"}}";
        var testFlow = new TestFlow(null);

        var ev = await testFlow.BuildAsync(flow, "STREAM_ERROR", raw, CancellationToken.None);

        Assert.Equal("PROVIDER_QUOTA_EXCEEDED", ev.Code);
        Assert.DoesNotContain("<details>", ev.Message);
        Assert.False(flow.DeferredError == null);
    }

    [Fact]
    [DisplayName("持久化：保留半截正文并把错误块追加到末尾")]
    public async Task Persist_KeepsPartialContentAndAppendsError()
    {
        var flow = BuildFlow(ChatFlowSource.Web);
        flow.AssistantMessage = new DbChatMessage { Id = 1 };
        flow.ContentBuilder.Append("这是已经输出的半截回答。");
        var raw = "{\"error\":{\"message\":\"The product is not activated.\"}}";
        var testFlow = new TestFlow(null);
        var ev = await testFlow.BuildAsync(flow, "STREAM_ERROR", raw, CancellationToken.None);
        Assert.Same(ev, flow.DeferredError);

        var handler = new PersistMessageHandler(new ChatSetting());
        try { await handler.HandleAsync(new TurnCompleted { Context = flow, Status = TurnStatus.Completed }, CancellationToken.None); }
        catch { /* 单元测试无数据库时忽略 Update 异常，字段赋值已完成 */ }

        var content = flow.AssistantMessage.Content;
        Assert.StartsWith("这是已经输出的半截回答。", content);
        Assert.Contains(ChatErrorExplainService.ErrorBlockMarker, content);
        Assert.Contains("The product is not activated", content);
        Assert.Equal("error", flow.AssistantMessage.FinishReason);

        // 错误块不进入后续对话上下文
        var history = ChatErrorExplainService.StripErrorBlock(content);
        Assert.Equal("这是已经输出的半截回答。", history);
    }

    #region 测试替身
    private static MessageFlowContext BuildFlow(ChatFlowSource source) => new()
    {
        Conversation = new Conversation { Id = 1 },
        ModelConfig = new ModelConfig { Id = 1, Code = "test-model" },
        Source = source,
    };

    private sealed class TestFlow : MessageFlow
    {
        public TestFlow(IChatErrorExplainer? explainer) : base(null!, null, new ChatSetting(), null, null, null)
        {
            ErrorExplainer = explainer;
        }

        public Task<ChatStreamEvent> BuildAsync(IChatContext context, String code, String? raw, CancellationToken cancellationToken)
            => BuildErrorEventAsync(context, code, raw, null, cancellationToken);
    }

    private sealed class FakeExplainer : IChatErrorExplainer
    {
        public Task<ChatErrorExplanation> ExplainAsync(String? rawError, String defaultCode, IConversation? conversation, Int32 fallbackModelId, CancellationToken cancellationToken = default)
            => Task.FromResult(new ChatErrorExplanation { Code = "SHOULD_NOT_BE_USED", Cause = "friendly", Advice = "advice" });
    }
    #endregion
}
