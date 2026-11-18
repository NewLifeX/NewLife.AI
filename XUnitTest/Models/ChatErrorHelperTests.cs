using System;
using System.ComponentModel;
using NewLife.AI.Models;
using Xunit;

namespace XUnitTest.Models;

/// <summary>聊天错误识别与友好化帮助类测试。覆盖上下文超限模式识别、窗口数提取与文案生成</summary>
[DisplayName("ChatErrorHelper错误识别测试")]
public class ChatErrorHelperTests
{
    [Fact]
    [DisplayName("LiteLLM qwen 输入长度超限原文可识别并提取窗口")]
    public void Classify_LiteLLM_Qwen_Recognizes()
    {
        var msg = "{\"error\":{\"message\":\"litellm.BadRequestError: OpenAIException - <400> InternalError.Algo.InvalidParameter: Range of input length should be [1, 983616]No fallback model group found for original model_group=qwen3.7-plus. Fallbacks=[].\",\"type\":\"invalid_request_error\",\"param\":null,\"code\":\"400\"}}";

        Assert.True(ChatErrorHelper.IsContextLengthError(msg));
        var info = ChatErrorHelper.Classify(msg);

        Assert.Equal("CONTEXT_TOO_LONG", info.Code);
        Assert.Equal(983616, info.ContextLength);
        Assert.Contains("983,616", info.Message);
        Assert.Contains("开启新会话", info.Message);
    }

    [Theory]
    [DisplayName("主流网关上下文超限文案均可识别")]
    [InlineData("This model's maximum context length is 32768 tokens. However, you requested 40000 tokens.")]
    [InlineData("Error code: 400 - {'error': {'code': 'context_length_exceeded'}}")]
    [InlineData("prompt is too long: 30000 tokens > 200000 maximum")]
    [InlineData("Request too large for claude-3-5-sonnet")]
    [InlineData("context window is 8192, but the prompt requires 9000")]
    [InlineData("too many tokens in the messages")]
    [InlineData("输入长度超出限制")]
    [InlineData("对话内容过长，已超出上下文窗口")]
    public void Classify_ContextPatterns_Recognized(String msg)
    {
        Assert.True(ChatErrorHelper.IsContextLengthError(msg));
        var info = ChatErrorHelper.Classify(msg);

        Assert.Equal("CONTEXT_TOO_LONG", info.Code);
        Assert.Contains("上下文窗口", info.Message);
    }

    [Fact]
    [DisplayName("OpenAI maximum context length 可提取窗口数")]
    public void TryExtractContextLength_MaximumContextLength_Extracts()
    {
        var limit = ChatErrorHelper.TryExtractContextLength("This model's maximum context length is 32768 tokens.");
        Assert.Equal(32768, limit);
    }

    [Fact]
    [DisplayName("无窗口数时友好文案不带数值")]
    public void Classify_NoLimit_MessageWithoutNumber()
    {
        var info = ChatErrorHelper.Classify("prompt is too long");
        Assert.Equal("CONTEXT_TOO_LONG", info.Code);
        Assert.Null(info.ContextLength);
        Assert.DoesNotContain("tokens）", info.Message);
    }

    [Fact]
    [DisplayName("非上下文超限错误保持原始信息")]
    public void Classify_OtherError_KeepsOriginal()
    {
        var info = ChatErrorHelper.Classify("模型不存在", "STREAM_ERROR");

        Assert.Equal("STREAM_ERROR", info.Code);
        Assert.Equal("模型不存在", info.Message);
    }

    [Fact]
    [DisplayName("空消息不误判为上下文超限")]
    public void Classify_Empty_NotContextError()
    {
        Assert.False(ChatErrorHelper.IsContextLengthError(null));
        Assert.False(ChatErrorHelper.IsContextLengthError(""));

        var info = ChatErrorHelper.Classify(null);
        Assert.Equal("STREAM_ERROR", info.Code);
    }

    #region 服务商错误体解析与分类

    [Fact]
    [DisplayName("解析 MiMo 产品未激活 JSON，提取 message 与 request_id")]
    public void ParseProviderError_MiMoNotActivated_Extracts()
    {
        var raw = "{\"error\":{\"message\":\"The product is not activated, please confirm that you have activated products and try again after activation.\",\"type\":\"invalid_request_error\",\"param\":null,\"code\":\"invalid_parameter_error\"},\"request_id\":\"10d15c14-bee2-920a-9c0a-c8f9ff577f58\"}";

        var err = ChatErrorHelper.ParseProviderError(raw);

        Assert.Contains("not activated", err.Message);
        Assert.Equal("invalid_parameter_error", err.Code);
        Assert.Equal("invalid_request_error", err.Type);
        Assert.Equal("10d15c14-bee2-920a-9c0a-c8f9ff577f58", err.RequestId);
        Assert.Equal(ChatErrorCategory.NotActivated, ChatErrorHelper.ClassifyCategory(err));
    }

    [Fact]
    [DisplayName("解析 DashScope 顶层 code/message")]
    public void ParseProviderError_DashScopeTopLevel_Extracts()
    {
        var raw = "{\"code\":\"InvalidApiKey\",\"message\":\"Invalid API-key provided.\",\"request_id\":\"abc-123\"}";

        var err = ChatErrorHelper.ParseProviderError(raw);

        Assert.Equal("Invalid API-key provided.", err.Message);
        Assert.Equal("InvalidApiKey", err.Code);
        Assert.Equal("abc-123", err.RequestId);
        Assert.Equal(ChatErrorCategory.Auth, ChatErrorHelper.ClassifyCategory(err));
    }

    [Fact]
    [DisplayName("解析带客户端前缀的流式错误文本")]
    public void ParseProviderError_ClientPrefix_Cleaned()
    {
        var err = ChatErrorHelper.ParseProviderError("[Anthropic] 流式错误 rate limit exceeded, please retry later");

        Assert.Equal("rate limit exceeded, please retry later", err.Message);
        Assert.Equal(ChatErrorCategory.RateLimit, ChatErrorHelper.ClassifyCategory(err));
    }

    [Fact]
    [DisplayName("非 JSON 错误文本保持可读原文")]
    public void ParseProviderError_PlainText_Kept()
    {
        var err = ChatErrorHelper.ParseProviderError("Error code: 400 - bad request");

        Assert.Equal("bad request", err.Message);
        Assert.Equal(ChatErrorCategory.InvalidRequest, ChatErrorHelper.ClassifyCategory(err));
    }

    [Theory]
    [DisplayName("主流服务商报错归类")]
    [InlineData("{\"error\":{\"message\":\"Insufficient balance, please recharge your account.\"}}", ChatErrorCategory.Quota)]
    [InlineData("{\"error\":{\"message\":\"invalid api key provided\"}}", ChatErrorCategory.Auth)]
    [InlineData("{\"error\":{\"message\":\"You exceeded your current quota\"}}", ChatErrorCategory.Quota)]
    [InlineData("{\"error\":{\"message\":\"content_policy_violation\"}}", ChatErrorCategory.ContentPolicy)]
    [InlineData("{\"error\":{\"message\":\"The model `gpt-x` does not exist\"}}", ChatErrorCategory.ModelNotFound)]
    [InlineData("{\"error\":{\"message\":\"upstream request timeout\"}}", ChatErrorCategory.Timeout)]
    [InlineData("{\"error\":{\"message\":\"internal server error\"}}", ChatErrorCategory.ServerError)]
    [InlineData("{\"error\":{\"message\":\"too many requests\",\"code\":\"429\"}}", ChatErrorCategory.RateLimit)]
    public void ParseProviderError_Categories_Mapped(String raw, ChatErrorCategory expected)
    {
        var err = ChatErrorHelper.ParseProviderError(raw);

        Assert.Equal(expected, ChatErrorHelper.ClassifyCategory(err));
    }

    #endregion
}
