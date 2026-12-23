#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text.Json;
using NewLife.AI.Clients.Anthropic;
using NewLife.AI.Clients.OpenAI;
using NewLife.AI.Models;
using NewLife.ChatAI.Services;
using Xunit;

namespace XUnitTest.Gateway;

/// <summary>网关流式终态契约测试。覆盖五协议成功封口、正文后 error、终态后晚到事件与无 done EOF。</summary>
public class GatewayStreamTerminationTests
{
    private static ChatStreamEvent Content(String value = "正文") => ChatStreamEvent.ContentDelta(value);

    private static ChatStreamEvent Error(String message = "上游中断", String code = "STREAM_ERROR") =>
        ChatStreamEvent.ErrorEvent(code, message);

    private static JsonDocument ParseDataFrame(String frame)
    {
        Assert.StartsWith("data: ", frame);
        Assert.EndsWith("\n\n", frame);
        return JsonDocument.Parse(frame[6..].TrimEnd('\n'));
    }

    private static List<String> EventNames(IEnumerable<String> frames) =>
        frames.Select(frame => frame.Split('\n')[0].Trim()).ToList();

    [Fact]
    [DisplayName("Responses流式_error在正文后即失败终态且只发一次")]
    public void Responses_ErrorAfterContent_IsTerminal()
    {
        var encoder = new OpenAIResponsesStreamEncoder("resp_1", "gpt-5");
        var frames = new List<String>();
        frames.AddRange(encoder.Start());
        frames.AddRange(encoder.OnEvent(Content()));

        var errorFrames = encoder.OnEvent(Error());
        Assert.Single(errorFrames);
        Assert.StartsWith("event: error\n", errorFrames[0]);
        frames.AddRange(errorFrames);
        var countAfterError = frames.Count;

        Assert.Empty(encoder.OnEvent(Error("第二次错误")));
        Assert.Empty(encoder.OnEvent(ChatStreamEvent.MessageDone(finishReason: "stop")));
        Assert.Empty(encoder.OnEvent(Content("晚到正文")));
        Assert.Empty(encoder.Complete());
        Assert.Equal(countAfterError, frames.Count);

        Assert.DoesNotContain("response.completed", String.Join("\n", frames));
        Assert.DoesNotContain("response.incomplete", String.Join("\n", frames));
        Assert.DoesNotContain("output_text.done", String.Join("\n", frames));
        Assert.Single(frames, frame => frame.StartsWith("event: error\n"));
    }

    [Fact]
    [DisplayName("Responses流式_成功message_done只完成一次且晚到error被忽略")]
    public void Responses_MessageDone_IsSingleTerminal()
    {
        var encoder = new OpenAIResponsesStreamEncoder("resp_1", "gpt-5");
        var frames = new List<String>();
        frames.AddRange(encoder.Start());
        frames.AddRange(encoder.OnEvent(Content()));
        Assert.DoesNotContain("response.completed", String.Join("\n", frames));

        frames.AddRange(encoder.OnEvent(ChatStreamEvent.MessageDone(finishReason: "stop")));
        var countAtDone = frames.Count;
        Assert.Empty(encoder.OnEvent(Error("终态后的错误")));
        Assert.Empty(encoder.OnEvent(ChatStreamEvent.MessageDone(finishReason: "stop")));
        Assert.Empty(encoder.Complete());
        Assert.Equal(countAtDone, frames.Count);

        Assert.Single(frames, frame => frame.StartsWith("event: response.completed\n"));
        Assert.DoesNotContain(frames, frame => frame.StartsWith("event: error\n"));
    }

    [Fact]
    [DisplayName("Anthropic流式_error在正文后只发error且不补正常收尾")]
    public void Anthropic_ErrorAfterContent_IsTerminal()
    {
        var encoder = new AnthropicStreamEncoder("msg_1", "claude");
        var frames = new List<String>();
        frames.AddRange(encoder.Start());
        frames.AddRange(encoder.OnEvent(Content()));

        var errorFrames = encoder.OnEvent(Error());
        Assert.Single(errorFrames);
        Assert.StartsWith("event: error\n", errorFrames[0]);
        frames.AddRange(errorFrames);
        var countAfterError = frames.Count;

        Assert.Empty(encoder.OnEvent(Error("第二次错误")));
        Assert.Empty(encoder.OnEvent(ChatStreamEvent.MessageDone(finishReason: "stop")));
        Assert.Empty(encoder.OnEvent(Content("晚到正文")));
        Assert.Empty(encoder.Complete("stop"));
        Assert.Equal(countAfterError, frames.Count);

        var names = EventNames(frames);
        Assert.DoesNotContain("content_block_stop", names);
        Assert.DoesNotContain("message_delta", names);
        Assert.DoesNotContain("message_stop", names);
        Assert.Single(names, name => name == "event: error");
    }

    [Fact]
    [DisplayName("Anthropic 流式成功封口—message_delta 补回 input_tokens 且扣除缓存")]
    public void Anthropic_Complete_ReportsInputTokens()
    {
        var encoder = new AnthropicStreamEncoder("msg_1", "claude");
        var frames = new List<String>();
        frames.AddRange(encoder.Start());
        frames.AddRange(encoder.OnEvent(Content()));
        frames.AddRange(encoder.OnEvent(ChatStreamEvent.MessageDone(
            usage: new UsageDetails { InputTokens = 100, OutputTokens = 20, CachedInputTokens = 30, CacheCreationTokens = 10 },
            finishReason: "stop")));

        var frame = frames.Single(e => e.StartsWith("event: message_delta\n", StringComparison.Ordinal));
        var json = frame[(frame.IndexOf("\ndata: ", StringComparison.Ordinal) + 7)..].Trim();
        using var doc = JsonDocument.Parse(json);
        var usage = doc.RootElement.GetProperty("usage");
        Assert.Equal(60, usage.GetProperty("input_tokens").GetInt32());
        Assert.Equal(20, usage.GetProperty("output_tokens").GetInt32());
        Assert.Equal(30, usage.GetProperty("cache_read_input_tokens").GetInt32());
        Assert.Equal(10, usage.GetProperty("cache_creation_input_tokens").GetInt32());
    }

    [Fact]
    [DisplayName("Anthropic流式_成功message_done只封口一次且晚到error被忽略")]
    public void Anthropic_MessageDone_IsSingleTerminal()
    {
        var encoder = new AnthropicStreamEncoder("msg_1", "claude");
        var frames = new List<String>();
        frames.AddRange(encoder.Start());
        frames.AddRange(encoder.OnEvent(Content()));
        frames.AddRange(encoder.OnEvent(ChatStreamEvent.MessageDone(finishReason: "tool_calls")));
        var countAtDone = frames.Count;

        Assert.Empty(encoder.OnEvent(Error("终态后的错误")));
        Assert.Empty(encoder.OnEvent(Content("晚到正文")));
        Assert.Empty(encoder.OnEvent(ChatStreamEvent.MessageDone(finishReason: "stop")));
        Assert.Empty(encoder.Complete("stop"));
        Assert.Equal(countAtDone, frames.Count);

        var names = EventNames(frames);
        Assert.Equal(1, names.Count(name => name == "event: message_stop"));
        Assert.Contains(frames, frame => frame.StartsWith("event: message_delta\n") && frame.Contains("\"stop_reason\":\"tool_use\""));
        Assert.DoesNotContain(names, name => name == "event: error");
    }

    [Fact]
    [DisplayName("OpenAI错误帧_是单条OpenAI风格error data帧")]
    public void GatewayService_OpenAIError_IsSingleDataFrame()
    {
        var frame = GatewayService.FormatStreamError(GatewayProtocol.OpenAI, "STREAM_ERROR", "上游中断");
        Assert.NotNull(frame);
        using var doc = ParseDataFrame(frame!);
        var root = doc.RootElement;

        Assert.Equal("上游中断", root.GetProperty("message").GetString());
        var error = root.GetProperty("error");
        Assert.Equal("STREAM_ERROR", error.GetProperty("code").GetString());
        Assert.Equal("api_error", error.GetProperty("type").GetString());
        Assert.Equal("上游中断", error.GetProperty("message").GetString());
    }

    [Fact]
    [DisplayName("Gemini错误帧_是单条Gemini风格error data帧")]
    public void GatewayService_GeminiError_IsSingleDataFrame()
    {
        var frame = GatewayService.FormatStreamError(GatewayProtocol.Gemini, "STREAM_ERROR", "上游中断");
        Assert.NotNull(frame);
        using var doc = ParseDataFrame(frame!);
        var root = doc.RootElement;

        var error = root.GetProperty("error");
        Assert.Equal(500, error.GetProperty("code").GetInt32());
        Assert.Equal("INTERNAL", error.GetProperty("status").GetString());
        Assert.Equal("上游中断", error.GetProperty("message").GetString());
    }

    [Theory]
    [InlineData(GatewayProtocol.Ollama)]
    [InlineData(GatewayProtocol.OllamaGenerate)]
    [DisplayName("Ollama错误帧_是单行NDJSON error")]
    public void GatewayService_OllamaError_IsSingleErrorLine(GatewayProtocol protocol)
    {
        var frame = GatewayService.FormatStreamError(protocol, "STREAM_ERROR", "上游中断");
        Assert.NotNull(frame);
        Assert.EndsWith("\n", frame);
        Assert.DoesNotContain("data:", frame);
        Assert.Equal(1, frame.Count(ch => ch == '\n'));

        using var doc = JsonDocument.Parse(frame!.TrimEnd('\n'));
        Assert.Single(doc.RootElement.EnumerateObject());
        Assert.Equal("上游中断", doc.RootElement.GetProperty("error").GetString());
    }

    [Theory]
    [InlineData(GatewayProtocol.OpenAIResponses)]
    [InlineData(GatewayProtocol.Anthropic)]
    [DisplayName("Responses与Anthropic错误帧由专用编码器负责")]
    public void GatewayService_EncoderProtocolsReturnNoGenericErrorFrame(GatewayProtocol protocol)
    {
        Assert.Null(GatewayService.FormatStreamError(protocol, "STREAM_ERROR", "上游中断"));
    }

    [Fact]
    [DisplayName("Gemini流式_普通内容不输出finishReason且显式结束仍映射")]
    public void Gemini_ContentHasNoFinishReason_ExplicitFinishStillMaps()
    {
        var contentChunk = GatewayService.ConvertEventToChunk(Content(), "gemini-test");
        Assert.NotNull(contentChunk);
        var contentFrame = Assert.Single(GatewayService.FormatStreamEvents(contentChunk!, GatewayProtocol.Gemini));
        using (var doc = ParseDataFrame(contentFrame))
        {
            Assert.False(doc.RootElement.GetProperty("candidates")[0].TryGetProperty("finishReason", out _));
        }

        var doneChunk = GatewayService.ConvertEventToChunk(ChatStreamEvent.MessageDone(finishReason: "length"), "gemini-test");
        Assert.NotNull(doneChunk);
        var doneFrame = Assert.Single(GatewayService.FormatStreamEvents(doneChunk!, GatewayProtocol.Gemini));
        using (var doc = ParseDataFrame(doneFrame))
        {
            Assert.Equal("MAX_TOKENS", doc.RootElement.GetProperty("candidates")[0].GetProperty("finishReason").GetString());
        }
    }

    [Theory]
    [InlineData(FinishReason.Stop, "stop")]
    [InlineData(FinishReason.Length, "length")]
    [InlineData(FinishReason.ContentFilter, "content_filter")]
    [InlineData(FinishReason.ToolCalls, "tool_calls")]
    [DisplayName("Ollama流式_done_reason保留截断和内容过滤原因")]
    public void Ollama_DoneReason_MapsFinishReason(FinishReason finishReason, String expected)
    {
        var chunk = new ChatResponse
        {
            Model = "qwen-test",
            Object = "chat.completion.chunk",
            Created = DateTimeOffset.UtcNow,
        };
        chunk.AddDelta(null, finishReason: finishReason);

        var frame = Assert.Single(GatewayService.FormatStreamEvents(chunk, GatewayProtocol.Ollama));
        using var doc = JsonDocument.Parse(frame.TrimEnd('\n'));
        Assert.True(doc.RootElement.GetProperty("done").GetBoolean());
        Assert.Equal(expected, doc.RootElement.GetProperty("done_reason").GetString());
    }

    [Theory]
    [InlineData(GatewayProtocol.OpenAI)]
    [InlineData(GatewayProtocol.OpenAIResponses)]
    [InlineData(GatewayProtocol.Anthropic)]
    [InlineData(GatewayProtocol.Gemini)]
    [InlineData(GatewayProtocol.Ollama)]
    [DisplayName("流终态状态_成功done只确认一次且终态后事件全部忽略")]
    public void StreamState_MessageDone_IsSingleSuccessTerminal(GatewayProtocol protocol)
    {
        _ = protocol;
        var state = new GatewayStreamState();
        Assert.True(state.TryAccept(Content()));
        Assert.False(state.IsTerminal);

        Assert.True(state.TryAccept(ChatStreamEvent.MessageDone(finishReason: "stop")));
        Assert.True(state.IsTerminal);
        Assert.True(state.Completed);
        Assert.False(state.Failed);
        Assert.True(state.ShouldCompleteSuccess);

        Assert.False(state.TryAccept(Error("终态后的错误")));
        Assert.False(state.TryAccept(ChatStreamEvent.MessageDone(finishReason: "stop")));
        Assert.False(state.TryAccept(Content("晚到正文")));
        Assert.True(state.ShouldCompleteSuccess);
        Assert.False(state.Failed);
    }

    [Theory]
    [InlineData(GatewayProtocol.OpenAI)]
    [InlineData(GatewayProtocol.OpenAIResponses)]
    [InlineData(GatewayProtocol.Anthropic)]
    [InlineData(GatewayProtocol.Gemini)]
    [InlineData(GatewayProtocol.Ollama)]
    [DisplayName("流终态状态_正文后error即失败终态且不允许成功收尾")]
    public void StreamState_ErrorAfterContent_BlocksSuccess(GatewayProtocol protocol)
    {
        _ = protocol;
        var state = new GatewayStreamState();
        Assert.True(state.TryAccept(Content()));
        Assert.True(state.TryAccept(Error()));
        Assert.True(state.IsTerminal);
        Assert.False(state.Completed);
        Assert.True(state.Failed);
        Assert.False(state.ShouldCompleteSuccess);

        Assert.False(state.TryAccept(ChatStreamEvent.MessageDone(finishReason: "stop")));
        Assert.False(state.TryAccept(Error("第二次错误")));
        Assert.False(state.TryAccept(Content("晚到正文")));
        Assert.False(state.ShouldCompleteSuccess);
        Assert.True(state.Failed);
    }

    [Theory]
    [InlineData(GatewayProtocol.OpenAI)]
    [InlineData(GatewayProtocol.OpenAIResponses)]
    [InlineData(GatewayProtocol.Anthropic)]
    [InlineData(GatewayProtocol.Gemini)]
    [InlineData(GatewayProtocol.Ollama)]
    [DisplayName("流终态状态_没有message_done的EOF不得成功收尾")]
    public void StreamState_NoDoneEof_DoesNotAllowSuccess(GatewayProtocol protocol)
    {
        _ = protocol;
        var state = new GatewayStreamState();
        Assert.True(state.TryAccept(Content()));
        // 枚举器在内容和 EOF 之间没有 message_done；模拟取消导致核心静默 break。
        Assert.False(state.IsTerminal);
        Assert.False(state.Completed);
        Assert.False(state.Failed);
        Assert.False(state.ShouldCompleteSuccess);
    }
}
