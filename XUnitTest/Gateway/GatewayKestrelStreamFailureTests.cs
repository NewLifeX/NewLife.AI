#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace XUnitTest.Gateway;

/// <summary>五协议流式失败收尾的真实 Kestrel HTTP 级 E2E 测试。</summary>
/// <remarks>
/// 通过 <see cref="KestrelFailureWebAppFactory"/> 在随机端口启动真实 Kestrel，并固定网关流输出
/// “正文 → error → 晚到正文 → message_done”。测试经真实 HTTP 连接验证控制器与协议编码器只保留一条错误终态，
/// 不再输出晚到正文、正常结束标记或成功收尾事件。
/// </remarks>
[Collection("Sequential")]
public class GatewayKestrelStreamFailureTests : IDisposable, IClassFixture<KestrelFailureWebAppFactory>
{
    private const String ApiKey = "sk-NewLifeAI2026";
    private const String TestModel = "qwen3.6-flash";

    private readonly HttpClient _http;

    public GatewayKestrelStreamFailureTests(KestrelFailureWebAppFactory factory)
    {
        _http = factory.CreateDefaultClient();
        _http.Timeout = TimeSpan.FromSeconds(20);
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ApiKey);

        var server = factory.Services.GetRequiredService<IServer>();
        var baseAddress = _http.BaseAddress;
        Assert.NotNull(baseAddress);
        Assert.Equal("http", baseAddress!.Scheme);
        Assert.Equal("127.0.0.1", baseAddress.Host);
        Assert.InRange(baseAddress.Port, 1, 65535);
        Assert.Contains("Kestrel", server.GetType().FullName ?? String.Empty);
        Assert.DoesNotContain("TestServer", server.GetType().FullName ?? String.Empty);
    }

    /// <inheritdoc/>
    public void Dispose() => _http.Dispose();

    #region 协议测试

    [Fact]
    [DisplayName("OpenAI Chat：真实 Kestrel 流正文后仅一条 error，无 [DONE] 与晚到帧")]
    public async Task OpenAIChat_PartialThenError_EndsOnce()
    {
        var body = new
        {
            model = TestModel,
            messages = new[] { new { role = "user", content = "测试失败收尾" } },
            stream = true,
            stream_options = new { include_usage = true },
        };
        var raw = await PostStreamAsync("v1/chat/completions", body, "text/event-stream");

        Assert.DoesNotContain(KestrelFailureWebAppFactory.LateContent, raw);
        Assert.DoesNotContain("[DONE]", raw);
        var frames = ParseSse(raw);
        Assert.NotEmpty(frames);
        var docs = frames.Select(frame => ParseJson(frame.Data)).ToList();

        var errorIndex = docs.FindIndex(root => root["error"] is JsonObject);
        Assert.True(errorIndex >= 0, "缺少 OpenAI error 帧");
        Assert.Equal(docs.Count - 1, errorIndex);
        Assert.Single(docs, root => root["error"] is JsonObject);

        var error = docs[errorIndex];
        Assert.Equal(KestrelFailureWebAppFactory.ErrorCode, error["code"]?.GetValue<String>());
        Assert.Equal(KestrelFailureWebAppFactory.ErrorCode, error["error"]?["code"]?.GetValue<String>());
        Assert.Equal("api_error", error["error"]?["type"]?.GetValue<String>());
        Assert.Equal(KestrelFailureWebAppFactory.ErrorMessage, error["error"]?["message"]?.GetValue<String>());

        var contents = new List<String>();
        var finishReasons = new List<String>();
        foreach (var root in docs)
        {
            if (root["choices"] is not JsonArray choices) continue;
            foreach (var choice in choices)
            {
                var content = choice?["delta"]?["content"]?.GetValue<String>();
                if (content != null) contents.Add(content);
                var finishReason = choice?["finish_reason"]?.GetValue<String>();
                if (finishReason != null) finishReasons.Add(finishReason);
            }
        }
        Assert.Equal(KestrelFailureWebAppFactory.PartialContent, String.Concat(contents));
        Assert.Empty(finishReasons);
    }

    [Fact]
    [DisplayName("OpenAI Responses：真实 Kestrel 流仅一条 error event，无完成事件与晚到正文")]
    public async Task OpenAIResponses_PartialThenError_EndsOnce()
    {
        var body = new
        {
            model = TestModel,
            input = "测试失败收尾",
            instructions = "仅输出正文",
            max_output_tokens = 64,
            stream = true,
        };
        var raw = await PostStreamAsync("v1/responses", body, "text/event-stream");

        Assert.DoesNotContain(KestrelFailureWebAppFactory.LateContent, raw);
        var frames = ParseSseJson(raw);
        Assert.NotEmpty(frames);
        foreach (var frame in frames)
        {
            Assert.False(String.IsNullOrEmpty(frame.EventName));
            Assert.Equal(frame.EventName, frame.Data["type"]?.GetValue<String>());
        }

        var names = frames.Select(frame => frame.EventName).ToList();
        Assert.DoesNotContain("response.completed", names);
        Assert.DoesNotContain("response.incomplete", names);
        Assert.DoesNotContain("response.output_text.done", names);
        Assert.DoesNotContain("response.content_part.done", names);
        Assert.DoesNotContain("response.output_item.done", names);

        Assert.Single(frames, frame => frame.EventName == "error" || frame.Data["type"]?.GetValue<String>() == "error");
        var errorIndex = frames.FindIndex(frame => frame.EventName == "error");
        Assert.True(errorIndex >= 0, "缺少 Responses error event");
        Assert.Equal(frames.Count - 1, errorIndex);
        var error = frames[errorIndex].Data;
        Assert.Equal("error", error["type"]?.GetValue<String>());
        Assert.Equal(KestrelFailureWebAppFactory.ErrorCode, error["code"]?.GetValue<String>());
        Assert.Equal(KestrelFailureWebAppFactory.ErrorMessage, error["message"]?.GetValue<String>());

        var contents = new List<String>();
        foreach (var frame in frames.Where(frame => frame.EventName == "response.output_text.delta"))
        {
            Assert.Equal("response.output_text.delta", frame.Data["type"]?.GetValue<String>());
            var delta = frame.Data["delta"]?.GetValue<String>();
            if (delta != null) contents.Add(delta);
        }
        Assert.NotEmpty(contents);
        Assert.Equal(KestrelFailureWebAppFactory.PartialContent, String.Concat(contents));
    }

    [Fact]
    [DisplayName("Anthropic Messages：真实 Kestrel 流仅一条 error event，无正常封口与晚到正文")]
    public async Task AnthropicMessages_PartialThenError_EndsOnce()
    {
        var body = new
        {
            model = TestModel,
            messages = new[] { new { role = "user", content = "测试失败收尾" } },
            max_tokens = 64,
            stream = true,
        };
        var raw = await PostStreamAsync("v1/messages", body, "text/event-stream");

        Assert.DoesNotContain(KestrelFailureWebAppFactory.LateContent, raw);
        var frames = ParseSseJson(raw);
        Assert.NotEmpty(frames);
        foreach (var frame in frames)
            Assert.Equal(frame.EventName, frame.Data["type"]?.GetValue<String>());

        var names = frames.Select(frame => frame.EventName).ToList();
        Assert.Contains("message_start", names);
        Assert.DoesNotContain("content_block_stop", names);
        Assert.DoesNotContain("message_delta", names);
        Assert.DoesNotContain("message_stop", names);
        Assert.Single(names, name => name == "error");

        var errorIndex = names.IndexOf("error");
        Assert.Equal(frames.Count - 1, errorIndex);
        var error = frames[errorIndex].Data;
        Assert.Equal("error", error["type"]?.GetValue<String>());
        Assert.Equal("api_error", error["error"]?["type"]?.GetValue<String>());
        Assert.Equal(KestrelFailureWebAppFactory.ErrorMessage, error["error"]?["message"]?.GetValue<String>());

        var contents = new List<String>();
        foreach (var frame in frames.Where(frame => frame.EventName == "content_block_delta"))
        {
            var delta = frame.Data["delta"];
            if (delta?["type"]?.GetValue<String>() == "text_delta")
                contents.Add(delta["text"]?.GetValue<String>() ?? String.Empty);
        }
        Assert.NotEmpty(contents);
        Assert.Equal(KestrelFailureWebAppFactory.PartialContent, String.Concat(contents));
    }

    [Fact]
    [DisplayName("Gemini：真实 Kestrel 流仅 error 对象，无 finishReason 与晚到正文")]
    public async Task GeminiStreamGenerate_PartialThenError_EndsOnce()
    {
        var body = new
        {
            contents = new[] { new { role = "user", parts = new[] { new { text = "测试失败收尾" } } } },
        };
        var raw = await PostStreamAsync($"v1beta/models/{TestModel}:streamGenerateContent", body, "text/event-stream");

        Assert.DoesNotContain(KestrelFailureWebAppFactory.LateContent, raw);
        Assert.DoesNotContain("finishReason", raw);
        var frames = ParseSseJson(raw);
        Assert.NotEmpty(frames);

        var errorIndexes = new List<Int32>();
        for (var i = 0; i < frames.Count; i++)
        {
            if (frames[i].Data["error"] is JsonObject) errorIndexes.Add(i);
        }
        Assert.Single(errorIndexes);
        var errorIndex = errorIndexes[0];
        Assert.Equal(frames.Count - 1, errorIndex);

        var error = frames[errorIndex].Data;
        Assert.Equal(KestrelFailureWebAppFactory.ErrorCode, error["code"]?.GetValue<String>());
        Assert.Equal(KestrelFailureWebAppFactory.ErrorMessage, error["error"]?["message"]?.GetValue<String>());
        Assert.Equal(500, error["error"]?["code"]?.GetValue<Int32>() ?? -1);
        Assert.Equal("INTERNAL", error["error"]?["status"]?.GetValue<String>());
        Assert.Null(error["candidates"]);

        var contents = new List<String>();
        foreach (var frame in frames.Take(errorIndex))
        {
            if (frame.Data["candidates"] is not JsonArray candidates) continue;
            foreach (var candidate in candidates)
            {
                if (candidate?["content"]?["parts"] is not JsonArray parts) continue;
                foreach (var part in parts)
                {
                    var text = part?["text"]?.GetValue<String>();
                    if (text != null) contents.Add(text);
                }
            }
        }
        Assert.NotEmpty(contents);
        Assert.Equal(KestrelFailureWebAppFactory.PartialContent, String.Concat(contents));
    }

    [Fact]
    [DisplayName("Ollama Chat：真实 Kestrel NDJSON 正文后单条 error，无 done:true 与晚到正文")]
    public async Task OllamaChat_PartialThenError_EndsOnce()
    {
        var body = new
        {
            model = TestModel,
            messages = new[] { new { role = "user", content = "测试失败收尾" } },
            stream = true,
        };
        var raw = await PostStreamAsync("api/chat", body, "application/x-ndjson");

        AssertOllamaFailureStream(raw, generate: false);
    }

    [Fact]
    [DisplayName("Ollama Generate：真实 Kestrel NDJSON 正文后单条 error，无 done:true 与晚到正文")]
    public async Task OllamaGenerate_PartialThenError_EndsOnce()
    {
        var body = new
        {
            model = TestModel,
            prompt = "测试失败收尾",
            stream = true,
        };
        var raw = await PostStreamAsync("api/generate", body, "application/x-ndjson");

        AssertOllamaFailureStream(raw, generate: true);
    }

    #endregion

    #region 非流式失败测试

    [Fact]
    [DisplayName("OpenAI Chat 非流式上游异常：返回 502 与真实错误码/消息")]
    public async Task OpenAIChat_NonStream_UpstreamError_ReturnsErrorEnvelope()
    {
        var body = new
        {
            model = TestModel,
            messages = new[] { new { role = "user", content = "测试非流式失败" } },
        };
        var root = await PostExpectErrorAsync("v1/chat/completions", body, HttpStatusCode.BadGateway);

        Assert.Equal("CHAT_ERROR", root["code"]?.GetValue<String>());
        Assert.Equal(KestrelFailureWebAppFactory.ErrorMessage, root["message"]?.GetValue<String>());
        Assert.Equal("CHAT_ERROR", root["error"]?["code"]?.GetValue<String>());
        Assert.Equal("api_error", root["error"]?["type"]?.GetValue<String>());
        Assert.Equal(KestrelFailureWebAppFactory.ErrorMessage, root["error"]?["message"]?.GetValue<String>());
        Assert.Null(root["choices"]);
    }

    [Fact]
    [DisplayName("OpenAI Responses 非流式上游异常：返回 502 与真实错误码/消息")]
    public async Task OpenAIResponses_NonStream_UpstreamError_ReturnsErrorEnvelope()
    {
        var body = new
        {
            model = TestModel,
            input = "测试非流式失败",
            max_output_tokens = 64,
        };
        var root = await PostExpectErrorAsync("v1/responses", body, HttpStatusCode.BadGateway);

        Assert.Equal("CHAT_ERROR", root["code"]?.GetValue<String>());
        Assert.Equal(KestrelFailureWebAppFactory.ErrorMessage, root["message"]?.GetValue<String>());
        Assert.Equal("CHAT_ERROR", root["error"]?["code"]?.GetValue<String>());
        Assert.Equal("api_error", root["error"]?["type"]?.GetValue<String>());
        Assert.Equal(KestrelFailureWebAppFactory.ErrorMessage, root["error"]?["message"]?.GetValue<String>());
        Assert.Null(root["output"]);
    }

    [Fact]
    [DisplayName("Anthropic 非流式上游异常：返回 502 与 Anthropic 错误信封")]
    public async Task AnthropicMessages_NonStream_UpstreamError_ReturnsErrorEnvelope()
    {
        var body = new
        {
            model = TestModel,
            messages = new[] { new { role = "user", content = "测试非流式失败" } },
            max_tokens = 64,
        };
        var root = await PostExpectErrorAsync("v1/messages", body, HttpStatusCode.BadGateway);

        Assert.Equal("CHAT_ERROR", root["code"]?.GetValue<String>());
        Assert.Equal(KestrelFailureWebAppFactory.ErrorMessage, root["message"]?.GetValue<String>());
        Assert.Equal("error", root["type"]?.GetValue<String>());
        Assert.Equal("api_error", root["error"]?["type"]?.GetValue<String>());
        Assert.Equal(KestrelFailureWebAppFactory.ErrorMessage, root["error"]?["message"]?.GetValue<String>());
    }

    [Fact]
    [DisplayName("Gemini 非流式上游异常：返回 502 与 Gemini 错误对象")]
    public async Task GeminiGenerate_NonStream_UpstreamError_ReturnsErrorEnvelope()
    {
        var body = new
        {
            contents = new[] { new { role = "user", parts = new[] { new { text = "测试非流式失败" } } } },
        };
        var root = await PostExpectErrorAsync($"v1beta/models/{TestModel}:generateContent", body, HttpStatusCode.BadGateway);

        Assert.Equal("CHAT_ERROR", root["code"]?.GetValue<String>());
        Assert.Equal(KestrelFailureWebAppFactory.ErrorMessage, root["message"]?.GetValue<String>());
        Assert.Equal(502, root["error"]?["code"]?.GetValue<Int32>() ?? -1);
        Assert.Equal(KestrelFailureWebAppFactory.ErrorMessage, root["error"]?["message"]?.GetValue<String>());
        Assert.Equal("INTERNAL", root["error"]?["status"]?.GetValue<String>());
        Assert.Null(root["candidates"]);
    }

    [Fact]
    [DisplayName("Ollama Chat 非流式上游异常：返回 502 与 error 字段")]
    public async Task OllamaChat_NonStream_UpstreamError_ReturnsErrorEnvelope()
    {
        var body = new
        {
            model = TestModel,
            messages = new[] { new { role = "user", content = "测试非流式失败" } },
            stream = false,
        };
        var root = await PostExpectErrorAsync("api/chat", body, HttpStatusCode.BadGateway);

        Assert.Equal("CHAT_ERROR", root["code"]?.GetValue<String>());
        Assert.Equal(KestrelFailureWebAppFactory.ErrorMessage, root["message"]?.GetValue<String>());
        Assert.Equal(KestrelFailureWebAppFactory.ErrorMessage, root["error"]?.GetValue<String>());
    }

    #endregion

    #region 辅助方法

    /// <summary>发送流式 POST，校验真实 HTTP 状态码与协议 Content-Type，并读取完整响应。</summary>
    private async Task<String> PostStreamAsync(String path, Object body, String expectedMediaType)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = JsonBody(body),
        };
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token);
        var text = await response.Content.ReadAsStringAsync(cts.Token);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"POST {path} 返回 {(Int32)response.StatusCode}：{text[..Math.Min(text.Length, 500)]}");
        Assert.Equal(expectedMediaType, response.Content.Headers.ContentType?.MediaType);
        return text;
    }

    /// <summary>发送非流式 POST，断言预期错误状态码与 JSON 信封后返回响应对象。</summary>
    private async Task<JsonNode> PostExpectErrorAsync(String path, Object body, HttpStatusCode expectedStatus)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = JsonBody(body),
        };
        using var response = await _http.SendAsync(request, cts.Token);
        var text = await response.Content.ReadAsStringAsync(cts.Token);
        Assert.True(response.StatusCode == expectedStatus, $"POST {path} 返回 {(Int32)response.StatusCode}，期望 {(Int32)expectedStatus}：{text[..Math.Min(text.Length, 500)]}");
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        return ParseJson(text);
    }

    /// <summary>构建 application/json 请求体。</summary>
    private static StringContent JsonBody(Object body) => new(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

    /// <summary>解析 SSE 帧为事件名与 data 原文，同时拒绝未按 event/data 前缀编码的裸行。</summary>
    private static List<(String EventName, String Data)> ParseSse(String raw)
    {
        var frames = new List<(String, String)>();
        var blocks = raw.Replace("\r\n", "\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries);
        foreach (var block in blocks)
        {
            String? eventName = null;
            var data = new List<String>();
            foreach (var line in block.Split('\n'))
            {
                if (line.Length == 0) continue;
                if (line.StartsWith("event:", StringComparison.Ordinal))
                    eventName = line[6..].Trim();
                else if (line.StartsWith("data:", StringComparison.Ordinal))
                    data.Add(line[5..].TrimStart());
                else if (!line.StartsWith(":", StringComparison.Ordinal))
                    Assert.True(false, $"SSE 帧包含无法识别的行：{line}");
            }
            if (data.Count == 0) continue;
            frames.Add((eventName ?? String.Empty, String.Join("\n", data)));
        }
        return frames;
    }

    /// <summary>解析 SSE 帧，并要求每个 data 都是完整 JSON。</summary>
    private static List<(String EventName, JsonNode Data)> ParseSseJson(String raw)
    {
        var frames = new List<(String EventName, JsonNode Data)>();
        foreach (var frame in ParseSse(raw))
            frames.Add((frame.EventName, ParseJson(frame.Data)));
        return frames;
    }

    /// <summary>解析单个 JSON 文本，失败时直接作为断言失败暴露。</summary>
    private static JsonNode ParseJson(String json)
    {
        JsonNode? node;
        try
        {
            // JsonDocument 默认拒绝多个根值，确保一帧/一行只有一个 JSON 对象，防止晚到裸 JSON 拼接混入。
            using var document = JsonDocument.Parse(json);
            node = JsonNode.Parse(json);
        }
        catch (JsonException ex)
        {
            Assert.True(false, $"响应帧不是完整 JSON：{ex.Message}；原文：{json}");
            throw;
        }
        Assert.NotNull(node);
        return node!;
    }

    /// <summary>校验 Ollama NDJSON：每行可解析、仅一条末尾 error、无 done:true 且只包含部分正文。</summary>
    private static void AssertOllamaFailureStream(String raw, Boolean generate)
    {
        Assert.DoesNotContain("data:", raw);
        Assert.DoesNotContain("[DONE]", raw);
        Assert.DoesNotContain(KestrelFailureWebAppFactory.LateContent, raw);

        var lines = raw.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.NotEmpty(lines);
        var docs = new List<JsonNode>();
        foreach (var rawLine in lines)
        {
            var line = rawLine.TrimEnd('\r');
            Assert.False(String.IsNullOrWhiteSpace(line));
            docs.Add(ParseJson(line));
        }
        Assert.True(docs.Count >= 2, "NDJSON 至少应包含正文帧和 error 帧");

        var errorIndexes = new List<Int32>();
        var completedCount = 0;
        for (var i = 0; i < docs.Count; i++)
        {
            if (docs[i]["error"] is JsonValue) errorIndexes.Add(i);
            if (docs[i]["done"] is JsonValue doneValue && doneValue.TryGetValue<Boolean>(out var isDone) && isDone)
                completedCount++;
        }
        Assert.Single(errorIndexes);
        Assert.Equal(0, completedCount);

        var errorIndex = errorIndexes[0];
        Assert.Equal(docs.Count - 1, errorIndex);
        var error = docs[errorIndex].AsObject();
        Assert.Equal(1, error.Count);
        Assert.Equal(KestrelFailureWebAppFactory.ErrorMessage, error["error"]?.GetValue<String>());

        var contents = new List<String>();
        foreach (var doc in docs.Take(errorIndex))
        {
            Assert.Equal(TestModel, doc["model"]?.GetValue<String>());
            var isDone = doc["done"] is JsonValue doneNode && doneNode.TryGetValue<Boolean>(out var done) && done;
            Assert.False(isDone, "内容帧 done 必须为 false");

            var text = generate
                ? doc["response"]?.GetValue<String>()
                : doc["message"]?["content"]?.GetValue<String>();
            if (text != null) contents.Add(text);
        }
        Assert.Equal(KestrelFailureWebAppFactory.PartialContent, String.Concat(contents));
    }

    #endregion
}
