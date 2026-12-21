using System;
using System.Collections.Generic;
using System.ComponentModel;
using NewLife.AI.Clients.OpenAI;
using NewLife.AI.Models;
using NewLife.Serialization;
using Xunit;

namespace XUnitTest.Models;

/// <summary>ChatCompletionResponse 模型类单元测试</summary>
[DisplayName("ChatCompletionResponse 单元测试")]
public class ChatCompletionResponseTests
{
    #region JSON 反序列化
    [Fact]
    [DisplayName("JSON 反序列化—标准 OpenAI 响应")]
    public void JsonDeserialize_StandardResponse()
    {
        var json = """
        {
            "id": "chatcmpl-123",
            "object": "chat.completion",
            "created": 1700000000,
            "model": "gpt-4o",
            "choices": [
                {
                    "index": 0,
                    "message": {
                        "role": "assistant",
                        "content": "Hello!"
                    },
                    "finish_reason": "stop"
                }
            ],
            "usage": {
                "prompt_tokens": 10,
                "completion_tokens": 5,
                "total_tokens": 15
            }
        }
        """;

        var result = json.ToJsonEntity<ChatCompletionResponse>(OpenAIChatClient.DefaultJsonOptions);

        Assert.NotNull(result);
        Assert.Equal("chatcmpl-123", result!.Id);
        Assert.Equal("chat.completion", result.Object);
        Assert.Equal(1700000000, result.Created);
        Assert.Equal("gpt-4o", result.Model);
        Assert.NotNull(result.Choices);
        Assert.Single(result.Choices!);
        Assert.Equal("assistant", result.Choices![0].Message?.Role);
        Assert.Equal("Hello!", result.Choices[0].Message?.Content?.ToString());
        Assert.Equal("stop", result.Choices[0].FinishReason);
        Assert.NotNull(result.Usage);
        Assert.Equal(10, result.Usage!.PromptTokens);
        Assert.Equal(5, result.Usage.CompletionTokens);
        Assert.Equal(15, result.Usage.TotalTokens);
    }

    [Fact]
    [DisplayName("JSON 反序列化—completion_tokens_details.reasoning_tokens 映射")]
    public void JsonDeserialize_Usage_ReasoningTokensMapped()
    {
        var json = """
        {
            "choices": [{ "message": { "role": "assistant", "content": "ok" } }],
            "usage": {
                "prompt_tokens": 10,
                "completion_tokens": 20,
                "total_tokens": 30,
                "completion_tokens_details": { "reasoning_tokens": 8 }
            }
        }
        """;

        var result = json.ToJsonEntity<ChatCompletionResponse>(OpenAIChatClient.DefaultJsonOptions)!;

        // Wire DTO 解析
        Assert.Equal(8, result.Usage!.CompletionTokensDetails!.ReasoningTokens);

        // 统一 UsageDetails 映射（UsageService 计费消费路径）
        var unified = result.ToChatResponse().Usage!;
        Assert.Equal(8, unified.ReasoningTokens);
        Assert.Equal(10, unified.InputTokens);
        Assert.Equal(20, unified.OutputTokens);
    }

    [Fact]
    [DisplayName("JSON 反序列化—DeepSeek prompt_cache_hit_tokens 回退映射")]
    public void JsonDeserialize_Usage_PromptCacheHitTokensFallback()
    {
        // 旧版 DeepSeek API/部分网关只返回 prompt_cache_hit_tokens，不返回 prompt_tokens_details
        var json = """
        {
            "choices": [{ "message": { "role": "assistant", "content": "ok" } }],
            "usage": {
                "prompt_tokens": 100,
                "completion_tokens": 20,
                "total_tokens": 120,
                "prompt_cache_hit_tokens": 64,
                "prompt_cache_miss_tokens": 36
            }
        }
        """;

        var result = json.ToJsonEntity<ChatCompletionResponse>(OpenAIChatClient.DefaultJsonOptions)!;

        Assert.Equal(64, result.Usage!.PromptCacheHitTokens);
        Assert.Equal(36, result.Usage.PromptCacheMissTokens);

        var unified = result.ToChatResponse().Usage!;
        Assert.Equal(64, unified.CachedInputTokens);
        Assert.Equal(100, unified.InputTokens);
    }

    [Fact]
    [DisplayName("JSON 反序列化—usage 顶层 cached_tokens 回退映射")]
    public void JsonDeserialize_Usage_TopLevelCachedTokensFallback()
    {
        // Kimi 等国内服务商在 usage 顶层直接返回 cached_tokens，没有 prompt_tokens_details
        var json = """
        {
            "choices": [{ "message": { "role": "assistant", "content": "ok" } }],
            "usage": {
                "prompt_tokens": 200,
                "completion_tokens": 20,
                "total_tokens": 220,
                "cached_tokens": 128
            }
        }
        """;

        var result = json.ToJsonEntity<ChatCompletionResponse>(OpenAIChatClient.DefaultJsonOptions)!;

        var unified = result.ToChatResponse().Usage!;
        Assert.Equal(128, unified.CachedInputTokens);
        Assert.Equal(200, unified.InputTokens);
    }

    [Fact]
    [DisplayName("Text—多模态数组内容提取 text 片段")]
    public void Text_MultimodalArray_ExtractsText()
    {
        var resp = new ChatCompletionResponse
        {
            Choices =
            [
                new CompletionChoice
                {
                    Message = new ChatMessage
                    {
                        Role = "assistant",
                        Content = new List<Object>
                        {
                            new Dictionary<String, Object> { ["type"] = "text", ["text"] = "你好，" },
                            new Dictionary<String, Object> { ["type"] = "image_url", ["image_url"] = new Dictionary<String, Object> { ["url"] = "https://x/1.png" } },
                            new Dictionary<String, Object> { ["type"] = "text", ["text"] = "世界" },
                        },
                    }
                }
            ]
        };

        Assert.Equal("你好，世界", resp.Text);
    }

    [Fact]
    [DisplayName("Text—空内容数组返回空字符串而非 NRE（A-52）")]
    public void Text_EmptyContentArray_ReturnsEmptyString()
    {
        // A-52：部分服务商在 tool_calls/content_filter 结束或思考-only 回合返回空 content 数组，
        // ChatResponse.Text 此前 list.FirstOrDefault() 返回 null 后落到 value.ToString() 抛 NRE
        var resp = new ChatResponse();
        resp.Add(new List<Object>());

        Assert.Equal(String.Empty, resp.Text);
    }

    [Fact]
    [DisplayName("JSON 反序列化—含工具调用")]
    public void JsonDeserialize_WithToolCalls()
    {
        var json = """
        {
            "id": "chatcmpl-456",
            "object": "chat.completion",
            "created": 1700000000,
            "model": "gpt-4o",
            "choices": [
                {
                    "index": 0,
                    "message": {
                        "role": "assistant",
                        "content": null,
                        "tool_calls": [
                            {
                                "id": "call_abc",
                                "type": "function",
                                "function": {
                                    "name": "get_weather",
                                    "arguments": "{\"city\":\"Beijing\"}"
                                }
                            }
                        ]
                    },
                    "finish_reason": "tool_calls"
                }
            ]
        }
        """;

        var result = json.ToJsonEntity<ChatCompletionResponse>(OpenAIChatClient.DefaultJsonOptions);

        Assert.NotNull(result);
        Assert.NotNull(result!.Choices);
        var msg = result.Choices![0].Message;
        Assert.NotNull(msg);
        Assert.NotNull(msg!.ToolCalls);
        Assert.Single(msg.ToolCalls!);
        Assert.Equal("call_abc", msg.ToolCalls![0].Id);
        Assert.Equal("get_weather", msg.ToolCalls[0].Function?.Name);
    }

    [Fact]
    [DisplayName("JSON 反序列化—含 reasoning_content")]
    public void JsonDeserialize_WithReasoningContent()
    {
        var json = """
        {
            "id": "chatcmpl-789",
            "object": "chat.completion",
            "created": 1700000000,
            "model": "qwq-plus",
            "choices": [
                {
                    "index": 0,
                    "message": {
                        "role": "assistant",
                        "content": "答案是42",
                        "reasoning_content": "让我分析一下..."
                    },
                    "finish_reason": "stop"
                }
            ]
        }
        """;

        var result = json.ToJsonEntity<ChatCompletionResponse>(OpenAIChatClient.DefaultJsonOptions);

        Assert.NotNull(result);
        var msg = result!.Choices![0].Message;
        Assert.NotNull(msg);
        Assert.Equal("答案是42", msg!.Content?.ToString());
        Assert.Equal("让我分析一下...", msg.ReasoningContent);
    }
    #endregion

    #region ToChatResponse
    [Fact]
    [DisplayName("ToChatResponse—基本字段映射")]
    public void ToChatResponse_BasicFields()
    {
        var ccr = new ChatCompletionResponse
        {
            Id = "chatcmpl-123",
            Object = "chat.completion",
            Created = 1700000000,
            Model = "gpt-4o",
            Choices =
            [
                new CompletionChoice
                {
                    Index = 0,
                    Message = new ChatMessage { Role = "assistant", Content = "Hi" },
                    FinishReason = "stop",
                }
            ],
            Usage = new CompletionUsage { PromptTokens = 10, CompletionTokens = 5, TotalTokens = 15 },
        };

        var result = ccr.ToChatResponse();

        Assert.Equal("chatcmpl-123", result.Id);
        Assert.Equal("chat.completion", result.Object);
        Assert.Equal("gpt-4o", result.Model);
        Assert.NotNull(result.Messages);
        Assert.Single(result.Messages!);
        Assert.Equal("Hi", result.Messages![0].Message?.Content?.ToString());
        Assert.Equal(FinishReason.Stop, result.Messages[0].FinishReason);
        Assert.NotNull(result.Usage);
        Assert.Equal(10, result.Usage!.InputTokens);
        Assert.Equal(5, result.Usage.OutputTokens);
        Assert.Equal(15, result.Usage.TotalTokens);
    }

    [Fact]
    [DisplayName("ToChatResponse—流式 chunk Delta 映射")]
    public void ToChatResponse_StreamChunk()
    {
        var ccr = new ChatCompletionResponse
        {
            Id = "chatcmpl-chunk",
            Object = "chat.completion.chunk",
            Model = "gpt-4o",
            Choices =
            [
                new CompletionChoice
                {
                    Index = 0,
                    Delta = new ChatMessage { Role = "assistant", Content = "He" },
                }
            ]
        };

        var result = ccr.ToChatResponse();

        Assert.Equal("chat.completion.chunk", result.Object);
        Assert.NotNull(result.Messages);
        Assert.NotNull(result.Messages![0].Delta);
        Assert.Equal("He", result.Messages[0].Delta!.Content?.ToString());
    }
    #endregion

    #region From / FromChunk
    [Fact]
    [DisplayName("From—从 ChatResponse 反向转换")]
    public void From_ReverseConversion()
    {
        var response = new ChatResponse
        {
            Id = "resp-1",
            Object = "chat.completion",
            Model = "gpt-4o",
        };
        response.Add("Hello world", null, FinishReason.Stop);
        response.Usage = new UsageDetails { InputTokens = 10, OutputTokens = 5, TotalTokens = 15 };

        var result = ChatCompletionResponse.From(response);

        Assert.Equal("resp-1", result.Id);
        Assert.Equal("gpt-4o", result.Model);
        Assert.NotNull(result.Choices);
        Assert.Single(result.Choices!);
        Assert.NotNull(result.Usage);
        Assert.Equal(10, result.Usage!.PromptTokens);
        Assert.Equal(5, result.Usage.CompletionTokens);
    }

    [Fact]
    [DisplayName("FromChunk—流式块反向转换")]
    public void FromChunk_StreamConversion()
    {
        var chunk = new ChatResponse
        {
            Id = "chunk-1",
            Object = "chat.completion.chunk",
            Model = "gpt-4o",
            Messages =
            [
                new ChatChoice { Index = 0, Delta = new ChatMessage { Role = "assistant", Content = "He" } }
            ],
        };

        var result = ChatCompletionResponse.FromChunk(chunk);

        Assert.Equal("chat.completion.chunk", result.Object);
        Assert.NotNull(result.Choices);
        Assert.NotNull(result.Choices![0].Delta);
        Assert.Null(result.Choices[0].Message);
    }

    [Fact]
    [DisplayName("From—created 输出 Unix 秒（非毫秒），id 缺失时自动生成")]
    public void From_CreatedInSeconds_AndGeneratedId()
    {
        var response = new ChatResponse
        {
            Model = "gpt-4o",
            Created = DateTimeOffset.FromUnixTimeSeconds(1700000000),
        };
        response.Add("hi", null, FinishReason.Stop);

        var result = ChatCompletionResponse.From(response);

        Assert.Equal(1700000000, result.Created);
        Assert.StartsWith("chatcmpl-", result.Id);
    }

    [Fact]
    [DisplayName("From—内部 Created 未赋值时用当前时间兜底，不输出 0")]
    public void From_DefaultCreated_FallsBackToNow()
    {
        var response = new ChatResponse { Id = "resp-default", Model = "gpt-4o" };
        response.Add("hi", null, FinishReason.Stop);

        var result = ChatCompletionResponse.From(response);

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        Assert.InRange(result.Created, now - 60, now + 60);
    }

    [Fact]
    [DisplayName("FromChunk—created 输出 Unix 秒，id 缺失时自动生成")]
    public void FromChunk_CreatedInSeconds_AndGeneratedId()
    {
        var chunk = new ChatResponse
        {
            Object = "chat.completion.chunk",
            Model = "gpt-4o",
            Created = DateTimeOffset.FromUnixTimeSeconds(1700000000),
            Messages =
            [
                new ChatChoice { Index = 0, Delta = new ChatMessage { Role = "assistant", Content = "He" } }
            ],
        };

        var result = ChatCompletionResponse.FromChunk(chunk);

        Assert.Equal(1700000000, result.Created);
        Assert.StartsWith("chatcmpl-", result.Id);
    }

    [Fact]
    [DisplayName("From—保留标题、指纹、服务等级与工具事件")]
    public void From_PreservesMetadataAndServerToolEvent()
    {
        var serverEvent = new Dictionary<String, Object> { ["type"] = "call_started" };
        var response = new ChatResponse
        {
            Id = "resp-meta",
            Object = "chat.completion",
            Model = "deepseek-chat",
            Title = "会话标题",
            SystemFingerprint = "fp-1",
            ServiceTier = "default",
        };
        response.Add("hi", finishReason: FinishReason.Stop).ServerToolEvent = serverEvent;

        var result = ChatCompletionResponse.From(response);
        var roundTrip = result.ToChatResponse();

        Assert.Equal("会话标题", result.Title);
        Assert.Equal("fp-1", result.SystemFingerprint);
        Assert.Equal("default", result.ServiceTier);
        Assert.Same(serverEvent, result.Choices![0].ServerToolEvent);
        Assert.Equal("会话标题", roundTrip.Title);
        Assert.Equal("fp-1", roundTrip.SystemFingerprint);
        Assert.Equal("default", roundTrip.ServiceTier);
        Assert.Same(serverEvent, roundTrip.Messages![0].ServerToolEvent);
    }

    [Fact]
    [DisplayName("FromChunk—保留标题、指纹、服务等级与工具事件")]
    public void FromChunk_PreservesMetadataAndServerToolEvent()
    {
        var serverEvent = new Dictionary<String, Object> { ["type"] = "call_completed" };
        var chunk = new ChatResponse
        {
            Id = "chunk-meta",
            Object = "chat.completion.chunk",
            Model = "deepseek-chat",
            Title = "流式标题",
            SystemFingerprint = "fp-2",
            ServiceTier = "default",
        };
        chunk.AddDelta("hi", finishReason: FinishReason.Stop).ServerToolEvent = serverEvent;

        var result = ChatCompletionResponse.FromChunk(chunk);
        var roundTrip = result.ToChatResponse();

        Assert.Equal("流式标题", result.Title);
        Assert.Equal("fp-2", result.SystemFingerprint);
        Assert.Equal("default", result.ServiceTier);
        Assert.Same(serverEvent, result.Choices![0].ServerToolEvent);
        Assert.Equal("流式标题", roundTrip.Title);
        Assert.Equal("fp-2", roundTrip.SystemFingerprint);
        Assert.Equal("default", roundTrip.ServiceTier);
        Assert.Same(serverEvent, roundTrip.Messages![0].ServerToolEvent);
    }
    #endregion
}
