#nullable enable
using System;
using System.ComponentModel;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Clients.OpenAI;
using NewLife.AI.Models;
using Xunit;
using XUnitTest.Helpers;

namespace XUnitTest.Clients;

/// <summary>SSE 与流式读取的取消测试。验证阻塞读取时取消令牌能及时中断，而不是等下一行数据。</summary>
public class SseReaderCancellationTests
{
    [Fact]
    [DisplayName("SseReader_阻塞读取_外部取消可及时中断")]
    public async Task SseReader_BlockingStream_CancelInterruptsRead()
    {
        using var stream = new BlockingStream();
        using var cts = new CancellationTokenSource(60);
        var readTask = Task.Run(async () =>
        {
            await foreach (var _ in SseReader.ReadAsync(stream, cts.Token)) { }
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => readTask.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.True(cts.IsCancellationRequested);
    }

    [Fact]
    [DisplayName("OpenAI流式_响应卡在未换行正文_取消可及时中断")]
    public async Task StreamingResponse_BlockingContent_CancelInterruptsRead()
    {
        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new BlockingStream()),
        });
        using var client = new OpenAIChatClient(new AiClientOptions
        {
            Endpoint = "https://stub.local",
            ApiKey = "test-key",
            Model = "gpt-4o",
        });
        client.HttpClient = new HttpClient(handler);
        using var cts = new CancellationTokenSource(60);
        var request = new ChatRequest
        {
            Model = "gpt-4o",
            Messages = [new ChatMessage { Role = "user", Content = "你好" }],
        };
        var readTask = Task.Run(async () =>
        {
            await foreach (var _ in client.GetStreamingResponseAsync(request, cts.Token)) { }
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => readTask.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.True(cts.IsCancellationRequested);
    }

    /// <summary>读取会一直阻塞且尊重取消令牌的数据流</summary>
    private sealed class BlockingStream : Stream
    {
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

        public override Int32 Read(Byte[] buffer, Int32 offset, Int32 count) => throw new NotSupportedException();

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
    }
}
