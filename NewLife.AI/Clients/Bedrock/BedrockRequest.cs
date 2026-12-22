using System.Runtime.Serialization;
using NewLife.AI.Models;
using NewLife.Serialization;

namespace NewLife.AI.Clients.Bedrock;

/// <summary>AWS Bedrock Converse API 请求体。兼容 https://docs.aws.amazon.com/bedrock/latest/userguide/conversation-api.html 协议，同时实现 IChatRequest 可直接作为统一请求传递</summary>
/// <remarks>
/// Bedrock Converse API 的主要特点：
/// <list type="bullet">
/// <item>支持 Claude、Llama、Mistral 等多种模型</item>
/// <item>使用 AWS SigV4 签名认证，而非 Bearer Token</item>
/// <item>system 消息为独立的顶级字段数组，不在 messages 中</item>
/// <item>推理配置通过顶级 inferenceConfig 字段传递</item>
/// <item>工具定义通过顶级 toolConfig 字段传递</item>
/// </list>
/// </remarks>
public class BedrockRequest : IChatRequest
{
    #region 属性
    /// <summary>模型编码（不包括版本号）</summary>
    [IgnoreDataMember]
    public String? Model { get; set; }

    /// <summary>系统提示词数组。每项包含 text 字段</summary>
    public IList<BedrockSystemContent>? System { get; set; }

    /// <summary>消息列表。role 为 user / assistant</summary>
    public IList<BedrockMessage> Messages { get; set; } = [];

    /// <summary>推理配置</summary>
    public BedrockInferenceConfig? InferenceConfig { get; set; }

    /// <summary>工具配置</summary>
    public BedrockToolConfig? ToolConfig { get; set; }

    /// <summary>模型专属附加请求字段。Converse 不原生支持的参数（如 Claude thinking）经此透传</summary>
    public IDictionary<String, Object>? AdditionalModelRequestFields { get; set; }
    #endregion

    #region IChatRequest 适配
    /// <summary>是否流式输出</summary>
    [IgnoreDataMember]
    public Boolean Stream { get; set; }

    /// <summary>消息列表适配。合并 System + Messages 转换为 ChatMessage</summary>
    [IgnoreDataMember]
    private IList<ChatMessage>? _chatMessages;

    /// <summary>消息列表适配</summary>
    [IgnoreDataMember]
    IList<ChatMessage> IChatRequest.Messages
    {
        get
        {
            if (_chatMessages == null)
            {
                var messages = new List<ChatMessage>();
                if (System != null)
                {
                    var systemText = String.Join("", System.Select(s => s.Text));
                    if (!String.IsNullOrEmpty(systemText))
                        messages.Add(new ChatMessage { Role = "system", Content = systemText });
                }
                foreach (var msg in Messages)
                {
                    messages.Add(new ChatMessage
                    {
                        Role = msg.Role,
                        Content = msg.Content != null
                            ? String.Join("", msg.Content.Select(c => c.Text ?? "").Where(t => !String.IsNullOrEmpty(t)))
                            : null,
                    });
                }
                _chatMessages = messages;
            }
            return _chatMessages;
        }
        set => _chatMessages = value;
    }

    /// <summary>温度适配</summary>
    [IgnoreDataMember]
    Double? IChatRequest.Temperature
    {
        get => InferenceConfig?.Temperature;
        set { InferenceConfig ??= new BedrockInferenceConfig(); InferenceConfig.Temperature = value; }
    }

    /// <summary>核采样适配</summary>
    [IgnoreDataMember]
    Double? IChatRequest.TopP
    {
        get => InferenceConfig?.TopP;
        set { InferenceConfig ??= new BedrockInferenceConfig(); InferenceConfig.TopP = value; }
    }

    /// <summary>最大生成令牌数适配</summary>
    [IgnoreDataMember]
    Int32? IChatRequest.MaxTokens
    {
        get => InferenceConfig?.MaxTokens;
        set { InferenceConfig ??= new BedrockInferenceConfig(); InferenceConfig.MaxTokens = value; }
    }

    /// <summary>停止词列表适配</summary>
    [IgnoreDataMember]
    IList<String>? IChatRequest.Stop
    {
        get => InferenceConfig?.StopSequences;
        set { InferenceConfig ??= new BedrockInferenceConfig(); InferenceConfig.StopSequences = value; }
    }

    /// <summary>可用工具列表适配</summary>
    [IgnoreDataMember]
    IList<ChatTool>? IChatRequest.Tools { get; set; }

    /// <summary>Top-K 采样</summary>
    [IgnoreDataMember]
    public Int32? TopK { get; set; }

    /// <summary>存在惩罚</summary>
    [IgnoreDataMember]
    public Double? PresencePenalty { get; set; }

    /// <summary>频率惩罚</summary>
    [IgnoreDataMember]
    public Double? FrequencyPenalty { get; set; }

    /// <summary>随机种子。固定后模型对相同输入产生确定性输出，便于复现与测试</summary>
    [IgnoreDataMember]
    public Int32? Seed { get; set; }

    /// <summary>工具选择策略</summary>
    [IgnoreDataMember]
    public Object? ToolChoice { get; set; }

    /// <summary>用户标识</summary>
    [IgnoreDataMember]
    public String? User { get; set; }

    /// <summary>推理强度</summary>
    [IgnoreDataMember]
    public String? ReasoningEffort { get; set; }

    /// <summary>是否启用思考模式</summary>
    [IgnoreDataMember]
    public Boolean? EnableThinking { get; set; }

    /// <summary>响应格式</summary>
    [IgnoreDataMember]
    public Object? ResponseFormat { get; set; }

    /// <summary>是否允许并行工具调用</summary>
    [IgnoreDataMember]
    public Boolean? ParallelToolCalls { get; set; }

    /// <summary>用户编号。内部管道传递</summary>
    [IgnoreDataMember]
    public String? UserId { get; set; }

    /// <summary>会话编号。内部管道传递</summary>
    [IgnoreDataMember]
    public String? ConversationId { get; set; }

    /// <summary>扩展数据</summary>
    [IgnoreDataMember]
    public IDictionary<String, Object?> Items { get; set; } = new Dictionary<String, Object?>();

    /// <summary>索引器</summary>
    [IgnoreDataMember]
    public Object? this[String key] { get => Items.TryGetValue(key, out var value) ? value : null; set => Items[key] = value; }
    #endregion

    #region 转换
    /// <summary>从内部统一 ChatRequest 构建 Bedrock Converse API 请求</summary>
    /// <param name="request">内部统一请求</param>
    /// <returns>可直接 ToJson 序列化的 Bedrock 请求</returns>
    public static BedrockRequest FromChatRequest(IChatRequest request)
    {
        var result = new BedrockRequest { Model = request.Model };

        // 分离 system 消息和普通消息
        var messages = new List<BedrockMessage>();
        var systemContents = new List<BedrockSystemContent>();

        if (request.Messages != null)
        {
            foreach (var msg in request.Messages)
            {
                if (msg.Role == "system")
                {
                    var content = AIContentHelper.GetText(msg);
                    if (!String.IsNullOrEmpty(content))
                        systemContents.Add(new BedrockSystemContent { Text = content });
                    continue;
                }

                var role = msg.Role switch
                {
                    "assistant" => "assistant",
                    "tool" => "user",
                    _ => "user",
                };

                var bmsg = new BedrockMessage { Role = role };

                if (msg.ToolCallId != null)
                {
                    // 工具结果消息 → toolResult 内容块
                    bmsg.Role = "user";
                    bmsg.Content = [
                        new BedrockContentBlock
                        {
                            ToolResult = new BedrockToolResult
                            {
                                ToolUseId = msg.ToolCallId,
                                Content = [new BedrockContentBlock { Text = msg.Content?.ToString() ?? "" }],
                            }
                        }
                    ];
                }
                else if (msg.ToolCalls != null && msg.ToolCalls.Count > 0)
                {
                    // assistant 工具调用 → toolUse 内容块
                    var contentBlocks = new List<BedrockContentBlock>();
                    if (msg.Content != null)
                        contentBlocks.Add(new BedrockContentBlock { Text = msg.Content.ToString()! });

                    foreach (var tc in msg.ToolCalls)
                    {
                        Object input = tc.Function?.Arguments != null
                            ? (JsonParser.Decode(tc.Function.Arguments) ?? new Dictionary<String, Object?>())
                            : new Dictionary<String, Object?>();

                        contentBlocks.Add(new BedrockContentBlock
                        {
                            ToolUse = new BedrockToolUse
                            {
                                ToolUseId = tc.Id ?? "",
                                Name = tc.Function?.Name ?? "",
                                Input = input,
                            }
                        });
                    }
                    bmsg.Content = contentBlocks;
                }
                else
                {
                    // 多模态图片输入：Converse API 通过 image 内容块接收 base64 图片
                    if (msg.Contents is { Count: > 0 })
                    {
                        var blocks = new List<BedrockContentBlock>();
                        foreach (var item in msg.Contents)
                        {
                            if (item is TextContent text)
                            {
                                if (!String.IsNullOrEmpty(text.Text))
                                    blocks.Add(new BedrockContentBlock { Text = text.Text });
                            }
                            else if (item is ImageContent img)
                            {
                                var data = img.Data;
                                String? dataUriMediaType = null;
                                var bytes = data is { Length: > 0 } ? Convert.ToBase64String(data) : AIContentHelper.ParseDataUri(img.Uri, out dataUriMediaType);
                                if (bytes != null)
                                {
                                    blocks.Add(new BedrockContentBlock
                                    {
                                        Image = new BedrockImage
                                        {
                                            Format = AIContentHelper.GetFormat(img.MediaType ?? dataUriMediaType),
                                            Source = new BedrockImageSource { Bytes = bytes },
                                        }
                                    });
                                }
                            }
                        }
                        if (blocks.Count > 0)
                            bmsg.Content = blocks;
                    }
                    else
                    {
                        // 普通文本消息
                        var textContent = msg.Content?.ToString();
                        if (!String.IsNullOrEmpty(textContent))
                        {
                            bmsg.Content = [new BedrockContentBlock { Text = textContent }];
                        }
                    }
                }

                messages.Add(bmsg);
            }
        }

        result.Messages = messages;
        if (systemContents.Count > 0)
            result.System = systemContents;

        // 推理配置
        var inferenceConfig = new BedrockInferenceConfig();
        if (request.MaxTokens > 0)
            inferenceConfig.MaxTokens = request.MaxTokens;
        if (request.Temperature != null)
            inferenceConfig.Temperature = request.Temperature.Value;
        if (request.TopP != null)
            inferenceConfig.TopP = request.TopP.Value;
        if (request.TopK != null)
            inferenceConfig.TopK = request.TopK.Value;
        if (request.PresencePenalty != null)
            inferenceConfig.PresencePenalty = request.PresencePenalty.Value;
        if (request.FrequencyPenalty != null)
            inferenceConfig.FrequencyPenalty = request.FrequencyPenalty.Value;
        if (request.Stop != null && request.Stop.Count > 0)
            inferenceConfig.StopSequences = request.Stop;

        if (!inferenceConfig.IsEmpty())
            result.InferenceConfig = inferenceConfig;

        // 思考模式：Claude on Bedrock 经 additionalModelRequestFields 透传 thinking（Anthropic 格式）
        // Converse 不原生支持 thinking 参数，该字段由服务端透传给模型；对不支持思考的底座模型无副作用
        if (request.EnableThinking != null)
        {
            var thinking = new Dictionary<String, Object> { ["type"] = request.EnableThinking.Value ? "enabled" : "disabled" };
            if (request.EnableThinking.Value)
            {
                var budget = request["ThinkingBudget"] as Int32? ?? 1024;
                thinking["budget_tokens"] = budget;
                if (inferenceConfig.MaxTokens != null && inferenceConfig.MaxTokens.Value <= budget)
                    inferenceConfig.MaxTokens = budget + 2048;
            }
            result.AdditionalModelRequestFields = new Dictionary<String, Object> { ["thinking"] = thinking };
        }

        // 工具配置：显式 none 时不发送工具表，避免模型仍调用；其余策略映射到 Converse toolChoice
        var disableTools = request.ToolChoice is String toolChoiceMode && toolChoiceMode.EqualIgnoreCase("none");
        if (!disableTools && request.Tools != null && request.Tools.Count > 0)
        {
            var toolList = new List<BedrockToolSpec>();
            foreach (var tool in request.Tools)
            {
                if (tool.Function == null) continue;
                toolList.Add(new BedrockToolSpec
                {
                    ToolSpec = new BedrockToolSpecDef
                    {
                        Name = tool.Function.Name ?? "",
                        Description = tool.Function.Description ?? "",
                        InputSchema = tool.Function.Parameters != null
                            ? new Dictionary<String, Object> { ["json"] = tool.Function.Parameters }
                            : new Dictionary<String, Object> { ["json"] = new { type = "object" } },
                    }
                });
            }

            if (toolList.Count > 0)
                result.ToolConfig = new BedrockToolConfig { Tools = toolList, ToolChoice = BuildToolChoice(request.ToolChoice) };
        }

        return result;
    }

    /// <summary>构建 Bedrock Converse toolChoice。支持 auto / required / 指定函数；none 由调用方省略工具表</summary>
    /// <param name="toolChoice">OpenAI 风格工具选择策略</param>
    /// <returns>Converse toolChoice 对象；未指定或无法识别时返回 null</returns>
    private static Object? BuildToolChoice(Object? toolChoice)
    {
        if (toolChoice == null) return null;

        if (toolChoice is String mode)
        {
            if (mode.EqualIgnoreCase("auto")) return new Dictionary<String, Object> { ["auto"] = new Dictionary<String, Object>() };
            if (mode.EqualIgnoreCase("required") || mode.EqualIgnoreCase("any")) return new Dictionary<String, Object> { ["any"] = new Dictionary<String, Object>() };
            return null;
        }

        var dic = toolChoice is IDictionary<String, Object?> d ? d : toolChoice.ToDictionary();
        var type = dic.TryGetValue("type", out var tv) ? tv as String : null;
        if (type.EqualIgnoreCase("function"))
        {
            IDictionary<String, Object?>? fn = null;
            if (dic.TryGetValue("function", out var f) && f != null)
                fn = f as IDictionary<String, Object?> ?? f.ToDictionary();
            if (fn != null && fn.TryGetValue("name", out var name) && name is String fnName && fnName.Length > 0)
                return new Dictionary<String, Object>
                {
                    ["tool"] = new Dictionary<String, Object> { ["name"] = fnName },
                };
        }

        return null;
    }

    /// <summary>转换为内部统一的 ChatRequest。从类型化内容块恢复 text/toolUse/toolResult（与 FromChatRequest 对称）</summary>
    /// <returns>等效的 ChatRequest 实例</returns>
    public ChatRequest ToChatRequest()
    {
        var messages = new List<ChatMessage>();

        // 将顶级 system 字段转为首条系统消息
        if (System != null)
        {
            var systemText = String.Join("", System.Select(s => s.Text));
            if (!String.IsNullOrEmpty(systemText))
                messages.Add(new ChatMessage { Role = "system", Content = systemText });
        }

        foreach (var msg in Messages)
        {
            var cm = new ChatMessage { Role = msg.Role };

            // 类型化内容块：text → Content，toolUse → ToolCalls，toolResult → ToolCallId + Content
            if (msg.Content is { Count: > 0 })
            {
                var textParts = new List<String>();
                var toolCalls = new List<ToolCall>();
                String? toolResultId = null;

                foreach (var block in msg.Content)
                {
                    if (block?.Text != null) textParts.Add(block.Text);
                    if (block?.ToolUse != null && !block.ToolUse.Name.IsNullOrEmpty())
                    {
                        toolCalls.Add(new ToolCall
                        {
                            Id = block.ToolUse.ToolUseId ?? "",
                            Type = "function",
                            Function = new FunctionCall
                            {
                                Name = block.ToolUse.Name,
                                Arguments = block.ToolUse.Input != null ? block.ToolUse.Input.ToJson() : null,
                            },
                        });
                    }
                    if (block?.ToolResult != null)
                    {
                        toolResultId = block.ToolResult.ToolUseId;
                        foreach (var sub in block.ToolResult.Content ?? [])
                        {
                            if (sub?.Text != null) textParts.Add(sub.Text);
                        }
                    }
                }

                if (toolResultId != null) cm.ToolCallId = toolResultId;
                if (toolCalls.Count > 0) cm.ToolCalls = toolCalls;
                var text = String.Join("", textParts);
                if (!text.IsNullOrEmpty()) cm.Content = text;
            }

            messages.Add(cm);
        }

        return new ChatRequest
        {
            Model = Model,
            Messages = messages,
            MaxTokens = InferenceConfig?.MaxTokens,
            Temperature = InferenceConfig?.Temperature,
            TopP = InferenceConfig?.TopP,
            Stop = InferenceConfig?.StopSequences,
        };
    }
    #endregion
}

/// <summary>Bedrock 系统内容块</summary>
public class BedrockSystemContent
{
    /// <summary>文本内容</summary>
    public String? Text { get; set; }
}

/// <summary>Bedrock 消息</summary>
public class BedrockMessage
{
    /// <summary>角色。user / assistant</summary>
    public String Role { get; set; } = "";

    /// <summary>消息内容块列表</summary>
    public IList<BedrockContentBlock>? Content { get; set; }
}

/// <summary>Bedrock 内容块。通用容器，包含 text / toolUse / toolResult / image</summary>
public class BedrockContentBlock
{
    /// <summary>文本内容</summary>
    public String? Text { get; set; }

    /// <summary>工具调用内容</summary>
    public BedrockToolUse? ToolUse { get; set; }

    /// <summary>工具结果内容</summary>
    public BedrockToolResult? ToolResult { get; set; }

    /// <summary>图片内容</summary>
    public BedrockImage? Image { get; set; }
}

/// <summary>Bedrock 图片内容块。对应 Converse API 的 {"image":{...}} 结构</summary>
public class BedrockImage
{
    /// <summary>图片格式。png/jpeg/gif/webp</summary>
    public String? Format { get; set; }

    /// <summary>图片源</summary>
    public BedrockImageSource? Source { get; set; }
}

/// <summary>Bedrock 图片源</summary>
public class BedrockImageSource
{
    /// <summary>base64 编码的图片字节</summary>
    public String? Bytes { get; set; }
}

/// <summary>Bedrock 工具调用</summary>
public class BedrockToolUse
{
    /// <summary>工具调用编号</summary>
    public String? ToolUseId { get; set; }

    /// <summary>工具名称</summary>
    public String? Name { get; set; }

    /// <summary>工具调用输入参数。反序列化后为 IDictionary</summary>
    public Object? Input { get; set; }
}

/// <summary>Bedrock 工具结果</summary>
public class BedrockToolResult
{
    /// <summary>关联的工具调用编号</summary>
    public String? ToolUseId { get; set; }

    /// <summary>工具结果内容</summary>
    public IList<BedrockContentBlock>? Content { get; set; }
}

/// <summary>Bedrock 推理配置</summary>
public class BedrockInferenceConfig
{
    /// <summary>最大生成令牌数</summary>
    public Int32? MaxTokens { get; set; }

    /// <summary>温度。0~1</summary>
    public Double? Temperature { get; set; }

    /// <summary>核采样。0~1</summary>
    public Double? TopP { get; set; }

    /// <summary>Top-K 采样</summary>
    public Int32? TopK { get; set; }

    /// <summary>存在惩罚。正值鼓励话题多样性</summary>
    public Double? PresencePenalty { get; set; }

    /// <summary>频率惩罚。正值抑制重复内容</summary>
    public Double? FrequencyPenalty { get; set; }

    /// <summary>停止序列</summary>
    public IList<String>? StopSequences { get; set; }

    /// <summary>判断配置是否为空</summary>
    public Boolean IsEmpty() =>
        MaxTokens == null &&
        Temperature == null &&
        TopP == null &&
        TopK == null &&
        PresencePenalty == null &&
        FrequencyPenalty == null &&
        (StopSequences == null || StopSequences.Count == 0);
}

/// <summary>Bedrock 工具配置</summary>
public class BedrockToolConfig
{
    /// <summary>工具列表</summary>
    public IList<BedrockToolSpec>? Tools { get; set; }

    /// <summary>工具选择策略。auto/any/tool</summary>
    public Object? ToolChoice { get; set; }
}

/// <summary>Bedrock 单个工具规范</summary>
public class BedrockToolSpec
{
    /// <summary>工具定义</summary>
    public BedrockToolSpecDef? ToolSpec { get; set; }
}

/// <summary>Bedrock 工具定义详情</summary>
public class BedrockToolSpecDef
{
    /// <summary>工具名称</summary>
    public String? Name { get; set; }

    /// <summary>工具描述</summary>
    public String? Description { get; set; }

    /// <summary>输入参数 Schema。键为 "json"，值为 JSON Schema 对象</summary>
    public Dictionary<String, Object>? InputSchema { get; set; }
}
