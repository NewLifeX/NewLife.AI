#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using NewLife;
using NewLife.AI.Clients;
using NewLife.AI.Clients.Anthropic;
using NewLife.AI.Models;
using NewLife.Serialization;
using Xunit;
using XUnitTest.Helpers;

namespace XUnitTest.Clients;

/// <summary>Anthropic Messages 协议细节测试。覆盖工具选择、模型列表、思考/工具块输出与流式事件</summary>
public class AnthropicProtocolDetailTests
{
    private static AnthropicChatClient CreateClient(StubHttpMessageHandler handler, String? beta = null)
    {
        var client = new AnthropicChatClient(new AiClientOptions
        {
            Endpoint = "https://stub.local",
            ApiKey = "test-key",
            Beta = beta,
        });
        client.HttpClient = new HttpClient(handler);
        return client;
    }

    [Fact]
    [DisplayName("Anthropic请求_tool_choice_required映射为any")]
    public void Request_ToolChoiceRequired_MapsToAny()
    {
        var chat = new ChatRequest
        {
            Model = "claude-sonnet-4-6",
            Messages = [new ChatMessage { Role = "user", Content = "hi" }],
            ToolChoice = "required",
        };

        var request = AnthropicRequest.FromChatRequest(chat);
        var dic = Assert.IsAssignableFrom<IDictionary<String, Object?>>(request.ToolChoice);
        Assert.Equal("any", dic["type"]);
    }

    [Fact]
    [DisplayName("Anthropic请求_tool选择映射为OpenAI格式")]
    public void Request_ToolChoiceTool_MapsToOpenAI()
    {
        var request = new AnthropicRequest
        {
            Model = "claude-sonnet-4-6",
            Messages = [new AnthropicMessage { Role = "user", Content = "hi" }],
            ToolChoice = new Dictionary<String, Object?> { ["type"] = "tool", ["name"] = "search" },
        };

        var chat = request.ToChatRequest();
        var dic = Assert.IsAssignableFrom<IDictionary<String, Object?>>(chat.ToolChoice);
        Assert.Equal("function", dic["type"]);
        var fn = Assert.IsAssignableFrom<IDictionary<String, Object?>>(dic["function"]);
        Assert.Equal("search", fn["name"]);
    }

    [Fact]
    [DisplayName("Anthropic请求_system内容块保留cache_control")]
    public void Request_SystemBlocks_PreserveCacheControl()
    {
        var request = new AnthropicRequest
        {
            Model = "claude-sonnet-4-6",
            System = new List<Object>
            {
                new Dictionary<String, Object?>
                {
                    ["type"] = "text",
                    ["text"] = "系统提示",
                    ["cache_control"] = new Dictionary<String, Object?> { ["type"] = "ephemeral" },
                }
            },
            Messages = [new AnthropicMessage { Role = "user", Content = "hi" }],
        };

        var chat = request.ToChatRequest();

        Assert.Equal("system", chat.Messages[0].Role);
        Assert.Equal("系统提示", chat.Messages[0].Content);
        var text = Assert.IsType<TextContent>(chat.Messages[0].Contents![0]);
        Assert.Equal("ephemeral", text.CacheControl);
    }

    [Fact]
    [DisplayName("Anthropic请求_出站system含缓存标记时输出内容块")]
    public void Request_OutboundSystemWithCache_BecomesBlocks()
    {
        var chat = new ChatRequest
        {
            Model = "claude-sonnet-4-6",
            Messages =
            [
                new ChatMessage
                {
                    Role = "system",
                    Contents = [new TextContent("系统提示") { CacheControl = "ephemeral" }],
                },
                new ChatMessage { Role = "user", Content = "hi" },
            ],
        };

        var request = AnthropicRequest.FromChatRequest(chat);

        var blocks = Assert.IsAssignableFrom<IList<Object>>(request.System);
        var dic = Assert.IsAssignableFrom<IDictionary<String, Object>>(blocks[0]);
        var cache = Assert.IsAssignableFrom<IDictionary<String, Object>>(dic["cache_control"]);
        Assert.Equal("ephemeral", cache["type"]);
    }

    [Fact]
    [DisplayName("Anthropic模型列表_解析分页字段与显示名")]
    public async Task ListModels_ParsesPaginationAndNames()
    {
        const String json = """{"data":[{"type":"model","id":"claude-opus-4-7","display_name":"Claude Opus 4.7","created_at":"2026-01-02T03:04:05Z"}],"has_more":true,"first_id":"claude-opus-4-7","last_id":"claude-opus-4-7"}""";
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Json(json));
        using var client = CreateClient(handler);

        var models = await client.ListModelsAsync("claude-opus-4-7", 10);

        Assert.NotNull(models);
        Assert.True(models!.HasMore);
        Assert.Equal("claude-opus-4-7", models.FirstId);
        Assert.Equal("Claude Opus 4.7", models.Data![0].Name);
        Assert.Equal("claude-opus-4-7", models.Data[0].Id);
        Assert.Contains("limit=10", handler.LastRequestUrl!);
        Assert.Contains("after_id=claude-opus-4-7", handler.LastRequestUrl!);
    }

    [Fact]
    [DisplayName("Anthropic请求_beta头写入anthropic-beta")]
    public async Task Request_BetaHeader_Set()
    {
        const String json = """{"id":"msg_1","type":"message","role":"assistant","content":[{"type":"text","text":"ok"}],"stop_reason":"end_turn","usage":{"input_tokens":1,"output_tokens":1}}""";
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Json(json));
        using var client = CreateClient(handler, "prompt-caching-2024-07-31");

        await client.GetResponseAsync(new ChatRequest
        {
            Model = "claude-sonnet-4-6",
            Messages = [new ChatMessage { Role = "user", Content = "hi" }],
        });

        Assert.Equal("prompt-caching-2024-07-31", handler.LastRequestHeaders["anthropic-beta"]);
        Assert.Equal("2023-06-01", handler.LastRequestHeaders["anthropic-version"]);
    }

    [Fact]
    [DisplayName("Anthropic非流式_思考与工具调用输出为内容块")]
    public void Response_From_ThinkingAndToolUse()
    {
        var response = new ChatResponse { Id = "msg_1", Model = "claude-sonnet-4-6" };
        var choice = response.Add("我来查一下", "先分析", FinishReason.ToolCalls);
        choice.Message!.ToolCalls =
        [
            new ToolCall
            {
                Id = "call_1",
                Type = "function",
                Function = new FunctionCall { Name = "search", Arguments = "{\"q\":\"x\"}" },
            }
        ];
        choice.Message["Signature"] = "sig";

        var result = AnthropicResponse.From(response);

        Assert.Equal(3, result.Content!.Count);
        Assert.Equal("thinking", result.Content[0].Type);
        Assert.Equal("先分析", result.Content[0].Thinking);
        Assert.Equal("sig", result.Content[0].Signature);
        Assert.Equal("text", result.Content[1].Type);
        Assert.Equal("tool_use", result.Content[2].Type);
        Assert.Equal("call_1", result.Content[2].Id);
        Assert.Equal("tool_use", result.StopReason);
    }

    [Fact]
    [DisplayName("Anthropic流式事件_tool_use与input_json_delta转工具调用块")]
    public void StreamEvent_ToolUseChunks()
    {
        var toolBlocks = new Dictionary<Int32, ToolCall>();
        var start = new AnthropicStreamEvent
        {
            Type = "content_block_start",
            Index = 0,
            ContentBlock = new AnthropicContentBlock { Type = "tool_use", Id = "call_1", Name = "search" },
        };
        var startChunk = start.ToChunkResponse("claude", toolBlocks)!;
        var first = startChunk.Messages![0].Delta!.ToolCalls![0];
        Assert.Equal("call_1", first.Id);
        Assert.Equal("search", first.Function!.Name);
        Assert.Equal(0, first.Index);

        var delta = new AnthropicStreamEvent
        {
            Type = "content_block_delta",
            Index = 0,
            Delta = new AnthropicDelta { Type = "input_json_delta", PartialJson = """{"q":1}""" },
        };
        var deltaChunk = delta.ToChunkResponse("claude", toolBlocks)!;
        var second = deltaChunk.Messages![0].Delta!.ToolCalls![0];
        Assert.Equal("call_1", second.Id);
        Assert.Equal("""{"q":1}""", second.Function!.Arguments);
        Assert.True(String.IsNullOrEmpty(second.Function.Name), "参数分片不应重复发送工具名");
        Assert.Equal(0, second.Index);
    }

    [Fact]
    [DisplayName("Anthropic流式_思考文本工具块索引递增且事件完整")]
    public void Stream_Encoder_BlockLifecycle()
    {
        var encoder = new AnthropicStreamEncoder("msg_1", "claude-sonnet-4-6");
        var events = new List<String>();
        events.AddRange(encoder.Start());
        events.AddRange(encoder.OnEvent(new ChatStreamEvent { Type = "thinking_delta", Content = "想" }));
        events.AddRange(encoder.OnEvent(new ChatStreamEvent { Type = "content_delta", Content = "答" }));
        events.AddRange(encoder.OnEvent(new ChatStreamEvent { Type = "tool_call_start", ToolCallId = "call_1", Name = "search", Arguments = "{}" }));
        events.AddRange(encoder.OnEvent(new ChatStreamEvent { Type = "tool_call_done", ToolCallId = "call_1" }));
        events.AddRange(encoder.OnEvent(ChatStreamEvent.MessageDone(new UsageDetails { InputTokens = 10, OutputTokens = 5, TotalTokens = 15 }, finishReason: "tool_calls")));

        Assert.Contains(events, e => e.Contains("message_start"));
        Assert.Contains(events, e => e.Contains("ping"));
        Assert.Contains(events, e => e.Contains("thinking_delta"));
        Assert.Contains(events, e => e.Contains("text_delta"));
        Assert.Contains(events, e => e.Contains("tool_use") && e.Contains("call_1"));
        Assert.Contains(events, e => e.Contains("input_json_delta"));
        Assert.Contains(events, e => e.Contains("content_block_stop"));
        Assert.Contains(events, e => e.Contains("message_delta") && e.Contains("tool_use") && e.Contains("\"output_tokens\":5"));
        Assert.Contains(events, e => e.Contains("message_stop"));

        // 三个内容块的索引应为 0/1/2
        var indexes = events
            .Where(e => e.Contains("\"type\":\"content_block_start\""))
            .Select(e => JsonParser.Decode(e.Substring(e.IndexOf("data: ") + 6).Trim())!["index"].ToInt())
            .ToList();
        Assert.Equal(new[] { 0, 1, 2 }, indexes);
    }

    [Fact]
    [DisplayName("Anthropic流式_透传模式done携带完整参数时补发input_json_delta")]
    public void Stream_Encoder_ToolArgumentsFromDone()
    {
        var encoder = new AnthropicStreamEncoder("msg_1", "claude");
        var events = new List<String>();
        events.AddRange(encoder.Start());
        // 透传模式下 start 仅作标记，参数为空
        events.AddRange(encoder.OnEvent(new ChatStreamEvent { Type = "tool_call_start", ToolCallId = "call_1", Name = "search" }));
        events.AddRange(encoder.OnEvent(new ChatStreamEvent { Type = "tool_call_done", ToolCallId = "call_1", Result = """{"q":"x"}""" }));
        events.AddRange(encoder.Complete("tool_calls"));

        var delta = Assert.Single(events.Where(e => e.Contains("input_json_delta")));
        var dic = JsonParser.Decode(delta.Substring(delta.IndexOf("data: ") + 6).Trim())!;
        var payload = Assert.IsAssignableFrom<IDictionary<String, Object>>(dic["delta"]);
        Assert.Equal("""{"q":"x"}""", payload["partial_json"]);
    }

    [Fact]
    [DisplayName("Anthropic流式_并行工具调用按done逐个输出完整tool_use块")]
    public void Stream_Encoder_ParallelTools()
    {
        var encoder = new AnthropicStreamEncoder("msg_1", "claude");
        var events = new List<String>();
        events.AddRange(encoder.Start());
        events.AddRange(encoder.OnEvent(new ChatStreamEvent { Type = "tool_call_start", ToolCallId = "call_1", Name = "search" }));
        events.AddRange(encoder.OnEvent(new ChatStreamEvent { Type = "tool_call_start", ToolCallId = "call_2", Name = "fetch" }));
        events.AddRange(encoder.OnEvent(new ChatStreamEvent { Type = "tool_call_done", ToolCallId = "call_1", Result = """{"q":"a"}""" }));
        events.AddRange(encoder.OnEvent(new ChatStreamEvent { Type = "tool_call_done", ToolCallId = "call_2", Result = """{"u":"b"}""" }));
        events.AddRange(encoder.Complete("tool_calls"));

        var starts = events
            .Where(e => e.Contains("\"type\":\"content_block_start\"") && e.Contains("tool_use"))
            .Select(e => JsonParser.Decode(e.Substring(e.IndexOf("data: ") + 6).Trim())!)
            .ToList();
        Assert.Equal(2, starts.Count);
        Assert.Contains(starts, e => (e["content_block"] as IDictionary<String, Object>)!["id"] as String == "call_1");
        Assert.Contains(starts, e => (e["content_block"] as IDictionary<String, Object>)!["id"] as String == "call_2");

        var deltas = events
            .Where(e => e.Contains("\"type\":\"input_json_delta\""))
            .Select(e => (JsonParser.Decode(e.Substring(e.IndexOf("data: ") + 6).Trim())!["delta"] as IDictionary<String, Object>)!["partial_json"] as String)
            .ToList();
        Assert.Equal(new[] { """{"q":"a"}""", """{"u":"b"}""" }, deltas);
    }

    [Fact]
    [DisplayName("Anthropic令牌计数_只发送消息与工具字段并解析input_tokens")]
    public async Task CountTokens_MinimalBody()
    {
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Json("""{"input_tokens":321}"""));
        using var client = CreateClient(handler);
        var chat = new ChatRequest
        {
            Model = "claude-sonnet-4-6",
            Messages = [new ChatMessage { Role = "user", Content = "统计我" }],
            MaxTokens = 1024,
            Temperature = 0.7,
        };

        var tokens = await client.CountTokensAsync(chat);

        Assert.Equal(321, tokens);
        Assert.EndsWith("/v1/messages/count_tokens", handler.LastRequestUrl);
        Assert.Equal("test-key", handler.LastRequestHeaders["x-api-key"]);
        Assert.Equal("2023-06-01", handler.LastRequestHeaders["anthropic-version"]);

        var body = JsonParser.Decode(handler.LastRequestBody!)!;
        Assert.Equal("claude-sonnet-4-6", body["model"] as String);
        Assert.True(body.ContainsKey("messages"));
        Assert.False(body.ContainsKey("stream"));
        Assert.False(body.ContainsKey("max_tokens"));
        Assert.False(body.ContainsKey("temperature"));
    }

    [Fact]
    [DisplayName("Anthropic流式_空流也输出完整空文本块与结束事件")]
    public void Stream_Encoder_Empty()
    {
        var encoder = new AnthropicStreamEncoder("msg_1", "claude");
        var events = encoder.Complete();

        Assert.Contains(events, e => e.Contains("content_block_start") && e.Contains("text"));
        Assert.Contains(events, e => e.Contains("content_block_stop"));
        Assert.Contains(events, e => e.Contains("message_delta"));
        Assert.Contains(events, e => e.Contains("message_stop"));
    }

    [Fact]
    [DisplayName("Anthropic请求_SystemTextJson把Object反序列化为JsonElement时仍能还原system与content")]
    public void Request_JsonElementSystemAndContent_Normalized()
    {
        // ASP.NET Core 默认用 System.Text.Json 反序列化请求体，System/Content 会得到 JsonElement
        var json = """
            {
              "model": "claude-sonnet-4-6",
              "system": [ { "type": "text", "text": "规则一", "cache_control": { "type": "ephemeral" } } ],
              "messages": [ { "role": "user", "content": [ { "type": "text", "text": "你好" } ] } ],
              "max_tokens": 64
            }
            """;
        var options = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)
        {
            PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.SnakeCaseLower,
        };

        var native = System.Text.Json.JsonSerializer.Deserialize<AnthropicRequest>(json, options)!;
        var chat = native.ToChatRequest();

        var system = Assert.Single(chat.Messages.Where(e => e.Role == "system"));
        Assert.Equal("规则一", system.Content);
        var block = Assert.IsType<TextContent>(Assert.Single(system.Contents!));
        Assert.Equal("ephemeral", block.CacheControl);

        var user = Assert.Single(chat.Messages.Where(e => e.Role == "user"));
        Assert.Equal("你好", user.Content);
    }
}
