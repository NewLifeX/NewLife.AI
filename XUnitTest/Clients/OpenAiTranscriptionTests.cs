#nullable enable
using System;
using System.ComponentModel;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Clients.OpenAI;
using NewLife.AI.Models;
using Xunit;
using XUnitTest.Helpers;

namespace XUnitTest.Clients;

/// <summary>OpenAI 语音识别单元测试。使用 Stub 处理器模拟，无需真实 API Key</summary>
public class OpenAiTranscriptionTests
{
    [Fact]
    [DisplayName("TranscribeAsync_未指定模型_默认使用gpt-transcribe而非已弃用的whisper-1")]
    public async Task TranscribeAsync_NoModel_UsesDefaultModel()
    {
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Json("{\"text\":\"hello\"}"));
        using var http = new HttpClient(handler);
        using var client = new OpenAIChatClient(new AiClientOptions { Endpoint = "https://stub.local", ApiKey = "test" });
        client.HttpClient = http;

        using var stream = new MemoryStream(new Byte[] { 1, 2, 3 });
        var response = await client.TranscribeAsync(new TranscriptionRequest { File = stream, FileName = "audio.mp3" });

        Assert.Equal("hello", response.Text);
        Assert.EndsWith("/v1/audio/transcriptions", handler.LastRequestUrl);
        Assert.Contains("gpt-transcribe", handler.LastRequestBody);
        Assert.DoesNotContain("whisper-1", handler.LastRequestBody);
    }

    [Fact]
    [DisplayName("TranscribeAsync_显式whisper1模型_仍按请求模型发送")]
    public async Task TranscribeAsync_ExplicitLegacyModel_UsesRequestedModel()
    {
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Json("{\"text\":\"hi\"}"));
        using var http = new HttpClient(handler);
        using var client = new OpenAIChatClient(new AiClientOptions { Endpoint = "https://stub.local", ApiKey = "test" });
        client.HttpClient = http;

        using var stream = new MemoryStream(new Byte[] { 1 });
        var response = await client.TranscribeAsync(new TranscriptionRequest { Model = "whisper-1", File = stream, FileName = "audio.mp3" });

        Assert.Equal("hi", response.Text);
        Assert.Contains("whisper-1", handler.LastRequestBody);
    }

    [Fact]
    [DisplayName("InferModelCapabilities_转写模型_识别为语音输入")]
    public void InferModelCapabilities_TranscriptionModels_SupportAudio()
    {
        using var client = new OpenAIChatClient(new AiClientOptions { ApiKey = "test" });

        foreach (var model in new[] { "gpt-transcribe", "gpt-live-transcribe", "gpt-4o-transcribe", "whisper-1" })
        {
            var caps = client.InferModelCapabilities(model);
            Assert.NotNull(caps);
            Assert.True(caps!.SupportAudio, model);
            Assert.False(caps.SupportSpeech, model);
            Assert.False(caps.SupportFunction, model);
        }
    }
}
