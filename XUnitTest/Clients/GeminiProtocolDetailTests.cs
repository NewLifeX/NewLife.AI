#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using NewLife;
using NewLife.AI.Clients;
using NewLife.AI.Clients.Gemini;
using NewLife.AI.Embedding;
using NewLife.AI.Models;
using NewLife.Serialization;
using Xunit;
using XUnitTest.Helpers;

namespace XUnitTest.Clients;

/// <summary>Gemini 协议细节测试。覆盖工具/思考往返、工具配置、模型列表、嵌入与原生认证</summary>
public class GeminiProtocolDetailTests
{
    private static GeminiChatClient CreateClient(StubHttpMessageHandler handler, String? model = null)
    {
        var client = new GeminiChatClient(new AiClientOptions
        {
            Endpoint = "https://stub.local",
            ApiKey = "test-key",
            Model = model,
        });
        client.HttpClient = new HttpClient(handler);
        return client;
    }

    [Fact]
    [DisplayName("Gemini请求_工具结果为内容分片数组时提取文本")]
    public void Request_ToolResult_ContentArray()
    {
        var chat = new ChatRequest
        {
            Model = "gemini-4-argon",
            Messages =
            [
                new ChatMessage
                {
                    Role = "tool",
                    ToolCallId = "call_1",
                    Name = "search",
                    Content = new List<Object>
                    {
                        new Dictionary<String, Object?> { ["type"] = "text", ["text"] = "结果一" },
                        "结果二",
                    },
                },
            ],
        };

        var request = GeminiRequest.FromChatRequest(chat);
        var part = Assert.Single(Assert.Single(request.Contents!).Parts!);
        var response = Assert.IsAssignableFrom<IDictionary<String, Object?>>(part.FunctionResponse!.Response);

        Assert.Equal("结果一\n结果二", response["result"]);
    }

    [Fact]
    [DisplayName("Gemini请求_工具调用与结果往返")]
    public void Request_ToolCallRoundTrip()
    {
        var chat = new ChatRequest
        {
            Model = "gemini-4-argon",
            Messages =
            [
                new ChatMessage
                {
                    Role = "assistant",
                    Content = "我来查",
                    ToolCalls =
                    [
                        new ToolCall
                        {
                            Id = "call_1",
                            Type = "function",
                            Function = new FunctionCall { Name = "search", Arguments = "{\"q\":\"x\"}" },
                        }
                    ],
                },
                new ChatMessage { Role = "tool", ToolCallId = "call_1", Name = "search", Content = "{\"result\":\"ok\"}" },
            ],
        };

        var request = GeminiRequest.FromChatRequest(chat);

        var assistantParts = request.Contents[0].Parts;
        Assert.Contains(assistantParts, p => p.Text == "我来查");
        Assert.Contains(assistantParts, p => p.FunctionCall != null && p.FunctionCall.Name == "search" && p.FunctionCall.Id == "call_1");
        var toolPart = Assert.Single(request.Contents[1].Parts.Where(p => p.FunctionResponse != null));
        Assert.Equal("call_1", toolPart.FunctionResponse!.Id);
        Assert.Equal("search", toolPart.FunctionResponse.Name);

        var back = request.ToChatRequest();
        Assert.Equal("call_1", back.Messages[0].ToolCalls![0].Id);
        Assert.Equal("tool", back.Messages[1].Role);
        Assert.Equal("call_1", back.Messages[1].ToolCallId);
        Assert.Contains("ok", back.Messages[1].Content?.ToString());
    }

    [Fact]
    [DisplayName("Gemini请求_工具结果未带Name时按调用编号解析函数名")]
    public void Request_ToolResult_ResolvesNameFromCallId()
    {
        var chat = new ChatRequest
        {
            Model = "gemini-4-argon",
            Messages =
            [
                new ChatMessage
                {
                    Role = "assistant",
                    ToolCalls =
                    [
                        new ToolCall
                        {
                            Id = "call_9",
                            Type = "function",
                            Function = new FunctionCall { Name = "lookup", Arguments = "{}" },
                        }
                    ],
                },
                // 工具循环生成的 tool 消息只带 ToolCallId，没有 Name
                new ChatMessage { Role = "tool", ToolCallId = "call_9", Content = "{\"result\":\"ok\"}" },
            ],
        };

        var request = GeminiRequest.FromChatRequest(chat);

        var part = Assert.Single(request.Contents[1].Parts.Where(p => p.FunctionResponse != null));
        Assert.Equal("call_9", part.FunctionResponse!.Id);
        Assert.Equal("lookup", part.FunctionResponse.Name);
    }

    [Fact]
    [DisplayName("Gemini请求_tool_choice映射functionCallingConfig")]
    public void Request_ToolChoice_MapsConfig()
    {
        var chat = new ChatRequest
        {
            Model = "gemini-4-argon",
            Messages = [new ChatMessage { Role = "user", Content = "hi" }],
            Tools = [new ChatTool { Type = "function", Function = new FunctionDefinition { Name = "search" } }],
            ToolChoice = new Dictionary<String, Object?>
            {
                ["type"] = "function",
                ["function"] = new Dictionary<String, Object?> { ["name"] = "search" },
            },
        };

        var request = GeminiRequest.FromChatRequest(chat);
        var config = Assert.IsAssignableFrom<IDictionary<String, Object?>>(request.ToolConfig);
        var fcc = Assert.IsAssignableFrom<IDictionary<String, Object?>>(config["functionCallingConfig"]);
        Assert.Equal("ANY", fcc["mode"]);
        var names = Assert.IsAssignableFrom<IList<String>>(fcc["allowedFunctionNames"]);
        Assert.Equal("search", names[0]);
    }

    [Fact]
    [DisplayName("Gemini原生请求_生成配置与工具配置归一化")]
    public void Request_NativeConfig_ToChatRequest()
    {
        var request = new GeminiRequest
        {
            Model = "gemini-4-argon",
            Contents = [new GeminiContent { Role = "user", Parts = [new GeminiPart { Text = "hi" }] }],
            GenerationConfig = new GeminiGenerationConfig
            {
                ResponseMimeType = "application/json",
                ResponseSchema = new Dictionary<String, Object?> { ["type"] = "object" },
                Seed = 42,
                ThinkingConfig = new GeminiThinkingConfig { ThinkingBudget = 1024, IncludeThoughts = true },
            },
            ToolConfig = new Dictionary<String, Object?>
            {
                ["functionCallingConfig"] = new Dictionary<String, Object?>
                {
                    ["mode"] = "ANY",
                    ["allowedFunctionNames"] = new List<Object> { "search" },
                },
            },
        };

        var chat = request.ToChatRequest();

        Assert.True(chat.EnableThinking);
        Assert.Equal(42, chat.Seed);
        var format = Assert.IsAssignableFrom<IDictionary<String, Object?>>(chat.ResponseFormat);
        Assert.Equal("json_schema", format["type"]);
        var choice = Assert.IsAssignableFrom<IDictionary<String, Object?>>(chat.ToolChoice);
        var fn = Assert.IsAssignableFrom<IDictionary<String, Object?>>(choice["function"]);
        Assert.Equal("search", fn["name"]);
    }

    [Fact]
    [DisplayName("Gemini响应_思考与函数调用输出为parts")]
    public void Response_From_ThoughtAndFunctionCall()
    {
        var response = new ChatResponse { Id = "resp_1", Model = "gemini-4-argon" };
        var choice = response.Add("我来查", "先分析", FinishReason.ToolCalls);
        choice.Message!.ToolCalls =
        [
            new ToolCall
            {
                Id = "call_1",
                Type = "function",
                Function = new FunctionCall { Name = "search", Arguments = "{\"q\":\"x\"}" },
            }
        ];
        choice.Message["ThoughtSignature"] = "sig";

        var result = GeminiResponse.From(response);

        var parts = result.Candidates![0].Content!.Parts!;
        Assert.Contains(parts, p => p.Text == "先分析" && p.Thought == true && p.ThoughtSignature == "sig");
        Assert.Contains(parts, p => p.Text == "我来查");
        Assert.Contains(parts, p => p.FunctionCall?.Name == "search" && p.FunctionCall.Id == "call_1");
        Assert.Equal("resp_1", result.ResponseId);
    }

    [Fact]
    [DisplayName("Gemini模型列表_解析分页与上下文长度")]
    public async Task ListModels_ParsesPagination()
    {
        const String json = """{"models":[{"name":"models/gemini-4-argon","displayName":"Gemini 4 Argon","inputTokenLimit":1048576,"supportedGenerationMethods":["generateContent"]}],"nextPageToken":"t2"}""";
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Json(json));
        using var client = CreateClient(handler);

        var models = await client.ListModelsAsync("t1", 20);

        Assert.Equal("t2", models!.NextPageToken);
        Assert.Equal("gemini-4-argon", models.Data![0].Id);
        Assert.Equal(1048576, models.Data[0].ContextLength);
        Assert.True(models.Data[0].SupportFunction);
        Assert.Contains("pageSize=20", handler.LastRequestUrl!);
        Assert.Contains("pageToken=t1", handler.LastRequestUrl!);
        Assert.Equal("test-key", handler.LastRequestHeaders["x-goog-api-key"]);
        Assert.DoesNotContain("key=", handler.LastRequestUrl!);
    }

    [Fact]
    [DisplayName("Gemini文生图_尺寸映射宽高比与扩展参数")]
    public async Task ImageGeneration_MapsAspectRatioAndParameters()
    {
        const String json = """{"predictions":[{"bytesBase64Encoded":"AAA","mimeType":"image/png","raiFilteredReason":"blocked"}]}""";
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Json(json));
        using var client = CreateClient(handler, "imagen-4.0-generate-001");

        var response = await client.TextToImageAsync(new NewLife.AI.Clients.OpenAI.ImageGenerationRequest
        {
            Prompt = "一只猫",
            Size = "1792x1024",
            NegativePrompt = "模糊",
            Seed = 7,
            PersonGeneration = "allow_adult",
        });

        var body = JsonParser.Decode(handler.LastRequestBody!)!;
        var parameters = Assert.IsAssignableFrom<IDictionary<String, Object>>(body["parameters"]);
        Assert.Equal("16:9", parameters["aspectRatio"] as String);
        Assert.Equal("模糊", parameters["negativePrompt"] as String);
        Assert.Equal(7, parameters["seed"].ToInt());
        Assert.Equal("blocked", response!.Data![0].RaiFilteredReason);
    }

    [Fact]
    [DisplayName("Gemini嵌入_单条走embedContent")]
    public async Task Embedding_Single_UsesEmbedContent()
    {
        const String json = """{"embedding":{"values":[0.1,0.2,0.3]}}""";
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Json(json));
        using var client = CreateClient(handler, "text-embedding-004");

        var response = await client.GenerateAsync(new EmbeddingRequest { Input = ["你好"] });

        Assert.Equal(3, response.Data[0].Embedding!.Length);
        Assert.Contains(":embedContent", handler.LastRequestUrl!);
        var body = JsonParser.Decode(handler.LastRequestBody!)!;
        Assert.Equal("models/text-embedding-004", body["model"] as String);
    }

    [Fact]
    [DisplayName("Gemini令牌计数_走countTokens并解析totalTokens")]
    public async Task CountTokens_UsesCountTokensEndpoint()
    {
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Json("""{"totalTokens":42}"""));
        using var client = CreateClient(handler);
        var chat = new ChatRequest
        {
            Model = "gemini-4-argon",
            Messages = [new ChatMessage { Role = "user", Content = "统计我" }],
            MaxTokens = 1024,
        };

        var tokens = await client.CountTokensAsync(chat);

        Assert.Equal(42, tokens);
        Assert.Contains("/v1beta/models/gemini-4-argon:countTokens", handler.LastRequestUrl);
        var body = JsonParser.Decode(handler.LastRequestBody!)!;
        Assert.True(body.ContainsKey("contents"));
        Assert.False(body.ContainsKey("generationConfig"));
    }

    [Fact]
    [DisplayName("Gemini嵌入_多条走batchEmbedContents")]
    public async Task Embedding_Batch_UsesBatchEndpoint()
    {
        const String json = """{"embeddings":[{"values":[0.1]},{"values":[0.2]}]}""";
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Json(json));
        using var client = CreateClient(handler, "text-embedding-004");

        var response = await client.GenerateAsync(new EmbeddingRequest { Input = ["a", "b"] });

        Assert.Equal(2, response.Data.Count);
        Assert.Contains(":batchEmbedContents", handler.LastRequestUrl!);
        var body = JsonParser.Decode(handler.LastRequestBody!)!;
        Assert.True(body.ContainsKey("requests"));
    }
}
