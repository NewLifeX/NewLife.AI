#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Clients.OpenAI;
using NewLife.AI.Models;
using NewLife.Serialization;
using Xunit;
using XUnitTest.Helpers;

namespace XUnitTest.Clients;

/// <summary>OpenAI 协议细节测试。覆盖 SSE 多行事件、标准请求/响应字段、流式语音与增量索引</summary>
public class OpenAiProtocolDetailTests
{
    private static OpenAIChatClient CreateClient(StubHttpMessageHandler handler, String model = "gpt-4o")
    {
        var client = new OpenAIChatClient(new AiClientOptions
        {
            Endpoint = "https://stub.local",
            ApiKey = "test-key",
            Model = model,
        });
        client.HttpClient = new HttpClient(handler);
        return client;
    }

    private static ChatRequest CreateRequest(String model = "gpt-4o")
        => new()
        {
            Model = model,
            Messages = [new ChatMessage { Role = "user", Content = "你好" }],
        };

    #region SSE 读取
    [Fact]
    [DisplayName("SSE_多行data合并_注释行忽略_流末尾无空行也派发")]
    public async Task SseReader_MultiLine_Comment_And_Trailing()
    {
        const String text = ": keepalive\nevent: message\ndata: {\"a\":\ndata: 1}\n\nevent: ping\ndata: {}\n";
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));

        var events = new List<SseEvent>();
        await foreach (var e in SseReader.ReadAsync(stream))
            events.Add(e);

        Assert.Equal(2, events.Count);
        Assert.Equal("message", events[0].Event);
        Assert.Equal("{\"a\":\n1}", events[0].Data);
        Assert.Equal("ping", events[1].Event);
        Assert.Equal("{}", events[1].Data);
    }

    [Fact]
    [DisplayName("OpenAI流式_多行data与注释_正常解析")]
    public async Task Stream_MultiLineDataAndComment_Parsed()
    {
        const String sse =
            ": keepalive\n\n" +
            "data: {\"id\":\"1\",\"object\":\"chat.completion.chunk\",\"created\":1700000000,\"model\":\"gpt-4o\",\n" +
            "data: \"choices\":[{\"index\":0,\"delta\":{\"content\":\"你好\"},\"finish_reason\":\"stop\"}]}\n\n" +
            "data: [DONE]\n\n";
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Sse(sse));
        using var client = CreateClient(handler);

        var chunks = new List<IChatResponse>();
        await foreach (var chunk in client.GetStreamingResponseAsync(CreateRequest()))
            chunks.Add(chunk);

        var only = Assert.Single(chunks);
        Assert.Equal("你好", only.Text);
    }
    #endregion

    #region 请求字段
    [Fact]
    [DisplayName("OpenAI请求_标准扩展字段全部序列化")]
    public async Task Request_OpenAiExtensions_Serialized()
    {
        const String json = """{"id":"1","object":"chat.completion","created":1700000000,"model":"gpt-4o","choices":[{"index":0,"message":{"role":"assistant","content":"ok"},"finish_reason":"stop"}],"usage":{"prompt_tokens":1,"completion_tokens":1,"total_tokens":2}}""";
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Json(json));
        using var client = CreateClient(handler);

        var request = new ChatRequest
        {
            Model = "gpt-4o",
            Messages = [new ChatMessage { Role = "user", Content = "hi" }],
            N = 2,
            LogitBias = new Dictionary<String, Int32> { ["50256"] = -100 },
            ServiceTier = "flex",
            Store = true,
            Metadata = new Dictionary<String, String> { ["trace"] = "t1" },
            PromptCacheKey = "cache-key",
            SafetyIdentifier = "user-hash",
            Modalities = ["text", "audio"],
            Audio = new Dictionary<String, Object> { ["voice"] = "alloy", ["format"] = "wav" },
            Verbosity = "low",
            Prediction = new Dictionary<String, Object> { ["type"] = "content", ["content"] = "ok" },
            WebSearchOptions = new Dictionary<String, Object> { ["search_context_size"] = "low" },
        };
        request["Logprobs"] = true;
        request["TopLogprobs"] = 2;

        await client.GetResponseAsync(request);

        var body = handler.LastRequestBody!;
        Assert.Contains("\"n\":2", body);
        Assert.Contains("\"logit_bias\"", body);
        Assert.Contains("\"service_tier\":\"flex\"", body);
        Assert.Contains("\"store\":true", body);
        Assert.Contains("\"metadata\"", body);
        Assert.Contains("\"prompt_cache_key\":\"cache-key\"", body);
        Assert.Contains("\"safety_identifier\":\"user-hash\"", body);
        Assert.Contains("\"modalities\"", body);
        Assert.Contains("\"audio\"", body);
        Assert.Contains("\"verbosity\":\"low\"", body);
        Assert.Contains("\"prediction\"", body);
        Assert.Contains("\"web_search_options\"", body);
        Assert.Contains("\"logprobs\":true", body);
        Assert.Contains("\"top_logprobs\":2", body);
    }

    [Fact]
    [DisplayName("OpenAI请求_stop字符串_兼容反序列化为数组")]
    public void Request_StopString_DeserializedAsList()
    {
        const String json = """{"model":"gpt-4o","messages":[{"role":"user","content":"hi"}],"stop":"END"}""";
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
        var request = JsonSerializer.Deserialize<ChatCompletionRequest>(json, options);

        Assert.NotNull(request);
        Assert.Equal(["END"], request!.Stop);
    }

    [Fact]
    [DisplayName("OpenAI请求_stop数组_正常反序列化")]
    public void Request_StopArray_Deserialized()
    {
        const String json = """{"model":"gpt-4o","messages":[{"role":"user","content":"hi"}],"stop":["A","B"]}""";
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
        var request = JsonSerializer.Deserialize<ChatCompletionRequest>(json, options);

        Assert.Equal(["A", "B"], request!.Stop);
    }
    #endregion

    #region 响应字段
    [Fact]
    [DisplayName("OpenAI响应_指纹_服务等级_logprobs_拒答_音频用量全部解析")]
    public async Task Response_OpenAiExtensions_Parsed()
    {
        const String json = """
            {"id":"1","object":"chat.completion","created":1700000000,"model":"gpt-4o","system_fingerprint":"fp_1","service_tier":"flex",
             "choices":[{"index":0,"message":{"role":"assistant","content":null,"refusal":"无法回答"},"finish_reason":"content_filter","logprobs":{"content":[{"token":"x"}]}}],
             "usage":{"prompt_tokens":10,"completion_tokens":6,"total_tokens":16,
               "prompt_tokens_details":{"cached_tokens":3,"audio_tokens":2},
               "completion_tokens_details":{"reasoning_tokens":1,"audio_tokens":2}}}
            """;
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Json(json));
        using var client = CreateClient(handler);

        var response = await client.GetResponseAsync(CreateRequest());

        var chat = Assert.IsType<ChatCompletionResponse>(response);
        Assert.Equal("fp_1", chat.SystemFingerprint);
        Assert.Equal("flex", chat.ServiceTier);
        Assert.Equal("无法回答", chat.Choices![0].Message!.Refusal);
        Assert.NotNull(chat.Choices[0].Logprobs);
        Assert.Equal(3, chat.Usage!.ResolveCachedTokens());
        Assert.Equal(2, chat.Usage.PromptTokensDetails!.AudioTokens);
        Assert.Equal(1, chat.Usage.CompletionTokensDetails!.ReasoningTokens);
        Assert.Equal(2, chat.Usage.CompletionTokensDetails.AudioTokens);

        var unified = chat.ToChatResponse();
        Assert.Equal("fp_1", unified.SystemFingerprint);
        Assert.Equal("flex", unified.ServiceTier);
        Assert.Equal(3, unified.Usage!.CachedInputTokens);
        Assert.Equal(2, unified.Usage.InputAudioTokens);
        Assert.Equal(8, unified.Usage.InputTextTokens);
        Assert.Equal(2, unified.Usage.OutputAudioTokens);
        Assert.Equal(4, unified.Usage.OutputTextTokens);
    }

    [Fact]
    [DisplayName("ChatResponse流式增量_索引始终为零")]
    public void ChatResponse_AddDelta_IndexAlwaysZero()
    {
        var response = new ChatResponse();
        response.AddDelta("a");
        response.AddDelta("b");
        response.AddToolCallDelta("call_1", "fn", "{}");

        Assert.All(response.Messages!, c => Assert.Equal(0, c.Index));
    }
    #endregion

    #region 语音识别与图像
    [Fact]
    [DisplayName("OpenAI语音识别_verbose_json_解析task与usage")]
    public async Task Transcription_VerboseJson_ParsesTaskAndUsage()
    {
        const String json = """{"task":"transcribe","language":"zh","duration":2.5,"text":"你好","usage":{"type":"duration","seconds":2.5,"input_tokens":10,"output_tokens":5,"total_tokens":15}}""";
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Json(json));
        using var client = CreateClient(handler, "gpt-transcribe");

        var response = await client.TranscribeAsync(new TranscriptionRequest
        {
            File = new MemoryStream([1, 2, 3]),
            FileName = "a.mp3",
            Model = "gpt-transcribe",
            ResponseFormat = "verbose_json",
            TimestampGranularities = ["word"],
            Include = ["logprobs"],
            ChunkingStrategy = new Dictionary<String, Object> { ["type"] = "server_vad" },
        });

        Assert.Equal("transcribe", response.Task);
        Assert.Equal("你好", response.Text);
        Assert.Equal(2.5, response.Duration);
        Assert.Equal(10, response.Usage!.InputTokens);
        Assert.Equal(15, response.Usage.TotalTokens);
        Assert.Contains("/v1/audio/transcriptions", handler.LastRequestUrl!);
        Assert.Contains("timestamp_granularities[]", handler.LastRequestBody!);
        Assert.Contains("chunking_strategy", handler.LastRequestBody!);
        Assert.Contains("include[]", handler.LastRequestBody!);
    }

    [Fact]
    [DisplayName("网关图像生成响应_规范化为url与b64_json")]
    public void NormalizeImageGeneration_StandardShape()
    {
        var response = new ImageGenerationResponse
        {
            Created = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            Data =
            [
                new ImageData { Url = "https://x/1.png", RevisedPrompt = "revised", RaiFilteredReason = "blocked" },
                new ImageData { B64Json = "AAA", RevisedPrompt = "revised2" },
            ],
        };

        var result = NewLife.ChatAI.Controllers.GatewayController.NormalizeImageGenerationResponse(response, "原始提示");
        var json = JsonSerializer.Serialize(result, NewLife.ChatAI.Services.GatewayService.SnakeCaseOptions);
        var dic = JsonParser.Decode(json)!;

        Assert.True(dic.ContainsKey("created"));
        var data = Assert.IsAssignableFrom<IList<Object>>(dic["data"]);
        Assert.Equal(2, data.Count);
        var first = Assert.IsAssignableFrom<IDictionary<String, Object>>(data[0]);
        Assert.Equal("https://x/1.png", first["url"] as String);
        Assert.Equal("revised", first["revised_prompt"] as String);
        Assert.Equal("blocked", first["rai_filtered_reason"] as String);
    }
    #endregion

    #region 流式语音
    [Fact]
    [DisplayName("OpenAI流式语音_非实时模型_SSE分片解码")]
    public async Task SpeechStream_NonRealtime_SseChunksDecoded()
    {
        const String sse =
            "event: speech.audio.delta\ndata: {\"type\":\"speech.audio.delta\",\"audio\":\"AQID\"}\n\n" +
            "event: speech.audio.delta\ndata: {\"type\":\"speech.audio.delta\",\"audio\":\"BAU=\"}\n\n" +
            "event: speech.audio.done\ndata: {\"type\":\"speech.audio.done\"}\n\n";
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Sse(sse));
        using var client = CreateClient(handler, "tts-1");

        var chunks = new List<Byte[]>();
        await foreach (var chunk in client.SpeechStreamAsync(new SpeechRequest { Input = "hi", Voice = "alloy", Model = "tts-1" }))
            chunks.Add(chunk);

        Assert.Equal(2, chunks.Count);
        Assert.Equal(new Byte[] { 1, 2, 3 }, chunks[0]);
        Assert.Equal(new Byte[] { 4, 5 }, chunks[1]);
        Assert.Contains("/v1/audio/speech", handler.LastRequestUrl!);
        var body = JsonParser.Decode(handler.LastRequestBody!);
        Assert.Equal("sse", body!["stream_format"] as String);
    }
    [Fact]
    [DisplayName("OpenAI流式语音_显式audio格式_仍强制SSE事件流")]
    public async Task SpeechStream_ExplicitAudioFormat_ForcesSse()
    {
        const String sse =
            "event: speech.audio.delta\ndata: {\"type\":\"speech.audio.delta\",\"audio\":\"AQID\"}\n\n" +
            "event: speech.audio.done\ndata: {\"type\":\"speech.audio.done\"}\n\n";
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Sse(sse));
        using var client = CreateClient(handler, "tts-1");

        var chunks = new List<Byte[]>();
        await foreach (var chunk in client.SpeechStreamAsync(new SpeechRequest { Input = "hi", Voice = "alloy", Model = "tts-1", StreamFormat = "audio" }))
            chunks.Add(chunk);

        Assert.Single(chunks);
        Assert.Equal(new Byte[] { 1, 2, 3 }, chunks[0]);
        var body = JsonParser.Decode(handler.LastRequestBody!);
        Assert.Equal("sse", body!["stream_format"] as String);
    }

    [Fact]
    [DisplayName("OpenAI非流式语音_清除stream_format_避免返回SSE正文")]
    public async Task Speech_NonStream_ClearsStreamFormat()
    {
        var audio = new Byte[] { 0xFF, 0xFB };
        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(audio) });
        using var client = CreateClient(handler, "tts-1");

        var result = await client.SpeechAsync(new SpeechRequest { Input = "hi", Voice = "alloy", Model = "tts-1", StreamFormat = "sse" });

        Assert.Equal(audio, result);
        var body = JsonParser.Decode(handler.LastRequestBody!);
        Assert.False(body!.ContainsKey("stream_format"));
    }
    #endregion
}
