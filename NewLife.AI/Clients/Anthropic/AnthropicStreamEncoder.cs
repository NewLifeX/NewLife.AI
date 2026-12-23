using NewLife.AI.Models;
using NewLife.Serialization;

namespace NewLife.AI.Clients.Anthropic;

/// <summary>Anthropic Messages 流式事件编码器。维护内容块索引，正确输出 text/thinking/tool_use 块的生命周期</summary>
/// <remarks>
/// 官方事件序列：message_start → content_block_start → content_block_delta* → content_block_stop →
/// message_delta（stop_reason + usage）→ message_stop。工具调用使用 tool_use 块 + input_json_delta，
/// 思考使用 thinking 块 + thinking_delta，文本使用 text 块 + text_delta。
/// </remarks>
public class AnthropicStreamEncoder
{
    private enum BlockKind
    {
        None,
        Text,
        Thinking,
        Tool,
    }

    private static readonly IJsonHost _host = AiClientBase.GetDefaultJsonHost();
    private static readonly JsonOptions _options = new()
    {
        PropertyNaming = PropertyNaming.SnakeCaseLower,
        IgnoreNullValues = true,
    };

    private readonly String _id;
    private readonly String? _model;
    private readonly List<String> _toolIds = [];
    private readonly Dictionary<String, String?> _pendingTools = new(StringComparer.Ordinal);
    private BlockKind _block;
    private Int32 _blockIndex = -1;
    private Int32 _nextIndex;
    private String? _toolId;
    private Boolean _toolHasArguments;
    private Boolean _stopped;
    private Boolean _hasContent;

    /// <summary>用消息编号与模型初始化编码器</summary>
    /// <param name="id">消息编号</param>
    /// <param name="model">模型编码</param>
    public AnthropicStreamEncoder(String id, String? model)
    {
        _id = id;
        _model = model;
    }

    /// <summary>生成流开始事件（message_start + ping）</summary>
    /// <returns>SSE 字符串列表</returns>
    public IList<String> Start() =>
    [
        Event("message_start", new Dictionary<String, Object?>
        {
            ["type"] = "message_start",
            ["message"] = new Dictionary<String, Object?>
            {
                ["id"] = _id,
                ["type"] = "message",
                ["role"] = "assistant",
                ["model"] = _model,
                ["content"] = new Object[0],
                ["stop_reason"] = null,
                ["stop_sequence"] = null,
                ["usage"] = new Dictionary<String, Object?>
                {
                    ["input_tokens"] = 0,
                    ["output_tokens"] = 0,
                },
            },
        }),
        Event("ping", new Dictionary<String, Object?> { ["type"] = "ping" }),
    ];

    /// <summary>处理单个内部事件</summary>
    /// <param name="ev">内部流式事件</param>
    /// <returns>SSE 字符串列表</returns>
    public IList<String> OnEvent(ChatStreamEvent ev)
    {
        var events = new List<String>();
        // 成功或失败终态一旦产生，后续晚到事件全部忽略，避免终态之后继续下发流事件。
        if (_stopped) return events;
        // 服务端工具循环已执行的内部工具事件只属于 Web 轨迹，不能编码成客户端 tool_use 块。
        if (ev.IsInternal && ev.Type is "tool_call_start" or "tool_call_done" or "tool_call_error") return events;

        switch (ev.Type)
        {
            case "content_delta":
                EnsureBlock(events, BlockKind.Text);
                events.Add(Delta(new Dictionary<String, Object?>
                {
                    ["type"] = "text_delta",
                    ["text"] = ev.Content ?? "",
                }));
                break;
            case "thinking_delta":
                EnsureBlock(events, BlockKind.Thinking);
                events.Add(Delta(new Dictionary<String, Object?>
                {
                    ["type"] = "thinking_delta",
                    ["thinking"] = ev.Content ?? "",
                }));
                break;
            case "tool_call_start":
                // 透传模式下 start 仅作标记（无参数），真正的参数在 done 事件；先挂起，等 done 再一次性输出
                if (ev.Arguments.IsNullOrEmpty())
                {
                    if (!ev.ToolCallId.IsNullOrEmpty()) _pendingTools[ev.ToolCallId!] = ev.Name;
                    break;
                }
                if (!ev.ToolCallId.IsNullOrEmpty()) _pendingTools.Remove(ev.ToolCallId!);
                EnsureBlock(events, BlockKind.Tool, ev.ToolCallId, ev.Name);
                if (!_toolHasArguments)
                {
                    events.Add(Delta(new Dictionary<String, Object?>
                    {
                        ["type"] = "input_json_delta",
                        ["partial_json"] = ev.Arguments,
                    }));
                    _toolHasArguments = true;
                }
                break;
            case "tool_call_done":
            case "tool_call_error":
                if (_block == BlockKind.Tool && (ev.ToolCallId == null || ev.ToolCallId == _toolId))
                {
                    // 透传模式下 tool_call_start 仅作标记，完整参数由 tool_call_done.Result 携带，需补发参数增量
                    if (ev.Type == "tool_call_done" && !_toolHasArguments && !ev.Result.IsNullOrEmpty())
                    {
                        events.Add(Delta(new Dictionary<String, Object?>
                        {
                            ["type"] = "input_json_delta",
                            ["partial_json"] = ev.Result,
                        }));
                        _toolHasArguments = true;
                    }
                    CloseBlock(events);
                }
                else if (ev.Type == "tool_call_done" && !ev.ToolCallId.IsNullOrEmpty() && _pendingTools.TryGetValue(ev.ToolCallId!, out var pendingName))
                {
                    // 并行工具调用：多个无参 start 先挂起，done 到达时按编号逐个补成完整的 tool_use 块
                    _pendingTools.Remove(ev.ToolCallId!);
                    EnsureBlock(events, BlockKind.Tool, ev.ToolCallId, pendingName);
                    if (!ev.Result.IsNullOrEmpty())
                    {
                        events.Add(Delta(new Dictionary<String, Object?>
                        {
                            ["type"] = "input_json_delta",
                            ["partial_json"] = ev.Result,
                        }));
                        _toolHasArguments = true;
                    }
                    CloseBlock(events);
                }
                else if (!ev.ToolCallId.IsNullOrEmpty())
                    _pendingTools.Remove(ev.ToolCallId!);
                break;
            case "message_done":
                return Complete(ev.FinishReason, ev.Usage);
            case "error":
                // 错误事件是失败终态：只发一次 error，不关闭内容块，也不伪造正常的 message_delta/message_stop。
                _stopped = true;
                var errorBody = new Dictionary<String, Object?>
                {
                    ["code"] = ev.Code,
                    ["type"] = "api_error",
                    ["message"] = ev.Message,
                };
                var errorEvent = new Dictionary<String, Object?>
                {
                    ["type"] = "error",
                    ["code"] = ev.Code,
                    ["error"] = errorBody,
                };
                if (ev.RetryAfterSeconds is > 0)
                {
                    errorBody["retry_after"] = ev.RetryAfterSeconds.Value;
                    errorEvent["retry_after"] = ev.RetryAfterSeconds.Value;
                }
                events.Add(Event("error", errorEvent));
                break;
        }
        return events;
    }

    /// <summary>生成流结束事件（收尾内容块 + message_delta + message_stop）</summary>
    /// <param name="finishReason">内部结束原因</param>
    /// <param name="usage">用量</param>
    /// <returns>SSE 字符串列表</returns>
    public IList<String> Complete(String? finishReason = null, UsageDetails? usage = null)
    {
        if (_stopped) return [];
        _stopped = true;
        _pendingTools.Clear();

        var events = new List<String>();
        if (_block == BlockKind.None && !_hasContent)
            EnsureBlock(events, BlockKind.Text);
        CloseBlock(events);

        var usageDic = new Dictionary<String, Object?>
        {
            ["output_tokens"] = usage?.OutputTokens ?? 0,
        };
        // Anthropic 的 input_tokens 不含缓存读写；message_start 已在流开始时写死 0，最终用量必须在 message_delta 补回。
        if (usage != null)
            usageDic["input_tokens"] = Math.Max(0, usage.InputTokens - usage.CachedInputTokens - usage.CacheCreationTokens);
        if (usage is { CachedInputTokens: > 0 }) usageDic["cache_read_input_tokens"] = usage.CachedInputTokens;
        if (usage is { CacheCreationTokens: > 0 }) usageDic["cache_creation_input_tokens"] = usage.CacheCreationTokens;

        events.Add(Event("message_delta", new Dictionary<String, Object?>
        {
            ["type"] = "message_delta",
            ["delta"] = new Dictionary<String, Object?>
            {
                ["stop_reason"] = MapFinishReason(finishReason),
                ["stop_sequence"] = null,
            },
            ["usage"] = usageDic,
        }));
        events.Add(Event("message_stop", new Dictionary<String, Object?> { ["type"] = "message_stop" }));
        return events;
    }

    private void EnsureBlock(List<String> events, BlockKind kind, String? toolId = null, String? toolName = null)
    {
        if (_block == kind && (kind != BlockKind.Tool || _toolId == toolId)) return;

        CloseBlock(events);

        _block = kind;
        _blockIndex = _nextIndex++;

        Dictionary<String, Object?> block;
        switch (kind)
        {
            case BlockKind.Text:
                block = new() { ["type"] = "text", ["text"] = "" };
                break;
            case BlockKind.Thinking:
                block = new() { ["type"] = "thinking", ["thinking"] = "" };
                break;
            case BlockKind.Tool:
                block = new()
                {
                    ["type"] = "tool_use",
                    ["id"] = toolId,
                    ["name"] = toolName,
                    ["input"] = new Dictionary<String, Object?>(),
                };
                _toolId = toolId;
                _toolHasArguments = false;
                break;
            default:
                return;
        }

        events.Add(Event("content_block_start", new Dictionary<String, Object?>
        {
            ["type"] = "content_block_start",
            ["index"] = _blockIndex,
            ["content_block"] = block,
        }));
        _hasContent = true;
    }

    private void CloseBlock(List<String> events)
    {
        if (_block == BlockKind.None) return;

        events.Add(Event("content_block_stop", new Dictionary<String, Object?>
        {
            ["type"] = "content_block_stop",
            ["index"] = _blockIndex,
        }));
        if (_block == BlockKind.Tool && _toolId != null) _toolIds.Add(_toolId);
        _block = BlockKind.None;
        _toolId = null;
        _toolHasArguments = false;
    }

    private String Delta(Dictionary<String, Object?> delta) => Event("content_block_delta", new Dictionary<String, Object?>
    {
        ["type"] = "content_block_delta",
        ["index"] = _blockIndex,
        ["delta"] = delta,
    });

    private static String MapFinishReason(String? reason) => reason switch
    {
        "length" => "max_tokens",
        "tool_calls" => "tool_use",
        "content_filter" => "refusal",
        _ => "end_turn",
    };

    private static String Event(String name, Object data) => $"event: {name}\ndata: {_host.Write(data, _options)}\n\n";
}
