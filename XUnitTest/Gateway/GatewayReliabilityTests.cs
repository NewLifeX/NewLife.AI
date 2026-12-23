using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NewLife.AI.Clients;
using NewLife.AI.Clients.OpenAI;
using NewLife.AI.Models;
using NewLife.ChatAI.Controllers;
using NewLife.ChatAI.Entity;
using NewLife.ChatAI.Services;
using NewLife.Log;
using Xunit;

namespace XUnitTest.Gateway;

/// <summary>网关可靠性兜底测试：GW-1l 长任务保活、GW-1m JSON 输出重试、GW-2f 模型别名映射。</summary>
[DisplayName("网关长任务保活、JSON 输出校验与模型别名测试")]
public class GatewayReliabilityTests
{
    #region GW-1l 长任务保活

    [Fact]
    [DisplayName("GW-1l 长任务保活：快速完成走常规 Ok，不写前导空白")]
    public async Task OkWithKeepAlive_FastCompletion_ReturnsNormalOk()
    {
        var controller = NewController(out var context, out var body);

        var action = await controller.OkWithKeepAliveAsync(
            () => Task.FromResult(new { ok = true }),
            _ => new BadRequestObjectResult("fast-error"),
            CancellationToken.None,
            TimeSpan.FromSeconds(5),
            TimeSpan.FromMilliseconds(10));

        var ok = Assert.IsType<OkObjectResult>(action);
        Assert.NotNull(ok.Value);
        Assert.Equal(0, body.Length);
        Assert.Equal(200, context.Response.StatusCode);
    }

    [Fact]
    [DisplayName("GW-1l 长任务保活：慢请求先提交 200 并写前导空白，完成后仍是合法 JSON")]
    public async Task OkWithKeepAlive_SlowCompletion_WritesWhitespaceThenJson()
    {
        var controller = NewController(out var context, out var body);
        var release = new TaskCompletionSource<Boolean>(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = controller.OkWithKeepAliveAsync(
            async () =>
            {
                await release.Task.ConfigureAwait(false);
                return new { ok = true, value = 42 };
            },
            _ => new BadRequestObjectResult("slow-error"),
            CancellationToken.None,
            TimeSpan.FromMilliseconds(20),
            TimeSpan.FromMilliseconds(15));

        await Task.Delay(90);
        release.SetResult(true);
        var action = await pending;

        Assert.IsType<EmptyResult>(action);
        Assert.Equal(200, context.Response.StatusCode);
        Assert.Equal("application/json; charset=utf-8", context.Response.ContentType);
        var raw = Encoding.UTF8.GetString(body.ToArray());
        Assert.StartsWith(" ", raw);
        using var doc = JsonDocument.Parse(raw.Trim());
        Assert.True(doc.RootElement.GetProperty("ok").GetBoolean());
        Assert.Equal(42, doc.RootElement.GetProperty("value").GetInt32());
    }

    [Fact]
    [DisplayName("GW-1l 长任务保活：慢请求异常在 200 响应体中返回结构化错误")]
    public async Task OkWithKeepAlive_SlowFailure_WritesStructuredError()
    {
        var controller = NewController(out var context, out var body);
        var release = new TaskCompletionSource<Boolean>(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = controller.OkWithKeepAliveAsync<Object>(
            async () =>
            {
                await release.Task.ConfigureAwait(false);
                throw new InvalidOperationException("upstream boom");
            },
            _ => new BadRequestObjectResult("fast-error"),
            CancellationToken.None,
            TimeSpan.FromMilliseconds(20),
            TimeSpan.FromMilliseconds(15));

        await Task.Delay(70);
        release.SetResult(true);
        var action = await pending;

        Assert.IsType<EmptyResult>(action);
        Assert.Equal(200, context.Response.StatusCode);
        var raw = Encoding.UTF8.GetString(body.ToArray());
        Assert.StartsWith(" ", raw);
        using var doc = JsonDocument.Parse(raw.Trim());
        var error = doc.RootElement.GetProperty("error");
        Assert.Equal("UPSTREAM_ERROR", error.GetProperty("code").GetString());
        Assert.Equal("upstream boom", error.GetProperty("message").GetString());
    }

    #endregion

    #region GW-1m JSON 输出校验

    [Fact]
    [DisplayName("GW-1m JSON 输出：json_object 首次返回非 JSON，重试一次返回合法对象")]
    public async Task CompletionGateway_JsonObject_InvalidThenValid_RetriesOnce()
    {
        var client = new SequenceChatClient("not json", """{"answer":"ok"}""");
        var flow = new SequenceFlow(new ChatSetting(), client);
        var request = JsonRequest(new Dictionary<String, Object> { ["type"] = "json_object" });

        var result = await flow.CompletionGatewayAsync(Messages(), NewModel(), 0, 0, request, CancellationToken.None);

        Assert.Equal(2, client.Calls);
        Assert.Equal("""{"answer":"ok"}""", GetContent(result));
    }

    [Fact]
    [DisplayName("GW-1m JSON 输出：重试成功时累加两次调用的 Usage")]
    public async Task CompletionGateway_JsonRetry_AccumulatesUsageFromBothAttempts()
    {
        var client = new SequenceChatClient("not json", """{"answer":"ok"}""");
        var flow = new SequenceFlow(new ChatSetting(), client);
        var request = JsonRequest(new Dictionary<String, Object> { ["type"] = "json_object" });

        var result = await flow.CompletionGatewayAsync(Messages(), NewModel(), 0, 0, request, CancellationToken.None);

        Assert.Equal(2, client.Calls);
        Assert.NotNull(result.Usage);
        Assert.Equal(2, result.Usage!.TotalTokens);
    }

    [Theory]
    [DisplayName("GW-1m 非流式 FinishReason：各协议保留真实完成原因，Responses 为 incomplete")]
    [InlineData(FinishReason.Length, "length", "max_tokens", "MAX_TOKENS", "max_output_tokens")]
    [InlineData(FinishReason.ContentFilter, "content_filter", "refusal", "SAFETY", "content_filter")]
    public async Task CompletionGateway_FinishReason_PropagatesToAllProtocols(FinishReason finishReason, String openaiValue, String anthropicStop, String geminiFinish, String responsesReason)
    {
        var client = new FinishReasonChatClient(finishReason);
        var flow = new SequenceFlow(new ChatSetting(), client);
        var result = await flow.CompletionGatewayAsync(Messages(), NewModel(), 0, 0, new ChatRequest { Model = "unit-test-model" }, CancellationToken.None);

        var choice = Assert.Single(result.Messages!);
        Assert.Equal(finishReason, choice.FinishReason);

        var openai = GatewayService.FormatResponse(result, GatewayProtocol.OpenAI);
        Assert.Contains($"\"finish_reason\":\"{openaiValue}\"", openai);
        var anthropic = GatewayService.FormatResponse(result, GatewayProtocol.Anthropic);
        Assert.Contains($"\"stop_reason\":\"{anthropicStop}\"", anthropic);
        var gemini = GatewayService.FormatResponse(result, GatewayProtocol.Gemini);
        Assert.Contains($"\"finishReason\":\"{geminiFinish}\"", gemini);

        var responses = OpenAIResponsesResponse.From(result);
        Assert.Equal("incomplete", responses.Status);
        var incompleteDetails = Assert.IsAssignableFrom<IDictionary<String, Object?>>(responses.IncompleteDetails);
        Assert.Equal(responsesReason, incompleteDetails["reason"]?.ToString());
    }

    [Fact]
    [DisplayName("GW-1m JSON 输出：json_schema 首次空白，重试一次返回合法数组")]
    public async Task CompletionGateway_JsonSchema_EmptyThenArray_RetriesOnce()
    {
        var client = new SequenceChatClient("   ", "[1,2,3]");
        var flow = new SequenceFlow(new ChatSetting(), client);
        var request = JsonRequest("""{"type":"json_schema","json_schema":{"name":"nums","schema":{"type":"array"}}}""");

        var result = await flow.CompletionGatewayAsync(Messages(), NewModel(), 0, 0, request, CancellationToken.None);

        Assert.Equal(2, client.Calls);
        Assert.Equal("[1,2,3]", GetContent(result));
    }

    [Fact]
    [DisplayName("GW-1m JSON 输出：两次都非法时只重试一次并保留最后结果")]
    public async Task CompletionGateway_StillInvalid_StopsAfterOneRetry()
    {
        var client = new SequenceChatClient("first invalid", "second invalid");
        var flow = new SequenceFlow(new ChatSetting(), client);
        var request = JsonRequest(new Dictionary<String, Object> { ["type"] = "json_object" });

        var result = await flow.CompletionGatewayAsync(Messages(), NewModel(), 0, 0, request, CancellationToken.None);

        Assert.Equal(2, client.Calls);
        Assert.Equal("second invalid", GetContent(result));
    }

    [Fact]
    [DisplayName("GW-1m JSON 输出：首次合法对象不重试")]
    public async Task CompletionGateway_ValidObject_DoesNotRetry()
    {
        var client = new SequenceChatClient("""{"ok":true}""");
        var flow = new SequenceFlow(new ChatSetting(), client);
        var request = JsonRequest(new Dictionary<String, Object> { ["type"] = "json_object" });

        var result = await flow.CompletionGatewayAsync(Messages(), NewModel(), 0, 0, request, CancellationToken.None);

        Assert.Equal(1, client.Calls);
        Assert.Equal("""{"ok":true}""", GetContent(result));
    }

    [Fact]
    [DisplayName("GW-1m JSON 输出：未声明 JSON 要求时普通文本不重试")]
    public async Task CompletionGateway_PlainText_DoesNotRetry()
    {
        var client = new SequenceChatClient("plain text");
        var flow = new SequenceFlow(new ChatSetting(), client);

        var result = await flow.CompletionGatewayAsync(Messages(), NewModel(), 0, 0, new ChatRequest { Model = "unit-test-model" }, CancellationToken.None);

        Assert.Equal(1, client.Calls);
        Assert.Equal("plain text", GetContent(result));
    }

    [Fact]
    [DisplayName("GW-1m JSON 输出：模型抛异常时不重试")]
    public async Task CompletionGateway_ProviderError_DoesNotRetry()
    {
        var client = new ThrowingChatClient();
        var flow = new SequenceFlow(new ChatSetting(), client);
        var request = JsonRequest(new Dictionary<String, Object> { ["type"] = "json_object" });

        var ex = await Assert.ThrowsAsync<GatewayFlowException>(() => flow.CompletionGatewayAsync(Messages(), NewModel(), 0, 0, request, CancellationToken.None));

        Assert.Equal(1, client.Calls);
        Assert.Equal("CHAT_ERROR", ex.Code);
        Assert.Equal("provider unavailable", ex.Message);
        Assert.Equal(502, ex.StatusCode);
    }

    [Theory]
    [DisplayName("非流式流程错误码映射对应 HTTP 状态码")]
    [InlineData("quota_exceeded", 429)]
    [InlineData("CONTEXT_TOO_LONG", 400)]
    [InlineData("content_blocked", 400)]
    [InlineData("MODEL_INVALID", 400)]
    [InlineData("MODEL_UNAVAILABLE", 503)]
    [InlineData("GATE_REJECTED", 403)]
    [InlineData("CHAT_ERROR", 502)]
    [InlineData("", 502)]
    public void GatewayFlowException_MapsStatusCode(String code, Int32 expected)
    {
        Assert.Equal(expected, GatewayFlowException.ResolveStatusCode(code));
    }

    [Theory]
    [DisplayName("GW-1m JSON 输出：只把对象或数组视为合法 JSON 输出")]
    [InlineData("{}", true)]
    [InlineData("[]", true)]
    [InlineData("""{"ok":1}""", true)]
    [InlineData("null", false)]
    [InlineData("42", false)]
    [InlineData("\"text\"", false)]
    [InlineData("not json", false)]
    [InlineData("", false)]
    public void IsJsonObjectOrArray_RequiresObjectOrArray(String content, Boolean expected)
        => Assert.Equal(expected, MessageFlowForGateway.IsJsonObjectOrArray(content));

    #endregion

    #region GW-2f 模型别名映射

    [Theory]
    [DisplayName("GW-2f 模型别名：按前缀归一到目标模型且忽略大小写")]
    [InlineData("claude-opus-4-7", "deepseek-v4-pro")]
    [InlineData("claude-opus", "deepseek-v4-pro")]
    [InlineData("CLAUDE-OPUS-4-8", "deepseek-v4-pro")]
    [InlineData("claude-sonnet-5.5", "deepseek-flash")]
    [InlineData("claude-sonnet", "deepseek-flash")]
    [InlineData("claude-haiku-4-5", "deepseek-flash")]
    [InlineData("CLAUDE-HAIKU", "deepseek-flash")]
    public void ResolveModelAlias_PrefixMappings(String modelCode, String expected)
        => Assert.Equal(expected, new AliasProbe().Resolve(modelCode));

    [Theory]
    [DisplayName("GW-2f 模型别名：精确目标模型、其他模型与空值不命中别名")]
    [InlineData("deepseek-v4-pro")]
    [InlineData("deepseek-flash")]
    [InlineData("qwen3.6-flash")]
    [InlineData("gpt-5")]
    [InlineData("")]
    [InlineData(null)]
    public void ResolveModelAlias_NonAlias_ReturnsNull(String? modelCode)
        => Assert.Null(new AliasProbe().Resolve(modelCode));

    #endregion

    #region 辅助

    private static IList<AiChatMessage> Messages() => [new AiChatMessage { Role = "user", Content = "请返回 JSON" }];

    private static ModelConfig NewModel() => new() { Code = "unit-test-model", Name = "unit-test-model" };

    private static ChatRequest JsonRequest(Object responseFormat) => new()
    {
        Model = "unit-test-model",
        ResponseFormat = responseFormat,
        Stream = false,
    };

    private static String? GetContent(ChatResponse result) => result.Messages?.FirstOrDefault()?.Message?.Content?.ToString();

    private static GatewayController NewController(out DefaultHttpContext context, out MemoryStream body)
    {
        context = new DefaultHttpContext();
        body = new MemoryStream();
        context.Response.Body = body;
        return new GatewayController(null!, null!, null!, null!)
        {
            ControllerContext = new ControllerContext { HttpContext = context },
        };
    }

    private sealed class SequenceFlow(ChatSetting setting, IChatClient client) : MessageFlowForGateway(null!, setting, null, Logger.Null, null)
    {
        protected override IChatClient? CreateClient(ModelConfig model) => client;
    }

    private sealed class SequenceChatClient(params String[] replies) : IChatClient
    {
        public Int32 Calls { get; private set; }

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            var index = Calls++;
            var reply = replies[Math.Min(index, replies.Length - 1)];
            var response = new ChatResponse { Usage = new UsageDetails { TotalTokens = 1 } };
            response.Add(reply, finishReason: FinishReason.Stop);
            return Task.FromResult<IChatResponse>(response);
        }

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;
            yield break;
        }

        public void Dispose() { }
    }

    private sealed class ThrowingChatClient : IChatClient
    {
        public Int32 Calls { get; private set; }

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            Calls++;
            throw new InvalidOperationException("provider unavailable");
        }

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;
            yield break;
        }

        public void Dispose() { }
    }

    private sealed class FinishReasonChatClient(FinishReason finishReason) : IChatClient
    {
        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            var response = new ChatResponse();
            response.Add("部分内容", finishReason: finishReason);
            return Task.FromResult<IChatResponse>(response);
        }

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;
            yield break;
        }

        public void Dispose() { }
    }

    private sealed class AliasProbe() : ModelService(null!, null, null!, Logger.Null)
    {
        public String? Resolve(String? modelCode) => ResolveModelAlias(modelCode);
    }

    #endregion
}
