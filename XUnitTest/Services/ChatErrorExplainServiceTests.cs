using System;
using System.ComponentModel;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using NewLife;
using NewLife.AI.Interfaces;
using NewLife.AI.Models;
using NewLife.ChatAI.Entity;
using NewLife.ChatAI.Services;
using Xunit;

namespace XUnitTest.Services;

/// <summary>ChatErrorExplainService 测试：规则优先、模型兜底、缓存、降级与错误块格式</summary>
[DisplayName("聊天错误解释服务测试")]
public class ChatErrorExplainServiceTests
{
    [Fact]
    [DisplayName("已知类别（未开通）走规则，不调用模型")]
    public async Task Explain_NotActivated_UsesRules()
    {
        var explainer = new FakeExplainer();
        var raw = "{\"error\":{\"message\":\"The product is not activated, please confirm that you have activated products.\",\"type\":\"invalid_request_error\"},\"request_id\":\"rid-1\"}";

        var result = await explainer.ExplainAsync(raw, "STREAM_ERROR", null, 0);

        Assert.Equal(ChatErrorCategory.NotActivated, result.Category);
        Assert.Equal("PROVIDER_NOT_ACTIVATED", result.Code);
        Assert.False(result.FromModel);
        Assert.Equal(0, explainer.Calls);
        Assert.False(result.Cause.IsNullOrEmpty());
        Assert.Contains("The product is not activated", result.Detail!);
    }

    [Fact]
    [DisplayName("未识别错误调用轻量模型并按 CAUSE/ADVICE 解析")]
    public async Task Explain_Unknown_UsesModel()
    {
        var explainer = new FakeExplainer { Response = "CAUSE: upstream exploded\nADVICE: 1) retry later" };
        var raw = "{\"error\":{\"message\":\"weird upstream glitch xyz-001\"}}";

        var result = await explainer.ExplainAsync(raw, "STREAM_ERROR", null, 0);

        Assert.Equal(1, explainer.Calls);
        Assert.True(result.FromModel);
        Assert.Equal("upstream exploded", result.Cause);
        Assert.Equal("1) retry later", result.Advice);
    }

    [Fact]
    [DisplayName("同一错误重复出现时命中缓存，只调用一次模型")]
    public async Task Explain_Unknown_Cached()
    {
        var explainer = new FakeExplainer { Response = "CAUSE: cached failure\nADVICE: 1) wait" };
        var raw = "{\"error\":{\"message\":\"weird upstream glitch xyz-cache-" + Guid.NewGuid().ToString("N") + "\"}}";

        var first = await explainer.ExplainAsync(raw, "STREAM_ERROR", null, 0);
        var second = await explainer.ExplainAsync(raw, "STREAM_ERROR", null, 0);

        Assert.Equal(1, explainer.Calls);
        Assert.Equal(first.Cause, second.Cause);
    }

    [Fact]
    [DisplayName("模型不可用时降级为规则文案")]
    public async Task Explain_ModelUnavailable_FallsBack()
    {
        var explainer = new FakeExplainer { Response = null };
        var raw = "{\"error\":{\"message\":\"totally unknown glitch-" + Guid.NewGuid().ToString("N") + "\"}}";

        var result = await explainer.ExplainAsync(raw, "STREAM_ERROR", null, 0);

        Assert.False(result.FromModel);
        Assert.Equal("STREAM_ERROR", result.Code);
        Assert.False(result.Cause.IsNullOrEmpty());
        Assert.False(result.Advice.IsNullOrEmpty());
    }

    [Fact]
    [DisplayName("开关关闭时不调用模型")]
    public async Task Explain_Disabled_UsesRules()
    {
        var explainer = new FakeExplainer { Response = "CAUSE: should not be used", Enabled = () => false };
        var raw = "{\"error\":{\"message\":\"totally unknown glitch-" + Guid.NewGuid().ToString("N") + "\"}}";

        var result = await explainer.ExplainAsync(raw, "STREAM_ERROR", null, 0);

        Assert.Equal(0, explainer.Calls);
        Assert.False(result.FromModel);
    }

    [Fact]
    [DisplayName("Markdown 错误块含折叠详情，三反引号被转义")]
    public void BuildMarkdown_ContainsDetails()
    {
        var explanation = new ChatErrorExplanation
        {
            Cause = "something failed",
            Advice = "1) retry",
            Detail = "```json {\"a\":1} ```",
        };

        var md = ChatErrorExplainService.BuildMarkdown(explanation);

        Assert.Contains("<details>", md);
        Assert.Contains("<summary>", md);
        Assert.Contains("something failed", md);
        Assert.Contains("1) retry", md);
        Assert.DoesNotContain("```json", md);
        Assert.Contains("'''json", md);
    }

    [Fact]
    [DisplayName("追加错误块使用隐藏标记且幂等")]
    public void AppendErrorBlock_Idempotent()
    {
        var content = ChatErrorExplainService.AppendErrorBlock("partial answer", "block-1");
        var again = ChatErrorExplainService.AppendErrorBlock(content, "block-1");

        Assert.Contains("partial answer", content);
        Assert.Contains(ChatErrorExplainService.ErrorBlockMarker, content);
        Assert.Contains("block-1", content);
        Assert.Equal(content, again);
    }

    [Fact]
    [DisplayName("剥离错误块只保留正文，正文为空时返回 null")]
    public void StripErrorBlock_Works()
    {
        Assert.Equal("partial", ChatErrorExplainService.StripErrorBlock("partial\n\n" + ChatErrorExplainService.ErrorBlockMarker + "\nblock"));
        Assert.Null(ChatErrorExplainService.StripErrorBlock(ChatErrorExplainService.ErrorBlockMarker + "\nblock"));
        Assert.Equal("plain", ChatErrorExplainService.StripErrorBlock("plain"));
        Assert.Null(ChatErrorExplainService.StripErrorBlock(null));
    }

    [Fact]
    [DisplayName("下发给前端前去掉隐藏标记，保留完整错误块")]
    public void CleanErrorMarker_RemovesMarker()
    {
        var stored = "partial\n\n" + ChatErrorExplainService.ErrorBlockMarker + "\n⚠️ 生成已中断：额度不足";
        var display = ChatErrorExplainService.CleanErrorMarker(stored);

        Assert.DoesNotContain(ChatErrorExplainService.ErrorBlockMarker, display);
        Assert.StartsWith("partial", display);
        Assert.Contains("生成已中断", display);
        Assert.Equal("plain", ChatErrorExplainService.CleanErrorMarker("plain"));
        Assert.Equal(String.Empty, ChatErrorExplainService.CleanErrorMarker(null));
    }

    [Fact]
    [DisplayName("可重试性按类别判定：限流/超时/服务端可重试，鉴权/上下文超限/审核不可重试")]
    public void IsRetryable_MapsByCategory()
    {
        Assert.True(ChatErrorExplainService.IsRetryable(ChatErrorCategory.RateLimit));
        Assert.True(ChatErrorExplainService.IsRetryable(ChatErrorCategory.Timeout));
        Assert.True(ChatErrorExplainService.IsRetryable(ChatErrorCategory.ServerError));
        Assert.True(ChatErrorExplainService.IsRetryable(ChatErrorCategory.Unknown));

        Assert.False(ChatErrorExplainService.IsRetryable(ChatErrorCategory.Auth));
        Assert.False(ChatErrorExplainService.IsRetryable(ChatErrorCategory.Quota));
        Assert.False(ChatErrorExplainService.IsRetryable(ChatErrorCategory.ContextTooLong));
        Assert.False(ChatErrorExplainService.IsRetryable(ChatErrorCategory.ContentPolicy));
    }

    [Fact]
    [DisplayName("规则解释携带可重试标记：限流为 true，未开通为 false")]
    public async Task Explain_CarriesRetryable()
    {
        var explainer = new FakeExplainer();
        var rateLimited = await explainer.ExplainAsync("{\"error\":{\"message\":\"rate limit exceeded, error code 429\"}}", "STREAM_ERROR", null, 0);
        var notActivated = await explainer.ExplainAsync("{\"error\":{\"message\":\"The product is not activated\"}}", "STREAM_ERROR", null, 0);

        Assert.True(rateLimited.Retryable);
        Assert.False(notActivated.Retryable);
    }

    #region 测试替身
    private sealed class FakeExplainer : ChatErrorExplainService
    {
        public FakeExplainer() : base(null, null, null) { }

        public Int32 Calls { get; private set; }

        public String? Response { get; set; }

        protected override ModelConfig? ResolveModel(Int32 fallbackModelId) => new() { Id = 1, Code = "fake-model", Name = "Fake" };

        protected override Task<String?> AnalyzeAsync(ModelConfig model, String detail, CultureInfo language, IConversation? conversation, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(Response);
        }
    }
    #endregion
}
