using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Models;
using Xunit;

namespace XUnitTest.Clients;

/// <summary>UsageByteChatClient 中间件测试：请求/响应字节写入 UsageDetails</summary>
[DisplayName("用量字节中间件测试")]
public class UsageByteChatClientTests
{
    [Fact]
    [DisplayName("非流式—输入字节与输出字节写入 Usage")]
    public async Task GetResponse_FillsBytes()
    {
        var client = new UsageByteChatClient(new FakeClient("hello"));
        var request = new ChatRequest
        {
            Messages = [new ChatMessage { Role = "user", Content = "hi" }],
            Tools = [new ChatTool { Type = "function", Function = new FunctionDefinition { Name = "search", Description = "web" } }],
        };

        var response = await client.GetResponseAsync(request);

        Assert.NotNull(response.Usage);
        Assert.True(response.Usage!.InputBytes > UsageByteCounterText(request.Messages));
        Assert.Equal(5, response.Usage.OutputBytes);
        Assert.True(response.Usage.EstimatedInputTokens > 0);
    }

    [Fact]
    [DisplayName("流式—每个 Usage chunk 携带截至当前的累计字节")]
    public async Task GetStreaming_FillsBytes()
    {
        var client = new UsageByteChatClient(new FakeClient("hello"));
        var request = new ChatRequest { Messages = [new ChatMessage { Role = "user", Content = "hi" }] };

        UsageDetails? last = null;
        await foreach (var chunk in client.GetStreamingResponseAsync(request))
        {
            if (chunk.Usage != null) last = chunk.Usage;
        }

        Assert.NotNull(last);
        Assert.True(last!.InputBytes > 0);
        Assert.True(last.OutputBytes >= 5);
        Assert.Equal(2, last.OutputTokens);
        Assert.True(last.FirstTokenMs > 0);
    }

    [Fact]
    [DisplayName("流式—首字时间取首个可见增量，延迟越大值越大")]
    public async Task GetStreaming_MeasuresFirstToken()
    {
        var client = new UsageByteChatClient(new SlowClient(60));
        var request = new ChatRequest { Messages = [new ChatMessage { Role = "user", Content = "hi" }] };

        UsageDetails? last = null;
        await foreach (var chunk in client.GetStreamingResponseAsync(request))
        {
            if (chunk.Usage != null) last = chunk.Usage;
        }

        Assert.NotNull(last);
        Assert.InRange(last!.FirstTokenMs, 40, 5000);
    }

    [Fact]
    [DisplayName("流式—无可见内容时首字时间为 0")]
    public async Task GetStreaming_NoContent_NoFirstToken()
    {
        var client = new UsageByteChatClient(new EmptyClient());
        var request = new ChatRequest { Messages = [new ChatMessage { Role = "user", Content = "hi" }] };

        UsageDetails? last = null;
        await foreach (var chunk in client.GetStreamingResponseAsync(request))
        {
            if (chunk.Usage != null) last = chunk.Usage;
        }

        Assert.NotNull(last);
        Assert.Equal(0, last!.FirstTokenMs);
    }

    private static Int64 UsageByteCounterText(IList<ChatMessage> messages)
    {
        var total = 0L;
        foreach (var message in messages)
        {
            total += NewLife.AI.Tools.UsageByteCounter.CountMessage(message);
        }
        return total;
    }

    private sealed class FakeClient(String content) : IChatClient
    {
        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            var response = new ChatResponse();
            response.Add(content);
            response.Usage = new UsageDetails { InputTokens = 10, OutputTokens = 2 };
            return Task.FromResult<IChatResponse>(response);
        }

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var first = new ChatResponse();
            first.AddDelta(content);
            first.Usage = new UsageDetails { InputTokens = 10 };
            yield return first;

            var last = new ChatResponse();
            last.AddDelta(null);
            last.Usage = new UsageDetails { OutputTokens = 2 };
            yield return last;

            await Task.CompletedTask;
        }

        public void Dispose() { }
    }

    private sealed class SlowClient(Int32 delayMs) : IChatClient
    {
        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult<IChatResponse>(new ChatResponse { Usage = new UsageDetails { InputTokens = 1 } });

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.Delay(delayMs, cancellationToken);

            var first = new ChatResponse();
            first.AddDelta("hi");
            first.Usage = new UsageDetails { InputTokens = 10 };
            yield return first;

            var last = new ChatResponse();
            last.AddDelta(null);
            last.Usage = new UsageDetails { OutputTokens = 1 };
            yield return last;
        }

        public void Dispose() { }
    }

    private sealed class EmptyClient : IChatClient
    {
        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult<IChatResponse>(new ChatResponse { Usage = new UsageDetails { InputTokens = 1 } });

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var last = new ChatResponse();
            last.AddDelta(null);
            last.Usage = new UsageDetails { InputTokens = 10, OutputTokens = 0 };
            yield return last;

            await Task.CompletedTask;
        }

        public void Dispose() { }
    }
}
