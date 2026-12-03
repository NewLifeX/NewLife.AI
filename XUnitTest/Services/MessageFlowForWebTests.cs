using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Models;
using NewLife.ChatAI;
using NewLife.ChatAI.Entity;
using NewLife.ChatAI.Services;
using NewLife.Log;
using Xunit;

namespace XUnitTest.Services;

/// <summary>社区版 Web 消息流薄通道测试</summary>
[DisplayName("MessageFlowForWeb 薄通道测试")]
public class MessageFlowForWebTests
{
    [Fact]
    [DisplayName("Web 流式适配器走薄通道且不重复发送边界事件")]
    public async Task ExecuteStreamAsync_UsesThinChannel_WithoutBoundaryEvents()
    {
        var client = new FakeChatClient();
        var flow = new TestWebFlow(client);
        var context = new MessageFlowContext
        {
            ModelConfig = new ModelConfig { Id = 1, Code = "test-model" },
            ContextMessages = [new AiChatMessage { Role = "user", Content = "你好" }],
        };

        var events = new List<ChatStreamEvent>();
        await foreach (var ev in flow.Execute(context, CancellationToken.None))
            events.Add(ev);

        Assert.Equal(1, client.StreamCalls);
        Assert.DoesNotContain(events, e => e.Type == "message_start");
        Assert.DoesNotContain(events, e => e.Type == "message_done");
        Assert.Equal("你好", String.Concat(events.Where(e => e.Type == "content_delta").Select(e => e.Content)));
    }

    private sealed class TestWebFlow(IChatClient client) : MessageFlowForWeb(null!, null, new ChatSetting(), null!, Logger.Null, null)
    {
        protected override IChatClient? CreateClient(ModelConfig model) => client;

        public IAsyncEnumerable<ChatStreamEvent> Execute(MessageFlowContext context, CancellationToken cancellationToken)
            => ExecuteStreamAsync(context, cancellationToken);
    }

    [Fact]
    [DisplayName("Web 流式适配器把核心原始错误翻译成友好错误事件")]
    public async Task ExecuteStreamAsync_TranslatesCoreError()
    {
        var flow = new TestWebFlow(new FakeChatClient { Error = "insufficient balance" });
        var context = new MessageFlowContext
        {
            ModelConfig = new ModelConfig { Id = 1, Code = "test-model" },
            ContextMessages = [new AiChatMessage { Role = "user", Content = "你好" }],
        };

        var events = new List<ChatStreamEvent>();
        await foreach (var ev in flow.Execute(context, CancellationToken.None))
            events.Add(ev);

        var error = Assert.Single(events, e => e.Type == "error");
        Assert.Equal("PROVIDER_QUOTA_EXCEEDED", error.Code);
        Assert.Same(error, context.DeferredError);
    }

    private sealed class FakeChatClient : IChatClient
    {
        public String? Error { get; set; }
        public Int32 StreamCalls { get; private set; }

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult<IChatResponse>(new ChatResponse());

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            StreamCalls++;

            if (Error != null) throw new InvalidOperationException(Error);

            var first = new ChatResponse();
            first.AddDelta("你");
            var second = new ChatResponse { Usage = new UsageDetails { TotalTokens = 2 } };
            second.AddDelta("好", finishReason: FinishReason.Stop);

            yield return first;
            yield return second;
        }

        public void Dispose() { }
    }
}
