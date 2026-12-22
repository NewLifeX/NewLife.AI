using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using NewLife.AI.Clients.Anthropic;
using NewLife.AI.Clients.Bedrock;
using NewLife.AI.Clients.DashScope;
using NewLife.AI.Clients.Gemini;
using NewLife.AI.Clients.OpenAI;
using NewLife.AI.Models;
using Xunit;

namespace XUnitTest.Clients;

/// <summary>多模态内容构建测试。覆盖 DashScope 原生与 OpenAI 兼容两种协议下文本/图片/音频内容块的转换</summary>
public class MultimodalContentBuildTests
{
    private static JsonNode? Serialize(Object? content)
    {
        var json = JsonSerializer.Serialize(content);
        return JsonNode.Parse(json);
    }

    #region DashScope 原生
    [Fact]
    [DisplayName("DashScope—纯文本非多模态模型直接返回字符串")]
    public void DashScope_TextOnly_NonMultimodal_ReturnsString()
    {
        var content = DashScopeRequest.BuildContent([new TextContent("你好")], false);

        Assert.Equal("你好", content);
    }

    [Fact]
    [DisplayName("DashScope—多模态文本使用 text 字段而非 type/text")]
    public void DashScope_TextOnly_Multimodal_UsesTextField()
    {
        var node = Serialize(DashScopeRequest.BuildContent([new TextContent("看图")], true));

        Assert.NotNull(node);
        var first = node!.AsArray()[0]!;
        Assert.Equal("看图", first["text"]?.GetValue<String>());
        Assert.Null(first["type"]);
    }

    [Fact]
    [DisplayName("DashScope—图片二进制转为 base64 data URI")]
    public void DashScope_ImageData_UsesDataUri()
    {
        var image = new ImageContent { Data = [1, 2, 3], MediaType = "image/png" };

        var node = Serialize(DashScopeRequest.BuildContent([new TextContent("描述"), image], true));

        Assert.NotNull(node);
        var arr = node!.AsArray();
        Assert.Equal(2, arr.Count);
        var url = arr[1]!["image"]?.GetValue<String>();
        Assert.Equal("data:image/png;base64," + Convert.ToBase64String([1, 2, 3]), url);
    }

    [Fact]
    [DisplayName("DashScope—图片 URL 原样透传")]
    public void DashScope_ImageUri_PassedThrough()
    {
        var image = new ImageContent { Uri = "https://example.com/a.jpg" };

        var node = Serialize(DashScopeRequest.BuildContent([image], false));

        var first = node!.AsArray()[0]!;
        Assert.Equal("image_url", first["type"]?.GetValue<String>());
        Assert.Equal("https://example.com/a.jpg", first["image_url"]?["url"]?.GetValue<String>());
    }

    [Fact]
    [DisplayName("DashScope—音频 URL 转换为 audio 字段")]
    public void DashScope_AudioUri_UsesAudioField()
    {
        var audio = new AudioContent { Uri = "https://example.com/a.mp3", MediaType = "audio/mpeg" };

        var node = Serialize(DashScopeRequest.BuildContent([new TextContent("听"), audio], true));

        var arr = node!.AsArray();
        Assert.Equal(2, arr.Count);
        Assert.Equal("https://example.com/a.mp3", arr[1]!["audio"]?.GetValue<String>());
    }
    #endregion

    #region OpenAI 兼容
    [Fact]
    [DisplayName("OpenAI—图片二进制转为 image_url data URI")]
    public void OpenAI_ImageData_UsesImageUrl()
    {
        var image = new ImageContent { Data = [4, 5], MediaType = "image/jpeg", Detail = "high" };

        var node = Serialize(ChatCompletionRequest.BuildContent([image]));

        var first = node!.AsArray()[0]!;
        Assert.Equal("image_url", first["type"]?.GetValue<String>());
        Assert.Equal("data:image/jpeg;base64," + Convert.ToBase64String([4, 5]), first["image_url"]?["url"]?.GetValue<String>());
        Assert.Equal("high", first["image_url"]?["detail"]?.GetValue<String>());
    }

    [Fact]
    [DisplayName("OpenAI—音频二进制转换为 input_audio，format 取媒体子类型")]
    public void OpenAI_AudioData_UsesInputAudio()
    {
        var audio = new AudioContent { Data = [7, 8, 9], MediaType = "audio/wav" };

        var node = Serialize(ChatCompletionRequest.BuildContent([new TextContent("听一下"), audio]));

        var arr = node!.AsArray();
        Assert.Equal(2, arr.Count);
        var inputAudio = arr[1]!["input_audio"];
        Assert.Equal("input_audio", arr[1]!["type"]?.GetValue<String>());
        Assert.Equal(Convert.ToBase64String([7, 8, 9]), inputAudio?["data"]?.GetValue<String>());
        Assert.Equal("wav", inputAudio?["format"]?.GetValue<String>());
    }

    [Fact]
    [DisplayName("OpenAI—文本缓存标记输出 cache_control")]
    public void OpenAI_TextCacheControl_EmitsMarker()
    {
        var text = new TextContent("长文档") { CacheControl = "ephemeral" };

        var node = Serialize(ChatCompletionRequest.BuildContent([text, new TextContent("问题")]));

        var first = node!.AsArray()[0]!;
        Assert.Equal("text", first["type"]?.GetValue<String>());
        Assert.Equal("ephemeral", first["cache_control"]?["type"]?.GetValue<String>());
    }
    #endregion

    #region Data URI MIME
    [Fact]
    [DisplayName("Anthropic—PNG data URI 保留声明的媒体类型")]
    public void Anthropic_ImageDataUri_PreservesDeclaredMimeType()
    {
        var b64 = Convert.ToBase64String([1, 2, 3]);
        var chat = new ChatRequest
        {
            Model = "claude-sonnet-4-6",
            Messages =
            [
                new ChatMessage
                {
                    Role = "user",
                    Contents = [new ImageContent { Uri = $"data:image/png;base64,{b64}" }],
                },
            ],
        };

        var request = AnthropicRequest.FromChatRequest(chat);

        var blocks = Assert.IsAssignableFrom<IList<Object>>(request.Messages[0].Content);
        var block = Assert.IsType<Dictionary<String, Object>>(blocks[0]);
        var source = Assert.IsType<Dictionary<String, Object>>(block["source"]);
        Assert.Equal("image/png", source["media_type"]);
        Assert.Equal(b64, source["data"]);
    }

    [Fact]
    [DisplayName("Gemini—PNG data URI 保留声明的 MIME 类型")]
    public void Gemini_ImageDataUri_PreservesDeclaredMimeType()
    {
        var b64 = Convert.ToBase64String([1, 2, 3]);
        var chat = new ChatRequest
        {
            Model = "gemini-4-argon",
            Messages =
            [
                new ChatMessage
                {
                    Role = "user",
                    Contents = [new ImageContent { Uri = $"data:image/png;base64,{b64}" }],
                },
            ],
        };

        var request = GeminiRequest.FromChatRequest(chat);

        var inline = Assert.Single(Assert.Single(request.Contents!).Parts!).InlineData!;
        Assert.Equal("image/png", inline.MimeType);
        Assert.Equal(b64, inline.Data);
    }

    [Fact]
    [DisplayName("Bedrock—JPEG data URI 保留声明的图片格式")]
    public void Bedrock_ImageDataUri_PreservesDeclaredFormat()
    {
        var b64 = Convert.ToBase64String([4, 5, 6]);
        var chat = new ChatRequest
        {
            Model = "anthropic.claude-sonnet-4-20250514-v1:0",
            Messages =
            [
                new ChatMessage
                {
                    Role = "user",
                    Contents = [new ImageContent { Uri = $"data:image/jpeg;base64,{b64}" }],
                },
            ],
        };

        var request = BedrockRequest.FromChatRequest(chat);

        var image = Assert.Single(request.Messages[0].Content!).Image!;
        Assert.Equal("jpeg", image.Format);
        Assert.Equal(b64, image.Source!.Bytes);
    }
    #endregion
}
