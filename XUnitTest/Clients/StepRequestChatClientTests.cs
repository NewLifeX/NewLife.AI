using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using NewLife.AI.Turns;
using Xunit;

namespace XUnitTest.Clients;

/// <summary>步骤请求整形测试。验证发送副本隔离、策略顺序、请求替换、观察者时机与流式一致性。</summary>
[DisplayName("步骤请求整形测试")]
public class StepRequestChatClientTests
{
    [Fact]
    [DisplayName("步骤请求—策略按顺序在发送副本上执行，观察者最后执行")]
    public async Task GetResponse_PoliciesRunInOrderOnIsolatedCopy()
    {
        var inner = new CapturingChatClient();
        var order = new List<String>();
        IChatRequest? seenOriginal = null;
        var original = new ChatRequest
        {
            Model = "unit-test-model",
            UserId = "user-1",
            ConversationId = "conv-1",
            Messages = [new ChatMessage { Role = "user", Content = "hi" }],
        };
        var originalMessage = original.Messages[0];

        var first = new DelegatePolicy(context =>
        {
            order.Add("first");
            seenOriginal = context.OriginalRequest;
            Assert.False(context.IsStreaming);
            Assert.True(context.IsFirstStep);
            Assert.Equal("user-1", context.UserId);
            Assert.Equal("conv-1", context.ConversationId);
            Assert.NotSame(original, context.Request);
            Assert.NotSame(original.Messages, context.Messages);
            Assert.NotSame(originalMessage, context.Messages[0]);
            context.Messages[0].Content = "changed";
            context.Messages.Add(new ChatMessage { Role = "user", Content = "first" });
        });
        var second = new DelegatePolicy(context =>
        {
            order.Add("second");
            Assert.Contains(context.Messages, m => (m.Content as String) == "first");
            context.UserId = "user-2";
            context.Messages.Add(new ChatMessage { Role = "user", Content = "second" });
        });
        var observer1 = new RecordingObserver((request, items) =>
        {
            order.Add("observe-1");
            Assert.Contains(request.Messages, m => (m.Content as String) == "first");
            Assert.Contains(request.Messages, m => (m.Content as String) == "second");
            Assert.Equal("user-2", request.UserId);
        });
        var observer2 = new RecordingObserver((request, items) => order.Add("observe-2"));

        using var client = new StepRequestChatClient(inner, [first, second], [observer1, observer2]);
        var response = await client.GetResponseAsync(original);

        Assert.Equal(["first", "second", "observe-1", "observe-2"], order);
        Assert.Same(original, seenOriginal);
        Assert.Equal("ok", response.Text);
        var sent = Assert.IsType<ChatRequest>(Assert.Single(inner.Requests));
        Assert.NotSame(original, sent);
        Assert.Equal("user-2", sent.UserId);
        Assert.Equal(["changed", "first", "second"], sent.Messages.Select(m => m.Content as String).ToArray());
        // 共享历史保持原样
        Assert.Equal(["hi"], original.Messages.Select(m => m.Content as String).ToArray());
        Assert.Equal("user-1", original.UserId);
        Assert.NotSame(originalMessage, sent.Messages[0]);
        Assert.Equal(1, observer1.Calls);
        Assert.Equal(1, observer2.Calls);
        Assert.Same(sent, observer1.LastRequest);
    }

    [Fact]
    [DisplayName("步骤请求—流式调用同样执行策略，观察者在策略后执行")]
    public async Task GetStreamingResponse_ObserverRunsAfterPolicies()
    {
        var inner = new CapturingChatClient();
        var order = new List<String>();
        var policy = new DelegatePolicy(context =>
        {
            order.Add("policy");
            Assert.True(context.IsStreaming);
            context.Messages.Add(new ChatMessage { Role = "user", Content = "POLICY" });
        });
        var observer = new RecordingObserver((request, items) =>
        {
            order.Add("observe");
            Assert.Contains(request.Messages, m => (m.Content as String) == "POLICY");
            Assert.Equal(2, request.Messages.Count);
            items["observed"] = true;
        });
        var original = new ChatRequest { Messages = [new ChatMessage { Role = "user", Content = "hi" }] };

        using var client = new StepRequestChatClient(inner, [policy], [observer]);
        var chunks = new List<String>();
        await foreach (var chunk in client.GetStreamingResponseAsync(original))
            chunks.Add(chunk.Messages?.FirstOrDefault()?.Delta?.Content as String ?? String.Empty);

        Assert.Equal("ok", String.Concat(chunks));
        Assert.Equal(["policy", "observe"], order);
        Assert.Equal(1, observer.Calls);
        Assert.Equal(true, observer.LastItems!["observed"]);
        Assert.Single(original.Messages);
        var sent = Assert.IsType<ChatRequest>(Assert.Single(inner.Requests));
        Assert.True(sent.Stream);
        Assert.Same(sent, observer.LastRequest);
    }

    [Fact]
    [DisplayName("步骤请求—策略替换 Request 后观察者与模型收到新请求")]
    public async Task GetResponse_PolicyCanReplaceRequest()
    {
        var inner = new CapturingChatClient();
        IChatRequest? observed = null;
        var replacement = new ChatRequest
        {
            Model = "replacement",
            Messages = [new ChatMessage { Role = "user", Content = "replaced" }],
        };
        var policy = new DelegatePolicy(context => context.Request = replacement);
        var observer = new RecordingObserver((request, items) => observed = request);

        using var client = new StepRequestChatClient(inner, [policy], [observer]);
        var original = new ChatRequest
        {
            Model = "original",
            Messages = [new ChatMessage { Role = "user", Content = "hi" }],
        };

        var response = await client.GetResponseAsync(original);

        Assert.Equal("ok", response.Text);
        var sent = Assert.Single(inner.Requests);
        Assert.Same(replacement, sent);
        Assert.Same(replacement, observed);
        Assert.Equal("original", original.Model);
        Assert.Single(original.Messages);
    }

    [Fact]
    [DisplayName("步骤请求—无策略与观察者时仍复制消息并转发")]
    public async Task GetResponse_NoPolicies_StillClonesAndForwards()
    {
        var inner = new CapturingChatClient();
        using var client = new StepRequestChatClient(inner, null, null);
        var original = new ChatRequest { Messages = [new ChatMessage { Role = "user", Content = "hi" }] };

        var response = await client.GetResponseAsync(original);

        Assert.Equal("ok", response.Text);
        var sent = Assert.Single(inner.Requests);
        Assert.NotSame(original, sent);
        Assert.NotSame(original.Messages, sent.Messages);
        Assert.NotSame(original.Messages[0], sent.Messages[0]);
    }

    [Fact]
    [DisplayName("步骤请求—从请求共享 Items 读取步骤序号")]
    public async Task GetResponse_ReadsStepIndexFromSharedItems()
    {
        var inner = new CapturingChatClient();
        Int32 seenIndex = -1;
        var policy = new DelegatePolicy(context =>
        {
            seenIndex = context.StepIndex;
            Assert.False(context.IsFirstStep);
        });
        using var client = new StepRequestChatClient(inner, [policy], []);
        var original = new ChatRequest { Messages = [new ChatMessage { Role = "user", Content = "hi" }] };
        original[ChatContextKeys.StepIndex] = 2;

        await client.GetResponseAsync(original);

        Assert.Equal(2, seenIndex);
    }

    #region 辅助

    private sealed class DelegatePolicy(Action<StepRequestContext> apply) : IStepRequestPolicy
    {
        public Task ApplyAsync(StepRequestContext context, CancellationToken cancellationToken = default)
        {
            apply(context);
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingObserver(Action<IChatRequest, IDictionary<String, Object?>> observe) : ITurnRequestObserver
    {
        public Int32 Calls { get; private set; }
        public IChatRequest? LastRequest { get; private set; }
        public IDictionary<String, Object?>? LastItems { get; private set; }

        public void Observe(IChatRequest request, IDictionary<String, Object?> items)
        {
            Calls++;
            LastRequest = request;
            LastItems = items;
            observe(request, items);
        }
    }

    private sealed class CapturingChatClient : IChatClient
    {
        public List<IChatRequest> Requests { get; } = [];

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            var response = new ChatResponse { Model = request.Model };
            response.Add("ok", finishReason: FinishReason.Stop);
            return Task.FromResult<IChatResponse>(response);
        }

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            var response = new ChatResponse { Model = request.Model };
            response.AddDelta("ok", finishReason: FinishReason.Stop);
            yield return response;
            await Task.CompletedTask;
        }

        public void Dispose() { }
    }

    #endregion
}
