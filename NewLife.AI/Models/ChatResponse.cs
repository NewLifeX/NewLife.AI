using System.Runtime.Serialization;
using NewLife.AI.Clients;
using NewLife.AI.Tools;

namespace NewLife.AI.Models;

/// <summary>对话完成响应。内部统一模型，由各协议专用响应类（ChatCompletionResponse / AnthropicResponse / GeminiResponse）转换后输出</summary>
public class ChatResponse : IChatResponse, ITitledChatResponse
{
    #region 属性
    /// <summary>响应编号</summary>
    public String? Id { get; set; }

    /// <summary>对象类型。chat.completion 或 chat.completion.chunk</summary>
    public String? Object { get; set; }

    /// <summary>创建时间戳（Unix 秒）</summary>
    public DateTimeOffset Created { get; set; }

    /// <summary>模型编码</summary>
    public String? Model { get; set; }

    /// <summary>会话标题。服务商在回答末尾顺带生成的标题（如 DeepSeek title），未生成时为 null</summary>
    public String? Title { get; set; }

    /// <summary>服务端指纹。OpenAI 返回的后端配置标识，可用于排查模型行为漂移</summary>
    public String? SystemFingerprint { get; set; }

    /// <summary>服务等级。响应实际使用的 service_tier</summary>
    public String? ServiceTier { get; set; }

    /// <summary>消息选择列表</summary>
    public IList<ChatChoice>? Messages { get; set; }

    /// <summary>工具调用事件列表。由 ToolChatClient 在工具执行前后注入，供管道层转换为 SSE 事件</summary>
    public IList<ToolCallEventInfo>? ToolCallEvents { get; set; }

    /// <summary>令牌用量统计</summary>
    public UsageDetails? Usage { get; set; }

    /// <summary>工具循环运行结果。由 <c>ToolChatClient</c> 在循环结束时附加，供调用方读取终止原因、调用计数和耗时</summary>
    [IgnoreDataMember]
    public ToolRunResult? ToolRun { get; set; }
    #endregion

    #region 便捷属性
    /// <summary>获取回复文本。返回第一个选择项的消息内容</summary>
    [IgnoreDataMember]
    public String? Text
    {
        get
        {
            var value = Messages?.FirstOrDefault()?.Message?.Content ?? Messages?.FirstOrDefault()?.Delta?.Content;
            if (value == null) return null;
            if (value is IList<Object> list) value = list.FirstOrDefault();
            // 空 content 数组（tool_calls/content_filter 结束、思考-only 回合）返回空字符串，避免 ToString 空引用
            if (value == null) return String.Empty;
            if (value is String str) return str;
            if (value is IDictionary<String, Object?> dic)
            {
                if (dic.Count == 0) return String.Empty;
                if (dic.TryGetValue("text", out var text)) return text + "";

                return dic.FirstOrDefault().Value + "";
            }

            return value.ToString();
        }
    }
    #endregion

    #region 方法
    /// <summary>添加消息项。返回新添加的项，便于后续修改</summary>
    public ChatChoice Add(Object? content, String? reasoning = null, FinishReason? finishReason = null)
    {
        var msgs = Messages ??= [];

        var choice = new ChatChoice
        {
            Index = msgs.Count,
            FinishReason = finishReason
        };
        if (content != null || !reasoning.IsNullOrEmpty())
            choice.Message = new ChatMessage { Content = content, ReasoningContent = reasoning, };

        msgs.Add(choice);

        return choice;
    }

    /// <summary>从 IChatResponse 转换为 ChatResponse。若已是 ChatResponse 则直接返回，否则从接口属性构建新实例</summary>
    /// <param name="response">任意协议的响应对象</param>
    /// <returns>ChatResponse 实例</returns>
    public static ChatResponse From(IChatResponse response)
    {
        if (response is ChatResponse cr) return cr;

        return new ChatResponse
        {
            Id = response.Id,
            Object = response.Object,
            Created = response.Created,
            Model = response.Model,
            Title = (response as ITitledChatResponse)?.Title,
            Messages = response.Messages,
            Usage = response.Usage,
        };
    }

    /// <summary>添加增量消息项。返回新添加的项，便于后续修改</summary>
    public ChatChoice AddDelta(Object? content, String? reasoning = null, FinishReason? finishReason = null)
    {
        var msgs = Messages ??= [];

        // 流式增量始终属于同一个选择项（index=0）。此前复用 msgs.Count 会让每个 delta 递增 index，
        // OpenAI 客户端会误认为出现多个候选回复
        var choice = new ChatChoice
        {
            Index = 0,
            FinishReason = finishReason
        };
        if (content != null || !reasoning.IsNullOrEmpty())
            choice.Delta = new ChatMessage { Content = content, ReasoningContent = reasoning, };

        msgs.Add(choice);

        return choice;
    }

    /// <summary>添加工具调用增量块。用于透传模式下将 tool_call delta 转换为 OpenAI 兼容的流式块</summary>
    /// <param name="toolCallId">工具调用编号</param>
    /// <param name="toolName">工具名称</param>
    /// <param name="arguments">当前已累积的参数字符串</param>
    /// <param name="finishReason">结束原因</param>
    /// <returns>新添加的项</returns>
    public ChatChoice AddToolCallDelta(String toolCallId, String toolName, String? arguments = null, FinishReason? finishReason = null)
        => AddToolCallDelta(toolCallId, toolName, arguments, finishReason, 0);

    /// <summary>添加工具调用增量块。用于透传模式下将 tool_call delta 转换为 OpenAI 兼容的流式块</summary>
    /// <param name="toolCallId">工具调用编号</param>
    /// <param name="toolName">工具名称</param>
    /// <param name="arguments">当前已累积的参数字符串</param>
    /// <param name="finishReason">结束原因</param>
    /// <param name="index">工具调用序号。并行工具调用时用于区分同一 choice 内的多个调用</param>
    /// <returns>新添加的项</returns>
    public ChatChoice AddToolCallDelta(String toolCallId, String toolName, String? arguments, FinishReason? finishReason, Int32 index)
    {
        var msgs = Messages ??= [];

        // 流式工具调用同样属于 index=0 的候选回复；工具序号由 ToolCall.Index 表达
        var choice = new ChatChoice
        {
            Index = 0,
            FinishReason = finishReason
        };
        choice.Delta = new ChatMessage
        {
            Role = "assistant",
            ToolCalls =
            [
                new ToolCall
                {
                    Index = index,
                    Id = toolCallId,
                    Type = "function",
                    Function = new FunctionCall
                    {
                        Name = toolName,
                        Arguments = arguments,
                    },
                }
            ]
        };

        msgs.Add(choice);

        return choice;
    }
    #endregion
}

/// <summary>对话消息项</summary>
public class ChatChoice
{
    /// <summary>序号</summary>
    public Int32 Index { get; set; }

    /// <summary>消息内容（非流式）</summary>
    public ChatMessage? Message { get; set; }

    /// <summary>增量内容（流式）</summary>
    public ChatMessage? Delta { get; set; }

    /// <summary>结束原因</summary>
    public FinishReason? FinishReason { get; set; }

    /// <summary>对数概率。OpenAI logprobs 字段，保持原始结构透传</summary>
    public Object? Logprobs { get; set; }

    /// <summary>服务端工具事件。DeepSeek 流式联网搜索的 call_started/call_completed 等进度事件</summary>
    public Object? ServerToolEvent { get; set; }
}

/// <summary>Token用量统计</summary>
public class UsageDetails
{
    /// <summary>输入Token数</summary>
    public Int32 InputTokens { get; set; }

    /// <summary>输出Token数</summary>
    public Int32 OutputTokens { get; set; }

    /// <summary>总Token数</summary>
    public Int32 TotalTokens { get; set; }

    /// <summary>命中缓存的输入Token数（隐式缓存或显式缓存命中）</summary>
    public Int32 CachedInputTokens { get; set; }

    /// <summary>创建显式缓存消耗的Token数（首次命中缓存标记时）</summary>
    public Int32 CacheCreationTokens { get; set; }

    /// <summary>推理Token数</summary>
    public Int32 ReasoningTokens { get; set; }

    /// <summary>音频输入Token数</summary>
    public Int32 InputAudioTokens { get; set; }

    /// <summary>文本输入Token数</summary>
    public Int32 InputTextTokens { get; set; }

    /// <summary>音频输出Token数</summary>
    public Int32 OutputAudioTokens { get; set; }

    /// <summary>文本输出Token数</summary>
    public Int32 OutputTextTokens { get; set; }

    /// <summary>输入字节数。最终请求文本（含工具定义）的 UTF-8 字节数，用于校准 Token 估算</summary>
    public Int64 InputBytes { get; set; }

    /// <summary>输出字节数。输出正文、思考内容与工具调用参数的 UTF-8 字节数</summary>
    public Int64 OutputBytes { get; set; }

    /// <summary>估算输入Token数。请求前按 TokenEstimator 估算，用于计算估算误差</summary>
    public Int32 EstimatedInputTokens { get; set; }

    /// <summary>完成原因。stop=正常结束/length=输出截断/tool_calls=工具调用/error=异常</summary>
    public String? FinishReason { get; set; }

    /// <summary>耗时。本次LLM调用的端到端毫秒数</summary>
    public Int32 ElapsedMs { get; set; }

    /// <summary>首字时间。流式调用从发出请求到首个可见增量（正文/思考/工具参数）的毫秒数；非流式调用或未收到可见内容时为 0</summary>
    public Int32 FirstTokenMs { get; set; }

    /// <summary>是否为本地估算值。服务商未返回用量（如部分本地 OpenAI 兼容网关不支持 stream_options.include_usage）时，
    /// 按请求与输出文本启发式估算，仅供展示参考，不代表真实计费数据</summary>
    public Boolean Estimated { get; set; }

    /// <summary>同一次 LLM 调用内的 chunk 用量局部填充。适用于 Anthropic 等将 Usage 拆成多个互补 chunk 的协议：
    /// incoming 中非零字段覆盖当前实例对应字段，零字段保留当前值，返回新实例</summary>
    /// <param name="incoming">新 chunk 携带的增量 Usage</param>
    /// <returns>填充后的新 <see cref="UsageDetails"/> 实例</returns>
    public UsageDetails Merge(UsageDetails incoming)
    {
        if (incoming == null) return this;

        var cached = incoming.CachedInputTokens != 0 ? incoming.CachedInputTokens : CachedInputTokens;
        var creation = incoming.CacheCreationTokens != 0 ? incoming.CacheCreationTokens : CacheCreationTokens;
        var input = incoming.InputTokens != 0 ? incoming.InputTokens : InputTokens;
        // 缓存分块补齐：分块协议把缓存 Token 拆到后续 chunk 时，新增部分同样属于输入总量
        // （输入 = 原始输入 + 缓存命中 + 缓存创建），否则缓存计数会大于输入
        if (incoming.InputTokens == 0)
            input += cached - CachedInputTokens + creation - CacheCreationTokens;

        var result = new UsageDetails
        {
            InputTokens = input,
            OutputTokens = incoming.OutputTokens != 0 ? incoming.OutputTokens : OutputTokens,
            TotalTokens = incoming.TotalTokens != 0 ? incoming.TotalTokens : TotalTokens,
            CachedInputTokens = cached,
            CacheCreationTokens = creation,
            ReasoningTokens = incoming.ReasoningTokens != 0 ? incoming.ReasoningTokens : ReasoningTokens,
            InputAudioTokens = incoming.InputAudioTokens != 0 ? incoming.InputAudioTokens : InputAudioTokens,
            InputTextTokens = incoming.InputTextTokens != 0 ? incoming.InputTextTokens : InputTextTokens,
            OutputAudioTokens = incoming.OutputAudioTokens != 0 ? incoming.OutputAudioTokens : OutputAudioTokens,
            OutputTextTokens = incoming.OutputTextTokens != 0 ? incoming.OutputTextTokens : OutputTextTokens,
            InputBytes = incoming.InputBytes != 0 ? incoming.InputBytes : InputBytes,
            OutputBytes = incoming.OutputBytes != 0 ? incoming.OutputBytes : OutputBytes,
            EstimatedInputTokens = incoming.EstimatedInputTokens != 0 ? incoming.EstimatedInputTokens : EstimatedInputTokens,
            FinishReason = incoming.FinishReason ?? FinishReason,
            ElapsedMs = incoming.ElapsedMs != 0 ? incoming.ElapsedMs : ElapsedMs,
            FirstTokenMs = incoming.FirstTokenMs != 0 ? incoming.FirstTokenMs : FirstTokenMs,
            Estimated = Estimated || incoming.Estimated,
        };
        // 分块协议各 chunk 只携带部分用量，TotalTokens 也随之为局部值；按合并后的输入+输出统一重算
        if (result.InputTokens > 0 || result.OutputTokens > 0)
            result.TotalTokens = result.InputTokens + result.OutputTokens;
        return result;
    }

    /// <summary>累加另一轮 LLM 调用的用量，返回新实例。用于多轮工具调用时汇总所有 LLM 调用的 Token 消耗</summary>
    /// <param name="other">另一轮的用量统计</param>
    /// <returns>合并后的新 <see cref="UsageDetails"/> 实例</returns>
    public UsageDetails Add(UsageDetails other)
    {
        if (other == null) return this;
        return new UsageDetails
        {
            InputTokens = InputTokens + other.InputTokens,
            OutputTokens = OutputTokens + other.OutputTokens,
            TotalTokens = TotalTokens + other.TotalTokens,
            CachedInputTokens = CachedInputTokens + other.CachedInputTokens,
            CacheCreationTokens = CacheCreationTokens + other.CacheCreationTokens,
            ReasoningTokens = ReasoningTokens + other.ReasoningTokens,
            InputAudioTokens = InputAudioTokens + other.InputAudioTokens,
            InputTextTokens = InputTextTokens + other.InputTextTokens,
            OutputAudioTokens = OutputAudioTokens + other.OutputAudioTokens,
            OutputTextTokens = OutputTextTokens + other.OutputTextTokens,
            InputBytes = InputBytes + other.InputBytes,
            OutputBytes = OutputBytes + other.OutputBytes,
            EstimatedInputTokens = EstimatedInputTokens + other.EstimatedInputTokens,
            FinishReason = other.FinishReason ?? FinishReason,
            ElapsedMs = ElapsedMs + other.ElapsedMs,
            // 首字时间保留最早一轮的取值：多轮工具调用的累计用量里，它表示用户看到第一个字的延迟
            FirstTokenMs = FirstTokenMs != 0 ? FirstTokenMs : other.FirstTokenMs,
            Estimated = Estimated || other.Estimated,
        };
    }
}

/// <summary>工具调用事件信息。由 ToolChatClient 在工具执行前后注入到 ChatResponse.ToolCallEvents</summary>
/// <param name="Type">事件类型。start/done/error</param>
/// <param name="ToolCallId">工具调用编号</param>
/// <param name="Name">工具名称</param>
/// <param name="Value">事件值。start 时为 Arguments，done 时为 Result，error 时为错误信息</param>
/// <param name="LlmResult">LLM 摘要。done 事件专用，role=tool 历史回放时优先使用；null 时回退到 Value</param>
/// <param name="Round">工具调用所属 LLM 轮次（从 1 开始）。用于历史回放按轮展开 assistant(tool_calls) 与 tool 结果</param>
/// <param name="IsInternal">是否服务端内部已执行工具的事件。true 表示工具由服务端工具循环执行，网关不得当成客户端待执行工具；false 表示客户端待执行透传</param>
/// <param name="DurationMs">工具执行耗时（毫秒）。done/error 事件携带</param>
public record ToolCallEventInfo(String Type, String ToolCallId, String Name, String? Value, String? LlmResult = null, Int32? Round = null, Boolean IsInternal = false, Int64? DurationMs = null);
