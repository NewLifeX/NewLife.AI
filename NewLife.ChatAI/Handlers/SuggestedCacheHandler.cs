using NewLife.AI.Turns;
using NewLife;
using NewLife.Log;
using NewLife.Serialization;
using System.Text.RegularExpressions;

namespace NewLife.ChatAI.Handlers;

/// <summary>推荐问题缓存处理器。同时实现 <see cref="IAnswerSource"/>（直接回答）与 <see cref="ITurnCompletedHandler"/>（事后回写）</summary>
/// <remarks>
/// <para>直接回答 (<see cref="TryAnswerAsync"/>)：精确匹配当天缓存，并要求模型编码与思考模式一致；带附件或开启联网搜索的请求不参与缓存。命中则返回已保存的正文、思考与工具调用记录，跳过上下文贡献者与模型调用。</para>
/// <para>事后 (<see cref="HandleAsync"/>)：仅在推荐列表中的问题回写本次回复，供下次命中回放缓存；推荐问题由人工维护。</para>
/// <para>总开关 <see cref="IChatSetting.EnableSuggestedQuestionCache"/> 关闭时整个处理器直接透传：不读缓存、不回放、不回写。</para>
/// </remarks>
public class SuggestedCacheHandler(IChatSetting setting) : IAnswerSource, ITurnCompletedHandler, ITurnSourceScope
{
    private const String HitKey = "SuggestedHit";

    /// <summary>轮次完成副作用：仅在推荐列表中的问题回写本次回复，供下次命中回放缓存</summary>
    /// <param name="completed">本轮完成信息</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    public ValueTask HandleAsync(TurnCompleted completed, CancellationToken cancellationToken = default)
    {
        // 失败/取消的半截输出不是有效答案，不能回写推荐问题缓存。
        if (!completed.Succeeded) return ValueTask.CompletedTask;
        if (completed.Context is IChatContext context)
            return new ValueTask(WriteBackAsync(context));
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    /// <remarks>推荐问题缓存按问题内容跨用户共享，仅适用于 Web 对话；重新生成、编辑重发始终回到模型</remarks>
    public ChatFlowSource SupportedSources => ChatFlowSource.Web;

    /// <summary>尝试直接返回推荐问题缓存。命中时写入跳过回写的内部标记并记录热度</summary>
    /// <param name="context">回答来源上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>缓存回放结果；未命中或源消息不存在时返回空</returns>
    public ValueTask<AnswerSourceResult?> TryAnswerAsync(AnswerSourceContext context, CancellationToken cancellationToken = default)
    {
        if (!setting.EnableSuggestedQuestionCache) return new((AnswerSourceResult?)null);

        // 重新生成和编辑重发必须真正回到模型；命中缓存会把上一次失败回复原样不断回放，用户永远无法恢复
        if (!CanReuseCachedReply(context.Kind)) return new((AnswerSourceResult?)null);

        var chatContext = context.Context;
        if (HasUncacheableInput(chatContext)) return new((AnswerSourceResult?)null);

        var content = context.Input;
        if (content.IsNullOrEmpty()) return new((AnswerSourceResult?)null);

        var cached = SuggestedQuestion.FindCachedTodayByQuestion(content);
        if (cached == null) return new((AnswerSourceResult?)null);

        var sourceMsg = DbChatMessage.FindById(cached.MessageId);
        if (sourceMsg == null) return new((AnswerSourceResult?)null);
        // 不同模型、不同思考模式的回答不能互相回放；缺少当前模型信息的旧调用方仍沿用原有按问题命中行为。
        if (!MatchesCacheScope(chatContext, sourceMsg)) return new((AnswerSourceResult?)null);

        var result = new AnswerSourceResult
        {
            Content = sourceMsg.Content ?? String.Empty,
            ThinkingContent = sourceMsg.ThinkingContent,
            ServerToolCalls = sourceMsg.ServerToolCalls,
            WebCitations = ExtractWebCitations(sourceMsg.ServerToolCalls),
        };
#if STARCHAT
        // 展示元数据存于会话事件账本；旧消息没有该事件时继续使用上面的 ServerToolCalls 回退。
        var view = NewLife.StarChat.Services.MessageViewStore.ReadForMessage(sourceMsg.ConversationId, sourceMsg);
        if (view != null)
        {
            if (!view.WebCitations.IsNullOrEmpty()) result.WebCitations = view.WebCitations;
            result.ThinkingTime = view.ThinkingTime;
            if (view.ThinkingSegments is { Count: > 0 }) result.ThinkingSegments.AddRange(view.ThinkingSegments);
        }
#endif
#if STARCHAT
        // StarChat 的消息表只保存工具调用摘要，完整入参/出参在 ChatToolCall 分片表。
        // 回放必须解析完整记录，否则缓存命中后图表、Widget、检查点等依赖结果的卡片会丢失内容。
        if (!sourceMsg.ToolCalls.IsNullOrEmpty())
            result.ToolCalls.AddRange(NewLife.StarChat.Services.ToolCallStore.Resolve(sourceMsg.Id, sourceMsg.ToolCalls));
#else
        result.ToolCalls.AddRange(ParseToolCalls(sourceMsg.ToolCalls));
#endif

        // 本轮是缓存回放：完成处理器不再反写推荐问题
        context.Context?[HitKey] = cached;
        DefaultSpan.Current?.AppendTag(cached.Title!);
        // fire-and-forget：记录命中，更新热度分数，不阻塞主流程
        _ = Task.Run(() => cached.RecordHit());

        return new(result);
    }

    /// <summary>是否允许使用推荐问题缓存。只有发送新消息时才回放缓存，重新生成或编辑重发始终重新调用模型。</summary>
    /// <param name="kind">消息流入口类型</param>
    /// <returns>允许命中缓存时返回 true</returns>
    internal static Boolean CanReuseCachedReply(FlowKind kind) => kind == FlowKind.Stream;

    /// <summary>是否带附件或开启联网搜索。此类请求依赖当轮输入，不读取也不回写通用推荐缓存。</summary>
    /// <param name="context">当前对话上下文</param>
    /// <returns>不可使用缓存时返回 true</returns>
    internal static Boolean HasUncacheableInput(IChatContext? context)
    {
        if (context == null) return false;
        if (context.Options?.EnableWebSearch == true) return true;

        if (!context.UserMessage?.Attachments.IsNullOrEmpty() == true) return true;
        if (HasAttachmentReference(context.UserMessage?.Content)) return true;

        // 当前会话历史中的附件对虚拟文件系统可见；即使本轮未保存 Attachments，也不能把
        // 依赖附件内容的推荐答案当作通用答案回放。
        if (context is MessageFlowContext flow)
        {
            foreach (var message in flow.HistoryMessages)
            {
                if (message.Role.EqualIgnoreCase("user") && !message.Attachments.IsNullOrEmpty()) return true;
                if (HasAttachmentReference(message.Content)) return true;
            }
        }

        // 附件也可能只进入本轮构造出的 user 多模态内容（内联图片、文档展开后的路径提示），
        // 而不出现在 UserMessage.Attachments 里。这里检查送去模型的最后一条 user 内容。
        var lastUser = context.ContextMessages?.LastOrDefault(e => e.Role.EqualIgnoreCase("user"));
        if (lastUser != null)
        {
            if (lastUser.Contents is { Count: > 0 })
            {
                foreach (var part in lastUser.Contents)
                {
                    if (part is ImageContent or AudioContent or DataContent or FileContent) return true;
                    if (part is TextContent text && HasAttachmentReference(text.Text)) return true;
                }
            }
            if (lastUser.Content is String textContent && HasAttachmentReference(textContent)) return true;
        }

        return false;
    }

    private static readonly Regex AttachmentPathRegex = new(@"(?i)(?:^|[\s""'`(\[{:/\\])attachments[\\/]", RegexOptions.Compiled);

    /// <summary>判断文本是否引用附件虚拟路径、附件下载地址或内联图片。命中时保守地不参与推荐缓存。</summary>
    /// <param name="text">待判断文本</param>
    /// <returns>含有附件引用时返回 true</returns>
    internal static Boolean HasAttachmentReference(String? text)
        => !text.IsNullOrEmpty()
           && (AttachmentPathRegex.IsMatch(text!)
               || text.Contains("/api/attachments/", StringComparison.OrdinalIgnoreCase)
               || text.Contains("data:image/", StringComparison.OrdinalIgnoreCase)
               || text.Contains("【附件：", StringComparison.Ordinal));

    /// <summary>判断源消息是否与当前请求的模型、思考模式一致。</summary>
    /// <param name="context">当前对话上下文</param>
    /// <param name="source">缓存绑定的源助手消息</param>
    /// <returns>匹配时返回 true</returns>
    internal static Boolean MatchesCacheScope(IChatContext? context, DbChatMessage source)
    {
        if (context == null) return true;
        if (HasUncacheableInput(context)) return false;
        if (context.ThinkingMode != source.ThinkingMode) return false;

        var modelCode = context.ModelConfig?.Code;
        return modelCode.IsNullOrEmpty() || String.Equals(modelCode, source.ModelName, StringComparison.OrdinalIgnoreCase);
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

    /// <summary>轮次完成后回写推荐问题缓存；命中回放或出错时不回写</summary>
    /// <param name="context">本轮消息流上下文</param>
    /// <returns></returns>
    private Task WriteBackAsync(IChatContext context)
    {
        if (!setting.EnableSuggestedQuestionCache) return Task.CompletedTask;
        if (context.HasError || context.ContentBuilder.Length == 0) return Task.CompletedTask;
        // 等待人工审批只是本轮暂停，不是最终答案；恢复完成后会再次进入完成处理器，届时才允许回写缓存。
        if (String.Equals(context["ToolStopReason"] as String, "WaitingForApproval", StringComparison.Ordinal)) return Task.CompletedTask;
        // 带附件或联网搜索的回答依赖当轮输入，不能成为其他请求的通用缓存。
        if (HasUncacheableInput(context)) return Task.CompletedTask;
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

}
