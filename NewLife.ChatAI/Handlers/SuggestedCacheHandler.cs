using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using NewLife.AI.Turns;
using NewLife;
using NewLife.Log;
using NewLife.Serialization;

namespace NewLife.ChatAI.Handlers;

/// <summary>推荐问题缓存处理器。同时实现 <see cref="IChatHandler"/>（事前匹配 + 事后回写）（核心阶段命中时短路回放缓存内容）</summary>
/// <remarks>
/// <para>事前 (<see cref="OnBefore"/>)：精确匹配当天缓存。命中则写入 <c>Items["SuggestedHit"]</c> 标记。</para>
/// <para>核心 (<see cref="InvokeAsync"/>)：检查标记。命中则插入 assistant 消息、流式回放缓存内容（固定节流速度）；
/// 未命中则透传给下游（最终 LLM 调用）。</para>
/// <para>事后 (<see cref="OnAfter"/>)：仅在推荐列表中的问题回写本次回复，供下次命中回放缓存；推荐问题由人工维护。</para>
/// <para>总开关 <see cref="IChatSetting.EnableSuggestedQuestionCache"/> 关闭时整个处理器直接透传：不读缓存、不回放、不回写。</para>
/// </remarks>
[ChatHandlerOrder(10)]
public class SuggestedCacheHandler(IChatSetting setting) : IChatHandler, IChatHandlerScope, ITurnCompletedHandler, ITurnCompletedSourceScope
{
    private const String HitKey = "SuggestedHit";

    /// <inheritdoc/>
    public ChatHandlerCapabilities Capabilities => ChatHandlerCapabilities.Before | ChatHandlerCapabilities.Interceptor;

    /// <summary>轮次完成副作用：仅在推荐列表中的问题回写本次回复，供下次命中回放缓存</summary>
    /// <param name="completed">本轮完成信息</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    public ValueTask HandleAsync(TurnCompleted completed, CancellationToken cancellationToken = default)
    {
        if (completed.Context != null)
            return new ValueTask(OnAfter(completed.Context, cancellationToken));
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    /// <remarks>推荐问题缓存按问题内容跨用户共享，仅适用于 Web 对话；重新生成、编辑重发始终回到模型</remarks>
    public ChatFlowSource SupportedSources => ChatFlowSource.Web;

    /// <inheritdoc/>
    public ChatHandlerTier Tier => ChatHandlerTier.Full;

    /// <inheritdoc/>
    public Task OnBefore(IChatContext context, CancellationToken cancellationToken)
    {
        if (!setting.EnableSuggestedQuestionCache) return Task.CompletedTask;

        // 重新生成和编辑重发必须真正回到模型；命中缓存会把上一次失败回复原样不断回放，用户永远无法恢复
        if (!CanReuseCachedReply(context.Kind)) return Task.CompletedTask;

        var content = context.UserMessage?.Content;
        if (content.IsNullOrEmpty()) return Task.CompletedTask;

        var cached = SuggestedQuestion.FindCachedTodayByQuestion(content);
        if (cached != null)
        {
            // 跳过后续处理器，直接回放缓存内容
            context.FlowControl = ChatFlowControl.SkipRemaining;
            context[HitKey] = cached;
            DefaultSpan.Current?.AppendTag(cached.Title!);
            // fire-and-forget：记录命中，更新热度分数，不阻塞主流程
            _ = Task.Run(() => cached.RecordHit());
        }

        TryHit(context);
        return Task.CompletedTask;
    }

    /// <summary>匹配推荐问题缓存，命中时设置后续跳过并记录热度</summary>
    /// <param name="context">当前对话上下文</param>
    /// <returns>命中缓存时返回缓存记录，否则返回 null</returns>
    internal SuggestedQuestion? TryHit(IChatContext context)
    {
        if (!setting.EnableSuggestedQuestionCache) return null;

        // 重新生成和编辑重发必须真正回到模型；命中缓存会把上一次失败回复原样不断回放，用户永远无法恢复
        if (!CanReuseCachedReply(context.Kind)) return null;

        var content = context.UserMessage?.Content;
        if (content.IsNullOrEmpty()) return null;

        var cached = SuggestedQuestion.FindCachedTodayByQuestion(content);
        if (cached == null) return null;

        // 跳过后续处理器，直接回放缓存内容
        context.FlowControl = ChatFlowControl.SkipRemaining;
        context[HitKey] = cached;
        DefaultSpan.Current?.AppendTag(cached.Title!);
        // fire-and-forget：记录命中，更新热度分数，不阻塞主流程
        _ = Task.Run(() => cached.RecordHit());

        return cached;
    }

    /// <summary>是否允许使用推荐问题缓存。只有发送新消息时才回放缓存，重新生成或编辑重发始终重新调用模型。</summary>
    /// <param name="kind">消息流入口类型</param>
    /// <returns>允许命中缓存时返回 true</returns>
    internal static Boolean CanReuseCachedReply(FlowKind kind) => kind == FlowKind.Stream;

    /// <summary>把缓存回答回放为统一流式事件，并同步上下文收集器供后续持久化</summary>
    /// <param name="context">当前对话上下文</param>
    /// <param name="cached">命中的推荐问题缓存</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>与模型流一致的事件序列；源消息缺失时返回空序列</returns>
    internal async IAsyncEnumerable<ChatStreamEvent> ReplayAsync(IChatContext context, SuggestedQuestion cached, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (cached == null) throw new ArgumentNullException(nameof(cached));
        if (context is not MessageFlowContext flow) throw new ArgumentException("The cache handler requires MessageFlowContext.", nameof(context));

        var sourceMsg = DbChatMessage.FindById(cached.MessageId);
        if (sourceMsg == null) yield break;

        // 同步填充上下文收集器，让统一的落库与引用处理沿用正常回复链路
        flow.Content = sourceMsg.Content;
        flow.ThinkingContent = sourceMsg.ThinkingContent;
        flow.ToolCalls.AddRange(ParseToolCalls(sourceMsg.ToolCalls));
        flow["ServerToolCalls"] = sourceMsg.ServerToolCalls;

        if (!sourceMsg.ThinkingContent.IsNullOrEmpty())
        {
            await foreach (var chunk in ThrottleTextAsync(sourceMsg.ThinkingContent, CachedChunkSize, CachedDelayMs, cancellationToken).ConfigureAwait(false))
            {
                flow.ThinkingBuilder.Append(chunk);
                yield return ChatStreamEvent.ThinkingDelta(chunk);
            }
        }

        foreach (var tc in flow.ToolCalls)
        {
            if (tc.Id.IsNullOrEmpty()) continue;

            yield return ChatStreamEvent.ToolCallStart(tc.Id, tc.Name, tc.Arguments);
            if (tc.Status == ToolCallStatus.Error || tc.IsError == true)
            {
                var error = tc.Result ?? tc.LlmResult ?? String.Empty;
                var failed = ChatStreamEvent.ToolCallError(tc.Id, error);
                failed.Name = tc.Name;
                yield return failed;
            }
            else
            {
                var done = ChatStreamEvent.ToolCallDone(tc.Id, tc.Result);
                done.Name = tc.Name;
                yield return done;
            }
        }

        await foreach (var chunk in ThrottleTextAsync(sourceMsg.Content ?? String.Empty, CachedChunkSize, CachedDelayMs, cancellationToken).ConfigureAwait(false))
        {
            flow.ContentBuilder.Append(chunk);
            yield return ChatStreamEvent.ContentDelta(chunk);
        }
    }

    /// <summary>解析缓存中的工具调用记录，忽略历史遗留的非法 JSON</summary>
    /// <param name="json">工具调用 JSON</param>
    /// <returns>工具调用列表</returns>
    internal static List<ToolCallDto> ParseToolCalls(String? json)
    {
        if (json.IsNullOrEmpty()) return [];

        try
        {
            return json.ToJsonEntity<List<ToolCallDto>>() ?? [];
        }
        catch
        {
            return [];
        }
    }

    /// <inheritdoc/>
    public async IAsyncEnumerable<ChatStreamEvent> InvokeAsync(IChatContext context, ChatNextDelegate next, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (!setting.EnableSuggestedQuestionCache || context[HitKey] is not SuggestedQuestion cached)
        {
            await foreach (var ev in next(cancellationToken).ConfigureAwait(false))
                yield return ev;
            yield break;
        }

        // 命中：从关联的助手消息读取并回放；源消息缺失时降级走正常 LLM 路径
        var sourceMsg = DbChatMessage.FindById(cached.MessageId);
        if (sourceMsg == null)
        {
            await foreach (var ev in next(cancellationToken).ConfigureAwait(false))
                yield return ev;
            yield break;
        }

        await foreach (var ev in ReplayAsync(context, cached, cancellationToken).ConfigureAwait(false))
            yield return ev;

        if (!sourceMsg.ServerToolCalls.IsNullOrEmpty())
        {
            var citations = ExtractWebCitations(sourceMsg.ServerToolCalls);
            if (!citations.IsNullOrEmpty())
            {
                context["WebCitations"] = citations;
                yield return ChatStreamEvent.WebCitationEvent(citations);
            }
        }

        yield return new ChatStreamEvent { Type = "message_done", Usage = context.Usage };
    }

    /// <summary>把 server_tool_calls 中候选的 sources/page 展平为前端可消费的网页引用数组。</summary>
    /// <param name="serverToolCalls">服务端工具调用原始 JSON</param>
    /// <returns>网页引用 JSON；没有来源时返回空字符串</returns>
    internal static String ExtractWebCitations(String? serverToolCalls)
    {
        if (serverToolCalls.IsNullOrEmpty()) return String.Empty;

        try
        {
            var parsed = new JsonParser(serverToolCalls!).Decode();
            var list = new List<Object>();
            var seen = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
            CollectWebSources(parsed, list, seen);
            return list.Count > 0 ? list.ToJson() : String.Empty;
        }
        catch
        {
            return String.Empty;
        }
    }

    /// <summary>递归收集服务端工具调用中的网页来源并去重。</summary>
    /// <param name="node">JSON 节点</param>
    /// <param name="list">收集结果</param>
    /// <param name="seen">已收集的网址集合</param>
    private static void CollectWebSources(Object? node, List<Object> list, HashSet<String> seen)
    {
        if (node is IDictionary<String, Object> dic)
        {
            if (dic.TryGetValue("url", out var urlValue) && urlValue is String url && !url.IsNullOrEmpty() && seen.Add(url))
            {
                var title = dic.TryGetValue("title", out var titleValue) ? titleValue as String : null;
                list.Add(new Dictionary<String, Object>
                {
                    ["url_citation"] = new Dictionary<String, Object>
                    {
                        ["url"] = url,
                        ["title"] = title.IsNullOrEmpty() ? url : title,
                    },
                });
            }

            foreach (var value in dic.Values)
                CollectWebSources(value, list, seen);
        }
        else if (node is IList<Object> items)
        {
            foreach (var item in items)
                CollectWebSources(item, list, seen);
        }
    }

    /// <inheritdoc/>
    public Task OnAfter(IChatContext context, CancellationToken cancellationToken)
    {
        if (!setting.EnableSuggestedQuestionCache) return Task.CompletedTask;
        if (context.HasError || context.ContentBuilder.Length == 0) return Task.CompletedTask;
        if (context[HitKey] is SuggestedQuestion) return Task.CompletedTask; // 命中场景不回写

        var question = context.UserMessage?.Content;
        if (question.IsNullOrEmpty()) return Task.CompletedTask;

        // 仅在推荐列表中的问题回写本次回复，供下次命中回放缓存（推荐问题由人工维护，不自动晋升）
        var sq = SuggestedQuestion.FindCachedByQuestion(question);
        if (sq == null) return Task.CompletedTask;

        if (context.AssistantMessage is DbChatMessage savedMsg)
        {
            sq.ConversationId = savedMsg.ConversationId;
            sq.MessageId = savedMsg.Id;
            sq.Update();
        }
        // fire-and-forget：记录命中，更新热度分数，不阻塞主流程
        _ = Task.Run(() => sq.RecordHit());
        return Task.CompletedTask;
    }

    /// <summary>缓存回放分块大小。固定速度 4 档：每块字符数</summary>
    private const Int32 CachedChunkSize = 14;

    /// <summary>缓存回放块间延迟（毫秒）。固定速度 4 档，兼顾快速输出与打字机效果</summary>
    private const Int32 CachedDelayMs = 16;

    private static async IAsyncEnumerable<String> ThrottleTextAsync(String text, Int32 chunkSize, Int32 delayMs, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (text.IsNullOrEmpty()) yield break;

        var enumerator = StringInfo.GetTextElementEnumerator(text);
        var buf = new StringBuilder(chunkSize * 4);
        var count = 0;
        while (enumerator.MoveNext())
        {
            buf.Append(enumerator.GetTextElement());
            count++;
            if (count >= chunkSize)
            {
                yield return buf.ToString();
                buf.Clear();
                count = 0;
                await Task.Delay(delayMs, cancellationToken).ConfigureAwait(false);
            }
        }
        if (buf.Length > 0) yield return buf.ToString();
    }
}
