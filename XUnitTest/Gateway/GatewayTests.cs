using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Net;
using System.Net.Http;
using NewLife;
using NewLife.AI.Clients;
using NewLife.AI.Clients.OpenAI;
using NewLife.ChatAI.Entity;
using XUnitTest.Helpers;
using Xunit;

namespace XUnitTest.Gateway;

/// <summary>API 网关单元测试</summary>
public class GatewayTests
{
    /// <summary>隔离数据库的网关服务桩，记录解析后的密钥</summary>
    private sealed class StubGatewayService : GatewayService
    {
        public String? LastSecret { get; private set; }

        public StubGatewayService() : base(null!, null!, null, null!, null!) { }

        protected internal override AppKey? FindAppKey(String secret)
        {
            LastSecret = secret;
            return null;
        }
    }

    #region 指数退避延迟测试
    [Fact]
    public void GetRetryDelayReturnsIncreasingValues()
    {
        var d0 = GatewayService.GetRetryDelay(0);
        var d1 = GatewayService.GetRetryDelay(1);
        var d2 = GatewayService.GetRetryDelay(2);
        var d3 = GatewayService.GetRetryDelay(3);

        // 指数退避延迟：1s, 2s, 4s, 8s + 0~250ms 抖动
        Assert.InRange(d0, 1000, 1250);
        Assert.InRange(d1, 2000, 2250);
        Assert.InRange(d2, 4000, 4250);
        Assert.InRange(d3, 8000, 8250);
    }

    [Fact]
    public void GetRetryDelayCapsAtMaximum()
    {
        // 超过10次重试，2^10 = 1024s >> 30s，应被上限截止在 30s
        var delay = GatewayService.GetRetryDelay(10);

        Assert.InRange(delay, 30000, 30250);
    }

    [Fact]
    public void GetRetryDelayIncludesJitter()
    {
        // 多次调用同一 retryIndex，不同调用结果不应完全相同
        var delays = Enumerable.Range(0, 100).Select(_ => GatewayService.GetRetryDelay(0)).ToList();
        var distinct = delays.Distinct().Count();

        // 合理情况下多数分布值不同，大概率不全相同
        Assert.True(distinct > 1, "抖动延迟应产生多个不同值");
    }
    #endregion

    #region 429 限流检测
    [Fact]
    public void Is429DetectsStatusCodeProperty()
    {
        var ex = new HttpRequestException("Too Many Requests", null, HttpStatusCode.TooManyRequests);

        Assert.True(GatewayService.Is429(ex));
    }

    [Fact]
    public void Is429DetectsMessageFallback()
    {
        var ex = new HttpRequestException("AI 服务商 OpenAI 返回错误 429: rate limit exceeded");

        Assert.True(GatewayService.Is429(ex));
    }

    [Fact]
    public void Is429ReturnsFalseForOtherErrors()
    {
        var ex = new HttpRequestException("Internal Server Error", null, HttpStatusCode.InternalServerError);

        Assert.False(GatewayService.Is429(ex));
    }

    [Fact]
    public void Is429ReturnsFalseForGenericError()
    {
        var ex = new HttpRequestException("Connection refused");

        Assert.False(GatewayService.Is429(ex));
    }
    #endregion

    #region 服务商路由测试
    [Fact]
    public void ProviderFactoryResolvesAllBuiltInProviders()
    {
        var registry = AiClientRegistry.Default;
        var byCode = registry.Descriptors.Values
            .ToDictionary(p => p.Code, StringComparer.OrdinalIgnoreCase);

        // 验证常见的服务商都能被正确识别
        var expectedCodes = new[] { "OpenAI", "DashScope", "DeepSeek", "Anthropic", "Gemini" };
        foreach (var code in expectedCodes)
        {
            Assert.True(byCode.ContainsKey(code), $"服务商 {code} 未注册");
        }
    }

    [Fact]
    public void ProviderFactoryReturnsNullForUnknown()
    {
        var registry = AiClientRegistry.Default;
        Assert.Null(registry.GetDescriptor("NonExistProvider"));
    }

    [Theory]
    [InlineData("OpenAI", "OpenAI")]
    [InlineData("DashScope", "DashScope")]
    [InlineData("DeepSeek", "OpenAI")]
    [InlineData("Anthropic", "AnthropicMessages")]
    [InlineData("Gemini", "Gemini")]
    public void ProviderProtocolMatchesExpected(String providerCode, String expectedProtocol)
    {
        var registry = AiClientRegistry.Default;
        var provider = registry.Descriptors.Values
            .FirstOrDefault(p => p.Code.Equals(providerCode, StringComparison.OrdinalIgnoreCase));

        Assert.NotNull(provider);
        Assert.Equal(expectedProtocol, provider.Protocol);
    }
    #endregion

    #region AiClientOptions 测试
    [Fact]
    public void BuildOptionsUsesEndpointAndApiKey()
    {
        var options = new AiClientOptions
        {
            Endpoint = "https://custom.api.com",
            ApiKey = "sk-test-key-123",
        };

        Assert.Equal("https://custom.api.com", options.Endpoint);
        Assert.Equal("sk-test-key-123", options.ApiKey);
    }

    [Fact]
    public void GetEndpointFallsBackToDefault()
    {
        var options = new AiClientOptions();
        Assert.Equal("https://api.openai.com", options.GetEndpoint("https://api.openai.com"));
    }

    [Fact]
    public void GetEndpointPrefersCustom()
    {
        var options = new AiClientOptions { Endpoint = "https://my-proxy.com" };
        Assert.Equal("https://my-proxy.com", options.GetEndpoint("https://api.openai.com"));
    }
    #endregion

    #region ChatCompletionRequest 构造测试
    [Fact]
    public void RequestCanSetModelAndMessages()
    {
        var request = new ChatCompletionRequest
        {
            Model = "gpt-4o",
            Messages =
            [
                new AiChatMessage { Role = "system", Content = "You are helpful." },
                new AiChatMessage { Role = "user", Content = "Hello" },
            ],
            Stream = true,
        };

        Assert.Equal("gpt-4o", request.Model);
        Assert.Equal(2, request.Messages.Count);
        Assert.True(request.Stream);
    }

    [Fact]
    public void RequestSupportsToolsDefinition()
    {
        var request = new ChatCompletionRequest
        {
            Model = "gpt-4o",
            Messages = [new AiChatMessage { Role = "user", Content = "What's the weather?" }],
            Tools =
            [
                new ChatTool
                {
                    Type = "function",
                    Function = new FunctionDefinition
                    {
                        Name = "get_weather",
                        Description = "Get current weather",
                        Parameters = new Dictionary<String, Object>
                        {
                            ["type"] = "object",
                            ["properties"] = new Dictionary<String, Object>
                            {
                                ["city"] = new Dictionary<String, Object> { ["type"] = "string" }
                            }
                        }
                    }
                }
            ],
            ToolChoice = "auto",
        };

        Assert.NotNull(request.Tools);
        Assert.Single(request.Tools);
        Assert.Equal("get_weather", request.Tools[0].Function?.Name);
    }
    #endregion

    #region ChatCompletionResponse 构造测试
    [Fact]
    public void ResponseHasCorrectStructure()
    {
        var response = new ChatResponse
        {
            Id = "chatcmpl-test123",
            Object = "chat.completion",
            Created = 1700000000.ToDateTimeOffset(),
            Model = "gpt-4o",
            Messages =
            [
                new ChatChoice
                {
                    Index = 0,
                    Message = new AiChatMessage { Role = "assistant", Content = "Hello!" },
                    FinishReason = FinishReason.Stop,
                }
            ],
            Usage = new UsageDetails
            {
                InputTokens = 10,
                OutputTokens = 5,
                TotalTokens = 15,
            }
        };

        Assert.Equal("chatcmpl-test123", response.Id);
        Assert.Equal("chat.completion", response.Object);
        Assert.Single(response.Messages);
        Assert.Equal("assistant", response.Messages[0].Message?.Role);
        Assert.Equal("Hello!", response.Messages[0].Message?.Content as String);
        Assert.Equal(15, response.Usage?.TotalTokens);
    }

    [Fact]
    public void StreamChunkHasDelta()
    {
        var chunk = new ChatResponse
        {
            Id = "chatcmpl-stream",
            Object = "chat.completion.chunk",
            Messages =
            [
                new ChatChoice
                {
                    Index = 0,
                    Delta = new AiChatMessage { Role = "assistant", Content = "He" },
                }
            ],
        };

        Assert.NotNull(chunk.Messages);
        Assert.NotNull(chunk.Messages[0].Delta);
        Assert.Equal("He", chunk.Messages[0].Delta.Content as String);
        Assert.Null(chunk.Messages[0].Message);
    }
    #endregion

    #region 鉴权测试
    [Fact]
    public void ValidateAppKeyReturnsNullForEmptyHeader()
    {
        var service = new GatewayService(null, null!, null, null, null!);

        Assert.Null(service.ValidateAppKey(null));
        Assert.Null(service.ValidateAppKey(""));
        Assert.Null(service.ValidateAppKey("   "));
    }

    [Fact]
    public void ValidateAppKeyParsesBearer()
    {
        var service = new StubGatewayService();

        // Bearer 前缀应被剥离后查询，数据库未命中时返回 null
        var result = service.ValidateAppKey("Bearer sk-test-nonexistent");
        Assert.Null(result);
        Assert.Equal("sk-test-nonexistent", service.LastSecret);
    }

    [Fact]
    public void ValidateAppKeyHandlesNoBearerPrefix()
    {
        var service = new StubGatewayService();

        // 直接传密钥，没有 Bearer 前缀
        var result = service.ValidateAppKey("sk-direct-key");
        Assert.Null(result);
        Assert.Equal("sk-direct-key", service.LastSecret);
    }
    #endregion

    #region 模型解析测试
    [Fact]
    public void ResolveModelReturnsNullForEmpty()
    {
        var service = new ModelService(null!, null, null!, null!);

        Assert.Null(service.ResolveModel(0));
        Assert.Null(service.ResolveModel(-1));
    }

    [DatabaseFact]
    public void ResolveModelReturnsNullForNonExistent()
    {
        var service = new ModelService(null!, null, null!, null!);

        // 数据库无数据时返回 null
        Assert.Null(service.ResolveModel(99999));
    }

    [Fact]
    public void IsModelAllowedReturnsTrueWhenNoFilter()
    {
        var service = new ModelService(null!, null, null!, null!);
        var appKey = new AppKey { Models = null };
        var model = new ModelConfig { Code = "gpt-4o", Name = "GPT-4o" };

        Assert.True(service.IsModelAllowed(appKey, model));
    }

    [Fact]
    public void IsModelAllowedMatchesByCodeOrName()
    {
        var service = new ModelService(null!, null, null!, null!);
        var appKey = new AppKey { Models = "qwen-max, GPT-4o" };

        Assert.True(service.IsModelAllowed(appKey, new ModelConfig { Code = "qwen-max", Name = "Qwen Max" }));
        Assert.True(service.IsModelAllowed(appKey, new ModelConfig { Code = "o4-mini", Name = "GPT-4o" }));
        Assert.False(service.IsModelAllowed(appKey, new ModelConfig { Code = "deepseek-r1", Name = "DeepSeek-R1" }));
    }

    [Fact]
    public void NormalizeModelsBuildsCommaSeparatedUniqueValues()
    {
        var text = AppKey.NormalizeModels(" gpt-4o，qwen-max\nGPT-4o ; deepseek-r1 ");

        Assert.Equal("gpt-4o,qwen-max,deepseek-r1", text);
    }
    #endregion

    #region SSE 事件模型测试
    [Fact]
    public void ChatStreamEventFactoryMethodsCreateCorrectTypes()
    {
        var start = ChatStreamEvent.MessageStart(1001, "gpt-4o");
        Assert.Equal("message_start", start.Type);
        Assert.Equal(1001, start.MessageId);
        Assert.Equal("gpt-4o", start.Model);

        var thinkDelta = ChatStreamEvent.ThinkingDelta("思考中...");
        Assert.Equal("thinking_delta", thinkDelta.Type);
        Assert.Equal("思考中...", thinkDelta.Content);

        var thinkDone = ChatStreamEvent.ThinkingDone(3200);
        Assert.Equal("thinking_done", thinkDone.Type);
        Assert.Equal(3200, thinkDone.ThinkingTime);

        var contentDelta = ChatStreamEvent.ContentDelta("Hello");
        Assert.Equal("content_delta", contentDelta.Type);
        Assert.Equal("Hello", contentDelta.Content);

        var done = ChatStreamEvent.MessageDone(new UsageDetails { TotalTokens = 100 }, "对话标题");
        Assert.Equal("message_done", done.Type);
        Assert.Equal(100, done.Usage?.TotalTokens);
        Assert.Equal("对话标题", done.Title);

        var error = ChatStreamEvent.ErrorEvent("MODEL_UNAVAILABLE", "模型不可用");
        Assert.Equal("error", error.Type);
        Assert.Equal("MODEL_UNAVAILABLE", error.Code);
        Assert.Equal("模型不可用", error.Message);
    }

    [Fact]
    public void ChatStreamEventToolCallEventsHaveCorrectFields()
    {
        var toolStart = ChatStreamEvent.ToolCallStart("call_001", "get_weather", "{\"city\":\"北京\"}");
        Assert.Equal("tool_call_start", toolStart.Type);
        Assert.Equal("call_001", toolStart.ToolCallId);
        Assert.Equal("get_weather", toolStart.Name);

        var toolDone = ChatStreamEvent.ToolCallDone("call_001", "{\"temp\":25}");
        Assert.Equal("tool_call_done", toolDone.Type);

        var toolError = ChatStreamEvent.ToolCallError("call_001", "服务不可用");
        Assert.Equal("tool_call_error", toolError.Type);
        Assert.Equal("服务不可用", toolError.Error);
    }
    #endregion

    #region 请求附加参数测试
    [Fact]
    public void RequestSupportsAllOptionalParameters()
    {
        var request = new ChatCompletionRequest
        {
            Model = "gpt-4o",
            Messages = [new AiChatMessage { Role = "user", Content = "test" }],
            Temperature = 0.7,
            TopP = 0.9,
            MaxTokens = 4096,
            Stop = ["###"],
            PresencePenalty = 0.5,
            FrequencyPenalty = -0.5,
            User = "user-123",
        };

        Assert.Equal(0.7, request.Temperature);
        Assert.Equal(0.9, request.TopP);
        Assert.Equal(4096, request.MaxTokens);
        Assert.Single(request.Stop);
        Assert.Equal(0.5, request.PresencePenalty);
        Assert.Equal(-0.5, request.FrequencyPenalty);
        Assert.Equal("user-123", request.User);
    }

    [Fact]
    public void MessageSupportsReasoningContent()
    {
        var msg = new AiChatMessage
        {
            Role = "assistant",
            Content = "最终答案",
            ReasoningContent = "先分析一下...",
        };

        Assert.Equal("assistant", msg.Role);
        Assert.Equal("最终答案", msg.Content as String);
        Assert.Equal("先分析一下...", msg.ReasoningContent);
    }

    [Fact]
    public void MessageSupportsToolCalls()
    {
        var msg = new AiChatMessage
        {
            Role = "assistant",
            ToolCalls =
            [
                new ToolCall
                {
                    Id = "call_abc",
                    Type = "function",
                    Function = new FunctionCall
                    {
                        Name = "search",
                        Arguments = "{\"query\":\"test\"}",
                    }
                }
            ],
        };

        Assert.NotNull(msg.ToolCalls);
        Assert.Single(msg.ToolCalls);
        Assert.Equal("call_abc", msg.ToolCalls[0].Id);
        Assert.Equal("search", msg.ToolCalls[0].Function?.Name);
    }

    [Fact]
    public void ToolRoleMessageHasToolCallId()
    {
        var msg = new AiChatMessage
        {
            Role = "tool",
            ToolCallId = "call_abc",
            Content = "{\"result\": \"found\"}",
        };

        Assert.Equal("tool", msg.Role);
        Assert.Equal("call_abc", msg.ToolCallId);
    }
    #endregion

    #region 服务商路由一致性测试
    [Fact]
    public void AllChatCompletionsProvidersShareSameInterface()
    {
        var registry = AiClientRegistry.Default;
        var chatCompletionProviders = registry.Descriptors.Values
            .Where(p => p.Protocol == "OpenAI")
            .ToList();

        // 至少有28个 OpenAI 协议 + 3个其他协议 = 31
        Assert.True(chatCompletionProviders.Count >= 28, $"ChatCompletions 协议数量应至少28，实际 {chatCompletionProviders.Count}");

        foreach (var descriptor in chatCompletionProviders)
        {
            Assert.NotNull(descriptor);
        }
    }

    [Fact]
    public void ProtocolGroupCountsMatchExpected()
    {
        var registry = AiClientRegistry.Default;
        var groups = registry.Descriptors.Values
            .GroupBy(p => p.Protocol)
            .ToDictionary(g => g.Key, g => g.Count());

        // Anthropic 协议1个，Gemini 协议1个
        Assert.Equal(1, groups["AnthropicMessages"]);
        Assert.Equal(1, groups["Gemini"]);
        // ChatCompletions 至少28个
        Assert.True(groups["OpenAI"] >= 28);
    }
    #endregion

    #region ConvertEventToChunk 流式块转换测试
    [Fact]
    [DisplayName("ConvertEventToChunk 纯文本回合 message_done 输出 stop")]
    public void ConvertEventToChunk_PlainTextRound_MessageDoneOutputsStop()
    {
        var evt = ChatStreamEvent.MessageDone(new UsageDetails { TotalTokens = 10 });
        var chunk = GatewayService.ConvertEventToChunk(evt, "gpt-4o");

        Assert.NotNull(chunk);
        var choice = chunk!.Messages!.FirstOrDefault();
        Assert.NotNull(choice);
        Assert.Equal(FinishReason.Stop, choice!.FinishReason);
    }

    [Fact]
    [DisplayName("ConvertEventToChunk 透传工具回合 message_done 携带 tool_calls")]
    public void ConvertEventToChunk_ToolRound_MessageDoneCarriesToolCalls()
    {
        var evt = ChatStreamEvent.MessageDone(null, finishReason: "tool_calls");
        var chunk = GatewayService.ConvertEventToChunk(evt, "gpt-4o", true);

        Assert.NotNull(chunk);
        var choice = chunk!.Messages!.FirstOrDefault();
        Assert.NotNull(choice);
        Assert.Equal(FinishReason.ToolCalls, choice!.FinishReason);
    }

    [Fact]
    [DisplayName("ConvertEventToChunk 服务端工具多轮最终文本轮 message_done 输出 stop")]
    public void ConvertEventToChunk_ServerToolLoop_FinalTextRoundOutputsStop()
    {
        // 服务端工具多轮：第 1 轮已发 tool_calls，最终文本轮 MessageFlow 携带真实 stop，不得被 hasToolCalls 吞掉
        var evt = ChatStreamEvent.MessageDone(null, finishReason: "stop");
        var chunk = GatewayService.ConvertEventToChunk(evt, "gpt-4o", true);

        Assert.NotNull(chunk);
        var choice = chunk!.Messages!.FirstOrDefault();
        Assert.NotNull(choice);
        Assert.Equal(FinishReason.Stop, choice!.FinishReason);
    }

    [Fact]
    [DisplayName("ConvertEventToChunk message_done 无 finish_reason 时工具回合回退 tool_calls")]
    public void ConvertEventToChunk_NoFinishReason_ToolRoundFallsBackToToolCalls()
    {
        var evt = ChatStreamEvent.MessageDone();
        var chunk = GatewayService.ConvertEventToChunk(evt, "gpt-4o", true);

        Assert.NotNull(chunk);
        var choice = chunk!.Messages!.FirstOrDefault();
        Assert.NotNull(choice);
        Assert.Equal(FinishReason.ToolCalls, choice!.FinishReason);
    }

    [Fact]
    [DisplayName("ConvertEventToChunk tool_call_done 输出完整参数但不提前发 finish_reason")]
    public void ConvertEventToChunk_ToolCallDone_OutputsToolCalls()
    {
        var evt = ChatStreamEvent.ToolCallDone("call_001", "{\"temp\":25}");
        var chunk = GatewayService.ConvertEventToChunk(evt, "gpt-4o");

        Assert.NotNull(chunk);
        var choice = chunk!.Messages!.FirstOrDefault();
        Assert.NotNull(choice);
        // 工具结束原因只在唯一的 message_done 终态输出；中间 done 分片不得提前发 finish_reason
        Assert.Null(choice!.FinishReason);
        Assert.NotNull(choice!.Delta?.ToolCalls);
        Assert.Single(choice.Delta.ToolCalls);
        Assert.Equal("call_001", choice.Delta.ToolCalls[0].Id);
        Assert.Equal("{\"temp\":25}", choice.Delta.ToolCalls[0].Function?.Arguments);
    }

    [Fact]
    [DisplayName("ConvertEventToChunk 内部工具事件不进入网关协议输出")]
    public void ConvertEventToChunk_InternalToolEvent_IsSkipped()
    {
        var start = ChatStreamEvent.ToolCallStart("call_001", "get_weather", "{}");
        start.IsInternal = true;
        var done = ChatStreamEvent.ToolCallDone("call_001", "{\"temp\":25}");
        done.IsInternal = true;

        Assert.Null(GatewayService.ConvertEventToChunk(start, "gpt-4o"));
        Assert.Null(GatewayService.ConvertEventToChunk(done, "gpt-4o"));
    }

    [Fact]
    [DisplayName("ConvertEventToChunk 并行工具调用按编号输出index")]
    public void ConvertEventToChunk_ToolCallIndex()
    {
        var evt = ChatStreamEvent.ToolCallStart("call_002", "get_weather", null);
        var chunk = GatewayService.ConvertEventToChunk(evt, "gpt-4o", false, 1);

        var choice = Assert.Single(chunk!.Messages!);
        Assert.Equal(1, Assert.Single(choice.Delta!.ToolCalls!).Index);
        Assert.Equal("call_002", choice.Delta.ToolCalls[0].Id);
    }

    [Fact]
    [DisplayName("ConvertEventToChunk tool_call_start 参数留空不崩溃且 Delta 含工具调用")]
    public void ConvertEventToChunk_ToolCallStartNullArgs_NoCrash()
    {
        var evt = ChatStreamEvent.ToolCallStart("call_001", "get_weather", null);
        var chunk = GatewayService.ConvertEventToChunk(evt, "gpt-4o");

        Assert.NotNull(chunk);
        var choice = chunk!.Messages!.FirstOrDefault();
        Assert.NotNull(choice);
        Assert.NotNull(choice!.Delta?.ToolCalls);
        Assert.Equal("get_weather", choice.Delta.ToolCalls[0].Function?.Name);
    }

    [Fact]
    [DisplayName("ConvertEventToChunk server_tool_calls 透传到 delta")]
    public void ConvertEventToChunk_ServerToolCalls_OutputsDelta()
    {
        var evt = ChatStreamEvent.ServerToolCallsEvent("""[{"index":0,"calls":[{"id":"srvtoolu_1","type":"deepseek_web_search","signature":"sig-1"}]}]""");
        var chunk = GatewayService.ConvertEventToChunk(evt, "deepseek-flash");

        Assert.NotNull(chunk);
        var choice = Assert.Single(chunk!.Messages!);
        Assert.NotNull(choice.Delta?.ServerToolCalls);
    }

    [Fact]
    [DisplayName("ConvertEventToChunk web_citation 透传到 delta.annotations")]
    public void ConvertEventToChunk_WebCitation_OutputsAnnotations()
    {
        var evt = ChatStreamEvent.WebCitationEvent("""[{"type":"url_citation","url_citation":{"url":"https://example.com","title":"t","start_index":0,"end_index":6}}]""");
        var chunk = GatewayService.ConvertEventToChunk(evt, "deepseek-flash");

        Assert.NotNull(chunk);
        var choice = Assert.Single(chunk!.Messages!);
        Assert.NotNull(choice.Delta?.Annotations);
        Assert.Single(choice.Delta!.Annotations!);
    }
    #endregion

    #region 嵌入请求兼容
    // 网关入站由 GatewayJsonInputFormatter 使用 System.Text.Json 反序列化，Object 属性中数组为 JsonElement
    private static NewLife.ChatAI.Models.GatewayEmbeddingRequest BindEmbedding(String json)
        => System.Text.Json.JsonSerializer.Deserialize<NewLife.ChatAI.Models.GatewayEmbeddingRequest>(json, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;

    [Fact]
    [DisplayName("v1/embeddings input 为单字符串时归一化为一条文本")]
    public void EmbeddingRequest_StringInput_Normalized()
    {
        var req = BindEmbedding("""{"model":"text-embedding-3-small","input":"hello"}""");

        var inputs = req.GetInputs();

        Assert.NotNull(inputs);
        Assert.Equal(["hello"], inputs!);
    }

    [Fact]
    [DisplayName("v1/embeddings input 为字符串数组时逐条转换")]
    public void EmbeddingRequest_ArrayInput_Normalized()
    {
        var req = BindEmbedding("""{"model":"text-embedding-3-small","input":["a","b"]}""");

        var inputs = req.GetInputs();

        Assert.NotNull(inputs);
        Assert.Equal(2, inputs!.Count);
        Assert.Equal("b", inputs[1]);
    }

    [Fact]
    [DisplayName("v1/embeddings input 为令牌数组时返回 null，由控制器返回 400")]
    public void EmbeddingRequest_TokenArray_ReturnsNull()
    {
        var req = BindEmbedding("""{"input":[1,2,3]}""");

        Assert.Null(req.GetInputs());
    }
    #endregion

    #region 语音合成 Content-Type
    [Fact]
    [DisplayName("TTS Content-Type 以字节魔数为准：请求 mp3 但返回 WAV 时输出 audio/wav")]
    public void ResolveAudioContentType_RiffBytes_ReturnsWav()
    {
        Byte[] bytes = [0x52, 0x49, 0x46, 0x46, 0x00, 0x00, 0x00, 0x00];

        Assert.Equal("audio/wav", NewLife.ChatAI.Controllers.GatewayController.ResolveAudioContentType(bytes, "mp3"));
    }

    [Fact]
    [DisplayName("TTS Content-Type：ID3 头识别为 audio/mpeg")]
    public void ResolveAudioContentType_Id3Bytes_ReturnsMp3()
    {
        Byte[] bytes = [0x49, 0x44, 0x33, 0x04, 0x00];

        Assert.Equal("audio/mpeg", NewLife.ChatAI.Controllers.GatewayController.ResolveAudioContentType(bytes, "wav"));
    }

    [Fact]
    [DisplayName("TTS Content-Type：字节无法识别时按请求格式兜底，未指定按 mp3")]
    public void ResolveAudioContentType_UnknownBytes_FallsBackToRequested()
    {
        Byte[] bytes = [0x00, 0x01, 0x02, 0x03];

        Assert.Equal("audio/opus", NewLife.ChatAI.Controllers.GatewayController.ResolveAudioContentType(bytes, "opus"));
        Assert.Equal("audio/mpeg", NewLife.ChatAI.Controllers.GatewayController.ResolveAudioContentType(bytes, null));
    }
    #endregion
}
