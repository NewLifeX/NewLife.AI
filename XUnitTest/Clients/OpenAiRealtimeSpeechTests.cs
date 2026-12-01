#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Clients.OpenAI;
using NewLife.Serialization;
using Xunit;
using XUnitTest.Helpers;

namespace XUnitTest.Clients;

/// <summary>OpenAI Realtime 语音合成单元测试。使用本地 WebSocket 服务端模拟，无需真实 API Key</summary>
public class OpenAiRealtimeSpeechTests
{
    private static CancellationToken TimeoutToken() => new CancellationTokenSource(TimeSpan.FromSeconds(20)).Token;

    [Fact]
    [DisplayName("SpeechAsync_未指定模型_默认走Realtime并返回WAV")]
    public async Task SpeechAsync_DefaultModel_UsesRealtimeAndWrapsWav()
    {
        var cts = TimeoutToken();
        var pcm = new Byte[] { 0x01, 0x02, 0x03, 0x04 };
        using var server = new LocalWebSocketServer(async (s, _, ct) =>
        {
            for (var i = 0; i < 3; i++) await s.ReceiveTextAsync(ct);
            await s.SendTextAsync("{\"type\":\"response.output_audio.delta\",\"delta\":\"" + Convert.ToBase64String(pcm) + "\"}", ct);
            await s.SendTextAsync("{\"type\":\"response.done\",\"response\":{\"status\":\"completed\"}}", ct);
        });

        using var client = new OpenAIChatClient(new AiClientOptions { Endpoint = server.Endpoint, ApiKey = "test" });
        var audio = await client.SpeechAsync(new SpeechRequest { Input = "你好", Voice = "alloy" }, cts);
        await server.HandlerTask;

        Assert.Equal(44 + pcm.Length, audio.Length);
        Assert.Equal("RIFF", Encoding.ASCII.GetString(audio, 0, 4));
        Assert.Equal("WAVE", Encoding.ASCII.GetString(audio, 8, 4));
        Assert.Equal(pcm, audio[44..]);

        Assert.Contains("model=gpt-realtime-2.1-mini", server.RequestUrl!);

        Assert.Equal(3, server.ReceivedMessages.Count);
        var session = JsonParser.Decode(server.ReceivedMessages[0])!;
        Assert.Equal("session.update", session["type"] as String);
        var sessionObj = (IDictionary<String, Object?>)session["session"]!;
        Assert.Equal("realtime", sessionObj["type"] as String);
        var audioConfig = (IDictionary<String, Object?>)sessionObj["audio"]!;
        var output = (IDictionary<String, Object?>)audioConfig["output"]!;
        Assert.Equal("alloy", output["voice"] as String);
        var format = (IDictionary<String, Object?>)output["format"]!;
        Assert.Equal("audio/pcm", format["type"] as String);
        Assert.Equal(24000L, Convert.ToInt64(format["rate"]));
        var input = (IDictionary<String, Object?>)audioConfig["input"]!;
        Assert.True(input.ContainsKey("turn_detection"));
        Assert.Null(input["turn_detection"]);

        var item = JsonParser.Decode(server.ReceivedMessages[1])!;
        Assert.Equal("conversation.item.create", item["type"] as String);
        var itemObj = (IDictionary<String, Object?>)item["item"]!;
        var content = (IList<Object>)itemObj["content"]!;
        var first = (IDictionary<String, Object?>)content[0]!;
        Assert.Equal("input_text", first["type"] as String);
        Assert.Equal("你好", first["text"] as String);

        Assert.Equal("response.create", JsonParser.Decode(server.ReceivedMessages[2])!["type"] as String);
    }

    [Fact]
    [DisplayName("SpeechAsync_Instructions属性_写入Realtime会话指令")]
    public async Task SpeechAsync_InstructionsProperty_PropagatesToSession()
    {
        var cts = TimeoutToken();
        using var server = new LocalWebSocketServer(async (s, _, ct) =>
        {
            for (var i = 0; i < 3; i++) await s.ReceiveTextAsync(ct);
            await s.SendTextAsync("{\"type\":\"response.output_audio.delta\",\"delta\":\"AQID\"}", ct);
            await s.SendTextAsync("{\"type\":\"response.done\",\"response\":{\"status\":\"completed\"}}", ct);
        });

        using var client = new OpenAIChatClient(new AiClientOptions { Endpoint = server.Endpoint, ApiKey = "test" });
        await client.SpeechAsync(new SpeechRequest { Input = "你好", Voice = "alloy", Instructions = "轻声慢读" }, cts);
        await server.HandlerTask;

        var session = JsonParser.Decode(server.ReceivedMessages[0])!;
        var sessionObj = (IDictionary<String, Object?>)session["session"]!;
        var instructions = sessionObj["instructions"] as String;
        Assert.Contains("轻声慢读", instructions);
        Assert.Contains("Read the user's message aloud exactly", instructions);
    }

    [Fact]
    [DisplayName("SpeechAsync_请求pcm格式_返回原始PCM")]
    public async Task SpeechAsync_PcmFormat_ReturnsRawPcm()
    {
        var cts = TimeoutToken();
        var pcm = new Byte[] { 0x0A, 0x0B };
        using var server = new LocalWebSocketServer(async (s, _, ct) =>
        {
            for (var i = 0; i < 3; i++) await s.ReceiveTextAsync(ct);
            await s.SendTextAsync("{\"type\":\"response.output_audio.delta\",\"delta\":\"" + Convert.ToBase64String(pcm) + "\"}", ct);
            await s.SendTextAsync("{\"type\":\"response.done\",\"response\":{\"status\":\"completed\"}}", ct);
        });

        using var client = new OpenAIChatClient(new AiClientOptions { Endpoint = server.Endpoint, ApiKey = "test" });
        var audio = await client.SpeechAsync(new SpeechRequest { Input = "hi", Voice = "alloy", ResponseFormat = "pcm" }, cts);
        await server.HandlerTask;

        Assert.Equal(pcm, audio);
    }

    [Fact]
    [DisplayName("SpeechStreamAsync_Realtime模型_逐块返回PCM")]
    public async Task SpeechStreamAsync_Realtime_YieldsPcmChunks()
    {
        var cts = TimeoutToken();
        var pcm1 = new Byte[] { 0x11, 0x12 };
        var pcm2 = new Byte[] { 0x21, 0x22, 0x23 };
        using var server = new LocalWebSocketServer(async (s, _, ct) =>
        {
            for (var i = 0; i < 3; i++) await s.ReceiveTextAsync(ct);
            await s.SendTextAsync("{\"type\":\"response.output_audio.delta\",\"delta\":\"" + Convert.ToBase64String(pcm1) + "\"}", ct);
            await s.SendTextAsync("{\"type\":\"response.output_audio.delta\",\"delta\":\"" + Convert.ToBase64String(pcm2) + "\"}", ct);
            await s.SendTextAsync("{\"type\":\"response.done\",\"response\":{\"status\":\"completed\"}}", ct);
        });

        using var client = new OpenAIChatClient(new AiClientOptions { Endpoint = server.Endpoint, ApiKey = "test" });
        var chunks = new List<Byte[]>();
        await foreach (var chunk in client.SpeechStreamAsync(new SpeechRequest { Input = "hi", Voice = "alloy" }, cts))
            chunks.Add(chunk);
        await server.HandlerTask;

        Assert.Equal(2, chunks.Count);
        Assert.Equal(pcm1, chunks[0]);
        Assert.Equal(pcm2, chunks[1]);
    }

    [Fact]
    [DisplayName("SpeechAsync_Realtime错误事件_抛出异常并携带服务端消息")]
    public async Task SpeechAsync_RealtimeErrorEvent_ThrowsWithServerMessage()
    {
        var cts = TimeoutToken();
        using var server = new LocalWebSocketServer(async (s, _, ct) =>
        {
            for (var i = 0; i < 3; i++) await s.ReceiveTextAsync(ct);
            await s.SendTextAsync("{\"type\":\"error\",\"error\":{\"code\":\"invalid_api_key\",\"message\":\"bad key\"}}", ct);
        });

        using var client = new OpenAIChatClient(new AiClientOptions { Endpoint = server.Endpoint, ApiKey = "test" });
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => client.SpeechAsync(new SpeechRequest { Input = "hi", Voice = "alloy" }, cts));
        await server.HandlerTask;

        Assert.Contains("bad key", ex.Message);
    }

    [Fact]
    [DisplayName("SpeechAsync_显式tts1模型_仍走HTTP语音接口")]
    public async Task SpeechAsync_ExplicitLegacyModel_UsesHttpSpeechApi()
    {
        var audio = new Byte[] { 0xFF, 0xFB };
        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(audio) });
        using var http = new HttpClient(handler);
        using var client = new OpenAIChatClient(new AiClientOptions { Endpoint = "https://stub.local", ApiKey = "test" });
        client.HttpClient = http;

        var result = await client.SpeechAsync(new SpeechRequest { Model = "tts-1", Input = "hi", Voice = "alloy" });

        Assert.Equal(audio, result);
        Assert.EndsWith("/v1/audio/speech", handler.LastRequestUrl);
        var body = JsonParser.Decode(handler.LastRequestBody!)!;
        Assert.Equal("tts-1", body["model"] as String);
    }

    [Fact]
    [DisplayName("SpeechRequest_默认模型为空_不再硬编码tts-1")]
    public void SpeechRequest_DefaultModel_IsNull() => Assert.Null(new SpeechRequest().Model);

    [Fact]
    [DisplayName("SupportsSpeechStreaming_Realtime与SSE模型均返回true")]
    public void SupportsSpeechStreaming_AllModels()
    {
        using var client = new OpenAIChatClient(new AiClientOptions { ApiKey = "test" });

        Assert.True(client.SupportsSpeechStreaming("gpt-realtime-2.1-mini"));
        Assert.True(client.SupportsSpeechStreaming("tts-1"));
        Assert.True(client.SupportsSpeechStreaming("gpt-4o-mini-tts"));
        Assert.True(client.SupportsSpeechStreaming(null));
    }
}
