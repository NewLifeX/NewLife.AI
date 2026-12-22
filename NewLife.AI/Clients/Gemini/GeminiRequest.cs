using System.Runtime.Serialization;
using NewLife.AI.Models;
using NewLife.Serialization;

namespace NewLife.AI.Clients.Gemini;

/// <summary>Google Gemini generateContent 请求体。兼容 https://ai.google.dev/api/generate-content 协议（camelCase 格式），同时实现 IChatRequest 可直接作为统一请求在管道中传递</summary>
/// <remarks>
/// 与 OpenAI Chat Completions 的主要差异：
/// <list type="bullet">
/// <item>消息列表字段名为 contents，角色使用 user / model（而非 assistant）</item>
/// <item>消息内容通过 parts 数组传递</item>
/// <item>系统指令通过独立的 systemInstruction 字段传递</item>
/// <item>生成参数封装在 generationConfig 对象中</item>
/// <item>原生 API 中 stream 通过不同端点区分，此处作为自定义扩展字段</item>
/// </list>
/// </remarks>
public class GeminiRequest : IChatRequest
{
    #region 属性
    /// <summary>模型编码。Gemini 原生 API 将模型置于 URL 路径，网关场景通过请求体传递</summary>
    public String? Model { get; set; }

    /// <summary>对话内容列表。role 为 user / model</summary>
    public IList<GeminiContent> Contents { get; set; } = [];

    /// <summary>系统指令</summary>
    public GeminiContent? SystemInstruction { get; set; }

    /// <summary>生成配置</summary>
    public GeminiGenerationConfig? GenerationConfig { get; set; }

    /// <summary>是否流式输出。Gemini 原生通过不同端点区分；NewLifeAI 网关通过此字段决定是否返回 SSE 事件流</summary>
    public Boolean Stream { get; set; }

    /// <summary>工具定义列表。Gemini 格式：[{functionDeclarations:[...]}]</summary>
    public IList<Object>? Tools { get; set; }

    /// <summary>工具声明列表。仅用于 FromChatRequest 构建时临时存储，序列化时由 Tools 输出</summary>
    [IgnoreDataMember]
    internal IList<Object>? ToolDeclarations { get => Tools; set => Tools = value; }

    /// <summary>安全设置列表。Gemini 原生安全设置（[{category, threshold}]），按类别阻断有害内容</summary>
    public IList<Object>? SafetySettings { get; set; }

    /// <summary>工具配置。{functionCallingConfig:{mode:"AUTO"|"ANY"|"NONE",allowedFunctionNames:[]}}</summary>
    public Object? ToolConfig { get; set; }
    #endregion

    #region IChatRequest 适配
    /// <summary>消息列表适配。合并 SystemInstruction 与 Contents 转换为 ChatMessage</summary>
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
                if (SystemInstruction?.Parts.Count > 0)
                {
                    var sysText = String.Join("\n", SystemInstruction.Parts
                        .Where(p => !String.IsNullOrEmpty(p.Text))
                        .Select(p => p.Text!));
                    if (!String.IsNullOrEmpty(sysText))
                        messages.Add(new ChatMessage { Role = "system", Content = sysText });
                }
                foreach (var content in Contents)
                {
                    var role = content.Role == "model" ? "assistant" : (content.Role ?? "user");
                    var text = String.Join("", content.Parts.Select(p => p.Text ?? ""));
                    messages.Add(new ChatMessage { Role = role, Content = text });
                }
                _chatMessages = messages;
            }
            return _chatMessages;
        }
        set => _chatMessages = value;
    }

    /// <summary>温度适配。委托到 GenerationConfig</summary>
    [IgnoreDataMember]
    Double? IChatRequest.Temperature
    {
        get => GenerationConfig?.Temperature;
        set { GenerationConfig ??= new GeminiGenerationConfig(); GenerationConfig.Temperature = value; }
    }

    /// <summary>核采样适配</summary>
    [IgnoreDataMember]
    Double? IChatRequest.TopP
    {
        get => GenerationConfig?.TopP;
        set { GenerationConfig ??= new GeminiGenerationConfig(); GenerationConfig.TopP = value; }
    }

    /// <summary>Top-K 采样适配</summary>
    [IgnoreDataMember]
    Int32? IChatRequest.TopK
    {
        get => GenerationConfig?.TopK;
        set { GenerationConfig ??= new GeminiGenerationConfig(); GenerationConfig.TopK = value; }
    }

    /// <summary>最大生成令牌数适配</summary>
    [IgnoreDataMember]
    Int32? IChatRequest.MaxTokens
    {
        get => GenerationConfig?.MaxOutputTokens;
        set { GenerationConfig ??= new GeminiGenerationConfig(); GenerationConfig.MaxOutputTokens = value; }
    }

    /// <summary>停止词列表适配</summary>
    [IgnoreDataMember]
    IList<String>? IChatRequest.Stop
    {
        get => GenerationConfig?.StopSequences;
        set { GenerationConfig ??= new GeminiGenerationConfig(); GenerationConfig.StopSequences = value; }
    }

    /// <summary>可用工具列表缓存。入站时从原生 Tools 数组惰性转换</summary>
    [IgnoreDataMember]
    private IList<ChatTool>? _chatTools;

    /// <summary>可用工具列表适配。入站时从原生 Tools（[{functionDeclarations:[...]}]）惰性转换为 ChatTool，与 Ollama 的 _chatTools 模式一致</summary>
    [IgnoreDataMember]
    IList<ChatTool>? IChatRequest.Tools
    {
        get
        {
            // A-106：自动属性在入站时保持 null（IgnoreDataMember），工具定义在网关统一化 ToChatRequest 转换中丢失。
            // 与 Ollama 一致改为惰性转换：原生 Tools 数组 → ChatTool 列表，仅在无缓存且存在工具时构建。
            if (_chatTools == null && Tools != null && Tools.Count > 0)
            {
                var list = new List<ChatTool>();
                foreach (var tool in Tools)
                {
                    // 复用 CollectionHelper.ToDictionary：统一处理 JsonElement（System.Text.Json，ASP.NET Core 入站）/
                    // Dictionary（NewLife SystemJson）/ POCO，JsonElement 递归转换且返回大小写不敏感字典。
                    // 工具元素必须是对象，String/数组等非对象形态跳过（ToDictionary 对基础类型抛 InvalidDataException）。
                    if (tool == null || tool is String || tool is System.Collections.IList) continue;
                    var dic = tool.ToDictionary();

                    // Gemini 格式：[{functionDeclarations:[{name, description, parameters}]}]
                    // ToDictionary 将 JSON 数组转为 IList<Object?>，元素为字典
                    if (dic["functionDeclarations"] is not IList<Object?> declarations) continue;
                    foreach (var decl in declarations)
                    {
                        // 声明元素必须是对象，跳过 String/数组等非对象形态
                        if (decl == null || decl is String || decl is System.Collections.IList) continue;
                        var ddic = decl.ToDictionary();

                        var name = ddic["name"] as String;
                        if (name.IsNullOrEmpty()) continue;

                        list.Add(new ChatTool
                        {
                            Type = "function",
                            Function = new FunctionDefinition
                            {
                                Name = name,
                                Description = ddic.TryGetValue("description", out var desc) ? desc as String : null,
                                // Gemini 的 parameters 直接对应 OpenAI 的 parameters
                                Parameters = ddic.TryGetValue("parameters", out var ps) ? ps : null,
                            },
                        });
                    }
                }
                _chatTools = list;
            }
            return _chatTools;
        }
        set => _chatTools = value;
    }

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
    /// <summary>从内部统一 ChatRequest 构建 Gemini 协议请求</summary>
    /// <param name="request">内部统一请求</param>
    /// <returns>可直接 ToJson 序列化的 Gemini 协议请求</returns>
    public static GeminiRequest FromChatRequest(IChatRequest request)
    {
        var result = new GeminiRequest
        {
            Model = request.Model,
            Stream = request.Stream,
        };

        // 分离 system 消息和普通消息
        var contents = new List<GeminiContent>();
        String? systemText = null;
        // 工具调用编号 → 函数名：工具结果消息通常只带编号，Gemini 的 functionResponse 必须带名称
        var toolNames = new Dictionary<String, String>(StringComparer.Ordinal);
        foreach (var msg in request.Messages)
        {
            if (msg.Role.Equals("system", StringComparison.OrdinalIgnoreCase))
            {
                // 多条 system 消息合并（调用方可能分段注入），避免静默覆盖
                var text = AIContentHelper.GetText(msg);
                if (!String.IsNullOrEmpty(text))
                    systemText = String.IsNullOrEmpty(systemText) ? text : systemText + "\n\n" + text;
                continue;
            }

            var isToolResult = !msg.ToolCallId.IsNullOrEmpty();
            var role = msg.Role.Equals("assistant", StringComparison.OrdinalIgnoreCase) ? "model" : "user";
            var parts = new List<GeminiPart>();
            var thoughtSignature = msg["ThoughtSignature"] as String;

            // 思考内容随 thought=true 的文本分片回传；签名供 Gemini 3 工具轮次校验
            if (!msg.ReasoningContent.IsNullOrEmpty())
            {
                parts.Add(new GeminiPart
                {
                    Text = msg.ReasoningContent,
                    Thought = true,
                    ThoughtSignature = thoughtSignature,
                });
            }

            if (isToolResult)
            {
                // 工具结果 → functionResponse 分片（Gemini 要求 response 为对象与函数名）
                var toolName = msg.Name;
                if (toolName.IsNullOrEmpty() && msg.ToolCallId != null && toolNames.TryGetValue(msg.ToolCallId, out var foundName))
                    toolName = foundName;

                parts.Add(new GeminiPart
                {
                    FunctionResponse = new GeminiFunctionResponse
                    {
                        Id = msg.ToolCallId,
                        Name = toolName ?? "tool",
                        Response = ParseFunctionResponse(msg.Content),
                    }
                });
            }
            else
            {
                // 类型化多模态内容（Contents）优先：文本→text，图片/音频→inlineData（base64）/ fileData（外部 URL）
                if (msg.Contents is { Count: > 0 })
                {
                    foreach (var item in msg.Contents)
                    {
                        if (item is TextContent text)
                        {
                            if (!String.IsNullOrEmpty(text.Text))
                                parts.Add(new GeminiPart { Text = text.Text });
                        }
                        else if (item is ImageContent img)
                            parts.Add(BuildBinaryPart(img.Data, img.MediaType ?? "image/jpeg", img.Uri));
                        else if (item is AudioContent audio)
                            parts.Add(BuildBinaryPart(audio.Data, audio.MediaType ?? "audio/wav", audio.Uri));
                    }
                }
                else if (msg.Content != null)
                {
                    parts.Add(new GeminiPart { Text = msg.Content.ToString() ?? "" });
                }

                // assistant 工具调用 → functionCall 分片
                if (msg.ToolCalls is { Count: > 0 })
                {
                    foreach (var tc in msg.ToolCalls)
                    {
                        if (!tc.Id.IsNullOrEmpty() && !tc.Function?.Name.IsNullOrEmpty() == true)
                            toolNames[tc.Id] = tc.Function!.Name!;

                        Object? args = null;
                        if (tc.Function?.Arguments is { Length: > 0 } argsJson)
                            args = (Object?)JsonParser.Decode(argsJson) ?? argsJson;
                        parts.Add(new GeminiPart
                        {
                            FunctionCall = new GeminiFunctionCall
                            {
                                Id = tc.Id,
                                Name = tc.Function?.Name,
                                Args = args ?? new Dictionary<String, Object?>(),
                            },
                            ThoughtSignature = thoughtSignature,
                        });
                    }
                }
            }

            contents.Add(new GeminiContent { Role = role, Parts = parts });
        }
        if (!String.IsNullOrEmpty(systemText))
            result.SystemInstruction = new GeminiContent { Parts = [new GeminiPart { Text = systemText }] };
        result.Contents = contents;

        // 生成配置
        var n = (request as ChatOptions)?.N ?? request["N"] as Int32?;
        var hasConfig = request.Temperature != null || request.TopP != null || request.TopK != null
            || request.MaxTokens != null || request.PresencePenalty != null || request.FrequencyPenalty != null
            || n != null || (request.Stop != null && request.Stop.Count > 0);
        if (hasConfig)
        {
            result.GenerationConfig = new GeminiGenerationConfig
            {
                Temperature = request.Temperature,
                TopP = request.TopP,
                TopK = request.TopK,
                MaxOutputTokens = request.MaxTokens,
                CandidateCount = n,
                StopSequences = request.Stop,
                PresencePenalty = request.PresencePenalty,
                FrequencyPenalty = request.FrequencyPenalty,
            };
        }

        // 思考模式：EnableThinking → generationConfig.thinkingConfig.thinkingBudget
        // Gemini 2.5 系列：thinkingBudget>0 开启思考并设预算，0 关闭思考；同时请求返回思考摘要
        if (request.EnableThinking != null || !request.ReasoningEffort.IsNullOrEmpty())
        {
            result.GenerationConfig ??= new GeminiGenerationConfig();
            var enabled = request.EnableThinking != false;
            var budget = enabled
                ? (request["ThinkingBudget"] as Int32? ?? MapThinkingBudget(request.ReasoningEffort))
                : 0;
            result.GenerationConfig.ThinkingConfig = new GeminiThinkingConfig
            {
                ThinkingBudget = budget,
                ThinkingLevel = request["ThinkingLevel"] as String,
                IncludeThoughts = enabled,
            };
        }

        // 响应格式：OpenAI 风格 {type:"json_object"/"json_schema", json_schema:{...}} → Gemini responseMimeType/responseSchema
        if (request.ResponseFormat != null)
        {
            result.GenerationConfig ??= new GeminiGenerationConfig();
            ApplyResponseFormat(result.GenerationConfig, request.ResponseFormat);
        }

        // 随机种子（可复现的确定性生成，Seed 走一等公民属性，Items 键名兼容旧调用方）
        var seed = request.Seed ?? (request["Seed"] as Int32?);
        if (seed != null)
        {
            result.GenerationConfig ??= new GeminiGenerationConfig();
            result.GenerationConfig.Seed = seed.Value;
        }

        // 工具定义 → functionDeclarations
        if (request.Tools != null && request.Tools.Count > 0)
        {
            var declarations = new List<Object>();
            foreach (var tool in request.Tools)
            {
                if (tool.Function == null) continue;
                var fn = new Dictionary<String, Object?> { ["name"] = tool.Function.Name };
                if (tool.Function.Description != null) fn["description"] = tool.Function.Description;
                if (tool.Function.Parameters != null) fn["parameters"] = JsonValueHelper.Normalize(tool.Function.Parameters);
                declarations.Add(fn);
            }
            result.ToolDeclarations = [new Dictionary<String, Object> { ["functionDeclarations"] = declarations }];
            result.ToolConfig = BuildToolConfig(request.ToolChoice);
        }

        // 安全设置：Gemini 原生 safetySettings（经 Items["SafetySettings"] 透传，[{category, threshold}]）
        var safety = request["SafetySettings"] as IList<Object>;
        if (safety is { Count: > 0 })
            result.SafetySettings = safety;

        return result;
    }

    /// <summary>将 Gemini 生成配置中的结构化输出转换为 OpenAI response_format</summary>
    /// <param name="config">Gemini 生成配置</param>
    /// <returns>OpenAI 风格 response_format；未配置时返回 null</returns>
    private static Object? BuildResponseFormat(GeminiGenerationConfig? config)
    {
        if (config?.ResponseMimeType.IsNullOrEmpty() != false) return null;

        if (config.ResponseMimeType.EqualIgnoreCase("application/json"))
        {
            if (config.ResponseSchema != null)
                return new Dictionary<String, Object?>
                {
                    ["type"] = "json_schema",
                    ["json_schema"] = new Dictionary<String, Object?>
                    {
                        ["name"] = "response",
                        ["schema"] = config.ResponseSchema,
                    },
                };
            return new Dictionary<String, Object?> { ["type"] = "json_object" };
        }

        return null;
    }

    /// <summary>将 Gemini toolConfig 转换为 OpenAI tool_choice</summary>
    /// <param name="toolConfig">toolConfig 对象</param>
    /// <returns>auto/none/required 或函数对象；未配置时返回 null</returns>
    private static Object? ParseToolConfig(Object? toolConfig)
    {
        if (toolConfig == null) return null;
        var dic = toolConfig is IDictionary<String, Object?> d ? d : toolConfig.ToDictionary();
        if (!dic.TryGetValue("functionCallingConfig", out var fcc) || fcc == null) return null;
        var config = fcc is IDictionary<String, Object?> c ? c : fcc.ToDictionary();
        var mode = config.TryGetValue("mode", out var m) ? m as String : null;

        if (mode.EqualIgnoreCase("NONE")) return "none";
        if (mode.EqualIgnoreCase("ANY"))
        {
            if (config.TryGetValue("allowedFunctionNames", out var names) && names is IList<Object> list && list.Count == 1 && list[0] is String name)
                return new Dictionary<String, Object?>
                {
                    ["type"] = "function",
                    ["function"] = new Dictionary<String, Object?> { ["name"] = name },
                };
            return "required";
        }
        return "auto";
    }

    /// <summary>构建 Gemini functionCallingConfig</summary>
    /// <param name="toolChoice">OpenAI 风格工具选择策略</param>
    /// <returns>toolConfig 对象；无法识别时返回 null</returns>
    private static Object? BuildToolConfig(Object? toolChoice)
    {
        if (toolChoice == null) return null;

        var mode = "AUTO";
        List<String>? allowed = null;
        if (toolChoice is String s)
        {
            mode = s.ToLowerInvariant() switch
            {
                "none" => "NONE",
                "required" => "ANY",
                _ => "AUTO",
            };
        }
        else
        {
            var dic = toolChoice is IDictionary<String, Object?> d ? d : toolChoice.ToDictionary();
            var type = dic.TryGetValue("type", out var tv) ? tv as String : null;
            if (type.EqualIgnoreCase("function"))
            {
                mode = "ANY";
                IDictionary<String, Object?>? fn = null;
                if (dic.TryGetValue("function", out var f) && f != null)
                    fn = f as IDictionary<String, Object?> ?? f.ToDictionary();
                if (fn != null && fn.TryGetValue("name", out var name) && name is String fnName && fnName.Length > 0)
                    allowed = [fnName];
            }
        }

        var config = new Dictionary<String, Object?> { ["mode"] = mode };
        if (allowed != null) config["allowedFunctionNames"] = allowed;
        return new Dictionary<String, Object?> { ["functionCallingConfig"] = config };
    }

    /// <summary>将推理强度映射为 Gemini 思考预算</summary>
    /// <param name="effort">推理强度 low/medium/high/max</param>
    /// <returns>思考预算 Token 数</returns>
    private static Int32 MapThinkingBudget(String? effort) => effort?.ToLowerInvariant() switch
    {
        "minimal" => 512,
        "low" => 1024,
        "medium" => 4096,
        "high" => 8192,
        "xhigh" or "max" => 16384,
        _ => 1024,
    };

    /// <summary>将工具结果内容转换为 Gemini functionResponse.response 对象</summary>
    /// <param name="content">工具结果内容，字符串或对象</param>
    /// <returns>JSON 对象</returns>
    private static Object ParseFunctionResponse(Object? content)
    {
        if (content == null) return new Dictionary<String, Object?> { ["result"] = "" };
        if (content is IDictionary<String, Object?> dic) return dic;

        // 工具结果可能是内容分片数组（Responses/Anthropic 多模态工具结果），提取文本后再包装
        if (content is System.Collections.IEnumerable items && content is not String)
        {
            var texts = new List<String>();
            foreach (var item in items)
            {
                if (item is String textValue) texts.Add(textValue);
                else if (item is TextContent textContent) texts.Add(textContent.Text ?? "");
                else if (item is IDictionary<String, Object?> part && part.TryGetValue("text", out var value) && value is String partText) texts.Add(partText);
                else if (item != null) texts.Add(item.ToString() ?? "");
            }
            return new Dictionary<String, Object?> { ["result"] = String.Join("\n", texts) };
        }

        var text = content.ToString() ?? "";
        if (text.TrimStart().StartsWith("{") && JsonParser.Decode(text) is { } parsed)
            return parsed;

        return new Dictionary<String, Object?> { ["result"] = text };
    }

    /// <summary>构建 Gemini 二进制内容分片。优先 base64 数据；data URI 解析为 inlineData；其余 URL 用 fileData 尽力转换</summary>
    /// <param name="data">二进制数据</param>
    /// <param name="mediaType">媒体类型</param>
    /// <param name="uri">资源地址（data URI 或外部 URL）</param>
    /// <returns>Gemini 内容分片</returns>
    private static GeminiPart BuildBinaryPart(Byte[]? data, String? mediaType, String? uri)
    {
        // 二进制数据优先
        if (data is { Length: > 0 })
            return new GeminiPart { InlineData = new GeminiInlineData { MimeType = mediaType, Data = Convert.ToBase64String(data) } };

        // data URI：data:image/jpeg;base64,xxxx → inlineData
        var b64 = AIContentHelper.ParseDataUri(uri, out var uriMediaType);
        if (b64 != null)
            return new GeminiPart { InlineData = new GeminiInlineData { MimeType = uriMediaType ?? mediaType, Data = b64 } };

        // 外部 URL：fileData 尽力转换（GCS 等可访问地址，不支持时服务商显式报错而非静默丢弃）
        return new GeminiPart { FileData = new GeminiFileData { FileUri = uri } };
    }

    /// <summary>映射响应格式到 Gemini 生成配置。兼容 Dictionary（FastJson）、JsonElement（SystemJson）与 JSON 字符串等表示</summary>
    /// <param name="config">Gemini 生成配置</param>
    /// <param name="responseFormat">统一响应格式对象，OpenAI 风格 {type:"json_object"/"json_schema", json_schema:{...}}</param>
    private static void ApplyResponseFormat(GeminiGenerationConfig config, Object? responseFormat)
    {
        if (responseFormat == null) return;

        // 统一转为字典：复用 CollectionHelper.ToDictionary 兼容 Dictionary / JsonElement（递归转换，返回大小写不敏感字典）；
        // JSON 字符串需单独解析（ToDictionary 对 String 等基础类型抛 InvalidDataException）
        IDictionary<String, Object?>? dic;
        if (responseFormat is String str)
        {
            if (str.IsNullOrEmpty()) return;
            dic = JsonParser.Decode(str);
        }
        else if (responseFormat is IDictionary<String, Object?> rawDic)
            dic = rawDic;
        else
            dic = responseFormat.ToDictionary();
        if (dic == null) return;

        var type = dic["type"] as String;
        if (type.IsNullOrEmpty()) return;

        if (type.EqualIgnoreCase("json_object") || type.EqualIgnoreCase("json_schema"))
        {
            config.ResponseMimeType = "application/json";

            // OpenAI 风格 json_schema：{name, schema, strict}，Gemini responseSchema 承接 schema 本体
            // ToDictionary 递归转换的嵌套对象为 IDictionary<String, Object?>（JsonElement 路径）
            if (type.EqualIgnoreCase("json_schema") && dic.TryGetValue("json_schema", out var js))
            {
                if (js is IDictionary<String, Object?> jsd)
                    config.ResponseSchema = jsd.TryGetValue("schema", out var s) ? s : js;
                else if (js is IDictionary<String, Object> jsd2)
                    config.ResponseSchema = jsd2.TryGetValue("schema", out var s2) ? s2 : js;
            }
        }
    }

    /// <summary>转换为内部统一的 ChatRequest</summary>
    /// <remarks>
    /// GeminiPart 仅建模 Text/InlineData/FileData（R7-1 补充），functionCall 与 thought 分片未建模，
    /// 因此工具调用与思考内容无法从此请求对象恢复（与 FromChatRequest 的对称性限制）。
    /// </remarks>
    /// <returns>等效的 ChatRequest 实例</returns>
    public ChatRequest ToChatRequest()
    {
        var messages = new List<ChatMessage>();

        // 系统指令转为首条系统消息
        if (SystemInstruction?.Parts.Count > 0)
        {
            var sysText = String.Join("\n", SystemInstruction.Parts
                .Where(p => !String.IsNullOrEmpty(p.Text))
                .Select(p => p.Text!));
            if (!String.IsNullOrEmpty(sysText))
                messages.Add(new ChatMessage { Role = "system", Content = sysText });
        }

        // Gemini 角色 "model" → OpenAI "assistant"
        // 工具调用编号 → 名称映射：functionResponse 只需编号，而统一消息需要名称，历史里可能未带 Name
        var toolNames = new Dictionary<String, String>(StringComparer.Ordinal);
        foreach (var content in Contents)
        {
            var role = content.Role == "model" ? "assistant" : (content.Role ?? "user");
            var message = new ChatMessage { Role = role };
            var textParts = new List<String>();
            var reasoningParts = new List<String>();
            var contents = new List<AIContent>();
            List<ToolCall>? toolCalls = null;
            String? toolCallId = null;
            String? toolName = null;
            Object? toolResult = null;
            String? thoughtSignature = null;

            foreach (var part in content.Parts)
            {
                if (part.FunctionCall != null)
                {
                    toolCalls ??= [];
                    var callId = part.FunctionCall.Id ?? $"call_{toolCalls.Count}";
                    var callName = part.FunctionCall.Name ?? "";
                    if (!callId.IsNullOrEmpty() && !callName.IsNullOrEmpty()) toolNames[callId] = callName;

                    var args = JsonValueHelper.Normalize(part.FunctionCall.Args);
                    toolCalls.Add(new ToolCall
                    {
                        Id = callId,
                        Type = "function",
                        Function = new FunctionCall
                        {
                            Name = callName,
                            Arguments = args switch
                            {
                                null => "{}",
                                String argsText => argsText,
                                _ => args.ToJson(),
                            },
                        },
                    });
                    if (!part.ThoughtSignature.IsNullOrEmpty()) thoughtSignature = part.ThoughtSignature;
                }
                else if (part.FunctionResponse != null)
                {
                    toolCallId = part.FunctionResponse.Id;
                    toolName = part.FunctionResponse.Name;
                    if (toolName.IsNullOrEmpty() && toolCallId != null && toolNames.TryGetValue(toolCallId, out var foundName))
                        toolName = foundName;
                    toolResult = JsonValueHelper.Normalize(part.FunctionResponse.Response);
                }
                else if (part.Text != null)
                {
                    if (part.Thought == true)
                        reasoningParts.Add(part.Text);
                    else
                        textParts.Add(part.Text);
                    if (!part.ThoughtSignature.IsNullOrEmpty()) thoughtSignature = part.ThoughtSignature;
                }
                else if (part.InlineData != null)
                {
                    var data = part.InlineData.Data != null ? Convert.FromBase64String(part.InlineData.Data) : null;
                    var mime = part.InlineData.MimeType ?? "application/octet-stream";
                    if (mime.StartsWith("image/"))
                        contents.Add(new ImageContent { Data = data, MediaType = mime });
                    else if (mime.StartsWith("audio/"))
                        contents.Add(new AudioContent { Data = data, MediaType = mime });
                    else if (data != null)
                        contents.Add(new DataContent(data, mime));
                }
                else if (part.FileData != null)
                {
                    contents.Add(new ImageContent { Uri = part.FileData.FileUri, MediaType = "image/jpeg" });
                }
            }

            if (toolCallId != null)
            {
                message.Role = "tool";
                message.ToolCallId = toolCallId;
                message.Name = toolName;
                message.Content = toolResult is String resultText ? resultText : toolResult?.ToJson() ?? "";
            }
            else
            {
                var text = String.Join("", textParts);
                if (text.Length > 0) message.Content = text;
                if (contents.Count > 0) message.Contents = contents;
            }

            var reasoning = String.Join("", reasoningParts);
            if (reasoning.Length > 0) message.ReasoningContent = reasoning;
            if (!thoughtSignature.IsNullOrEmpty()) message["ThoughtSignature"] = thoughtSignature;
            if (toolCalls != null) message.ToolCalls = toolCalls;

            messages.Add(message);
        }

        return new ChatRequest
        {
            Model = Model,
            Messages = messages,
            MaxTokens = GenerationConfig?.MaxOutputTokens,
            Temperature = GenerationConfig?.Temperature,
            TopP = GenerationConfig?.TopP,
            TopK = GenerationConfig?.TopK,
            Stream = Stream,
            Stop = GenerationConfig?.StopSequences,
            PresencePenalty = GenerationConfig?.PresencePenalty ?? PresencePenalty,
            FrequencyPenalty = GenerationConfig?.FrequencyPenalty ?? FrequencyPenalty,
            Seed = GenerationConfig?.Seed ?? Seed,
            EnableThinking = GenerationConfig?.ThinkingConfig == null
                ? EnableThinking
                : GenerationConfig.ThinkingConfig.ThinkingBudget is > 0 || GenerationConfig.ThinkingConfig.IncludeThoughts == true,
            ResponseFormat = BuildResponseFormat(GenerationConfig) ?? JsonValueHelper.Normalize(ResponseFormat),
            ToolChoice = ParseToolConfig(JsonValueHelper.Normalize(ToolConfig)) ?? JsonValueHelper.Normalize(ToolChoice),
            ParallelToolCalls = ParallelToolCalls,
            Tools = ((IChatRequest)this).Tools,
            User = User,
            UserId = UserId,
            ConversationId = ConversationId,
            Items = Items,
        };
    }
    #endregion
}

/// <summary>Gemini 内容对象</summary>
public class GeminiContent
{
    /// <summary>角色。user / model（Gemini 将 assistant 称为 model）</summary>
    public String? Role { get; set; }

    /// <summary>内容分片列表</summary>
    public IList<GeminiPart> Parts { get; set; } = [];
}

/// <summary>Gemini 内容分片</summary>
public class GeminiPart
{
    /// <summary>文本内容</summary>
    public String? Text { get; set; }

    /// <summary>内联二进制数据（图片/音频）。对应协议 inlineData 字段</summary>
    public GeminiInlineData? InlineData { get; set; }

    /// <summary>文件引用（外部存储）。对应协议 fileData 字段</summary>
    public GeminiFileData? FileData { get; set; }

    /// <summary>是否为思考内容。Gemini 2.5+ 的 thought 文本分片</summary>
    public Boolean? Thought { get; set; }

    /// <summary>思考签名。Gemini 3 函数调用轮次需原样回传</summary>
    public String? ThoughtSignature { get; set; }

    /// <summary>函数调用。assistant/model 轮次发起的工具调用</summary>
    public GeminiFunctionCall? FunctionCall { get; set; }

    /// <summary>函数结果。tool/user 轮次回传的工具执行结果</summary>
    public GeminiFunctionResponse? FunctionResponse { get; set; }
}

/// <summary>Gemini 函数结果</summary>
public class GeminiFunctionResponse
{
    /// <summary>调用编号。Gemini 3 支持，与 functionCall.id 对应</summary>
    public String? Id { get; set; }

    /// <summary>函数名称</summary>
    public String? Name { get; set; }

    /// <summary>执行结果。对象结构，Gemini 要求 response 为对象</summary>
    public Object? Response { get; set; }
}

/// <summary>Gemini 内联数据。用于图片/音频等二进制内容，对应协议 inlineData 字段</summary>
public class GeminiInlineData
{
    /// <summary>媒体类型。如 image/jpeg、audio/wav</summary>
    public String? MimeType { get; set; }

    /// <summary>base64 编码的二进制数据</summary>
    public String? Data { get; set; }
}

/// <summary>Gemini 文件引用。用于外部存储资源，对应协议 fileData 字段</summary>
public class GeminiFileData
{
    /// <summary>文件地址。如 gs://bucket/file.png</summary>
    public String? FileUri { get; set; }
}

/// <summary>Gemini 生成配置</summary>
public class GeminiGenerationConfig
{
    /// <summary>最大输出令牌数。对应 OpenAI 的 max_tokens</summary>
    public Int32? MaxOutputTokens { get; set; }

    /// <summary>候选回复数量。对应 OpenAI 的 n</summary>
    public Int32? CandidateCount { get; set; }

    /// <summary>温度</summary>
    public Double? Temperature { get; set; }

    /// <summary>核采样</summary>
    public Double? TopP { get; set; }

    /// <summary>Top-K 采样</summary>
    public Int32? TopK { get; set; }

    /// <summary>存在惩罚。正值惩罚已使用的令牌，-2~2</summary>
    public Double? PresencePenalty { get; set; }

    /// <summary>频率惩罚。正值抑制重复使用令牌，-2~2</summary>
    public Double? FrequencyPenalty { get; set; }

    /// <summary>停止序列</summary>
    public IList<String>? StopSequences { get; set; }

    /// <summary>响应 MIME 类型。如 "application/json" 启用 JSON 结构化输出</summary>
    public String? ResponseMimeType { get; set; }

    /// <summary>响应 Schema。配合 <see cref="ResponseMimeType"/> 使用，定义 JSON 输出结构</summary>
    public Object? ResponseSchema { get; set; }

    /// <summary>响应 JSON Schema。Gemini 新版本字段，与 responseSchema 二选一</summary>
    public Object? ResponseJsonSchema { get; set; }

    /// <summary>思考配置。thinkingBudget 大于 0 时开启思考并设预算，0 时关闭</summary>
    public GeminiThinkingConfig? ThinkingConfig { get; set; }

    /// <summary>随机种子。可复现的确定性生成</summary>
    public Int32? Seed { get; set; }
}

/// <summary>Gemini 思考配置。对应 generationConfig.thinkingConfig 字段</summary>
public class GeminiThinkingConfig
{
    /// <summary>思考预算（Token 数）。0 表示关闭思考</summary>
    public Int32? ThinkingBudget { get; set; }

    /// <summary>思考等级。Gemini 3 支持 low/high，与 thinkingBudget 二选一</summary>
    public String? ThinkingLevel { get; set; }

    /// <summary>是否返回思考内容。true 时响应包含 thought=true 的文本分片</summary>
    public Boolean? IncludeThoughts { get; set; }
}
