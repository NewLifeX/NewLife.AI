#nullable enable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Clients.Anthropic;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using Xunit;
using XUnitTest.Helpers;

namespace XUnitTest.Clients;

/// <summary>Anthropic 原生历史内工具追加（inline-tools beta）协议与能力门禁测试</summary>
[DisplayName("Anthropic 原生历史内工具追加")]
public class AnthropicInlineToolHistoryTests
{
    private const String TextResponse = """{"id":"msg_1","type":"message","role":"assistant","model":"claude-sonnet-5.5","content":[{"type":"text","text":"ok"}],"stop_reason":"end_turn","usage":{"input_tokens":10,"output_tokens":5}}""";

    private static ChatTool Tool(String name, String description = "d", String? property = null)
        => new()
        {
            Type = "function",
            Function = new FunctionDefinition
            {
                Name = name,
                Description = description,
                Parameters = property == null ? null : new Dictionary<String, Object?> { ["type"] = "object", ["x"] = property },
            },
        };

    private static IList<ChatMessage> AppendMessages()
        =>
        [
            new ChatMessage { Role = "system", Content = "BASE" },
            new ChatMessage { Role = "user", Content = "hi" },
            new ChatMessage
            {
                Role = "assistant",
                ToolCalls =
                [
                    new ToolCall
                    {
                        Id = "c1",
                        Type = "function",
                        Function = new FunctionCall { Name = "alpha", Arguments = "{}" },
                    }
                ],
            },
            new ChatMessage { Role = "tool", Content = "tool result", ToolCallId = "c1" },
            new ChatMessage { Role = "system", ToolAdditions = [Tool("beta", "beta desc", "y")] },
        ];

    private static ChatRequest NativeAppendRequest()
        => new()
        {
            Model = "claude-sonnet-5.5",
            Tools = [Tool("alpha", "alpha desc", "x")],
            Messages = AppendMessages(),
        };

    private static AnthropicChatClient CreateClient(StubHttpMessageHandler handler, String? beta = null)
    {
        var client = new AnthropicChatClient(new AiClientOptions
        {
            Endpoint = "https://stub.local",
            ApiKey = "test-key",
            Model = "claude-sonnet-5.5",
            Beta = beta,
        });
        client.HttpClient = new HttpClient(handler);
        return client;
    }

    [Fact]
    [DisplayName("请求转换：内部工具声明只在 messages 中输出 tool_addition，顶层 tools 与普通 system 保持原行为")]
    public void FromChatRequest_NativeToolAdditions_StayOutOfTopLevelSystemAndKeepToolsStable()
    {
        var alpha = Tool("alpha", "alpha desc", "x");
        var beta = Tool("beta", "beta desc", "y");
        var initialWire = AnthropicRequest.FromChatRequest(new ChatRequest
        {
            Model = "claude-sonnet-5.5",
            Tools = [alpha],
            Messages =
            [
                new ChatMessage { Role = "system", Content = "BASE" },
                new ChatMessage { Role = "user", Content = "hi" },
            ],
        });
        var appendWire = AnthropicRequest.FromChatRequest(NativeAppendRequest());

        // 顶层 system 与 tools 保持首步原样（逐字节一致）
        Assert.Equal("BASE", initialWire.System as String);
        Assert.Equal("BASE", appendWire.System as String);
        Assert.Equal(JsonSerializer.Serialize(initialWire.Tools), JsonSerializer.Serialize(appendWire.Tools));
        Assert.Equal(["alpha"], appendWire.Tools!.Select(t => (String)((IDictionary<String, Object?>)t)["name"]!).ToArray());

        // 追加步 messages 按原顺序输出 tool_addition 的 system 消息
        Assert.Equal(["user", "assistant", "user", "system"], appendWire.Messages.Select(m => m.Role).ToArray());
        var blocks = Assert.IsAssignableFrom<IList<Object>>(appendWire.Messages[^1].Content);
        var block = Assert.IsAssignableFrom<IDictionary<String, Object?>>(Assert.Single(blocks));
        Assert.Equal("tool_addition", block["type"]);
        var tool = Assert.IsAssignableFrom<IDictionary<String, Object?>>(block["tool"]);
        Assert.Equal("tool_definition", tool["type"]);
        var definition = Assert.IsAssignableFrom<IDictionary<String, Object?>>(tool["definition"]);
        Assert.Equal("beta", definition["name"]);
        Assert.Equal("beta desc", definition["description"]);
        var schema = Assert.IsAssignableFrom<IDictionary<String, Object?>>(definition["input_schema"]);
        Assert.Equal("object", schema["type"]);
        Assert.Equal("y", schema["x"]);

        // 历史内 definition 与顶层 tools 条目使用同一结构
        var topWire = AnthropicRequest.FromChatRequest(new ChatRequest
        {
            Model = "claude-sonnet-5.5",
            Tools = [alpha, beta],
            Messages = [new ChatMessage { Role = "user", Content = "hi" }],
        });
        var topBeta = Assert.IsAssignableFrom<IDictionary<String, Object?>>(topWire.Tools![1]);
        Assert.Equal(JsonSerializer.Serialize(topBeta), JsonSerializer.Serialize(definition));
    }

    [Fact]
    [DisplayName("请求转换：普通历史 system 仍按原行为合并到顶层，不混入 SystemUpdateMode 变更")]
    public void FromChatRequest_NormalSystemMessages_StillMergeIntoTopLevelSystem()
    {
        var wire = AnthropicRequest.FromChatRequest(new ChatRequest
        {
            Model = "claude-sonnet-5.5",
            Messages =
            [
                new ChatMessage { Role = "system", Content = "BASE" },
                new ChatMessage { Role = "user", Content = "hi" },
                new ChatMessage { Role = "system", Content = "UPDATE" },
                new ChatMessage { Role = "assistant", Content = "ok" },
            ],
        });

        Assert.Equal("BASE\n\nUPDATE", wire.System as String);
        Assert.DoesNotContain(wire.Messages, m => m.Role == "system");
    }

    [Fact]
    [DisplayName("能力探测：直连 Anthropic 且模型在白名单才支持，代理与其他模型明确降级")]
    public void GetToolHistorySupport_OnlyDirectAnthropicAndWhitelistedModels()
    {
        using var direct = new AnthropicChatClient(new AiClientOptions { Model = "claude-sonnet-5.5" });
        Assert.True(direct.GetToolHistorySupport("claude-sonnet-5.5").Supported);
        Assert.Null(direct.GetToolHistorySupport("claude-sonnet-5.5").FallbackReason);
        Assert.True(direct.GetToolHistorySupport("claude-sonnet-5.5").Supported);
        Assert.True(direct.GetToolHistorySupport("claude-opus-5-5-20260101").Supported);
        Assert.True(direct.GetToolHistorySupport("claude-haiku-5.5").Supported);
        Assert.True(direct.GetToolHistorySupport("claude-fable-5.2").Supported);

        var modelUnsupported = direct.GetToolHistorySupport("claude-sonnet-4-6");
        Assert.False(modelUnsupported.Supported);
        Assert.Equal(ToolHistoryFallbackReasons.ModelNotSupported, modelUnsupported.FallbackReason);
        Assert.False(direct.GetToolHistorySupport("claude-opus-4-7").Supported);
        Assert.False(direct.GetToolHistorySupport("unknown-model").Supported);
        // 未传模型时使用客户端默认模型（此处为白名单模型 claude-sonnet-5.5）
        Assert.True(direct.GetToolHistorySupport(null).Supported);
        using var noModel = new AnthropicChatClient(new AiClientOptions());
        Assert.False(noModel.GetToolHistorySupport(null).Supported);

        using var proxy = new AnthropicChatClient(new AiClientOptions { Code = "LiteLLM", Protocol = "AnthropicMessages", Model = "claude-sonnet-5.5" });
        var proxySupport = proxy.GetToolHistorySupport("claude-sonnet-5.5");
        Assert.False(proxySupport.Supported);
        Assert.Equal(ToolHistoryFallbackReasons.ProxyNotSupported, proxySupport.FallbackReason);

        using var registryProxy = AiClientRegistry.Default.CreateClient("LiteLLM", new AiClientOptions
        {
            Protocol = "AnthropicMessages",
            ApiKey = "test-key",
            Model = "claude-sonnet-5.5",
        });
        var registryProxySupport = Assert.IsAssignableFrom<IInlineToolHistorySupport>(registryProxy).GetToolHistorySupport("claude-sonnet-5.5");
        Assert.False(registryProxySupport.Supported);
        Assert.Equal(ToolHistoryFallbackReasons.ProxyNotSupported, registryProxySupport.FallbackReason);

        using var registryDirect = AiClientRegistry.Default.CreateClient("Anthropic", new AiClientOptions
        {
            ApiKey = "test-key",
            Model = "claude-sonnet-5.5",
        });
        Assert.True(Assert.IsAssignableFrom<IInlineToolHistorySupport>(registryDirect).GetToolHistorySupport("claude-sonnet-5.5").Supported);
    }

    [Fact]
    [DisplayName("Beta 头：已有 beta 保留并与 inline-tools 合并去重，无历史声明时不注入")]
    public async Task SetHeaders_MergesAndDeduplicatesInlineToolsBeta()
    {
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Json(TextResponse));
        using var merged = CreateClient(handler, "prompt-caching-2024-07-31");
        await merged.GetResponseAsync(NativeAppendRequest());
        Assert.Equal(["prompt-caching-2024-07-31", "inline-tools-2026-09-15"], SplitBeta(handler.LastRequestHeaders["anthropic-beta"]));

        var handler2 = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Json(TextResponse));
        using var duplicate = CreateClient(handler2, "prompt-caching-2024-07-31, inline-tools-2026-09-15,inline-tools-2026-09-15");
        await duplicate.GetResponseAsync(NativeAppendRequest());
        Assert.Equal(["prompt-caching-2024-07-31", "inline-tools-2026-09-15"], SplitBeta(handler2.LastRequestHeaders["anthropic-beta"]));

        var handler3 = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Json(TextResponse));
        using var plain = CreateClient(handler3, "prompt-caching-2024-07-31");
        await plain.GetResponseAsync(new ChatRequest
        {
            Model = "claude-sonnet-5.5",
            Messages = [new ChatMessage { Role = "user", Content = "hi" }],
        });
        Assert.Equal("prompt-caching-2024-07-31", handler3.LastRequestHeaders["anthropic-beta"]);
    }

    [Fact]
    [DisplayName("本地 Stub HTTP：两步工具循环保持顶层 tools 逐字节一致，线格式含 tool_addition，缓存用量累计正确")]
    public async Task ToolStepLoop_StubHttp_NativeAppend_WireFormatAndCacheUsage()
    {
        const String firstJson = """{"id":"msg_1","type":"message","role":"assistant","model":"claude-sonnet-5.5","content":[{"type":"tool_use","id":"toolu_1","name":"load_tool_definitions","input":{"names":["beta"]}}],"stop_reason":"tool_use","usage":{"input_tokens":100,"output_tokens":5,"cache_read_input_tokens":40}}""";
        const String betaJson = """{"id":"msg_2","type":"message","role":"assistant","model":"claude-sonnet-5.5","content":[{"type":"tool_use","id":"toolu_2","name":"beta","input":{}}],"stop_reason":"tool_use","usage":{"input_tokens":110,"output_tokens":5,"cache_read_input_tokens":50}}""";
        const String finalJson = """{"id":"msg_3","type":"message","role":"assistant","model":"claude-sonnet-5.5","content":[{"type":"text","text":"done"}],"stop_reason":"end_turn","usage":{"input_tokens":120,"output_tokens":7,"cache_read_input_tokens":80}}""";
        var handler = new RecordingHandler((_, index) => StubHttpMessageHandler.Json(index == 0 ? firstJson : index == 1 ? betaJson : finalJson));
        using var anthropic = new AnthropicChatClient(new AiClientOptions
        {
            Endpoint = "https://stub.local",
            ApiKey = "test-key",
            Model = "claude-sonnet-5.5",
        });
        anthropic.HttpClient = new HttpClient(handler);
        using var step = new StepRequestChatClient(anthropic, null, null);
        var provider = new DynamicProvider();
        provider.Tools.Add(Tool("alpha", "alpha desc", "x"));
        provider.Tools.Add(Tool("beta", "beta desc", "y"));
        using var loop = new ToolStepLoop(step, new ToolDefinitionProvider(), provider)
        {
            SelectedTools = new HashSet<String>(StringComparer.OrdinalIgnoreCase) { ToolDefinitionProvider.ToolName, "alpha" },
            ToolSetting = new StubToolSetting(),
        };
        var request = new ChatRequest
        {
            Model = "claude-sonnet-5.5",
            Messages = [new ChatMessage { Role = "user", Content = "hi" }],
            Capabilities = new ChatRequestCapabilities { ToolsInHistory = true },
        };

        var response = await loop.GetResponseAsync(request);

        Assert.Equal("done", response.Text);
        Assert.Equal(3, handler.Bodies.Count);
        Assert.Equal(["beta"], provider.Calls);

        using var firstDoc = JsonDocument.Parse(handler.Bodies[0]);
        using var secondDoc = JsonDocument.Parse(handler.Bodies[1]);
        // 顶层 tools 在首步与追加步逐字节一致，且始终只有初始工具 alpha
        var firstTools = firstDoc.RootElement.GetProperty("tools").GetRawText();
        var secondTools = secondDoc.RootElement.GetProperty("tools").GetRawText();
        using var thirdDoc = JsonDocument.Parse(handler.Bodies[2]);
        Assert.Equal(firstTools, secondTools);
        Assert.Equal(firstTools, thirdDoc.RootElement.GetProperty("tools").GetRawText());
        Assert.Equal([ToolDefinitionProvider.ToolName, "alpha"], firstDoc.RootElement.GetProperty("tools").EnumerateArray().Select(t => t.GetProperty("name").GetString()).ToArray());

        // 首次请求没有系统消息块；追加步在工具结果之后出现 system + tool_addition + tool_definition
        Assert.Equal(["user"], firstDoc.RootElement.GetProperty("messages").EnumerateArray().Select(m => m.GetProperty("role").GetString()).ToArray());
        var secondMessages = secondDoc.RootElement.GetProperty("messages").EnumerateArray().ToArray();
        Assert.Equal(["user", "assistant", "user", "system"], secondMessages.Select(m => m.GetProperty("role").GetString()).ToArray());
        Assert.Single(secondMessages, m => m.GetProperty("role").GetString() == "system");
        var systemMessage = secondMessages[3];
        var systemContent = systemMessage.GetProperty("content").EnumerateArray().ToArray();
        Assert.Single(systemContent);
        Assert.Equal("tool_addition", systemContent[0].GetProperty("type").GetString());
        var toolObject = systemContent[0].GetProperty("tool");
        Assert.Equal("tool_definition", toolObject.GetProperty("type").GetString());
        var definition = toolObject.GetProperty("definition");
        Assert.Equal("beta", definition.GetProperty("name").GetString());
        Assert.Equal("beta desc", definition.GetProperty("description").GetString());
        Assert.Equal("object", definition.GetProperty("input_schema").GetProperty("type").GetString());
        Assert.Equal("y", definition.GetProperty("input_schema").GetProperty("x").GetString());

        // 只有追加步携带 inline-tools beta 头，首步不额外注入
        Assert.False(handler.Headers[0].ContainsKey("anthropic-beta"));
        var betaValues = handler.Headers[1]["anthropic-beta"].Split(',').Select(v => v.Trim()).ToArray();
        Assert.Equal(["inline-tools-2026-09-15"], betaValues);

        // 两轮 cache_read_input_tokens 累计到最终 Usage.CachedInputTokens
        var chatResponse = Assert.IsAssignableFrom<ChatResponse>(response);
        Assert.NotNull(chatResponse.Usage);
        Assert.Equal(170, chatResponse.Usage!.CachedInputTokens);
        Assert.Equal(500, chatResponse.Usage.InputTokens);
        Assert.Equal(517, chatResponse.Usage.TotalTokens);
    }

    private static String[] SplitBeta(String value)
        => value.Split(',').Select(v => v.Trim()).Where(v => v.Length > 0).ToArray();

    private sealed class RecordingHandler(Func<HttpRequestMessage, Int32, HttpResponseMessage> responder) : HttpMessageHandler
    {
        private Int32 _index;

        public List<String> Bodies { get; } = [];
        public List<IDictionary<String, String>> Headers { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content == null ? "" : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            Bodies.Add(body);
            var headers = new Dictionary<String, String>(StringComparer.OrdinalIgnoreCase);
            foreach (var header in request.Headers)
                headers[header.Key] = String.Join(",", header.Value);
            Headers.Add(headers);
            return responder(request, _index++);
        }
    }

    private sealed class DynamicProvider : IToolProvider
    {
        public List<ChatTool> Tools { get; } = [];
        public List<String> Calls { get; } = [];

        public IList<ChatTool> GetTools(ISet<String>? filterNames = null)
            => filterNames == null ? Tools.ToList() : Tools.Where(t => filterNames.Contains(t.Function!.Name)).ToList();

        public Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
        {
            Calls.Add(toolName);
            return Task.FromResult<IToolResult>(new ToolResult("ok"));
        }
    }

    private sealed class StubToolSetting : IToolSetting
    {
        public Int32 ToolMaxIterations => 10;
        public Int32 ToolResultMaxChars => 0;
    }
}
