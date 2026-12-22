#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Clients.Bedrock;
using NewLife.AI.Clients.DashScope;
using NewLife.AI.Clients.Ollama;
using NewLife.AI.Models;
using Xunit;
using XUnitTest.Helpers;

namespace XUnitTest.Clients;

/// <summary>逐行流式读取的取消测试。响应头已返回但正文阻塞时，取消令牌必须立即唤醒读取。</summary>
public class LineStreamCancellationTests
{
    private static ChatRequest CreateRequest(String model)
        => new()
        {
            Model = model,
            Messages = [new ChatMessage { Role = "user", Content = "你好" }],
        };

    private static StubHttpMessageHandler CreateHandler(HangingStream stream)
        => new(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(stream) });

    private static async Task AssertCancelAsync(IChatClient client, ChatRequest request, HangingStream stream)
    {
        using var cts = new CancellationTokenSource(150);
        var readTask = Task.Run(async () =>
        {
            await foreach (var _ in client.GetStreamingResponseAsync(request, cts.Token)) { }
        });

        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => readTask.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.True(cts.IsCancellationRequested);
        }
        finally
        {
            // 释放同步读取，避免旧实现（EndOfStream 阻塞）留下永久阻塞线程
            stream.Release();
            await Task.WhenAny(readTask, Task.Delay(TimeSpan.FromSeconds(2)));
        }
    }

    [Fact]
    [DisplayName("Ollama_流式正文阻塞_取消可及时中断")]
    public async Task Ollama_BlockingLineStream_CancelInterruptsRead()
    {
        using var stream = new HangingStream();
        var handler = CreateHandler(stream);
        using var client = new OllamaChatClient(new AiClientOptions
        {
            Endpoint = "https://stub.local",
            ApiKey = "test-key",
            Model = "qwen3.5:0.8b",
        });
        client.HttpClient = new HttpClient(handler);

        await AssertCancelAsync(client, CreateRequest("qwen3.5:0.8b"), stream);
    }

    [Fact]
    [DisplayName("Bedrock_流式正文阻塞_取消可及时中断")]
    public async Task Bedrock_BlockingLineStream_CancelInterruptsRead()
    {
        using var stream = new HangingStream();
        var handler = CreateHandler(stream);
        using var client = new BedrockChatClient(new AiClientOptions
        {
            Endpoint = "https://stub.local",
            ApiKey = "AKIDEXAMPLE",
            Organization = "SECRETKEY",
            Model = "anthropic.claude-sonnet-4-20250514-v1:0",
            Protocol = "us-east-1",
        });
        client.HttpClient = new HttpClient(handler);

        await AssertCancelAsync(client, CreateRequest("anthropic.claude-sonnet-4-20250514-v1:0"), stream);
    }

    [Theory]
    [DisplayName("DashScope_流式正文阻塞_取消可及时中断")]
    [InlineData("qwen-plus")]
    [InlineData("glm-5.1")]
    [InlineData("qwen3.5-omni-plus")]
    public async Task DashScope_BlockingLineStream_CancelInterruptsRead(String model)
    {
        using var stream = new HangingStream();
        var handler = CreateHandler(stream);
        using var client = new DashScopeChatClient(new AiClientOptions
        {
            Endpoint = "https://stub.local",
            ApiKey = "test-key",
        });
        client.HttpClient = new HttpClient(handler);

        await AssertCancelAsync(client, CreateRequest(model), stream);
    }

    /// <summary>同步 Read 永久阻塞、异步 Read 尊重取消令牌的网络流替身</summary>
    private sealed class HangingStream : Stream
    {
        private readonly ManualResetEventSlim _released = new(false);

        public void Release() => _released.Set();

        public override Boolean CanRead => true;
        public override Boolean CanSeek => false;
        public override Boolean CanWrite => false;
        public override Int64 Length => throw new NotSupportedException();
        public override Int64 Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() { }

        public override Int32 Read(Byte[] buffer, Int32 offset, Int32 count)
        {
            _released.Wait();
            return 0;
        }

        public override Int32 Read(Span<Byte> buffer)
        {
            _released.Wait();
            return 0;
        }

        public override async Task<Int32> ReadAsync(Byte[] buffer, Int32 offset, Int32 count, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
            return 0;
        }

        public override async ValueTask<Int32> ReadAsync(Memory<Byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
            return 0;
        }

        public override Int64 Seek(Int64 offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(Int64 value) => throw new NotSupportedException();
        public override void Write(Byte[] buffer, Int32 offset, Int32 count) => throw new NotSupportedException();

        protected override void Dispose(Boolean disposing)
        {
            if (disposing) _released.Set();
            base.Dispose(disposing);
        }
    }
}
