using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Handlers;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using NewLife.AI.Turns;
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
    [DisplayName("请求采样与高级参数透传到上游")]
    public void CreateFlowContext_CopiesSamplingAndAdvancedOptions()
    {
        var request = new ChatRequest
        {
            Model = "unit-test-model",
            MaxTokens = 123,
            Temperature = 0.5,
            TopP = 0.8,
            TopK = 40,
            Stop = ["END"],
            PresencePenalty = 0.1,
            FrequencyPenalty = 0.2,
            Seed = 7,
            ParallelToolCalls = false,
            ReasoningEffort = "high",
            ResponseFormat = new Dictionary<String, Object> { ["type"] = "json_object" },
            LogitBias = new Dictionary<String, Int32> { ["1"] = 2 },
            ServiceTier = "priority",
            Store = true,
            Metadata = new Dictionary<String, String> { ["k"] = "v" },
            PromptCacheKey = "cache-key",
            SafetyIdentifier = "safe-id",
            Verbosity = "low",
            Prediction = new Dictionary<String, Object> { ["type"] = "content" },
            WebSearchOptions = new Dictionary<String, Object> { ["search_context_size"] = "high" },
            N = 2,
            Modalities = ["text", "audio"],
            Audio = new Dictionary<String, Object> { ["voice"] = "alloy", ["format"] = "wav" },
            EnableWebSearch = false,
        };

        var flow = NewFlow(enableUserIsolation: false).CreateGatewayFlowContext([], NewModel(), 1, 0, request);
        var options = flow.Options;

        Assert.Equal(123, options.MaxTokens);
        Assert.Equal(0.5, options.Temperature);
        Assert.Equal(0.8, options.TopP);
        Assert.Equal(40, options.TopK);
        Assert.Equal(new[] { "END" }, options.Stop);
        Assert.Equal(0.1, options.PresencePenalty);
        Assert.Equal(0.2, options.FrequencyPenalty);
        Assert.Equal(7, options.Seed);
        Assert.False(options.ParallelToolCalls);
        Assert.Equal("high", options.ReasoningEffort);
        Assert.Equal("json_object", Assert.IsAssignableFrom<IDictionary<String, Object>>(options.ResponseFormat)["type"]);
        Assert.Equal(2, options.LogitBias!["1"]);
        Assert.Equal("priority", options.ServiceTier);
        Assert.True(options.Store);
        Assert.Equal("v", options.Metadata!["k"]);
        Assert.Equal("cache-key", options.PromptCacheKey);
        Assert.Equal("safe-id", options.SafetyIdentifier);
        Assert.Equal("low", options.Verbosity);
        Assert.Equal("content", Assert.IsAssignableFrom<IDictionary<String, Object>>(options.Prediction)["type"]);
        Assert.Equal("high", Assert.IsAssignableFrom<IDictionary<String, Object>>(options.WebSearchOptions)["search_context_size"]);
        Assert.Equal(2, options.N);
        Assert.Equal(["text", "audio"], options.Modalities);
        Assert.False(options.EnableWebSearch);
        Assert.NotNull(options.Audio);
    }

    [Fact]
    [DisplayName("网关流式纯转发—透传内容、工具调用、服务端工具与引用")]
    public async Task StreamGatewayAsync_ThinMode_PropagatesEvents()
    {
        var flow = new StreamingFlow(new ChatSetting(), new StreamingRichChatClient());

        var events = new List<ChatStreamEvent>();
        await foreach (var ev in flow.StreamGatewayAsync([new AiChatMessage { Role = "user", Content = "你好" }], NewModel(), 0, 0, null, CancellationToken.None))
            events.Add(ev);

        Assert.Equal("你好", String.Concat(events.Where(e => e.Type == "content_delta").Select(e => e.Content)));
        Assert.Single(events.Where(e => e.Type == "tool_call_start"));
        Assert.Single(events.Where(e => e.Type == "tool_call_done"));
        Assert.Single(events.Where(e => e.Type == "server_tool_calls"));
        Assert.Single(events.Where(e => e.Type == "web_citation"));
        Assert.Equal("message_done", events.Last().Type);
    }

    [Fact]
    [DisplayName("网关薄通道—流式与非流式都执行统一的步骤请求策略")]
    public async Task GatewayThinChannels_RunStepRequestPolicies()
    {
        var policy = new CountingPolicy();
        var observer = new CountingObserver();
        var completionFlow = new PolicyFlow(new ChatSetting(), new ThinkingChatClient(), policy, observer);

        var result = await completionFlow.CompletionGatewayAsync([new AiChatMessage { Role = "user", Content = "你好" }], NewModel(), 0, 0, null, CancellationToken.None);
        Assert.Equal("正文", result.Messages![0].Message!.Content);

        var streamFlow = new PolicyFlow(new ChatSetting(), new StreamingRichChatClient(), policy, observer);
        var events = new List<ChatStreamEvent>();
        await foreach (var ev in streamFlow.StreamGatewayAsync([new AiChatMessage { Role = "user", Content = "你好" }], NewModel(), 0, 0, null, CancellationToken.None))
            events.Add(ev);

        Assert.Equal("你好", String.Concat(events.Where(e => e.Type == "content_delta").Select(e => e.Content)));
        Assert.Contains(events, e => e.Type == "message_done");
        Assert.Equal(2, policy.Calls);
        Assert.Equal(2, observer.Calls);
    }

    [Fact]
    [DisplayName("网关非流式纯转发—透传工具调用、服务端工具与引用")]
    public async Task CompletionGatewayAsync_ThinMode_PropagatesToolCallsAndCitations()
    {
        var client = new RichChatClient
        {
            ToolCalls =
            [
                new ToolCall
                {
                    Id = "call_1",
                    Type = "function",
                    Function = new FunctionCall { Name = "search", Arguments = "{}" },
                },
            ],
            ServerToolCalls = new[] { new { type = "web_search", signature = "sig" } },
            Annotations = [new { url = "https://example.com", title = "示例" }],
        };
        var flow = new RichFlow(new ChatSetting(), client);

        var result = await flow.CompletionGatewayAsync([new AiChatMessage { Role = "user", Content = "你好" }], NewModel(), 0, 0, null, CancellationToken.None);

        var choice = result.Messages![0];
        var message = choice.Message!;
        Assert.Equal(FinishReason.ToolCalls, choice.FinishReason);
        Assert.Single(message.ToolCalls!);
        Assert.Equal("search", message.ToolCalls![0].Function!.Name);
        Assert.NotNull(message.ServerToolCalls);
        Assert.NotNull(message.Annotations);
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
        protected override IChatClient? CreateClient(ModelConfig model) => new ThinkingChatClient();
    }

    private sealed class PolicyFlow(ChatSetting setting, IChatClient client, IStepRequestPolicy policy, ITurnRequestObserver observer)
        : MessageFlowForGateway(null!, setting, null, Logger.Null, null)
    {
        protected override IChatClient? CreateClient(ModelConfig model) => client;

        protected override TurnProfile CreateTurnProfile(ChatFlowRequest request)
        {
            var profile = base.CreateTurnProfile(request);
            profile.RequestPolicies.Add(policy);
            profile.RequestObservers.Add(observer);
            profile.EnableTools = false;
            return profile;
        }
    }

    private sealed class CountingPolicy : IStepRequestPolicy
    {
        public Int32 Calls { get; private set; }

        public Task ApplyAsync(StepRequestContext context, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.CompletedTask;
        }
    }

    private sealed class CountingObserver : ITurnRequestObserver
    {
        public Int32 Calls { get; private set; }

        public void Observe(IChatRequest request, IDictionary<String, Object?> items) => Calls++;
    }

    private sealed class RichFlow(ChatSetting setting, IChatClient client) : MessageFlowForGateway(null!, setting, null, Logger.Null, null)
    {
        protected override IChatClient? CreateClient(ModelConfig model) => client;
    }

    private sealed class StreamingFlow(ChatSetting setting, IChatClient client) : MessageFlowForGateway(null!, setting, null, Logger.Null, null)
    {
        protected override IChatClient? CreateClient(ModelConfig model) => client;
    }

    private sealed class StreamingRichChatClient : IChatClient
    {
        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var first = new ChatResponse();
            var firstChoice = first.AddDelta("你");
            firstChoice.Delta!.ToolCalls =
            [
                new ToolCall
                {
                    Id = "call_1",
                    Function = new FunctionCall { Name = "search", Arguments = "{}" },
                },
            ];
            firstChoice.Delta.ServerToolCalls = new[] { new { type = "web_search", signature = "sig" } };
            firstChoice.Delta.Annotations = [new { url = "https://example.com", title = "示例" }];
            yield return first;

            var second = new ChatResponse { Usage = new UsageDetails { TotalTokens = 2 } };
            second.AddDelta("好", finishReason: FinishReason.Stop);
            yield return second;

            await Task.CompletedTask;
        }

        public void Dispose() { }
    }

    private sealed class RichChatClient : IChatClient
    {
        public IList<ToolCall>? ToolCalls { get; set; }
        public Object? ServerToolCalls { get; set; }
        public IList<Object>? Annotations { get; set; }

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            var response = new ChatResponse { Usage = new UsageDetails { TotalTokens = 1 } };
            var choice = response.Add("正文", "思考内容", ToolCalls is { Count: > 0 } ? FinishReason.ToolCalls : FinishReason.Stop);
            if (choice?.Message != null)
            {
                choice.Message.ToolCalls = ToolCalls;
                choice.Message.ServerToolCalls = ServerToolCalls;
                choice.Message.Annotations = Annotations;
            }
            return Task.FromResult<IChatResponse>(response);
        }

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;
            yield break;
        }

        public void Dispose() { }
    }

    private sealed class ThinkingChatClient : IChatClient
    {
        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            var response = new ChatResponse { Usage = new UsageDetails { TotalTokens = 1 } };
            response.Add("正文", "思考内容", FinishReason.Stop);
            return Task.FromResult<IChatResponse>(response);
        }

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;
            yield break;
        }

        public void Dispose() { }
    }

    #endregion
}
