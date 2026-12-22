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

    [Fact]
    [DisplayName("步骤生命周期—非流式按开始、策略、请求观察、完成的顺序通知")]
    public async Task GetResponse_NotifiesStepLifecycleInOrder()
    {
        var inner = new CapturingChatClient();
        var order = new List<String>();
        var policy = new DelegatePolicy(context => order.Add("policy"));
        var observer = new RecordingObserver((request, items) => order.Add("observe"));
        var stepObserver = new RecordingStepObserver();
        stepObserver.Starting = context => order.Add($"start:{context.StepIndex}");
        stepObserver.Completed = (context, completion) => order.Add($"end:{context.StepIndex}:{completion.Status}");
        var original = new ChatRequest { Messages = [new ChatMessage { Role = "user", Content = "hi" }] };
        original[ChatContextKeys.StepIndex] = 2;

        using var client = new StepRequestChatClient(inner, [policy], [observer, stepObserver]);
        var response = await client.GetResponseAsync(original);

        Assert.Equal("ok", response.Text);
        Assert.Equal(["start:2", "policy", "observe", "end:2:completed"], order);
        var completion = Assert.Single(stepObserver.Completions);
        Assert.Equal("completed", completion.Status);
        Assert.Equal("stop", completion.StopReason);
        Assert.True(completion.ElapsedMs >= 0);
        Assert.Null(completion.ErrorType);
        Assert.True(stepObserver.Contexts[0].IsFirstStep == false);
        Assert.Equal(2, stepObserver.Contexts[0].StepIndex);
    }

    [Fact]
    [DisplayName("步骤生命周期—模型异常时通知失败并继续抛出原异常")]
    public async Task GetResponse_Failure_NotifiesFailedAndRethrows()
    {
        var inner = new ThrowingChatClient(new InvalidOperationException("boom"));
        var stepObserver = new RecordingStepObserver();
        var original = new ChatRequest { Messages = [new ChatMessage { Role = "user", Content = "hi" }] };

        using var client = new StepRequestChatClient(inner, null, [stepObserver]);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetResponseAsync(original));

        Assert.Equal("boom", ex.Message);
        var completion = Assert.Single(stepObserver.Completions);
        Assert.Equal("failed", completion.Status);
        Assert.Equal("error", completion.StopReason);
        Assert.Equal(nameof(InvalidOperationException), completion.ErrorType);
        Assert.Equal("boom", completion.ErrorMessage);
    }

    [Fact]
    [DisplayName("步骤生命周期—调用方取消时通知 cancelled")]
    public async Task GetResponse_Cancelled_NotifiesCancelled()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var inner = new ThrowingChatClient(new OperationCanceledException(cts.Token));
        var stepObserver = new RecordingStepObserver();
        var original = new ChatRequest { Messages = [new ChatMessage { Role = "user", Content = "hi" }] };

        using var client = new StepRequestChatClient(inner, null, [stepObserver]);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetResponseAsync(original, cts.Token));

        var completion = Assert.Single(stepObserver.Completions);
        Assert.Equal("cancelled", completion.Status);
        Assert.Equal("cancelled", completion.StopReason);
    }

    [Fact]
    [DisplayName("步骤生命周期—流式正常读完只通知一次完成")]
    public async Task GetStreamingResponse_NotifiesCompletedOnce()
    {
        var inner = new CapturingChatClient();
        var stepObserver = new RecordingStepObserver();
        var original = new ChatRequest { Messages = [new ChatMessage { Role = "user", Content = "hi" }] };

        using var client = new StepRequestChatClient(inner, null, [stepObserver]);
        var chunks = new List<String>();
        await foreach (var chunk in client.GetStreamingResponseAsync(original))
            chunks.Add(chunk.Messages?.FirstOrDefault()?.Delta?.Content as String ?? String.Empty);

        Assert.Equal("ok", String.Concat(chunks));
        Assert.Single(stepObserver.Contexts);
        Assert.True(stepObserver.Contexts[0].IsStreaming);
        var completion = Assert.Single(stepObserver.Completions);
        Assert.Equal("completed", completion.Status);
        Assert.Equal("stop", completion.StopReason);
    }

    [Fact]
    [DisplayName("步骤生命周期—流式提前 break 视为取消并通知一次")]
    public async Task GetStreamingResponse_EarlyBreak_NotifiesCancelledOnce()
    {
        var inner = new ManyChunksChatClient(3);
        var stepObserver = new RecordingStepObserver();
        var original = new ChatRequest { Messages = [new ChatMessage { Role = "user", Content = "hi" }] };

        using var client = new StepRequestChatClient(inner, null, [stepObserver]);
        await foreach (var _ in client.GetStreamingResponseAsync(original))
            break;

        var completion = Assert.Single(stepObserver.Completions);
        Assert.Equal("cancelled", completion.Status);
        Assert.Equal("cancelled", completion.StopReason);
    }

    [Fact]
    [DisplayName("步骤生命周期—观察者抛错不影响模型调用与其他观察者")]
    public async Task StepObserver_Throws_DoesNotBreakModelCall()
    {
        var inner = new CapturingChatClient();
        var bad = new RecordingStepObserver
        {
            Starting = _ => throw new InvalidOperationException("start failed"),
            Completed = (_, _) => throw new InvalidOperationException("end failed"),
        };
        var good = new RecordingStepObserver();
        var original = new ChatRequest { Messages = [new ChatMessage { Role = "user", Content = "hi" }] };

        using var client = new StepRequestChatClient(inner, null, [bad, good]);
        var response = await client.GetResponseAsync(original);

        Assert.Equal("ok", response.Text);
        Assert.Single(bad.Contexts);
        Assert.Single(good.Contexts);
        Assert.Single(good.Completions);
        Assert.Equal("completed", good.Completions[0].Status);
    }

    [Fact]
    [DisplayName("步骤生命周期—请求整形策略抛错也通知失败并继续抛出")]
    public async Task PolicyThrows_NotifiesFailed()
    {
        var inner = new CapturingChatClient();
        var stepObserver = new RecordingStepObserver();
        var policy = new ThrowingPolicy();
        var original = new ChatRequest { Messages = [new ChatMessage { Role = "user", Content = "hi" }] };

        using var client = new StepRequestChatClient(inner, [policy], [stepObserver]);
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetResponseAsync(original));

        Assert.Empty(inner.Requests);
        var completion = Assert.Single(stepObserver.Completions);
        Assert.Equal("failed", completion.Status);
        Assert.Equal("error", completion.StopReason);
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

    private sealed class ThrowingPolicy : IStepRequestPolicy
    {
        public Task ApplyAsync(StepRequestContext context, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("policy failed");
    }

    private sealed class RecordingStepObserver : ITurnRequestObserver, ITurnStepObserver
    {
        public List<StepRequestContext> Contexts { get; } = [];
        public List<StepCompletion> Completions { get; } = [];
        public Action<StepRequestContext>? Starting { get; set; }
        public Action<StepRequestContext, StepCompletion>? Completed { get; set; }

        public void Observe(IChatRequest request, IDictionary<String, Object?> items) { }

        public void OnStepStarting(StepRequestContext context)
        {
            Contexts.Add(context);
            Starting?.Invoke(context);
        }

        public void OnStepCompleted(StepRequestContext context, StepCompletion completion)
        {
            Completions.Add(completion);
            Completed?.Invoke(context, completion);
        }
    }

    private sealed class ThrowingChatClient(Exception error) : IChatClient
    {
        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => Task.FromException<IChatResponse>(error);

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            throw error;
#pragma warning disable CS0162
            yield break;
#pragma warning restore CS0162
        }

        public void Dispose() { }
    }

    private sealed class ManyChunksChatClient(Int32 count) : IChatClient
    {
        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            for (var i = 0; i < count; i++)
            {
                var response = new ChatResponse { Model = request.Model };
                response.AddDelta($"c{i}", finishReason: i == count - 1 ? FinishReason.Stop : null);
                yield return response;
            }
            await Task.CompletedTask;
        }

        public void Dispose() { }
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
