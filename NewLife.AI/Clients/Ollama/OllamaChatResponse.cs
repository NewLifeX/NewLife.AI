using System.Runtime.Serialization;
using NewLife.AI.Models;
using NewLife.Serialization;

namespace NewLife.AI.Clients.Ollama;

/// <summary>Ollama /api/chat 对话响应（非流式和流式共用结构），同时实现 IChatResponse 可直接作为统一响应</summary>
/// <remarks>
/// 非流式响应包含完整消息和统计信息（done=true）。
/// 流式响应每帧包含部分消息（done=false），最后一帧包含统计信息（done=true）。
/// </remarks>
public class OllamaChatResponse : IChatResponse
{
    /// <summary>模型名称</summary>
    public String? Model { get; set; }

    /// <summary>创建时间</summary>
    public String? CreatedAt { get; set; }

    /// <summary>消息对象</summary>
    public OllamaChatMessage? Message { get; set; }

    /// <summary>是否完成</summary>
    public Boolean Done { get; set; }

    /// <summary>完成原因</summary>
    public String? DoneReason { get; set; }

    /// <summary>总耗时（纳秒）</summary>
    public Int64 TotalDuration { get; set; }

    /// <summary>模型加载耗时（纳秒）</summary>
    public Int64 LoadDuration { get; set; }

    /// <summary>输入 token 数</summary>
    public Int32 PromptEvalCount { get; set; }

    /// <summary>输入评估耗时（纳秒）</summary>
    public Int64 PromptEvalDuration { get; set; }

    /// <summary>输出 token 数</summary>
    public Int32 EvalCount { get; set; }

    /// <summary>输出评估耗时（纳秒）</summary>
    public Int64 EvalDuration { get; set; }

    #region IChatResponse 适配
    /// <summary>响应标识。未由 Ollama 返回时自动生成</summary>
    [IgnoreDataMember]
    public String? Id
    {
        get => _id ??= CreatedAt != null ? $"ollama-{CreatedAt}" : $"ollama-{DateTime.UtcNow.Ticks}";
        set => _id = value;
    }
    private String? _id;

    /// <summary>对象类型。非流式为 chat.completion，流式为 chat.completion.chunk</summary>
    [IgnoreDataMember]
    String? IChatResponse.Object
    {
        get => _object ??= Done ? "chat.completion" : "chat.completion.chunk";
        set => _object = value;
    }
    private String? _object;

    /// <summary>创建时间适配。从 CreatedAt 解析或使用当前时间</summary>
    [IgnoreDataMember]
    DateTimeOffset IChatResponse.Created
    {
        get => CreatedAt != null && DateTimeOffset.TryParse(CreatedAt, out var dt) ? dt : DateTimeOffset.UtcNow;
        set => CreatedAt = value.ToString("O");
    }

    /// <summary>响应消息列表适配</summary>
    [IgnoreDataMember]
    private IList<ChatChoice>? _messages;

    /// <summary>消息列表适配</summary>
    [IgnoreDataMember]
    IList<ChatChoice>? IChatResponse.Messages
    {
        get
        {
            if (_messages == null && Message != null)
            {
                var msg = Message.ToChatMessage();
                var fr = FinishReasonHelper.Parse(DoneReason);
                if (fr == null && Done) fr = FinishReason.Stop;
                // Ollama 原生 API 在返回工具调用时 done_reason 始终为 "stop"，
                // 需手动映射为 "tool_calls" 以便 ToolChatClient 流式路径正确识别
                if (fr == FinishReason.Stop && Message.ToolCalls is { Count: > 0 })
                    fr = FinishReason.ToolCalls;
                _messages = [new ChatChoice { Index = 0, Message = msg, Delta = msg, FinishReason = fr }];
            }
            return _messages;
        }
        set => _messages = value;
    }

    /// <summary>用量统计适配</summary>
    [IgnoreDataMember]
    private UsageDetails? _usageDetails;

    /// <summary>用量统计适配</summary>
    [IgnoreDataMember]
    UsageDetails? IChatResponse.Usage
    {
        get
        {
            if (_usageDetails == null && (PromptEvalCount > 0 || EvalCount > 0))
            {
                _usageDetails = new UsageDetails
                {
                    InputTokens = PromptEvalCount,
                    OutputTokens = EvalCount,
                    TotalTokens = PromptEvalCount + EvalCount,
                };
            }
            return _usageDetails;
        }
        set => _usageDetails = value;
    }

    /// <summary>首条回复文本</summary>
    [IgnoreDataMember]
    public String? Text => Message?.Content as String;
    #endregion

    /// <summary>转换为通用 ChatResponse（非流式）</summary>
    /// <returns>通用对话响应</returns>
    public ChatResponse ToChatResponse()
    {
        var response = new ChatResponse
        {
            Id = CreatedAt != null ? $"ollama-{CreatedAt}" : $"ollama-{DateTime.UtcNow.Ticks}",
            Object = "chat.completion",
            Model = Model,
        };

        if (Message != null)
        {
            var msg = Message.ToChatMessage();
            // 与 IChatResponse.Messages getter 保持一致：done 缺省 Stop，tool_calls 映射为 ToolCalls
            var fr = FinishReasonHelper.Parse(DoneReason);
            if (fr == null && Done) fr = FinishReason.Stop;
            if (fr == FinishReason.Stop && Message.ToolCalls is { Count: > 0 }) fr = FinishReason.ToolCalls;
            response.Messages = [new ChatChoice { Index = 0, Message = msg, FinishReason = fr }];
        }

        if (PromptEvalCount > 0 || EvalCount > 0)
        {
            response.Usage = new UsageDetails
            {
                InputTokens = PromptEvalCount,
                OutputTokens = EvalCount,
                TotalTokens = PromptEvalCount + EvalCount,
            };
        }

        return response;
    }

    /// <summary>从内部统一 ChatResponse 构建 Ollama 协议响应（非流式）。供网关等对外伪装 Ollama 协议的场景使用</summary>
    /// <param name="response">内部统一响应</param>
    /// <returns>Ollama 协议响应对象</returns>
    public static OllamaChatResponse From(ChatResponse response)
    {
        var result = new OllamaChatResponse
        {
            Model = response.Model,
            CreatedAt = FormatTime(response.Created),
            Done = true,
        };

        // 完成原因映射：工具调用输出 tool_calls，其余为 stop
        var fr = response.Messages?.FirstOrDefault()?.FinishReason;
        if (fr == FinishReason.ToolCalls)
            result.DoneReason = "tool_calls";
        else
            result.DoneReason = "stop";

        var msg = response.Messages?.FirstOrDefault()?.Message;
        if (msg != null)
        {
            var m = new OllamaChatMessage { Role = "assistant" };
            if (msg.Content != null) m.Content = msg.Content;
            if (!msg.ReasoningContent.IsNullOrEmpty()) m.Thinking = msg.ReasoningContent;
            if (msg.ToolCalls is { Count: > 0 })
            {
                var toolCalls = new List<OllamaToolCall>(msg.ToolCalls.Count);
                foreach (var tc in msg.ToolCalls)
                {
                    var otc = new OllamaToolCall { Id = tc.Id, Type = tc.Type };
                    if (tc.Function != null)
                    {
                        // arguments JSON 字符串解析为对象，Ollama 协议要求 arguments 为对象
                        Object? args;
                        var argsStr = tc.Function.Arguments;
                        if (!argsStr.IsNullOrEmpty())
                            args = JsonParser.Decode(argsStr) ?? (Object)argsStr;
                        else
                            args = new Dictionary<String, Object?>();

                        otc.Function = new OllamaFunctionCall { Name = tc.Function.Name, Arguments = args };
                    }
                    toolCalls.Add(otc);
                }
                m.ToolCalls = toolCalls;
            }
            result.Message = m;
        }

        if (response.Usage != null)
        {
            result.PromptEvalCount = response.Usage.InputTokens;
            result.EvalCount = response.Usage.OutputTokens;
        }

        return result;
    }

    /// <summary>格式化 Ollama 时间戳。RFC3339 UTC 格式（如 2026-08-05T10:00:00.123Z），与 Ollama 官方响应一致</summary>
    /// <param name="time">时间</param>
    /// <returns>Ollama 格式时间字符串</returns>
    private static String FormatTime(DateTimeOffset time) => (time > DateTimeOffset.MinValue ? time : DateTimeOffset.UtcNow).ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'");

    /// <summary>转换为通用 ChatResponse（流式 chunk）</summary>
    /// <returns>流式 chunk 响应，解析失败返回 null</returns>
    public ChatResponse? ToStreamChunk()
    {
        var chunk = new ChatResponse
        {
            Id = CreatedAt != null ? $"ollama-{CreatedAt}" : $"ollama-{DateTime.UtcNow.Ticks}",
            Object = "chat.completion.chunk",
            Model = Model,
        };

        FinishReason? finishReason = null;
        if (Done) finishReason = FinishReasonHelper.Parse(DoneReason) ?? FinishReason.Stop;
        // 与 IChatResponse.Messages getter 保持一致：tool_calls 映射为 ToolCalls（Ollama done_reason 始终为 stop）
        if (finishReason == FinishReason.Stop && Message?.ToolCalls is { Count: > 0 })
            finishReason = FinishReason.ToolCalls;

        if (Message != null)
        {
            var msg = Message.ToChatMessage();
            chunk.Messages = [new ChatChoice { Index = 0, Delta = msg, FinishReason = finishReason }];
        }
        else if (Done)
        {
            chunk.Messages = [new ChatChoice { Index = 0, Delta = new ChatMessage { Role = "assistant" }, FinishReason = finishReason }];
        }

        if (Done && (PromptEvalCount > 0 || EvalCount > 0))
        {
            chunk.Usage = new UsageDetails
            {
                InputTokens = PromptEvalCount,
                OutputTokens = EvalCount,
                TotalTokens = PromptEvalCount + EvalCount,
            };
        }

        return chunk;
    }
}
