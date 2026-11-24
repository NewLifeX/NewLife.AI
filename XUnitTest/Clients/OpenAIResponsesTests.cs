#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using NewLife.AI.Clients.OpenAI;
using NewLife.AI.Models;
using NewLife.Serialization;
using Xunit;

namespace XUnitTest.Clients;

/// <summary>OpenAI Responses API 测试。覆盖 input/instructions 转换、output 数组与流式事件序列</summary>
public class OpenAIResponsesTests
{
    [Fact]
    [DisplayName("Responses请求_字符串input与instructions转消息")]
    public void Request_StringInput_ToChatRequest()
    {
        var request = new OpenAIResponsesRequest
        {
            Model = "gpt-5",
            Instructions = "你是助手",
            Input = "你好",
            MaxOutputTokens = 128,
        };

        var chat = request.ToChatRequest();

        Assert.Equal("gpt-5", chat.Model);
        Assert.Equal(128, chat.MaxTokens);
        Assert.Equal(2, chat.Messages.Count);
        Assert.Equal("system", chat.Messages[0].Role);
        Assert.Equal("你是助手", chat.Messages[0].Content);
        Assert.Equal("user", chat.Messages[1].Role);
        Assert.Equal("你好", chat.Messages[1].Content);
    }

    [Fact]
    [DisplayName("Responses请求_输入项数组_恢复工具调用与结果")]
    public void Request_InputItems_ToChatRequest()
    {
        var request = new OpenAIResponsesRequest
        {
            Model = "gpt-5",
            Input = new List<Object>
            {
                new Dictionary<String, Object?>
                {
                    ["role"] = "user",
                    ["content"] = new List<Object>
                    {
                        new Dictionary<String, Object?> { ["type"] = "input_text", ["text"] = "天气如何" },
                    },
                },
                new Dictionary<String, Object?>
                {
                    ["type"] = "function_call",
                    ["call_id"] = "call_1",
                    ["name"] = "get_weather",
                    ["arguments"] = "{\"city\":\"北京\"}",
                },
                new Dictionary<String, Object?>
                {
                    ["type"] = "function_call_output",
                    ["call_id"] = "call_1",
                    ["output"] = "晴",
                },
            },
        };

        var chat = request.ToChatRequest();

        Assert.Equal(3, chat.Messages.Count);
        Assert.Equal("user", chat.Messages[0].Role);
        Assert.Equal("天气如何", chat.Messages[0].Content);
        Assert.Equal("assistant", chat.Messages[1].Role);
        Assert.Equal("call_1", chat.Messages[1].ToolCalls![0].Id);
        Assert.Equal("tool", chat.Messages[2].Role);
        Assert.Equal("call_1", chat.Messages[2].ToolCallId);
        Assert.Equal("晴", chat.Messages[2].Content);
    }

    [Fact]
    [DisplayName("Responses请求_工具平铺格式转ChatTool")]
    public void Request_FlatTools_Converted()
    {
        var request = new OpenAIResponsesRequest
        {
            Input = "hi",
            Tools =
            [
                new Dictionary<String, Object?>
                {
                    ["type"] = "function",
                    ["name"] = "search",
                    ["description"] = "搜索",
                    ["parameters"] = new Dictionary<String, Object?> { ["type"] = "object" },
                }
            ],
            ToolChoice = new Dictionary<String, Object?> { ["type"] = "function", ["name"] = "search" },
            Reasoning = new Dictionary<String, Object?> { ["effort"] = "high" },
        };

        var chat = request.ToChatRequest();

        Assert.Single(chat.Tools!);
        Assert.Equal("search", chat.Tools![0].Function!.Name);
        Assert.Equal("high", chat.ReasoningEffort);
        var toolChoice = Assert.IsAssignableFrom<IDictionary<String, Object?>>(chat.ToolChoice);
        var fn = Assert.IsAssignableFrom<IDictionary<String, Object?>>(toolChoice["function"]);
        Assert.Equal("search", fn["name"]);
    }

    [Fact]
    [DisplayName("Responses请求_多模态Contents转input分片")]
    public void Request_MultimodalContents_ToInputParts()
    {
        var chat = new ChatRequest
        {
            Model = "gpt-5",
            Messages =
            [
                new ChatMessage
                {
                    Role = "user",
                    Contents =
                    [
                        new TextContent("看图"),
                        new ImageContent { Uri = "https://x/a.png", Detail = "high" },
                        new ImageContent { Data = [1, 2, 3], MediaType = "image/png" },
                    ],
                },
            ],
        };

        var request = OpenAIResponsesRequest.FromChatRequest(chat);
        var input = Assert.IsAssignableFrom<IList<Object>>(request.Input);
        var message = Assert.IsAssignableFrom<IDictionary<String, Object?>>(input[0]);
        var parts = Assert.IsAssignableFrom<IList<Object>>(message["content"]);

        Assert.Equal(3, parts.Count);

        var text = Assert.IsAssignableFrom<IDictionary<String, Object?>>(parts[0]);
        Assert.Equal("input_text", text["type"]);
        Assert.Equal("看图", text["text"]);

        var image = Assert.IsAssignableFrom<IDictionary<String, Object?>>(parts[1]);
        Assert.Equal("input_image", image["type"]);
        Assert.Equal("https://x/a.png", image["image_url"]);
        Assert.Equal("high", image["detail"]);

        var inline = Assert.IsAssignableFrom<IDictionary<String, Object?>>(parts[2]);
        Assert.StartsWith("data:image/png;base64,", inline["image_url"] as String);
    }

    [Fact]
    [DisplayName("Responses请求_网关OpenAI格式多模态Content也能转input分片")]
    public void Request_LegacyMultimodalContent_ToInputParts()
    {
        var chat = new ChatRequest
        {
            Model = "gpt-5",
            Messages =
            [
                new ChatMessage
                {
                    Role = "user",
                    Content = new List<Object>
                    {
                        new Dictionary<String, Object> { ["type"] = "text", ["text"] = "描述" },
                        new Dictionary<String, Object> { ["type"] = "image_url", ["image_url"] = new Dictionary<String, Object> { ["url"] = "https://x/b.png" } },
                    },
                },
            ],
        };

        var request = OpenAIResponsesRequest.FromChatRequest(chat);
        var input = Assert.IsAssignableFrom<IList<Object>>(request.Input);
        var message = Assert.IsAssignableFrom<IDictionary<String, Object?>>(input[0]);
        var parts = Assert.IsAssignableFrom<IList<Object>>(message["content"]);

        Assert.Equal(2, parts.Count);
        Assert.Equal("input_text", Assert.IsAssignableFrom<IDictionary<String, Object?>>(parts[0])["type"]);
        Assert.Equal("input_image", Assert.IsAssignableFrom<IDictionary<String, Object?>>(parts[1])["type"]);
    }

    [Fact]
    [DisplayName("Responses请求_高级参数映射service_tier与text.verbosity")]
    public void Request_AdvancedOptions_Mapped()
    {
        var chat = new ChatRequest
        {
            Model = "gpt-5",
            ServiceTier = "priority",
            PromptCacheKey = "cache-1",
            SafetyIdentifier = "hashed-user",
            Verbosity = "high",
            ResponseFormat = new Dictionary<String, Object> { ["type"] = "json_object" },
            Messages = [new ChatMessage { Role = "user", Content = "hi" }],
        };
        chat["TopLogprobs"] = 3;

        var request = OpenAIResponsesRequest.FromChatRequest(chat);

        Assert.Equal("priority", request.ServiceTier);
        Assert.Equal("cache-1", request.PromptCacheKey);
        Assert.Equal("hashed-user", request.SafetyIdentifier);
        Assert.Equal(3, request.TopLogprobs);
        var text = Assert.IsAssignableFrom<IDictionary<String, Object?>>(request.Text);
        Assert.Equal("high", text["verbosity"]);
        var format = Assert.IsAssignableFrom<IDictionary<String, Object?>>(text["format"]);
        Assert.Equal("json_object", format["type"]);
    }

    [Fact]
    [DisplayName("Responses非流式_文本与用量输出为output数组")]
    public void Response_From_TextAndUsage()
    {
        var response = new ChatResponse
        {
            Id = "chatcmpl-1",
            Model = "gpt-5",
            Created = DateTimeOffset.FromUnixTimeSeconds(1700000000),
            Usage = new UsageDetails { InputTokens = 10, OutputTokens = 5, TotalTokens = 15, CachedInputTokens = 2, ReasoningTokens = 1 },
        };
        response.Add("你好", finishReason: FinishReason.Stop);

        var result = OpenAIResponsesResponse.From(response, new OpenAIResponsesRequest { Instructions = "sys" });

        Assert.StartsWith("resp_", result.Id);
        Assert.Equal("response", result.Object);
        Assert.Equal("completed", result.Status);
        Assert.Equal("sys", result.Instructions);
        var item = Assert.Single(result.Output!);
        Assert.Equal("message", item.Type);
        Assert.Equal("assistant", item.Role);
        Assert.Equal("output_text", item.Content![0].Type);
        Assert.Equal("你好", item.Content[0].Text);
        Assert.Equal(10, result.Usage!.InputTokens);
        Assert.Equal(2, result.Usage.InputTokensDetails!.CachedTokens);
        Assert.Equal(1, result.Usage.OutputTokensDetails!.ReasoningTokens);
    }

    [Fact]
    [DisplayName("Responses非流式_工具调用输出function_call项")]
    public void Response_From_ToolCall()
    {
        var response = new ChatResponse { Model = "gpt-5" };
        var choice = response.Add(null, finishReason: FinishReason.ToolCalls);
        choice.Message = new ChatMessage
        {
            Role = "assistant",
            ToolCalls =
            [
                new ToolCall
                {
                    Id = "call_1",
                    Type = "function",
                    Function = new FunctionCall { Name = "search", Arguments = "{}" },
                }
            ],
        };

        var result = OpenAIResponsesResponse.From(response);

        var item = Assert.Single(result.Output!);
        Assert.Equal("function_call", item.Type);
        Assert.Equal("call_1", item.CallId);
        Assert.Equal("search", item.Name);
        Assert.Equal("{}", item.Arguments);
    }

    [Fact]
    [DisplayName("Responses流式_文本事件序列完整")]
    public void Stream_Text_EventSequence()
    {
        var encoder = new OpenAIResponsesStreamEncoder("resp_1", "gpt-5");

        var start = encoder.Start();
        Assert.Equal(2, start.Count);
        Assert.Contains("response.created", start[0]);
        Assert.Contains("response.in_progress", start[1]);

        var events = new List<String>();
        events.AddRange(encoder.OnEvent(new ChatStreamEvent { Type = "content_delta", Content = "你" }));
        events.AddRange(encoder.OnEvent(new ChatStreamEvent { Type = "content_delta", Content = "好" }));
        events.AddRange(encoder.OnEvent(ChatStreamEvent.MessageDone(new UsageDetails { InputTokens = 1, OutputTokens = 2, TotalTokens = 3 })));

        Assert.Contains(events, e => e.Contains("response.output_item.added") && e.Contains("\"message\""));
        Assert.Contains(events, e => e.Contains("response.content_part.added"));
        Assert.Equal(2, events.Count(e => e.Contains("response.output_text.delta")));
        Assert.Contains(events, e => e.Contains("response.output_text.done") && e.Contains("你好"));
        Assert.Contains(events, e => e.Contains("response.output_item.done"));
        Assert.Contains(events, e => e.Contains("response.completed") && e.Contains("\"total_tokens\":3"));
    }

    [Fact]
    [DisplayName("Responses流式_推理与工具调用各自输出项")]
    public void Stream_ReasoningAndToolCall()
    {
        var encoder = new OpenAIResponsesStreamEncoder("resp_1", "gpt-5");

        var events = new List<String>();
        events.AddRange(encoder.OnEvent(new ChatStreamEvent { Type = "thinking_delta", Content = "思考" }));
        events.AddRange(encoder.OnEvent(new ChatStreamEvent { Type = "tool_call_start", ToolCallId = "call_1", Name = "search", Arguments = "{\"q\":\"x\"}" }));
        events.AddRange(encoder.OnEvent(new ChatStreamEvent { Type = "tool_call_done", ToolCallId = "call_1", Result = "ok" }));
        events.AddRange(encoder.Complete());

        Assert.Contains(events, e => e.Contains("response.reasoning_summary_text.delta") && e.Contains("思考"));
        Assert.Contains(events, e => e.Contains("response.function_call_arguments.delta") && e.Contains("search") == false && e.Contains("q"));
        Assert.Contains(events, e => e.Contains("response.function_call_arguments.done"));
        Assert.Contains(events, e => e.Contains("response.completed"));
    }

    [Fact]
    [DisplayName("Responses流式_空流Complete也输出completed")]
    public void Stream_Complete_WithoutContent()
    {
        var encoder = new OpenAIResponsesStreamEncoder("resp_1", "gpt-5");
        var events = encoder.Complete();

        var only = Assert.Single(events);
        Assert.Contains("response.completed", only);
    }

    [Fact]
    [DisplayName("Responses流式_先无参start后补全参数时输出项携带完整arguments")]
    public void Stream_ToolCallArgs_UpdatedBySecondStart()
    {
        var encoder = new OpenAIResponsesStreamEncoder("resp_1", "gpt-5");
        var events = new List<String>();
        // 工具层会先发无参 start 打破 SSE 静默，随后补发完整参数
        events.AddRange(encoder.OnEvent(new ChatStreamEvent { Type = "tool_call_start", ToolCallId = "call_1", Name = "search" }));
        events.AddRange(encoder.OnEvent(new ChatStreamEvent { Type = "tool_call_start", ToolCallId = "call_1", Name = "search", Arguments = "{\"q\":\"x\"}" }));
        events.AddRange(encoder.OnEvent(new ChatStreamEvent { Type = "tool_call_done", ToolCallId = "call_1", Result = "ok" }));
        events.AddRange(encoder.Complete());

        var done = SingleEvent(events, "response.function_call_arguments.done");
        Assert.Equal("{\"q\":\"x\"}", done["arguments"] as String);

        var completed = SingleEvent(events, "response.completed");
        var response = Assert.IsAssignableFrom<IDictionary<String, Object>>(completed["response"]);
        var output = Assert.IsAssignableFrom<IList<Object>>(response["output"]);
        var call = output.Select(e => Assert.IsAssignableFrom<IDictionary<String, Object>>(e)).First(e => e["type"] as String == "function_call");
        Assert.Equal("{\"q\":\"x\"}", call["arguments"] as String);
    }

    [Fact]
    [DisplayName("Responses响应_output_text注解透传到ChatMessage")]
    public void Response_Annotations_Content()
    {
        var response = new OpenAIResponsesResponse
        {
            Status = "completed",
            Output =
            [
                new OpenAIResponsesOutputItem
                {
                    Type = "message",
                    Content =
                    [
                        new OpenAIResponsesContent
                        {
                            Type = "output_text",
                            Text = "引用内容",
                            Annotations = [new Dictionary<String, Object> { ["type"] = "url_citation", ["url"] = "https://x" }],
                        }
                    ],
                }
            ],
        };

        var chat = response.ToChatResponse();

        var message = Assert.Single(chat.Messages!).Message!;
        Assert.Equal("引用内容", message.Content);
        Assert.Single(message.Annotations!);
    }

    [Fact]
    [DisplayName("Responses响应_refusal内容写入Refusal而非正文")]
    public void Response_Refusal_Content()
    {
        var response = new OpenAIResponsesResponse
        {
            Status = "completed",
            Output =
            [
                new OpenAIResponsesOutputItem
                {
                    Type = "message",
                    Content = [new OpenAIResponsesContent { Type = "refusal", Refusal = "无法回答" }],
                }
            ],
        };

        var chat = response.ToChatResponse();

        var message = Assert.Single(chat.Messages!).Message!;
        Assert.Equal("无法回答", message.Refusal);
        Assert.Null(message.Content);
    }

    [Fact]
    [DisplayName("Responses响应_incomplete=content_filter映射为content_filter结束原因")]
    public void Response_IncompleteContentFilter_FinishReason()
    {
        var response = new OpenAIResponsesResponse
        {
            Status = "incomplete",
            IncompleteDetails = new Dictionary<String, Object> { ["reason"] = "content_filter" },
            Output = [],
        };

        var chat = response.ToChatResponse();

        Assert.Equal(FinishReason.ContentFilter, Assert.Single(chat.Messages!).FinishReason);
    }

    [Fact]
    [DisplayName("Responses流式_finish_reason=length时输出incomplete与原因")]
    public void Stream_Length_MarksIncomplete()
    {
        var encoder = new OpenAIResponsesStreamEncoder("resp_1", "gpt-5");
        var events = new List<String>();
        events.AddRange(encoder.OnEvent(new ChatStreamEvent { Type = "content_delta", Content = "abc" }));
        events.AddRange(encoder.OnEvent(new ChatStreamEvent { Type = "message_done", FinishReason = "length" }));

        var incomplete = SingleEvent(events, "response.incomplete");
        var response = Assert.IsAssignableFrom<IDictionary<String, Object>>(incomplete["response"]);
        Assert.Equal("incomplete", response["status"] as String);
        var details = Assert.IsAssignableFrom<IDictionary<String, Object>>(response["incomplete_details"]);
        Assert.Equal("max_output_tokens", details["reason"] as String);
    }

    [Fact]
    [DisplayName("Responses请求_SystemTextJson把Object反序列化为JsonElement时仍能还原消息与工具")]
    public void Request_InputItems_FromSystemTextJson()
    {
        // ASP.NET Core 默认用 System.Text.Json 反序列化请求体，Object 字段会得到 JsonElement
        var json = """
            {
              "model": "gpt-5",
              "input": [
                { "role": "user", "content": [ { "type": "input_text", "text": "你好" } ] }
              ],
              "tools": [
                { "type": "function", "name": "search", "parameters": { "type": "object" } }
              ],
              "tool_choice": "auto"
            }
            """;
        var options = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)
        {
            PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.SnakeCaseLower,
        };

        var native = System.Text.Json.JsonSerializer.Deserialize<OpenAIResponsesRequest>(json, options)!;
        var chat = native.ToChatRequest();

        var user = Assert.Single(chat.Messages.Where(e => e.Role == "user"));
        Assert.Equal("你好", user.Content);
        Assert.Equal("auto", chat.ToolChoice);
        var tool = Assert.Single(chat.Tools!);
        Assert.Equal("search", tool.Function?.Name);
        Assert.NotNull(tool.Function?.Parameters);
    }

    [Fact]
    [DisplayName("Responses请求_function_call_output为内容分片数组时提取文本")]
    public void Request_FunctionCallOutput_ContentArray()
    {
        var request = new OpenAIResponsesRequest
        {
            Model = "gpt-5",
            Input = new List<Object>
            {
                new Dictionary<String, Object?>
                {
                    ["type"] = "function_call_output",
                    ["call_id"] = "call_1",
                    ["output"] = new List<Object>
                    {
                        new Dictionary<String, Object?> { ["type"] = "input_text", ["text"] = "结果一" },
                        new Dictionary<String, Object?> { ["type"] = "input_text", ["text"] = "结果二" },
                    },
                },
            },
        };

        var chat = request.ToChatRequest();

        var tool = Assert.Single(chat.Messages);
        Assert.Equal("tool", tool.Role);
        Assert.Equal("call_1", tool.ToolCallId);
        Assert.Equal("结果一\n结果二", tool.Content);
    }

    [Fact]
    [DisplayName("Responses请求_FromChatRequest回程保留previous_response_id等网关透传字段")]
    public void FromChatRequest_PreservesResponsesOnlyItems()
    {
        var request = new ChatRequest { Model = "gpt-5" };
        request.Messages.Add(new ChatMessage { Role = "user", Content = "你好" });
        request["PreviousResponseId"] = "resp_1";
        request["Truncation"] = "auto";
        request["Include"] = new List<String> { "reasoning.encrypted_content" };
        request["Store"] = true;
        request["Metadata"] = new Dictionary<String, String> { ["k"] = "v" };
        request["ServiceTier"] = "priority";

        var result = OpenAIResponsesRequest.FromChatRequest(request);

        Assert.Equal("resp_1", result.PreviousResponseId);
        Assert.Equal("auto", result.Truncation);
        Assert.Equal(new[] { "reasoning.encrypted_content" }, result.Include);
        Assert.True(result.Store);
        Assert.Equal("v", result.Metadata!["k"]);
        Assert.Equal("priority", result.ServiceTier);
    }

    [Fact]
    [DisplayName("Responses流式_透传模式下done携带完整参数时补发arguments增量")]
    public void Stream_ToolArgumentsFromDone()
    {
        var encoder = new OpenAIResponsesStreamEncoder("resp_1", "gpt-5");
        var events = new List<String>();
        events.AddRange(encoder.Start());
        events.AddRange(encoder.OnEvent(new ChatStreamEvent { Type = "tool_call_start", ToolCallId = "call_1", Name = "search" }));
        events.AddRange(encoder.OnEvent(new ChatStreamEvent { Type = "tool_call_done", ToolCallId = "call_1", Result = """{"q":"x"}""" }));
        events.AddRange(encoder.Complete());

        var delta = SingleEvent(events, "response.function_call_arguments.delta");
        Assert.Equal("""{"q":"x"}""", delta["delta"] as String);
        var done = SingleEvent(events, "response.function_call_arguments.done");
        Assert.Equal("""{"q":"x"}""", done["arguments"] as String);
    }

    private static IDictionary<String, Object?> SingleEvent(IList<String> events, String name)
    {
        var sse = Assert.Single(events.Where(e => e.StartsWith("event: " + name + "\n")));
        var index = sse.IndexOf("data: ", StringComparison.Ordinal);
        return JsonParser.Decode(sse[(index + 6)..])!;
    }
}
