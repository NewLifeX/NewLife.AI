using System.Runtime.Serialization;
using NewLife.AI.Models;
using NewLife.Serialization;

namespace NewLife.AI.Clients.OpenAI;

/// <summary>OpenAI Responses API 请求。兼容 POST /v1/responses 协议</summary>
/// <remarks>
/// 与 Chat Completions 的差异：输入字段为 input（字符串或输入项数组），系统提示词为 instructions，
/// 最大输出为 max_output_tokens，工具为扁平结构（type=function/name/parameters），
/// 响应输出为 output 数组（message/reasoning/function_call 项）。
/// </remarks>
public class OpenAIResponsesRequest
{
    /// <summary>模型编码</summary>
    public String? Model { get; set; }

    /// <summary>输入。字符串或输入项数组（message/function_call/function_call_output 等）</summary>
    public Object? Input { get; set; }

    /// <summary>系统指令</summary>
    public String? Instructions { get; set; }

    /// <summary>最大输出 Token 数</summary>
    public Int32? MaxOutputTokens { get; set; }

    /// <summary>温度</summary>
    public Double? Temperature { get; set; }

    /// <summary>核采样</summary>
    public Double? TopP { get; set; }

    /// <summary>是否流式输出</summary>
    public Boolean Stream { get; set; }

    /// <summary>是否存储响应</summary>
    public Boolean? Store { get; set; }

    /// <summary>工具定义。Responses 扁平格式：{type:"function",name,description,parameters}</summary>
    public IList<Object>? Tools { get; set; }

    /// <summary>工具选择策略</summary>
    public Object? ToolChoice { get; set; }

    /// <summary>是否允许并行工具调用</summary>
    public Boolean? ParallelToolCalls { get; set; }

    /// <summary>请求元数据</summary>
    public IDictionary<String, String>? Metadata { get; set; }

    /// <summary>推理配置。如 {effort:"high",summary:"auto"}</summary>
    public Object? Reasoning { get; set; }

    /// <summary>文本输出配置。如 {format:{type:"json_schema",name,schema}}</summary>
    public Object? Text { get; set; }

    /// <summary>上一轮响应编号</summary>
    public String? PreviousResponseId { get; set; }

    /// <summary>截断策略。auto/disabled</summary>
    public String? Truncation { get; set; }

    /// <summary>用户标识</summary>
    public String? User { get; set; }

    /// <summary>需要额外返回的字段</summary>
    public IList<String>? Include { get; set; }

    /// <summary>服务等级。auto/default/flex/priority</summary>
    public String? ServiceTier { get; set; }

    /// <summary>提示缓存键</summary>
    public String? PromptCacheKey { get; set; }

    /// <summary>安全标识。按最终用户维度做滥用检测</summary>
    public String? SafetyIdentifier { get; set; }

    /// <summary>Top 对数概率数量</summary>
    public Int32? TopLogprobs { get; set; }

    /// <summary>后台执行。长时间任务可异步生成</summary>
    public Boolean? Background { get; set; }

    /// <summary>工具调用上限</summary>
    public Int32? MaxToolCalls { get; set; }

    /// <summary>会话编号。用于跨响应维护会话状态</summary>
    public String? Conversation { get; set; }

    /// <summary>从统一 ChatRequest 构建 Responses 请求</summary>
    /// <param name="request">统一请求</param>
    /// <returns>Responses 请求</returns>
    public static OpenAIResponsesRequest FromChatRequest(IChatRequest request)
    {
        var options = request as ChatOptions;
        var result = new OpenAIResponsesRequest
        {
            Model = request.Model,
            Stream = request.Stream,
            MaxOutputTokens = request.MaxTokens,
            Temperature = request.Temperature,
            TopP = request.TopP,
            ParallelToolCalls = request.ParallelToolCalls,
            User = request.User,
            Store = options?.Store ?? request["Store"] as Boolean?,
            Metadata = options?.Metadata ?? request["Metadata"] as IDictionary<String, String>,
            ServiceTier = options?.ServiceTier ?? request["ServiceTier"] as String,
            PromptCacheKey = options?.PromptCacheKey ?? request["PromptCacheKey"] as String,
            SafetyIdentifier = options?.SafetyIdentifier ?? request["SafetyIdentifier"] as String,
            // 网关入站 Responses 请求在 ToChatRequest 中写入 Items，回程需还原这些 Responses 专属字段
            PreviousResponseId = request["PreviousResponseId"] as String,
            Truncation = request["Truncation"] as String,
            Include = request["Include"] as IList<String>,
            TopLogprobs = request["TopLogprobs"] as Int32?,
        };

        var instructions = new List<String>();
        var input = new List<Object>();
        foreach (var msg in request.Messages)
        {
            if (msg.Role.EqualIgnoreCase("system"))
            {
                var text = AIContentHelper.GetText(msg);
                if (!text.IsNullOrEmpty()) instructions.Add(text!);
                continue;
            }

            if (!msg.ToolCallId.IsNullOrEmpty())
            {
                input.Add(new Dictionary<String, Object?>
                {
                    ["type"] = "function_call_output",
                    ["call_id"] = msg.ToolCallId,
                    ["output"] = ContentToString(msg.Content is String output ? output : msg.Content),
                });
                continue;
            }

            if (msg.ToolCalls is { Count: > 0 })
            {
                foreach (var tc in msg.ToolCalls)
                {
                    input.Add(new Dictionary<String, Object?>
                    {
                        ["type"] = "function_call",
                        ["call_id"] = tc.Id,
                        ["name"] = tc.Function?.Name,
                        ["arguments"] = tc.Function?.Arguments ?? "{}",
                    });
                }
            }

            var content = BuildResponsesContent(msg);
            var hasContent = content is String contentText ? !contentText.IsNullOrEmpty() : content != null;
            if (hasContent)
            {
                input.Add(new Dictionary<String, Object?>
                {
                    ["role"] = msg.Role,
                    ["content"] = content,
                });
            }
        }

        if (instructions.Count > 0) result.Instructions = String.Join("\n\n", instructions);
        result.Input = input;

        if (request.Tools is { Count: > 0 })
        {
            var tools = new List<Object>();
            foreach (var tool in request.Tools)
            {
                if (tool.Function == null) continue;
                var dic = new Dictionary<String, Object?>
                {
                    ["type"] = "function",
                    ["name"] = tool.Function.Name,
                };
                if (tool.Function.Description != null) dic["description"] = tool.Function.Description;
                if (tool.Function.Parameters != null) dic["parameters"] = JsonValueHelper.Normalize(tool.Function.Parameters);
                tools.Add(dic);
            }
            result.Tools = tools;
        }

        result.ToolChoice = ConvertToResponsesToolChoice(request.ToolChoice);
        if (!request.ReasoningEffort.IsNullOrEmpty())
            result.Reasoning = new Dictionary<String, Object?> { ["effort"] = request.ReasoningEffort, ["summary"] = "auto" };

        var textOptions = new Dictionary<String, Object?>();
        if (request.ResponseFormat != null)
            textOptions["format"] = ConvertResponseFormat(request.ResponseFormat);
        if (options?.Verbosity is { Length: > 0 } verbosity)
            textOptions["verbosity"] = verbosity;
        if (textOptions.Count > 0) result.Text = textOptions;

        return result;
    }

    /// <summary>将统一消息内容转换为 Responses 输入内容。文本/图片/音频使用 input_* 分片，纯文本可直接用字符串</summary>
    /// <param name="message">统一消息</param>
    /// <returns>字符串或内容分片数组</returns>
    private static Object? BuildResponsesContent(ChatMessage message)
    {
        message.ResolveContents();
        if (message.Contents is { Count: > 0 } contents)
        {
            if (contents.Count == 1 && contents[0] is TextContent single) return single.Text;

            var parts = new List<Object>(contents.Count);
            foreach (var item in contents)
            {
                if (item is TextContent text)
                    parts.Add(new Dictionary<String, Object> { ["type"] = "input_text", ["text"] = text.Text });
                else if (item is ImageContent image)
                {
                    var url = image.Data is { Length: > 0 }
                        ? $"data:{image.MediaType ?? "image/jpeg"};base64,{Convert.ToBase64String(image.Data)}"
                        : image.Uri ?? "";
                    var part = new Dictionary<String, Object> { ["type"] = "input_image", ["image_url"] = url };
                    if (!image.Detail.IsNullOrEmpty()) part["detail"] = image.Detail!;
                    parts.Add(part);
                }
                else if (item is AudioContent audio)
                {
                    var data = audio.Data is { Length: > 0 } ? Convert.ToBase64String(audio.Data) : audio.Uri ?? "";
                    var format = audio.MediaType.Contains('/') ? audio.MediaType.Split('/')[^1] : audio.MediaType;
                    parts.Add(new Dictionary<String, Object>
                    {
                        ["type"] = "input_audio",
                        ["input_audio"] = new Dictionary<String, Object> { ["data"] = data, ["format"] = format },
                    });
                }
            }
            if (parts.Count > 0) return parts;
        }

        return message.Content is String text2 ? text2 : message.Content?.ToString();
    }

    /// <summary>把工具结果等动态内容还原为字符串。Responses 的 output 允许字符串或内容分片数组</summary>
    /// <param name="value">动态内容</param>
    /// <returns>文本内容；结构化内容转 JSON</returns>
    private static String ContentToString(Object? value)
    {
        if (value == null) return "";
        if (value is String str) return str;

        if (value is IDictionary<String, Object?> dic)
        {
            if (dic.TryGetValue("text", out var text) && text is String textValue) return textValue;
            if (dic.TryGetValue("content", out var content)) return ContentToString(content);
            return value.ToJson();
        }

        if (value is System.Collections.IEnumerable items)
        {
            var texts = new List<String>();
            foreach (var item in items)
            {
                if (item is TextContent text) texts.Add(text.Text);
                else texts.Add(ContentToString(item));
            }
            return String.Join("\n", texts);
        }

        return value + "";
    }

    private static Object? ConvertToResponsesToolChoice(Object? toolChoice)
    {
        if (toolChoice == null) return null;
        if (toolChoice is String s) return s;

        var dic = toolChoice is IDictionary<String, Object?> d ? d : toolChoice.ToDictionary();
        var type = dic.TryGetValue("type", out var tv) ? tv as String : null;
        if (type.EqualIgnoreCase("function"))
        {
            IDictionary<String, Object?>? fn = null;
            if (dic.TryGetValue("function", out var f) && f != null)
                fn = f as IDictionary<String, Object?> ?? f.ToDictionary();
            if (fn != null && fn.TryGetValue("name", out var name))
                return new Dictionary<String, Object?> { ["type"] = "function", ["name"] = name };
        }
        return toolChoice;
    }

    private static Object? ConvertResponseFormat(Object responseFormat)
    {
        var dic = responseFormat is IDictionary<String, Object?> d ? d : responseFormat.ToDictionary();
        var type = dic.TryGetValue("type", out var tv) ? tv as String : null;
        if (type.EqualIgnoreCase("json_schema") && dic.TryGetValue("json_schema", out var js) && js != null)
        {
            var schema = js is IDictionary<String, Object?> sd ? sd : js.ToDictionary();
            return new Dictionary<String, Object?>
            {
                ["type"] = "json_schema",
                ["name"] = schema.TryGetValue("name", out var name) ? name : "response",
                ["schema"] = schema.TryGetValue("schema", out var s) ? s : null,
            };
        }
        if (type.EqualIgnoreCase("json_object"))
            return new Dictionary<String, Object?> { ["type"] = "json_object" };
        return responseFormat;
    }

    /// <summary>转换为内部统一 ChatRequest</summary>
    /// <returns>统一请求对象，Items 中保留原始 Responses 请求供响应格式化使用</returns>
    public ChatRequest ToChatRequest()
    {
        // ASP.NET Core 的 System.Text.Json 把 Object 字段反序列化为 JsonElement，先归一化再解析
        Input = JsonValueHelper.Normalize(Input);
        Tools = JsonValueHelper.NormalizeList(Tools);
        ToolChoice = JsonValueHelper.Normalize(ToolChoice);
        Reasoning = JsonValueHelper.Normalize(Reasoning);
        Text = JsonValueHelper.Normalize(Text);

        var messages = new List<ChatMessage>();
        if (!Instructions.IsNullOrEmpty())
            messages.Add(new ChatMessage { Role = "system", Content = Instructions });

        ParseInput(messages);

        var request = new ChatRequest
        {
            Model = Model,
            Messages = messages,
            Stream = Stream,
            MaxTokens = MaxOutputTokens,
            Temperature = Temperature,
            TopP = TopP,
            ParallelToolCalls = ParallelToolCalls,
            Tools = ConvertTools(Tools),
            ToolChoice = ConvertToolChoice(ToolChoice),
            User = User,
        };

        if (!PreviousResponseId.IsNullOrEmpty()) request["PreviousResponseId"] = PreviousResponseId;
        if (!Truncation.IsNullOrEmpty()) request["Truncation"] = Truncation;
        if (Store != null) request["Store"] = Store;
        if (Metadata is { Count: > 0 }) request["Metadata"] = Metadata;
        if (Include is { Count: > 0 }) request["Include"] = Include;
        if (!ServiceTier.IsNullOrEmpty()) request["ServiceTier"] = ServiceTier;
        if (!PromptCacheKey.IsNullOrEmpty()) request["PromptCacheKey"] = PromptCacheKey;
        if (!SafetyIdentifier.IsNullOrEmpty()) request["SafetyIdentifier"] = SafetyIdentifier;
        if (TopLogprobs != null) request["TopLogprobs"] = TopLogprobs;

        var effort = GetString(Reasoning, "effort");
        if (!effort.IsNullOrEmpty()) request.ReasoningEffort = effort;

        var format = GetDictionary(Text, "format");
        if (format != null)
            request.ResponseFormat = ConvertTextFormat(format);

        request["OpenAIResponsesRequest"] = this;

        return request;
    }

    private void ParseInput(IList<ChatMessage> messages)
    {
        if (Input == null) return;

        if (Input is String text)
        {
            messages.Add(new ChatMessage { Role = "user", Content = text });
            return;
        }

        if (Input is not IList<Object> items)
        {
            // 归一化后单个 message 对象也可能直接作为 input
            if (Input is IDictionary<String, Object?> single)
                items = [single];
            else
            {
                messages.Add(new ChatMessage { Role = "user", Content = Input.ToString() });
                return;
            }
        }

        foreach (var item in items)
        {
            if (item is String str)
            {
                messages.Add(new ChatMessage { Role = "user", Content = str });
                continue;
            }

            var dic = item is IDictionary<String, Object?> d ? d : item.ToDictionary();
            var type = dic.TryGetValue("type", out var typeValue) ? typeValue as String : null;
            var role = dic.TryGetValue("role", out var roleValue) ? roleValue as String ?? "user" : "user";

            if (type.EqualIgnoreCase("function_call") || type.EqualIgnoreCase("function_call_output"))
            {
                if (type.EqualIgnoreCase("function_call_output"))
                {
                    var callId = dic.TryGetValue("call_id", out var cid) ? cid + "" : null;
                    messages.Add(new ChatMessage
                    {
                        Role = "tool",
                        ToolCallId = callId,
                        Content = dic.TryGetValue("output", out var output) ? ContentToString(output) : "",
                    });
                }
                else
                {
                    var callId = dic.TryGetValue("call_id", out var cid) ? cid + "" : null;
                    messages.Add(new ChatMessage
                    {
                        Role = "assistant",
                        ToolCalls =
                        [
                            new ToolCall
                            {
                                Id = callId ?? "",
                                Type = "function",
                                Function = new FunctionCall
                                {
                                    Name = dic.TryGetValue("name", out var name) ? name + "" : "",
                                    Arguments = dic.TryGetValue("arguments", out var args) ? args + "" : "{}",
                                },
                            }
                        ],
                    });
                }
                continue;
            }

            // message 项：role + content（字符串或内容分片数组）
            // 其他类型（reasoning/web_search_call/item_reference 等）当前网关不还原，跳过以免产生空用户消息
            if (!type.IsNullOrEmpty() && !type.EqualIgnoreCase("message")) continue;

            var contents = new List<AIContent>();
            var plainText = new List<String>();
            if (dic.TryGetValue("content", out var content))
            {
                if (content is String cs)
                    plainText.Add(cs);
                else if (content is IList<Object> parts)
                {
                    foreach (var part in parts)
                    {
                        var pd = part is IDictionary<String, Object?> p ? p : part.ToDictionary();
                        var partType = pd.TryGetValue("type", out var ptv) ? ptv as String : null;
                        if (partType is "input_text" or "output_text" or "text" or "summary_text")
                            contents.Add(new TextContent(pd.TryGetValue("text", out var pt) ? pt + "" : ""));
                        else if (partType == "input_image")
                        {
                            var url = pd.TryGetValue("image_url", out var iu) ? iu + "" : null;
                            contents.Add(new ImageContent { Uri = url });
                        }
                        else if (partType == "input_audio")
                        {
                            var audio = GetDictionary(pd, "input_audio");
                            var data = audio?["data"] as String;
                            var format = audio?["format"] as String ?? "wav";
                            if (data != null)
                                contents.Add(new AudioContent { Data = Convert.FromBase64String(data), MediaType = $"audio/{format}" });
                        }
                    }
                }
            }

            var message = new ChatMessage { Role = role };
            if (contents.Count > 0)
            {
                message.Contents = contents;
                // 纯文本内容同时写入 Content，兼容只读取 Content 的旧调用方
                if (contents.All(c => c is TextContent))
                    message.Content = String.Join("", contents.OfType<TextContent>().Select(c => c.Text));
            }
            if (plainText.Count > 0) message.Content = String.Join("\n", plainText);
            messages.Add(message);
        }
    }

    private static IList<ChatTool>? ConvertTools(IList<Object>? tools)
    {
        if (tools == null || tools.Count == 0) return null;

        var list = new List<ChatTool>();
        foreach (var tool in tools)
        {
            var dic = tool is IDictionary<String, Object?> d ? d : tool.ToDictionary();
            var type = dic.TryGetValue("type", out var tv) ? tv as String : null;
            if (!type.EqualIgnoreCase("function")) continue;

            list.Add(new ChatTool
            {
                Type = "function",
                Function = new FunctionDefinition
                {
                    Name = dic.TryGetValue("name", out var name) ? name + "" : "",
                    Description = dic.TryGetValue("description", out var desc) ? desc + "" : null,
                    Parameters = dic.TryGetValue("parameters", out var ps) ? ps : null,
                },
            });
        }
        return list.Count > 0 ? list : null;
    }

    private static Object? ConvertToolChoice(Object? toolChoice)
    {
        if (toolChoice is not IDictionary<String, Object?> dic)
        {
            if (toolChoice is String s) return s;
            if (toolChoice == null) return null;
            dic = toolChoice.ToDictionary();
        }

        var type = dic.TryGetValue("type", out var tv) ? tv as String : null;
        if (type.EqualIgnoreCase("function"))
        {
            var name = dic.TryGetValue("name", out var n) ? n + "" : "";
            return new Dictionary<String, Object?>
            {
                ["type"] = "function",
                ["function"] = new Dictionary<String, Object?> { ["name"] = name },
            };
        }

        return toolChoice;
    }

    private static Object? ConvertTextFormat(IDictionary<String, Object?> format)
    {
        var type = format.TryGetValue("type", out var tv) ? tv as String : null;
        if (type.EqualIgnoreCase("json_schema"))
        {
            return new Dictionary<String, Object?>
            {
                ["type"] = "json_schema",
                ["json_schema"] = new Dictionary<String, Object?>
                {
                    ["name"] = format.TryGetValue("name", out var name) ? name : null,
                    ["schema"] = format.TryGetValue("schema", out var schema) ? schema : null,
                    ["strict"] = format.TryGetValue("strict", out var strict) ? strict : null,
                },
            };
        }
        if (type.EqualIgnoreCase("json_object"))
            return new Dictionary<String, Object?> { ["type"] = "json_object" };

        return null;
    }

    private static IDictionary<String, Object?>? GetDictionary(Object? value, String key)
    {
        if (value == null) return null;
        var dic = value is IDictionary<String, Object?> d ? d : value.ToDictionary();
        if (!dic.TryGetValue(key, out var sub) || sub == null) return null;
        return sub is IDictionary<String, Object?> sd ? sd : sub.ToDictionary();
    }

    private static String? GetString(Object? value, String key)
    {
        if (value == null) return null;
        var dic = value is IDictionary<String, Object?> d ? d : value.ToDictionary();
        return dic.TryGetValue(key, out var s) ? s as String : null;
    }
}

/// <summary>OpenAI Responses API 响应。兼容 POST /v1/responses 返回结构</summary>
public class OpenAIResponsesResponse
{
    /// <summary>响应编号</summary>
    public String? Id { get; set; }

    /// <summary>对象类型。固定 response</summary>
    public String? Object { get; set; } = "response";

    /// <summary>创建时间（Unix 秒）</summary>
    public Int64 CreatedAt { get; set; }

    /// <summary>状态。completed/incomplete/failed/in_progress</summary>
    public String? Status { get; set; }

    /// <summary>模型编码</summary>
    public String? Model { get; set; }

    /// <summary>错误信息</summary>
    public Object? Error { get; set; }

    /// <summary>未完成详情</summary>
    public Object? IncompleteDetails { get; set; }

    /// <summary>系统指令</summary>
    public String? Instructions { get; set; }

    /// <summary>最大输出 Token 数</summary>
    public Int32? MaxOutputTokens { get; set; }

    /// <summary>输出项列表</summary>
    public IList<OpenAIResponsesOutputItem>? Output { get; set; }

    /// <summary>是否允许并行工具调用</summary>
    public Boolean? ParallelToolCalls { get; set; }

    /// <summary>上一轮响应编号</summary>
    public String? PreviousResponseId { get; set; }

    /// <summary>推理配置</summary>
    public Object? Reasoning { get; set; }

    /// <summary>是否存储</summary>
    public Boolean? Store { get; set; }

    /// <summary>温度</summary>
    public Double? Temperature { get; set; }

    /// <summary>文本输出配置</summary>
    public Object? Text { get; set; }

    /// <summary>工具选择策略</summary>
    public Object? ToolChoice { get; set; }

    /// <summary>工具定义</summary>
    public IList<Object>? Tools { get; set; }

    /// <summary>核采样</summary>
    public Double? TopP { get; set; }

    /// <summary>截断策略</summary>
    public String? Truncation { get; set; }

    /// <summary>用量</summary>
    public OpenAIResponsesUsage? Usage { get; set; }

    /// <summary>用户标识</summary>
    public String? User { get; set; }

    /// <summary>请求元数据</summary>
    public IDictionary<String, String>? Metadata { get; set; }

    /// <summary>从内部统一响应构建 Responses 响应</summary>
    /// <param name="response">内部响应</param>
    /// <param name="request">原始 Responses 请求，可为 null</param>
    /// <returns>Responses 响应</returns>
    public static OpenAIResponsesResponse From(ChatResponse response, OpenAIResponsesRequest? request = null)
    {
        var id = response.Id != null && response.Id.StartsWith("resp_") ? response.Id : $"resp_{Guid.NewGuid():N}";
        var output = new List<OpenAIResponsesOutputItem>();
        var incomplete = false;
        var incompleteReason = "max_output_tokens";

        if (response.Messages != null)
        {
            foreach (var choice in response.Messages)
            {
                var msg = choice.Message ?? choice.Delta;
                if (msg == null) continue;

                if (!msg.ReasoningContent.IsNullOrEmpty())
                {
                    output.Add(new OpenAIResponsesOutputItem
                    {
                        Type = "reasoning",
                        Id = $"rs_{Guid.NewGuid():N}",
                        Status = "completed",
                        Summary = [new OpenAIResponsesSummary { Type = "summary_text", Text = msg.ReasoningContent }],
                    });
                }

                if (msg.ToolCalls is { Count: > 0 })
                {
                    foreach (var tc in msg.ToolCalls)
                    {
                        output.Add(new OpenAIResponsesOutputItem
                        {
                            Type = "function_call",
                            Id = $"fc_{Guid.NewGuid():N}",
                            CallId = tc.Id,
                            Name = tc.Function?.Name,
                            Arguments = tc.Function?.Arguments,
                            Status = "completed",
                        });
                    }
                }

                var content = msg.Content is String s ? s : msg.Content?.ToString();
                if (!content.IsNullOrEmpty() || !msg.Refusal.IsNullOrEmpty())
                {
                    var parts = new List<OpenAIResponsesContent>();
                    if (!msg.Refusal.IsNullOrEmpty())
                        parts.Add(new OpenAIResponsesContent { Type = "refusal", Refusal = msg.Refusal });
                    if (!content.IsNullOrEmpty())
                        parts.Add(new OpenAIResponsesContent { Type = "output_text", Text = content, Annotations = msg.Annotations ?? [] });

                    output.Add(new OpenAIResponsesOutputItem
                    {
                        Type = "message",
                        Id = $"msg_{Guid.NewGuid():N}",
                        Status = "completed",
                        Role = "assistant",
                        Content = parts,
                    });
                }

                if (choice.FinishReason == FinishReason.Length)
                {
                    incomplete = true;
                    incompleteReason = "max_output_tokens";
                }
                else if (choice.FinishReason == FinishReason.ContentFilter)
                {
                    incomplete = true;
                    incompleteReason = "content_filter";
                }
            }
        }

        var result = new OpenAIResponsesResponse
        {
            Id = id,
            CreatedAt = OpenAIResponsesJson.ToUnixSeconds(response.Created > DateTimeOffset.MinValue ? response.Created : DateTimeOffset.UtcNow),
            Status = incomplete ? "incomplete" : "completed",
            Model = response.Model,
            Instructions = request?.Instructions,
            MaxOutputTokens = request?.MaxOutputTokens,
            Output = output,
            ParallelToolCalls = request?.ParallelToolCalls,
            PreviousResponseId = request?.PreviousResponseId,
            Reasoning = request?.Reasoning,
            Store = request?.Store,
            Temperature = request?.Temperature,
            Text = request?.Text,
            ToolChoice = request?.ToolChoice,
            Tools = request?.Tools,
            TopP = request?.TopP,
            Truncation = request?.Truncation,
            User = request?.User,
            Metadata = request?.Metadata,
        };

        if (incomplete)
            result.IncompleteDetails = new Dictionary<String, Object?> { ["reason"] = incompleteReason };

        if (response.Usage != null) result.Usage = OpenAIResponsesUsage.From(response.Usage);

        return result;
    }

    /// <summary>转换为内部统一 ChatResponse</summary>
    /// <returns>统一响应</returns>
    public ChatResponse ToChatResponse()
    {
        var response = new ChatResponse
        {
            Id = Id,
            Object = "chat.completion",
            Created = CreatedAt > 0 ? new DateTimeOffset(1970, 1, 1, 0, 0, 0, TimeSpan.Zero).AddSeconds(CreatedAt) : DateTimeOffset.UtcNow,
            Model = Model,
        };

        var textParts = new List<String>();
        var refusalParts = new List<String>();
        var reasoningParts = new List<String>();
        var annotations = new List<Object>();
        var toolCalls = new List<ToolCall>();

        if (Output != null)
        {
            foreach (var item in Output)
            {
                if (item.Type == "reasoning" && item.Summary != null)
                {
                    foreach (var summary in item.Summary)
                    {
                        if (!summary.Text.IsNullOrEmpty()) reasoningParts.Add(summary.Text!);
                    }
                }
                else if (item.Type == "message" && item.Content != null)
                {
                    foreach (var part in item.Content)
                    {
                        if (part.Type == "output_text" && !part.Text.IsNullOrEmpty())
                        {
                            textParts.Add(part.Text!);
                            if (part.Annotations is { Count: > 0 }) annotations.AddRange(part.Annotations);
                        }
                        else if (part.Type == "refusal" && !part.Refusal.IsNullOrEmpty()) refusalParts.Add(part.Refusal!);
                    }
                }
                else if (item.Type == "function_call")
                {
                    toolCalls.Add(new ToolCall
                    {
                        Id = item.CallId ?? item.Id ?? "",
                        Type = "function",
                        Function = new FunctionCall { Name = item.Name, Arguments = item.Arguments ?? "{}" },
                    });
                }
            }
        }

        var incompleteReason = Status == "incomplete" && IncompleteDetails is IDictionary<String, Object> details && details.TryGetValue("reason", out var reason)
            ? reason as String
            : null;
        var finish = toolCalls.Count > 0
            ? FinishReason.ToolCalls
            : incompleteReason.EqualIgnoreCase("content_filter")
                ? FinishReason.ContentFilter
                : Status == "incomplete" ? FinishReason.Length : FinishReason.Stop;
        var choice = response.Add(textParts.Count > 0 ? String.Join("", textParts) : null,
            reasoningParts.Count > 0 ? String.Join("", reasoningParts) : null,
            finish);
        if (refusalParts.Count > 0)
        {
            choice.Message ??= new ChatMessage { Role = "assistant" };
            choice.Message.Refusal = String.Join("", refusalParts);
        }
        if (annotations.Count > 0)
        {
            choice.Message ??= new ChatMessage { Role = "assistant" };
            choice.Message.Annotations = annotations;
        }
        if (toolCalls.Count > 0)
        {
            choice.Message ??= new ChatMessage { Role = "assistant" };
            choice.Message.ToolCalls = toolCalls;
        }

        if (Usage != null)
        {
            response.Usage = new UsageDetails
            {
                InputTokens = Usage.InputTokens,
                OutputTokens = Usage.OutputTokens,
                TotalTokens = Usage.TotalTokens,
                CachedInputTokens = Usage.InputTokensDetails?.CachedTokens ?? 0,
                ReasoningTokens = Usage.OutputTokensDetails?.ReasoningTokens ?? 0,
            };
        }

        return response;
    }

    /// <summary>序列化为 snake_case JSON</summary>
    /// <returns>JSON 字符串</returns>
    public String ToJson() => OpenAIResponsesJson.Serialize(this);
}

/// <summary>Responses 输出项</summary>
public class OpenAIResponsesOutputItem
{
    /// <summary>类型。message/reasoning/function_call</summary>
    public String? Type { get; set; }

    /// <summary>输出项编号</summary>
    public String? Id { get; set; }

    /// <summary>状态</summary>
    public String? Status { get; set; }

    /// <summary>角色</summary>
    public String? Role { get; set; }

    /// <summary>内容分片</summary>
    public IList<OpenAIResponsesContent>? Content { get; set; }

    /// <summary>工具调用编号</summary>
    public String? CallId { get; set; }

    /// <summary>工具名称</summary>
    public String? Name { get; set; }

    /// <summary>工具参数 JSON 字符串</summary>
    public String? Arguments { get; set; }

    /// <summary>推理摘要</summary>
    public IList<OpenAIResponsesSummary>? Summary { get; set; }
}

/// <summary>Responses 输出内容分片</summary>
public class OpenAIResponsesContent
{
    /// <summary>类型。output_text/refusal</summary>
    public String? Type { get; set; }

    /// <summary>文本</summary>
    public String? Text { get; set; }

    /// <summary>拒答内容</summary>
    public String? Refusal { get; set; }

    /// <summary>注解</summary>
    public IList<Object>? Annotations { get; set; }
}

/// <summary>Responses 推理摘要</summary>
public class OpenAIResponsesSummary
{
    /// <summary>类型。summary_text</summary>
    public String? Type { get; set; }

    /// <summary>摘要文本</summary>
    public String? Text { get; set; }
}

/// <summary>Responses 用量</summary>
public class OpenAIResponsesUsage
{
    /// <summary>输入 Token</summary>
    public Int32 InputTokens { get; set; }

    /// <summary>输入 Token 明细</summary>
    public OpenAIResponsesInputTokensDetails? InputTokensDetails { get; set; }

    /// <summary>输出 Token</summary>
    public Int32 OutputTokens { get; set; }

    /// <summary>输出 Token 明细</summary>
    public OpenAIResponsesOutputTokensDetails? OutputTokensDetails { get; set; }

    /// <summary>总 Token</summary>
    public Int32 TotalTokens { get; set; }

    /// <summary>从内部用量转换</summary>
    /// <param name="usage">内部用量</param>
    /// <returns>Responses 用量</returns>
    public static OpenAIResponsesUsage From(UsageDetails usage) => new()
    {
        InputTokens = usage.InputTokens,
        OutputTokens = usage.OutputTokens,
        TotalTokens = usage.TotalTokens,
        InputTokensDetails = new OpenAIResponsesInputTokensDetails { CachedTokens = usage.CachedInputTokens },
        OutputTokensDetails = new OpenAIResponsesOutputTokensDetails { ReasoningTokens = usage.ReasoningTokens },
    };
}

/// <summary>Responses 输入 Token 明细</summary>
public class OpenAIResponsesInputTokensDetails
{
    /// <summary>缓存命中 Token</summary>
    public Int32 CachedTokens { get; set; }
}

/// <summary>Responses 输出 Token 明细</summary>
public class OpenAIResponsesOutputTokensDetails
{
    /// <summary>推理 Token</summary>
    public Int32 ReasoningTokens { get; set; }
}

/// <summary>Responses JSON 序列化选项</summary>
internal static class OpenAIResponsesJson
{
    private static readonly DateTimeOffset _epoch = new(1970, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly IJsonHost _host = AiClientBase.GetDefaultJsonHost();
    private static readonly JsonOptions _options = new()
    {
        PropertyNaming = PropertyNaming.SnakeCaseLower,
        IgnoreNullValues = true,
    };

    /// <summary>序列化为 snake_case JSON</summary>
    public static String Serialize(Object value) => _host.Write(value, _options) ?? "";

    /// <summary>DateTimeOffset 转 Unix 秒（兼容 net45）</summary>
    public static Int64 ToUnixSeconds(DateTimeOffset time) => (Int64)(time.ToUniversalTime() - _epoch).TotalSeconds;
}

/// <summary>Responses 流式事件编码器。将内部 ChatStreamEvent 转为 response.* SSE 事件</summary>
public class OpenAIResponsesStreamEncoder
{
    private sealed class OutputState
    {
        public OpenAIResponsesOutputItem Item { get; set; } = new();
        public Int32 Index { get; set; }
        public Boolean ArgumentsDeltaSent { get; set; }
    }

    private readonly String _id;
    private readonly String? _model;
    private readonly OpenAIResponsesRequest? _request;
    private readonly Int64 _createdAt;
    private readonly List<OutputState> _outputs = [];
    private readonly Dictionary<String, OutputState> _toolStates = [];
    private OutputState? _textState;
    private OutputState? _reasoningState;
    private readonly System.Text.StringBuilder _text = new();
    private readonly System.Text.StringBuilder _reasoning = new();
    private UsageDetails? _usage;
    private String? _finishReason;
    private Int32 _sequence;
    private Boolean _completed;
    private Boolean _failed;

    /// <summary>用响应编号、模型与原始请求初始化编码器</summary>
    /// <param name="id">响应编号</param>
    /// <param name="model">模型编码</param>
    /// <param name="request">原始请求</param>
    public OpenAIResponsesStreamEncoder(String id, String? model, OpenAIResponsesRequest? request = null)
    {
        // Responses API 的响应编号以 resp_ 开头，网关内部用 chatcmpl- 前缀，这里统一补齐
        _id = id != null && id.StartsWith("resp_") ? id : $"resp_{Guid.NewGuid():N}";
        _model = model;
        _request = request;
        _createdAt = OpenAIResponsesJson.ToUnixSeconds(DateTimeOffset.UtcNow);
    }

    /// <summary>生成流开始事件（response.created + response.in_progress）</summary>
    /// <returns>SSE 字符串列表</returns>
    public IList<String> Start() =>
    [
        Event("response.created", new { type = "response.created", response = BuildResponse("in_progress") }),
        Event("response.in_progress", new { type = "response.in_progress", response = BuildResponse("in_progress") }),
    ];

    /// <summary>处理单个内部事件</summary>
    /// <param name="ev">内部流式事件</param>
    /// <returns>SSE 字符串列表</returns>
    public IList<String> OnEvent(ChatStreamEvent ev)
    {
        var events = new List<String>();
        // 成功完成或失败后都是终态，晚到事件不再输出，避免 terminal 事件之后再有帧。
        if (_completed || _failed) return events;
        // 服务端工具循环已执行的内部工具事件只属于 Web 轨迹，不能编码成客户端 function_call 输出项。
        if (ev.IsInternal && ev.Type is "tool_call_start" or "tool_call_done" or "tool_call_error") return events;

        if (ev.Usage != null) _usage = ev.Usage;

        switch (ev.Type)
        {
            case "content_delta":
                EnsureText(events);
                _text.Append(ev.Content);
                events.Add(Event("response.output_text.delta", new
                {
                    type = "response.output_text.delta",
                    item_id = _textState!.Item.Id,
                    output_index = _textState.Index,
                    content_index = 0,
                    delta = ev.Content,
                    sequence_number = _sequence++,
                }));
                break;
            case "thinking_delta":
                EnsureReasoning(events);
                _reasoning.Append(ev.Content);
                events.Add(Event("response.reasoning_summary_text.delta", new
                {
                    type = "response.reasoning_summary_text.delta",
                    item_id = _reasoningState!.Item.Id,
                    output_index = _reasoningState.Index,
                    summary_index = 0,
                    delta = ev.Content,
                    sequence_number = _sequence++,
                }));
                break;
            case "tool_call_start":
                CloseText(events);
                var state = AddToolCall(ev.ToolCallId, ev.Name, ev.Arguments, events);
                if (!ev.Arguments.IsNullOrEmpty() && !state.ArgumentsDeltaSent)
                {
                    events.Add(Event("response.function_call_arguments.delta", new
                    {
                        type = "response.function_call_arguments.delta",
                        item_id = state.Item.Id,
                        output_index = state.Index,
                        delta = ev.Arguments,
                        sequence_number = _sequence++,
                    }));
                    state.ArgumentsDeltaSent = true;
                }
                break;
            case "tool_call_done":
            case "tool_call_error":
                if (ev.ToolCallId != null && _toolStates.TryGetValue(ev.ToolCallId, out var done))
                {
                    // 透传模式下 start 仅作标记，完整参数由 done.Result 携带；已发过参数增量时 done.Result 是工具结果，不能当参数
                    var arguments = ev.Arguments;
                    if (arguments.IsNullOrEmpty() && !done.ArgumentsDeltaSent) arguments = ev.Result;
                    if (!arguments.IsNullOrEmpty()) done.Item.Arguments = arguments;
                    if (!arguments.IsNullOrEmpty() && !done.ArgumentsDeltaSent)
                    {
                        events.Add(Event("response.function_call_arguments.delta", new
                        {
                            type = "response.function_call_arguments.delta",
                            item_id = done.Item.Id,
                            output_index = done.Index,
                            delta = arguments,
                            sequence_number = _sequence++,
                        }));
                        done.ArgumentsDeltaSent = true;
                    }
                    done.Item.Status = ev.Type == "tool_call_error" ? "incomplete" : "completed";
                    events.Add(Event("response.function_call_arguments.done", new
                    {
                        type = "response.function_call_arguments.done",
                        item_id = done.Item.Id,
                        output_index = done.Index,
                        arguments = done.Item.Arguments,
                        sequence_number = _sequence++,
                    }));
                    events.Add(Event("response.output_item.done", new
                    {
                        type = "response.output_item.done",
                        output_index = done.Index,
                        item = done.Item,
                        sequence_number = _sequence++,
                    }));
                }
                break;
            case "message_done":
                _finishReason = ev.FinishReason;
                Complete(events);
                break;
            case "error":
                // 错误事件即失败终态：只发一次 error，Complete 不再补 response.completed/incomplete。
                _failed = true;
                events.Add(Event("error", new
                {
                    type = "error",
                    code = ev.Code,
                    message = ev.Message,
                    retry_after = ev.RetryAfterSeconds,
                    sequence_number = _sequence++,
                }));
                break;
        }

        return events;
    }

    /// <summary>生成完成事件（幂等）</summary>
    /// <returns>SSE 字符串列表</returns>
    public IList<String> Complete()
    {
        var events = new List<String>();
        Complete(events);
        return events;
    }

    private void Complete(List<String> events)
    {
        if (_completed || _failed) return;
        _completed = true;

        CloseText(events);
        CloseReasoning(events);

        // max_output_tokens / content_filter 属于未完成响应，官方使用 response.incomplete 事件并携带 incomplete_details
        var incomplete = _finishReason.EqualIgnoreCase("length", "content_filter");
        var status = incomplete ? "incomplete" : "completed";
        var name = incomplete ? "response.incomplete" : "response.completed";
        events.Add(Event(name, new
        {
            type = name,
            response = BuildResponse(status),
            sequence_number = _sequence++,
        }));
    }

    private void EnsureText(List<String> events)
    {
        if (_textState != null) return;

        var state = new OutputState
        {
            Index = _outputs.Count,
            Item = new OpenAIResponsesOutputItem
            {
                Type = "message",
                Id = $"msg_{Guid.NewGuid():N}",
                Status = "in_progress",
                Role = "assistant",
                Content = [new OpenAIResponsesContent { Type = "output_text", Text = "", Annotations = [] }],
            },
        };
        _outputs.Add(state);
        _textState = state;

        events.Add(Event("response.output_item.added", new
        {
            type = "response.output_item.added",
            output_index = state.Index,
            item = state.Item,
            sequence_number = _sequence++,
        }));
        events.Add(Event("response.content_part.added", new
        {
            type = "response.content_part.added",
            item_id = state.Item.Id,
            output_index = state.Index,
            content_index = 0,
            part = state.Item.Content![0],
            sequence_number = _sequence++,
        }));
    }

    private void EnsureReasoning(List<String> events)
    {
        if (_reasoningState != null) return;

        var state = new OutputState
        {
            Index = _outputs.Count,
            Item = new OpenAIResponsesOutputItem
            {
                Type = "reasoning",
                Id = $"rs_{Guid.NewGuid():N}",
                Status = "in_progress",
                Summary = [new OpenAIResponsesSummary { Type = "summary_text", Text = "" }],
            },
        };
        _outputs.Add(state);
        _reasoningState = state;

        events.Add(Event("response.output_item.added", new
        {
            type = "response.output_item.added",
            output_index = state.Index,
            item = state.Item,
            sequence_number = _sequence++,
        }));
        events.Add(Event("response.reasoning_summary_part.added", new
        {
            type = "response.reasoning_summary_part.added",
            item_id = state.Item.Id,
            output_index = state.Index,
            summary_index = 0,
            part = state.Item.Summary![0],
            sequence_number = _sequence++,
        }));
    }

    private void CloseText(List<String> events)
    {
        if (_textState == null) return;

        var state = _textState;
        state.Item.Status = "completed";
        state.Item.Content![0].Text = _text.ToString();
        events.Add(Event("response.output_text.done", new
        {
            type = "response.output_text.done",
            item_id = state.Item.Id,
            output_index = state.Index,
            content_index = 0,
            text = _text.ToString(),
            sequence_number = _sequence++,
        }));
        events.Add(Event("response.content_part.done", new
        {
            type = "response.content_part.done",
            item_id = state.Item.Id,
            output_index = state.Index,
            content_index = 0,
            part = state.Item.Content[0],
            sequence_number = _sequence++,
        }));
        events.Add(Event("response.output_item.done", new
        {
            type = "response.output_item.done",
            output_index = state.Index,
            item = state.Item,
            sequence_number = _sequence++,
        }));
        _textState = null;
    }

    private void CloseReasoning(List<String> events)
    {
        if (_reasoningState == null) return;

        var state = _reasoningState;
        state.Item.Status = "completed";
        state.Item.Summary![0].Text = _reasoning.ToString();
        events.Add(Event("response.reasoning_summary_text.done", new
        {
            type = "response.reasoning_summary_text.done",
            item_id = state.Item.Id,
            output_index = state.Index,
            summary_index = 0,
            text = _reasoning.ToString(),
            sequence_number = _sequence++,
        }));
        events.Add(Event("response.reasoning_summary_part.done", new
        {
            type = "response.reasoning_summary_part.done",
            item_id = state.Item.Id,
            output_index = state.Index,
            summary_index = 0,
            part = state.Item.Summary[0],
            sequence_number = _sequence++,
        }));
        events.Add(Event("response.output_item.done", new
        {
            type = "response.output_item.done",
            output_index = state.Index,
            item = state.Item,
            sequence_number = _sequence++,
        }));
        _reasoningState = null;
    }

    private OutputState AddToolCall(String? callId, String? name, String? arguments, List<String> events)
    {
        var key = callId ?? name ?? Guid.NewGuid().ToString("N");
        if (_toolStates.TryGetValue(key, out var existing))
        {
            // 同一次工具调用先发无参 start 打破 SSE 静默，随后由工具层补发完整参数；
            // 这里更新输出项，保证 arguments.done 与 response.completed 都携带完整参数
            if (!arguments.IsNullOrEmpty()) existing.Item.Arguments = arguments;
            return existing;
        }

        var state = new OutputState
        {
            Index = _outputs.Count,
            Item = new OpenAIResponsesOutputItem
            {
                Type = "function_call",
                Id = $"fc_{Guid.NewGuid():N}",
                CallId = callId,
                Name = name,
                Arguments = arguments ?? "",
                Status = "in_progress",
            },
        };
        _outputs.Add(state);
        _toolStates[key] = state;

        events.Add(Event("response.output_item.added", new
        {
            type = "response.output_item.added",
            output_index = state.Index,
            item = state.Item,
            sequence_number = _sequence++,
        }));

        return state;
    }

    private OpenAIResponsesResponse BuildResponse(String status)
    {
        var response = new OpenAIResponsesResponse
        {
            Id = _id,
            CreatedAt = _createdAt,
            Status = status,
            Model = _model,
            Instructions = _request?.Instructions,
            MaxOutputTokens = _request?.MaxOutputTokens,
            Output = _outputs.Select(e => e.Item).ToList(),
            ParallelToolCalls = _request?.ParallelToolCalls,
            PreviousResponseId = _request?.PreviousResponseId,
            Reasoning = _request?.Reasoning,
            Store = _request?.Store,
            Temperature = _request?.Temperature,
            Text = _request?.Text,
            ToolChoice = _request?.ToolChoice,
            Tools = _request?.Tools,
            TopP = _request?.TopP,
            Truncation = _request?.Truncation,
            User = _request?.User,
            Metadata = _request?.Metadata,
        };
        if (status == "incomplete")
            response.IncompleteDetails = new Dictionary<String, Object?> { ["reason"] = _finishReason.EqualIgnoreCase("content_filter") ? "content_filter" : "max_output_tokens" };
        if (_usage != null) response.Usage = OpenAIResponsesUsage.From(_usage);
        return response;
    }

    private static String Event(String name, Object data) => $"event: {name}\ndata: {OpenAIResponsesJson.Serialize(data)}\n\n";
}
