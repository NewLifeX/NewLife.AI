#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using NewLife.AI.Clients.Bedrock;
using NewLife.AI.Clients.Gemini;
using NewLife.AI.Clients.OpenAI;
using NewLife.AI.Models;
using Xunit;

namespace XUnitTest.Clients;

/// <summary>跨协议请求映射测试：类型化系统提示词与 Bedrock toolChoice。</summary>
public class CrossProtocolRequestMappingTests
{
    private static ChatRequest CreateSystemContentsRequest()
        => new()
        {
            Model = "test-model",
            Messages =
            [
                new ChatMessage
                {
                    Role = "system",
                    Contents = [new TextContent("你是助手"), new TextContent("必须遵守安全规则")],
                },
                new ChatMessage { Role = "user", Content = "你好" },
            ],
        };

    private static ChatRequest CreateToolRequest()
        => new()
        {
            Model = "test-model",
            Messages = [new ChatMessage { Role = "user", Content = "查北京天气" }],
            Tools =
            [
                new ChatTool
                {
                    Type = "function",
                    Function = new FunctionDefinition { Name = "get_weather", Description = "天气" },
                },
            ],
        };

    [Fact]
    [DisplayName("Gemini_Contents-only系统消息_转为systemInstruction")]
    public void Gemini_SystemContentsOnly_MapsToSystemInstruction()
    {
        var request = GeminiRequest.FromChatRequest(CreateSystemContentsRequest());

        Assert.Equal("你是助手\n必须遵守安全规则", Assert.Single(request.SystemInstruction!.Parts!).Text);
        Assert.Equal("user", Assert.Single(request.Contents!).Role);
        Assert.DoesNotContain(request.Contents!, c => c.Role == "system");
    }

    [Fact]
    [DisplayName("Bedrock_Contents-only系统消息_转为System")]
    public void Bedrock_SystemContentsOnly_MapsToSystem()
    {
        var request = BedrockRequest.FromChatRequest(CreateSystemContentsRequest());

        Assert.Equal("你是助手\n必须遵守安全规则", Assert.Single(request.System!).Text);
        Assert.Equal("user", Assert.Single(request.Messages!).Role);
    }

    [Fact]
    [DisplayName("OpenAIResponses_Contents-only系统消息_转为Instructions")]
    public void OpenAIResponses_SystemContentsOnly_MapsToInstructions()
    {
        var request = OpenAIResponsesRequest.FromChatRequest(CreateSystemContentsRequest());

        Assert.Equal("你是助手\n必须遵守安全规则", request.Instructions);
    }

    [Theory]
    [DisplayName("Bedrock_ToolChoice字符串_映射auto/any")]
    [InlineData("auto", "auto")]
    [InlineData("required", "any")]
    public void Bedrock_ToolChoiceString_MapsToolChoice(String toolChoice, String expectedKey)
    {
        var chat = CreateToolRequest();
        chat.ToolChoice = toolChoice;

        var request = BedrockRequest.FromChatRequest(chat);

        Assert.NotNull(request.ToolConfig);
        Assert.Single(request.ToolConfig!.Tools!);
        var choice = Assert.IsAssignableFrom<IDictionary<String, Object>>(request.ToolConfig.ToolChoice);
        Assert.True(choice.ContainsKey(expectedKey), $"toolChoice 应包含 {expectedKey}");
    }

    [Fact]
    [DisplayName("Bedrock_ToolChoice指定函数_映射tool.name")]
    public void Bedrock_ToolChoiceFunction_MapsToolName()
    {
        var chat = CreateToolRequest();
        chat.ToolChoice = new Dictionary<String, Object?>
        {
            ["type"] = "function",
            ["function"] = new Dictionary<String, Object?> { ["name"] = "get_weather" },
        };

        var request = BedrockRequest.FromChatRequest(chat);

        var choice = Assert.IsAssignableFrom<IDictionary<String, Object>>(request.ToolConfig!.ToolChoice);
        var tool = Assert.IsAssignableFrom<IDictionary<String, Object>>(choice["tool"]);
        Assert.Equal("get_weather", tool["name"]);
    }

    [Fact]
    [DisplayName("Bedrock_ToolChoice为none_不发送工具表")]
    public void Bedrock_ToolChoiceNone_OmitsToolConfig()
    {
        var chat = CreateToolRequest();
        chat.ToolChoice = "none";

        var request = BedrockRequest.FromChatRequest(chat);

        Assert.Null(request.ToolConfig);
    }
}
