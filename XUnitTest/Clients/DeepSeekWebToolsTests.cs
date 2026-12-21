#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Net.Http;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Clients.OpenAI;
using NewLife.AI.Models;
using Xunit;
using XUnitTest.Helpers;

namespace XUnitTest.Clients;

/// <summary>DeepSeek 服务端联网工具测试。验证请求声明、参数裁剪、响应解析与多轮 signature 回传</summary>
public class DeepSeekWebToolsTests
{
    private static DeepSeekChatClient CreateClient(StubHttpMessageHandler handler)
    {
        var client = new DeepSeekChatClient(new AiClientOptions
        {
            Endpoint = "https://stub.local",
            ApiKey = "test-key",
            Model = "deepseek-flash",
        });
        client.HttpClient = new HttpClient(handler);
        return client;
    }

    private const String ResponseJson = """
        {
          "id": "chatcmpl-1",
          "object": "chat.completion",
          "created": 1700000000,
          "model": "deepseek-flash",
          "choices": [
            {
              "index": 0,
              "message": {
                "role": "assistant",
                "content": "DeepSeek 已联网。",
                "server_tool_calls": [
                  {
                    "index": 0,
                    "reasoning_content": "",
                    "calls": [
                      {
                        "index": 0,
                        "id": "srvtoolu_1",
                        "type": "deepseek_web_search",
                        "kind": "search",
                        "action": { "type": "search", "queries": ["DeepSeek V4"] },
                        "status": "completed",
                        "sources": [
                          { "type": "url", "url": "https://example.com/news", "title": "Example News" }
                        ]
                      }
                    ]
                  }
                ],
                "annotations": [
                  {
                    "type": "url_citation",
                    "url_citation": {
                      "url": "https://example.com/news",
                      "title": "Example News",
                      "start_index": 0,
                      "end_index": 6
                    }
                  }
                ]
              },
              "finish_reason": "stop"
            }
          ],
          "usage": { "prompt_tokens": 10, "completion_tokens": 5, "total_tokens": 15 }
        }
        """;

    [Fact]
    [DisplayName("DeepSeek联网工具_声明两个服务端工具_并移除被忽略的采样参数")]
    public async Task EnableWebSearch_InjectsServerTools_RemovesIgnoredParameters()
    {
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Json(ResponseJson));
        using var client = CreateClient(handler);

        var request = new ChatRequest
        {
            Model = "deepseek-flash",
            EnableWebSearch = true,
            Temperature = 0.7,
            TopP = 0.9,
            Seed = 42,
            ParallelToolCalls = true,
            Messages = [new ChatMessage { Role = "user", Content = "hello" }],
        };

        var response = await client.GetResponseAsync(request);

        var body = handler.LastRequestBody!;
        Assert.Contains("\"deepseek_web_search\"", body);
        Assert.Contains("\"deepseek_read_url\"", body);
        Assert.DoesNotContain("\"temperature\"", body);
        Assert.DoesNotContain("\"top_p\"", body);
        Assert.DoesNotContain("\"seed\"", body);
        Assert.DoesNotContain("\"parallel_tool_calls\"", body);

        var message = response.Messages![0].Message!;
        Assert.Equal("DeepSeek 已联网。", message.Content);
        Assert.NotNull(message.ServerToolCalls);
        Assert.Single(message.Annotations!);
    }

    [Fact]
    [DisplayName("DeepSeek联网工具_用户关键词自动声明服务端工具_且不污染请求")]
    public async Task UserSearchKeyword_AutoEnablesServerTools()
    {
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Json(ResponseJson));
        using var client = CreateClient(handler);

        var request = new ChatRequest
        {
            Model = "deepseek-flash",
            Messages = [new ChatMessage { Role = "user", Content = "请帮我搜索今天的大模型最新进展" }],
        };

        await client.GetResponseAsync(request);

        var body = handler.LastRequestBody!;
        Assert.Contains("\"deepseek_web_search\"", body);
        Assert.Contains("\"deepseek_read_url\"", body);
        Assert.Null(request.EnableWebSearch);
        Assert.Null(request["EnableWebSearch"]);
    }

    [Fact]
    [DisplayName("DeepSeek联网工具_用户输入URL时自动声明服务端工具")]
    public async Task UserUrl_AutoEnablesServerTools()
    {
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Json(ResponseJson));
        using var client = CreateClient(handler);

        var request = new ChatRequest
        {
            Model = "deepseek-flash",
            Messages = [new ChatMessage { Role = "user", Content = "分析 https://example.com/news 的内容" }],
        };

        await client.GetResponseAsync(request);

        Assert.Contains("\"deepseek_read_url\"", handler.LastRequestBody!);
    }

    [Fact]
    [DisplayName("DeepSeek联网工具_普通提问不自动声明服务端工具")]
    public async Task PlainQuestion_DoesNotAutoEnableServerTools()
    {
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Json(ResponseJson));
        using var client = CreateClient(handler);

        var request = new ChatRequest
        {
            Model = "deepseek-flash",
            Messages = [new ChatMessage { Role = "user", Content = "请只回复收到" }],
        };

        await client.GetResponseAsync(request);

        Assert.DoesNotContain("deepseek_web_search", handler.LastRequestBody!);
    }

    [Fact]
    [DisplayName("DeepSeek联网工具_显式关闭时即使有搜索关键词也不声明服务端工具")]
    public async Task ExplicitWebSearchFalse_SuppressesKeywordDetection()
    {
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Json(ResponseJson));
        using var client = CreateClient(handler);

        var request = new ChatRequest
        {
            Model = "deepseek-flash",
            EnableWebSearch = false,
            Messages = [new ChatMessage { Role = "user", Content = "请搜索今天的大模型最新进展" }],
        };

        await client.GetResponseAsync(request);

        Assert.DoesNotContain("deepseek_web_search", handler.LastRequestBody!);
    }

    [Fact]
    [DisplayName("DeepSeek联网工具_非Flash模型不声明服务端工具")]
    public async Task EnableWebSearch_NonFlashModel_NoInjection()
    {
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Json(ResponseJson));
        using var client = CreateClient(handler);

        var request = new ChatRequest
        {
            Model = "deepseek-v4-pro",
            EnableWebSearch = true,
            Messages = [new ChatMessage { Role = "user", Content = "hello" }],
        };

        await client.GetResponseAsync(request);

        Assert.DoesNotContain("deepseek_web_search", handler.LastRequestBody!);
    }

    [Fact]
    [DisplayName("DeepSeek联网工具_历史server_tool_calls原样回传_保留signature")]
    public async Task ServerToolCalls_RoundTrip_PreservedInRequestBody()
    {
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Json(ResponseJson));
        using var client = CreateClient(handler);

        var request = new ChatRequest
        {
            Model = "deepseek-flash",
            Messages =
            [
                new ChatMessage { Role = "user", Content = "读一下这个网页" },
                new ChatMessage
                {
                    Role = "assistant",
                    Content = "已读。",
                    ServerToolCalls = new List<Object>
                    {
                        new Dictionary<String, Object>
                        {
                            ["index"] = 0,
                            ["calls"] = new List<Object>
                            {
                                new Dictionary<String, Object>
                                {
                                    ["index"] = 0,
                                    ["id"] = "srvtoolu_rl_1",
                                    ["type"] = "deepseek_read_url",
                                    ["kind"] = "read_link",
                                    ["action"] = new Dictionary<String, Object> { ["type"] = "read_link", ["url"] = "https://example.com" },
                                    ["status"] = "completed",
                                    ["signature"] = "sig-123",
                                }
                            }
                        }
                    },
                },
                new ChatMessage { Role = "user", Content = "它的第一句是什么" },
            ],
        };

        await client.GetResponseAsync(request);

        var body = handler.LastRequestBody!;
        Assert.Contains("\"server_tool_calls\"", body);
        Assert.Contains("\"signature\":\"sig-123\"", body);
    }

    [Fact]
    [DisplayName("DeepSeek联网工具_流式server_tool_event与最终调用链均可解析")]
    public async Task Stream_ServerToolEvent_AndFinalCallsParsed()
    {
        const String sse = """
            data: {"id":"1","object":"chat.completion.chunk","created":1700000000,"model":"deepseek-flash","choices":[{"index":0,"delta":{"role":"assistant","content":""},"server_tool_event":{"type":"call_started","step":0,"call":{"index":0,"id":"srvtoolu_1","type":"deepseek_web_search","kind":"search","action":{"type":"search","queries":["q"]}}}}]}

            data: {"id":"1","object":"chat.completion.chunk","created":1700000000,"model":"deepseek-flash","choices":[{"index":0,"delta":{"content":"answer","server_tool_calls":[{"index":0,"calls":[{"index":0,"id":"srvtoolu_1","type":"deepseek_web_search","kind":"search","action":{"type":"search","queries":["q"]},"status":"completed"}]}],"annotations":[{"type":"url_citation","url_citation":{"url":"https://example.com","title":"t","start_index":0,"end_index":6}}]},"finish_reason":"stop"}]}

            data: [DONE]

            """;

        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Sse(sse));
        using var client = CreateClient(handler);

        var request = new ChatRequest
        {
            Model = "deepseek-flash",
            EnableWebSearch = true,
            Stream = true,
            Messages = [new ChatMessage { Role = "user", Content = "q" }],
        };

        var sawEvent = false;
        var sawCalls = false;
        await foreach (var chunk in client.GetStreamingResponseAsync(request))
        {
            var choice = chunk.Messages?[0];
            if (choice?.ServerToolEvent != null) sawEvent = true;
            if (choice?.Delta?.ServerToolCalls != null) sawCalls = true;
        }

        Assert.True(sawEvent);
        Assert.True(sawCalls);
    }
}
