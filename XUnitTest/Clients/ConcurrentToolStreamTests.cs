#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Clients.Anthropic;
using NewLife.AI.Clients.Bedrock;
using NewLife.AI.Models;
using Xunit;
using XUnitTest.Helpers;

namespace XUnitTest.Clients;

/// <summary>Anthropic/Bedrock 并发流工具调用状态隔离测试。共享客户端时每个流必须持有独立内容块状态。</summary>
public class ConcurrentToolStreamTests
{
    private static ChatRequest CreateRequest(String model)
        => new()
        {
            Model = model,
            Messages = [new ChatMessage { Role = "user", Content = "查询" }],
        };

    private static AnthropicChatClient CreateAnthropicClient(StubHttpMessageHandler handler)
    {
        var client = new AnthropicChatClient(new AiClientOptions
        {
            Endpoint = "https://stub.local",
            ApiKey = "test-key",
            Model = "claude-sonnet-4-6",
        });
        client.HttpClient = new HttpClient(handler);
        return client;
    }

    private static BedrockChatClient CreateBedrockClient(StubHttpMessageHandler handler)
    {
        var client = new BedrockChatClient(new AiClientOptions
        {
            Endpoint = "https://stub.local",
            ApiKey = "AKIDEXAMPLE",
            Organization = "SECRETKEY",
            Model = "anthropic.claude-sonnet-4-20250514-v1:0",
            Protocol = "us-east-1",
        });
        client.HttpClient = new HttpClient(handler);
        return client;
    }

    private static ToolCall? FirstToolDelta(IChatResponse chunk)
        => chunk.Messages?.FirstOrDefault()?.Delta?.ToolCalls?.FirstOrDefault();

    private static String Sse(params Object[] payloads)
        => String.Concat(payloads.Select(p => "data: " + JsonSerializer.Serialize(p) + "\n\n"));

    private static String AnthropicSse(String id, String args)
        => Sse(
            new
            {
                type = "content_block_start",
                index = 0,
                content_block = new { type = "tool_use", id, name = id, input = new { } },
            },
            new { type = "content_block_delta", index = 0, delta = new { type = "input_json_delta", partial_json = args } },
            new { type = "content_block_stop", index = 0 },
            new { type = "message_delta", delta = new { stop_reason = "tool_use" }, usage = new { output_tokens = 1 } },
            new { type = "message_stop" });

    private static String BedrockSse(String id, String args)
        => Sse(
            new { contentBlockStart = new { contentBlockIndex = 0, start = new { toolUse = new { toolUseId = id, name = id } } } },
            new { contentBlockDelta = new { contentBlockIndex = 0, delta = new { toolUse = new { input = args } } } },
            new { contentBlockStop = new { contentBlockIndex = 0 } },
            new { messageStop = new { stopReason = "tool_use" } });

    [Fact]
    [DisplayName("Anthropic_并发流_工具块状态互不串台")]
    public async Task Anthropic_ConcurrentStreams_KeepIndependentToolBlocks()
    {
        var queue = new Queue<HttpResponseMessage>();
        queue.Enqueue(StubHttpMessageHandler.Sse(AnthropicSse("tool_a", """{"a":1}""")));
        queue.Enqueue(StubHttpMessageHandler.Sse(AnthropicSse("tool_b", """{"b":2}""")));
        var handler = new StubHttpMessageHandler(_ => queue.Dequeue());
        using var client = CreateAnthropicClient(handler);

        await using var first = client.GetStreamingResponseAsync(CreateRequest("claude-sonnet-4-6")).GetAsyncEnumerator();
        await using var second = client.GetStreamingResponseAsync(CreateRequest("claude-sonnet-4-6")).GetAsyncEnumerator();

        Assert.True(await first.MoveNextAsync());
        var firstStart = FirstToolDelta(first.Current)!;
        Assert.Equal("tool_a", firstStart.Id);
        Assert.Equal("tool_a", firstStart.Function!.Name);

        Assert.True(await second.MoveNextAsync());
        var secondStart = FirstToolDelta(second.Current)!;
        Assert.Equal("tool_b", secondStart.Id);
        Assert.Equal("tool_b", secondStart.Function!.Name);

        // 第二个流开始后，第一个流的参数分片仍必须使用自己的工具 Id/Name
        Assert.True(await first.MoveNextAsync());
        var firstArgs = FirstToolDelta(first.Current)!;
        Assert.Equal("tool_a", firstArgs.Id);
        Assert.True(String.IsNullOrEmpty(firstArgs.Function!.Name), "参数分片不应重复携带工具名");
        Assert.Equal("""{"a":1}""", firstArgs.Function.Arguments);

        Assert.True(await second.MoveNextAsync());
        var secondArgs = FirstToolDelta(second.Current)!;
        Assert.Equal("tool_b", secondArgs.Id);
        Assert.True(String.IsNullOrEmpty(secondArgs.Function!.Name), "参数分片不应重复携带工具名");
        Assert.Equal("""{"b":2}""", secondArgs.Function.Arguments);
    }

    [Fact]
    [DisplayName("Bedrock_并发流_工具块状态互不串台")]
    public async Task Bedrock_ConcurrentStreams_KeepIndependentToolBlocks()
    {
        var queue = new Queue<HttpResponseMessage>();
        queue.Enqueue(StubHttpMessageHandler.Sse(BedrockSse("tool_a", """{"a":1}""")));
        queue.Enqueue(StubHttpMessageHandler.Sse(BedrockSse("tool_b", """{"b":2}""")));
        var handler = new StubHttpMessageHandler(_ => queue.Dequeue());
        using var client = CreateBedrockClient(handler);

        await using var first = client.GetStreamingResponseAsync(CreateRequest("anthropic.claude-sonnet-4-20250514-v1:0")).GetAsyncEnumerator();
        await using var second = client.GetStreamingResponseAsync(CreateRequest("anthropic.claude-sonnet-4-20250514-v1:0")).GetAsyncEnumerator();

        Assert.True(await first.MoveNextAsync());
        var firstStart = FirstToolDelta(first.Current)!;
        Assert.Equal("tool_a", firstStart.Id);
        Assert.Equal("tool_a", firstStart.Function!.Name);

        Assert.True(await second.MoveNextAsync());
        var secondStart = FirstToolDelta(second.Current)!;
        Assert.Equal("tool_b", secondStart.Id);
        Assert.Equal("tool_b", secondStart.Function!.Name);

        Assert.True(await first.MoveNextAsync());
        var firstArgs = FirstToolDelta(first.Current)!;
        Assert.Equal("tool_a", firstArgs.Id);
        Assert.True(String.IsNullOrEmpty(firstArgs.Function!.Name), "参数分片不应重复携带工具名");
        Assert.Equal("""{"a":1}""", firstArgs.Function.Arguments);

        Assert.True(await second.MoveNextAsync());
        var secondArgs = FirstToolDelta(second.Current)!;
        Assert.Equal("tool_b", secondArgs.Id);
        Assert.True(String.IsNullOrEmpty(secondArgs.Function!.Name), "参数分片不应重复携带工具名");
        Assert.Equal("""{"b":2}""", secondArgs.Function.Arguments);
    }
}
