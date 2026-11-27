using NewLife.AI.Models;
using NewLife.Serialization;

namespace NewLife.AI.Filters;

/// <summary>请求快照过滤器。在过滤器链最后一环采集最终请求的五大盒子事实，供持久化与重建</summary>
/// <remarks>
/// <para>只采集首轮请求：工具循环的后续轮次会追加工具结果、可能扩展工具，不属于“本轮初始装配”。</para>
/// <para>采集结果写入 <see cref="ChatFilterContext.Items"/>；该字典与 <see cref="ChatOptions.Items"/> 共享，
/// 因此 <c>PersistMessageHandler</c> 能在事后读取。</para>
/// </remarks>
public class ContextSnapshotFilter : IChatFilter
{
    // net45 没有 Task.CompletedTask，缓存一个已完成任务
    private static readonly Task _completed = Task.FromResult(0);

    /// <inheritdoc/>
    public Task OnChatAsync(ChatFilterContext context, Func<ChatFilterContext, CancellationToken, Task> next, CancellationToken cancellationToken = default)
    {
        Capture(context);

        return next(context, cancellationToken);
    }

    /// <inheritdoc/>
    public Task OnStreamCompletedAsync(ChatFilterContext context, CancellationToken cancellationToken = default) => _completed;

    /// <summary>采集最终请求事实</summary>
    /// <param name="context">过滤器上下文</param>
    private static void Capture(ChatFilterContext context)
    {
        var items = context.Items;
        if (items == null) return;

        // 只记首轮；未启用采集（如子流程）直接跳过
        if (items.TryGetValue(ChatContextKeys.Captured, out var captured) && captured is true) return;
        if (!items.TryGetValue(ChatContextKeys.Capture, out var enabled) || enabled is not true) return;

        var messages = context.Request?.Messages;
        if (messages == null || messages.Count == 0) return;

        items[ChatContextKeys.Captured] = true;

        CaptureSystem(messages, items);
        CaptureHistory(messages, items);

        // 工具定义：工具层合并后的最终列表
        var tools = context.Request?.Tools;
        if (tools != null) items[ChatContextKeys.Tools] = tools.ToJson();
    }

    /// <summary>采集头/中/尾三段 system</summary>
    /// <param name="messages">最终请求消息</param>
    /// <param name="items">共享数据字典</param>
    private static void CaptureSystem(IList<ChatMessage> messages, IDictionary<String, Object?> items)
    {
        // 头部：优先取 FlushSystemSegments 打过标记的首条 system；兼容未标记场景
        var headIndex = -1;
        for (var i = 0; i < messages.Count; i++)
        {
            if (!messages[i].Role.EqualIgnoreCase("system")) continue;

            if (messages[i].Items.TryGetValue(ChatContextKeys.IsHead, out var isHead) && isHead is true)
            {
                headIndex = i;
                break;
            }
            if (headIndex < 0) headIndex = i;
        }

        if (headIndex < 0) return;

        if (messages[headIndex].Content is String head && !String.IsNullOrEmpty(head))
            items[ChatContextKeys.SystemHead] = head;

        // 中段：头部之后、第一条非 system 之前的 system（压缩摘要 + durable context）
        var middle = new List<String>();
        for (var i = headIndex + 1; i < messages.Count; i++)
        {
            if (!messages[i].Role.EqualIgnoreCase("system")) break;

            if (messages[i].Content is String text && !String.IsNullOrEmpty(text)) middle.Add(text);
        }
        if (middle.Count > 0) items[ChatContextKeys.SystemMiddle] = String.Join("\n\n", middle);

        // 尾部：最后一条 user 之后的 system。hoisted 协议会把尾部并入 user 正文，
        // 此时以 FlushSystemSegments 记录的逻辑尾为准
        var lastUser = -1;
        for (var i = messages.Count - 1; i >= 0; i--)
        {
            if (messages[i].Role.EqualIgnoreCase("user"))
            {
                lastUser = i;
                break;
            }
        }

        var tail = new List<String>();
        if (lastUser >= 0)
        {
            for (var i = lastUser + 1; i < messages.Count; i++)
            {
                if (messages[i].Role.EqualIgnoreCase("system") && messages[i].Content is String text && !String.IsNullOrEmpty(text))
                    tail.Add(text);
            }
        }
        if (tail.Count > 0 && !items.ContainsKey(ChatContextKeys.SystemTail))
            items[ChatContextKeys.SystemTail] = String.Join("\n\n", tail);
    }

    /// <summary>采集本轮请求实际带上的历史消息编号</summary>
    /// <param name="messages">最终请求消息</param>
    /// <param name="items">共享数据字典</param>
    private static void CaptureHistory(IList<ChatMessage> messages, IDictionary<String, Object?> items)
    {
        var currentId = items.TryGetValue(ChatContextKeys.CurrentUserMessageId, out var value) ? Convert.ToInt64(value) : 0L;
        var ids = new List<Int64>();
        var set = new HashSet<Int64>();

        foreach (var message in messages)
        {
            if (message.Role.EqualIgnoreCase("system")) continue;
            if (!message.Items.TryGetValue(ChatContextKeys.DbMessageId, out var raw)) continue;

            var id = Convert.ToInt64(raw);
            if (id <= 0 || id == currentId) continue;
            if (set.Add(id)) ids.Add(id);
        }

        items[ChatContextKeys.HistoryIds] = ids.ToArray();
    }
}
