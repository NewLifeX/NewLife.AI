#nullable enable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Clients.Gemini;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>工具轮 assistant 历史回放：流式与非流式都保留签名类字段，且不透传展示字段</summary>
[DisplayName("工具循环签名回放测试")]
public class ToolReplaySignatureTests
{
    private const String GeminiSignature = "gemini-thought-signature";
    private const String AnthropicSignature = "anthropic-thinking-signature";

    private sealed class ScriptedClient : IChatClient
    {
        private readonly Queue<IChatResponse> _responses = new();
        private readonly Queue<IChatResponse[]> _streams = new();

        public List<IChatRequest> Requests { get; } = [];

        public void Enqueue(IChatResponse response) => _responses.Enqueue(response);

        public void EnqueueStream(params IChatResponse[] chunks) => _streams.Enqueue(chunks);

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            return Task.FromResult(_responses.Dequeue());
        }

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            foreach (var chunk in _streams.Dequeue())
                yield return chunk;
            await Task.CompletedTask;
        }

        public void Dispose() { }
    }

    private sealed class ToolProvider : IToolProvider
    {
        public Int32 Calls { get; private set; }

        public IList<ChatTool> GetTools(ISet<String>? filterNames = null)
            =>
            [
                new ChatTool
                {
                    Type = "function",
                    Function = new FunctionDefinition
                    {
                        Name = "test_tool",
                        Description = "签名回放测试工具",
                        Parameters = new Dictionary<String, Object> { ["type"] = "object" },
                    },
                }
            ];

        public Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult<IToolResult>(new ToolResult("ok"));
        }
    }

    private static ChatRequest NewRequest() => new()
    {
        Model = "test",
        Messages = [new ChatMessage { Role = "user", Content = "测试" }],
    };

    private static ChatResponse NonStreamToolRound()
    {
        var response = new ChatResponse { Object = "chat.completion" };
        var choice = response.Add(null, null, FinishReason.ToolCalls);
        var message = new ChatMessage
        {
            Role = "assistant",
            ToolCalls =
            [
                new ToolCall
                {
                    Id = "c1",
                    Type = "function",
                    Function = new FunctionCall { Name = "test_tool", Arguments = "{}" },
                }
            ],
        };
        message["ThoughtSignature"] = GeminiSignature;
        message["Signature"] = AnthropicSignature;
        message["RedactedThinking"] = new List<String> { "redacted-data" };
        message["DisplayHint"] = "must-not-be-replayed";
        choice.Message = message;
        return response;
    }

    private static ChatResponse StreamToolRound()
    {
        var response = new ChatResponse { Object = "chat.completion.chunk" };
        var choice = response.AddToolCallDelta("c1", "test_tool", "{}", FinishReason.ToolCalls);
        var delta = choice.Delta!;
        delta["ThoughtSignature"] = GeminiSignature;
        delta["Signature"] = AnthropicSignature;
        delta["RedactedThinking"] = new List<String> { "redacted-data" };
        delta["DisplayHint"] = "must-not-be-replayed";
        return response;
    }

    private static ChatResponse Final(String text)
    {
        var response = new ChatResponse { Object = "chat.completion" };
        response.Add(text, null, FinishReason.Stop);
        return response;
    }

    private static ChatResponse StreamFinal(String text)
    {
        var response = new ChatResponse { Object = "chat.completion.chunk" };
        response.AddDelta(text, null, FinishReason.Stop);
        return response;
    }

    private static void AssertReplayOnSecondRequest(IChatRequest secondRequest, ToolProvider provider)
    {
        Assert.Equal(1, provider.Calls);
        var assistant = Assert.Single(
            secondRequest.Messages.Where(m => m.Role == "assistant" && m.ToolCalls is { Count: > 0 }));
        Assert.Equal(GeminiSignature, assistant["ThoughtSignature"] as String);
        Assert.Equal(AnthropicSignature, assistant["Signature"] as String);
        var redacted = Assert.IsAssignableFrom<IList<String>>(assistant["RedactedThinking"]);
        Assert.Equal("redacted-data", Assert.Single(redacted));
        Assert.False(assistant.Items.ContainsKey("DisplayHint"));

        var gemini = GeminiRequest.FromChatRequest(secondRequest);
        var model = Assert.Single(gemini.Contents, c => c.Role == "model" && c.Parts.Any(p => p.FunctionCall != null));
        var functionCall = Assert.Single(model.Parts, p => p.FunctionCall != null);
        Assert.Equal(GeminiSignature, functionCall.ThoughtSignature);
    }

    [Fact]
    [DisplayName("非流式：工具轮签名回放至下一轮 assistant 消息及 Gemini functionCall")]
    public async Task NonStream_ToolRound_ReplaysSignatures()
    {
        var inner = new ScriptedClient();
        inner.Enqueue(NonStreamToolRound());
        inner.Enqueue(Final("done"));
        var provider = new ToolProvider();
        using var client = new ToolChatClient(inner, provider);

        var response = await client.GetResponseAsync(NewRequest());

        Assert.Equal("done", response.Text);
        Assert.Equal(2, inner.Requests.Count);
        AssertReplayOnSecondRequest(inner.Requests[1], provider);
    }

    [Fact]
    [DisplayName("流式：工具轮 ThoughtSignature 回放至下一轮 assistant 消息及 Gemini functionCall")]
    public async Task Stream_ToolRound_ReplaysSignatures()
    {
        var inner = new ScriptedClient();
        inner.EnqueueStream(StreamToolRound());
        inner.EnqueueStream(StreamFinal("done"));
        var provider = new ToolProvider();
        using var client = new ToolChatClient(inner, provider);

        var chunks = new List<IChatResponse>();
        await foreach (var chunk in client.GetStreamingResponseAsync(NewRequest()))
            chunks.Add(chunk);

        Assert.Contains(chunks, c => c.Text == "done");
        Assert.Equal(2, inner.Requests.Count);
        AssertReplayOnSecondRequest(inner.Requests[1], provider);
    }
}
