using System.Security.Cryptography;
using System.Text;
using NewLife.AI.Interfaces;
using NewLife.AI.Models;
using NewLife.AI.Turns;
using NewLife.Serialization;

namespace NewLife.ChatAI.Handlers;

/// <summary>消息持久化处理器。通过贡献者落请求快照，通过完成处理器将 <see cref="IChatContext"/> 收集器中的内容写入 DbChatMessage / Conversation</summary>
/// <remarks>
/// <para>事后职责：从 <see cref="IChatContext.ContentBuilder"/>、<see cref="IChatContext.ThinkingBuilder"/>、
/// <see cref="IChatContext.ToolCalls"/>、<see cref="IChatContext.Usage"/> 等收集字段读取最终结果，
/// 写入 <c>flow.AssistantMessage</c> / <c>flow.UserMessage</c> / <c>flow.Conversation</c> 实体。</para>
/// <para>注意：UsageService.Record 由 <c>UsageRecordHandler</c> 负责，本处理器仅写入消息/会话字段。</para>
/// </remarks>
public class PersistMessageHandler(ChatSetting setting) : ITurnContributor, ITurnCompletedHandler, ITurnSourceScope
{
    /// <summary>按当前领域模式声明可持久化的入口来源，供 TurnProfile 在会话入口筛选</summary>
    /// <remarks>Web、定时任务与子智能体始终持久化；网关仅在领域模式开启时保留；StarChat 渠道同样由渠道领域模式控制</remarks>
    public ChatFlowSource SupportedSources
    {
        get
        {
            var sources = ChatFlowSource.Web | ChatFlowSource.Schedule | ChatFlowSource.SubAgent;
            if (setting.EnableGatewayDomainMode) sources |= ChatFlowSource.Gateway;
#if STARCHAT
            // 内置 IM 入站始终保存对话，不再由全局领域模式开关决定是否持久化。
            sources |= ChatFlowSource.Channel;
#endif
            return sources;
        }
    }

    /// <inheritdoc/>
    public ValueTask ContributeAsync(TurnDraft draft, CancellationToken cancellationToken = default)
    {
        if (draft.Context is not IChatContext context) return ValueTask.CompletedTask;

        // 来源范围由 TurnProfile 的 SupportedSources 筛选；网关还需按当前密钥是否开启记录能力判断
        if (ShouldPersist(context))
        {
            // 用户消息
            if (context.UserMessage is DbChatMessage userMessage)
            {
                // 贡献者阶段 AvailableToolNames 尚未填充（由 ChatFlowCore 在模型调用前填充），
                // 此处保存用户 @引用的工具（SelectedTools），完成阶段再覆盖为实际注入 LLM 的工具
                if (draft.SelectedTools.Count > 0)
                    userMessage.ToolNames = String.Join(",", draft.SelectedTools);
                userMessage.Update();
            }

            // 助手消息 Before 快照：尽早记录激活技能，便于极端错误（管道构建失败）时分析
            if (context.AssistantMessage is DbChatMessage assistantBefore)
            {
                // 记录本轮激活的非系统技能
                var activatedSkills = context.ActivatedSkills
                    .Where(s => !s.IsSystem && !s.Name.IsNullOrEmpty())
                    .Select(s => s.Name)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                if (activatedSkills.Count > 0)
                    assistantBefore.SkillNames = String.Join(",", activatedSkills);
                assistantBefore.Update();
            }
        }

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    public ValueTask HandleAsync(TurnCompleted completed, CancellationToken cancellationToken = default)
    {
        if (completed.Context is not IChatContext context) return ValueTask.CompletedTask;

        // 来源范围由 TurnProfile 的 SupportedSources 筛选；网关还需按当前密钥是否开启记录能力判断
        if (ShouldPersist(context))
        {

            // 助手消息
            if (context.AssistantMessage is DbChatMessage assistantMsg)
            {
                // 写入消息内容；收集器为空时回退到缓存回放或非流式原始文本
                var flowContext = context as MessageFlowContext;
                var content = context.ContentBuilder.Length > 0 ? context.ContentBuilder.ToString() : flowContext?.Content;
                var thinking = context.ThinkingBuilder.Length > 0 ? context.ThinkingBuilder.ToString() : flowContext?.ThinkingContent;
                assistantMsg.Content = content;
                assistantMsg.ThinkingContent = thinking;

                // 拒答：流式下发的文本无法撤回，但落库内容必须清空并替换为合规提示，
                // 否则刷新页面或分享会话时会重新展示被拦截的内容
                if (context.FinishReason.EqualIgnoreCase(FinishReason.Refusal.ToApiString()))
                {
                    assistantMsg.Content = L.T("The request was rejected by the provider's content safety policy.");
                    assistantMsg.ThinkingContent = null;
                }
                var toolCalls = context.ToolCalls;
                if (toolCalls.Count > 0)
                {
                    // 工具信息序列化跳过 null 值字段（未执行的入参/出参等省略），存储与解析均更精简
                    assistantMsg.ToolCalls = toolCalls.ToJson(new JsonOptions { IgnoreNullValues = true });
                    assistantMsg.ToolNames = toolCalls.Select(t => t.Name).Distinct().Join();
                }
                // DeepSeek 服务端联网工具：原始调用链单独保存，下一轮原样回传
                if (context["ServerToolCalls"] is String serverToolCalls && !serverToolCalls.IsNullOrEmpty())
                    assistantMsg.ServerToolCalls = serverToolCalls;

                // 记录本轮激活的非系统技能（Loop 过程中可能变化，覆盖 Before 快照）
                var activatedSkills = context.ActivatedSkills
                    .Where(s => !s.IsSystem && !s.Name.IsNullOrEmpty())
                    .Select(s => s.Name)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                if (activatedSkills.Count > 0)
                    assistantMsg.SkillNames = String.Join(",", activatedSkills);

                // 用量与请求参数（不记录到 UsageService，仅写入消息字段）
                var errorDetail = (context as MessageFlowContext)?.DeferredError?.Message;
                // 非流式异常/取消在核心收口后直接通知完成处理器，没有经过适配器的 DeferredError；
                // 回退使用 CancelMessage，避免持久化只留下通用“[生成失败]”而丢失真实错误原因。
                if (errorDetail.IsNullOrEmpty()) errorDetail = context.CancelMessage;
                // 延迟审批恢复前后的两段共享同一助手消息：消息展示用量按整轮累计，context.Usage 仍只代表当前段。
                var messageUsage = CombineUsage(context[ChatContextKeys.PriorUsage] as UsageDetails, context.Usage);
                ApplyUsageToMessage(assistantMsg, messageUsage, context.HasError, errorDetail);
                ApplyRequestParams(assistantMsg, context.ModelConfig, context);
                // 保存本轮系统提示词命名段的完整状态；下一轮按状态差量把新增、替换和退役作为历史内 system 更新投递。
                if (context[ChatContextKeys.SystemSectionsState] is String systemSections)
                    assistantMsg.SystemSections = systemSections;

                // 轮次状态：错误 → 失败；调用方取消 → 取消；其余正常保存 → 已完成。
                // 后台停止不经过调用方令牌，完成后由 OnBackgroundCompleteAsync 按任务终态校正。
                var turnStatus = context.HasError ? TurnStatus.Failed
                    : completed.Status == TurnStatus.Cancelled ? TurnStatus.Cancelled
                    : TurnStatus.Completed;
                assistantMsg.TurnStatus = turnStatus;
                assistantMsg.ErrorCode = turnStatus == TurnStatus.Failed ? (context.CancelCode ?? "STREAM_ERROR")
                    : turnStatus == TurnStatus.Cancelled ? "CANCELLED" : null;
                assistantMsg.UpdateTime = DateTime.Now;

#if STARCHAT
                // 工具调用剥离：完整调用链（含入参/出参，巨型结果压缩）写入独立分片表 ChatToolCall，消息仅存不含参数的摘要，瘦身消息表
                if (!assistantMsg.ToolCalls.IsNullOrEmpty())
                    assistantMsg.ToolCalls = NewLife.StarChat.Services.ToolCallStore.Split(assistantMsg.ConversationId, assistantMsg.Id, assistantMsg.ToolCalls);
#endif
                assistantMsg.Update();

#if STARCHAT
                // 工具循环检查点：请求结束后落最终状态，避免下一轮把已完成任务误判为中断
                if (assistantMsg.Id > 0)
                {
                    var checkpoint = NewLife.StarChat.Entity.AgentTask.FindByTaskId($"conv_{assistantMsg.ConversationId}_msg_{assistantMsg.Id}");
                    if (checkpoint != null)
                    {
                        var waitingApproval = (context["ToolStopReason"] as String) == "WaitingForApproval";
                        // 只有真正完成才置 2；等待审批置 1，失败/取消置 3
                        checkpoint.Status = context.HasError || completed.Status == TurnStatus.Cancelled ? 3 : waitingApproval ? 1 : 2;
                        checkpoint.Update();
                    }
                }
#endif
            }

            // 用户消息：本轮请求装配快照。头/中/尾 system、工具定义、历史窗口与元数据分别落库，
            // 供管理员面板、完整导出与 ChatRequestRebuilder 还原五大盒子
            if (context.UserMessage is DbChatMessage userMessage)
            {
#if STARCHAT
                // StarChat：双写期默认把五列快照落库，完成阶段再写 context.snapshot v2。
                // 仅事件开关开启时停写五列，把“本应落库”的值暂存给完成阶段；事件写失败由完成阶段回写旧列兜底。
                if (setting.ContextSnapshotEventsOnly)
                {
                    userMessage.ToolNames = context.AvailableToolNames?.Join();
                    userMessage.Update();
                    var (turnId, at) = ChatContextSnapshotStore.ResolveTurn(context);
                    context[ChatContextSnapshotKeys.PendingKey] = ChatContextSnapshot.FromContext(context, userMessage, BuildContextMeta(context).ToJson(), at, turnId);
                    context[ChatContextSnapshotKeys.PersistedKey] = true;
                }
                else
                {
                    var snapshotHead = context[ChatContextKeys.SystemHead] as String;
                    var snapshotMiddle = context[ChatContextKeys.SystemMiddle] as String;
                    var snapshotTail = context[ChatContextKeys.SystemTail] as String;
                    var snapshotTools = context[ChatContextKeys.Tools] as String;
                    var snapshotMeta = BuildContextMeta(context).ToJson();
                    // 内容变化，或显式重生成即使内容未变，也要推进代次留下新 TurnId 的快照。
                    // 普通重复完成通知不设置 FreshSnapshot，仍复用原代次并按“代次+内容”幂等判重。
                    var snapshotChanged = userMessage.SnapshotGeneration <= 0
                        || userMessage.SystemHead != snapshotHead
                        || userMessage.SystemMiddle != snapshotMiddle
                        || userMessage.SystemTail != snapshotTail
                        || userMessage.Tools != snapshotTools
                        || userMessage.ContextMeta != snapshotMeta;
                    userMessage.SystemHead = snapshotHead;
                    userMessage.SystemMiddle = snapshotMiddle;
                    userMessage.SystemTail = snapshotTail;
                    userMessage.Tools = snapshotTools;
                    userMessage.ContextMeta = snapshotMeta;
                    userMessage.ToolNames = context.AvailableToolNames?.Join();
                    // 快照代次与五列同时推进，先让主库可识别“列已更新、事件尚未写入”的崩溃窗口；
                    // 若完成阶段事件写失败，Reader 会据列代次领先回到列并标降级，不会把上一代事件当真值。
                    var (snapshotTurnId, _) = ChatContextSnapshotStore.ResolveTurn(context);
                    if (snapshotChanged || (context[ChatContextKeys.FreshSnapshot] is true && snapshotTurnId > userMessage.SnapshotGeneration))
                        userMessage.SnapshotGeneration = Math.Max(userMessage.SnapshotGeneration, snapshotTurnId);
                    userMessage.Update();
                    context[ChatContextSnapshotKeys.PersistedKey] = true;
                }
#else
                userMessage.SystemHead = context[ChatContextKeys.SystemHead] as String;
                userMessage.SystemMiddle = context[ChatContextKeys.SystemMiddle] as String;
                userMessage.SystemTail = context[ChatContextKeys.SystemTail] as String;
                userMessage.Tools = context[ChatContextKeys.Tools] as String;
                userMessage.ContextMeta = BuildContextMeta(context).ToJson();
                userMessage.ToolNames = context.AvailableToolNames?.Join();
                userMessage.Update();
#endif
            }

            // 会话（网关会话的统计由 GatewayService.RecordGatewayConversationAsync 统一累计，
            // 这里若再更新会用桩实体覆盖合并会话的历史累计值）
            if (context.Conversation is Conversation conversation && !context.Source.HasFlag(ChatFlowSource.Gateway))
            {
                conversation.LastMessageTime = DateTime.Now;
                conversation.MessageCount = DbChatMessage.CountByConversationId(conversation.Id);
                if (context.Usage != null)
                {
                    conversation.InputTokens += context.Usage.InputTokens;
                    conversation.OutputTokens += context.Usage.OutputTokens;
                    conversation.TotalTokens += context.Usage.TotalTokens;
                    conversation.ElapsedMs += context.Usage.ElapsedMs;
                }
                if (context.ModelConfig != null) conversation.ModelName = context.ModelConfig.Name;

                // 聚合会话级技能列表：合并本轮用户消息 SkillNames 与会话已有 SkillNames，去重
                MergeConversationSkillNames(context, conversation);

                conversation.Update();
            }
        }

        return ValueTask.CompletedTask;
    }

    private static Boolean ShouldPersist(IChatContext context)
    {
        // TurnProfile.Persist=false 是显式的临时/无存储模式：贡献者和完成处理器都不得写消息快照或正文。
        if (context is MessageFlowContext flow && flow.Profile?.Persist == false) return false;

        // 入口来源范围已由 TurnProfile 按 SupportedSources 筛选；此处只判断网关密钥是否开启记录（非网关请求缺省为 true）
        return MessageFlowForGateway.IsCapabilityEnabled(context, MessageFlowForGateway.EnableRecordingItemKey);
    }

    /// <summary>构建本轮请求上下文元数据。装配阶段由 ContextSnapshotObserver 采集事实，这里补齐哈希、模型参数与分段来源</summary>
    /// <param name="context">对话上下文</param>
    /// <returns>请求上下文元数据</returns>
    private static ChatContextMeta BuildContextMeta(IChatContext context)
    {
        var head = context[ChatContextKeys.SystemHead] as String;
        var middle = context[ChatContextKeys.SystemMiddle] as String;
        var tail = context[ChatContextKeys.SystemTail] as String;
        var tools = context[ChatContextKeys.Tools] as String;

        // 兜底：过滤器未执行（缓存命中/提前取消）时，至少把头尾从上下文补上
        if (head.IsNullOrEmpty() && context.ContextMessages?.FirstOrDefault(m => m.Role.EqualIgnoreCase("system"))?.Content is String h)
            head = h;
        if (tail.IsNullOrEmpty()) tail = context[ChatContextKeys.SystemTail] as String;

        var meta = new ChatContextMeta
        {
            Version = 1,
            HeadHash = Hash(head),
            MiddleHash = Hash(middle),
            TailHash = Hash(tail),
            ToolsHash = Hash(tools),
            HistoryIds = context[ChatContextKeys.HistoryIds] as Int64[] ?? [],
            Compacted = context[ChatContextKeys.Compacted] is true,
            EarlyTruncated = context[ChatContextKeys.EarlyTruncated] is true,
            HardTruncated = context[ChatContextKeys.HardTruncated] is true,
            Model = context.Options?.Model,
            MaxOutputTokens = context.Options?.MaxTokens ?? 0,
            Temperature = context.Options?.Temperature,
            ThinkingMode = (Int32)context.ThinkingMode,
            InputBudget = Convert.ToInt32(context[ChatContextKeys.InputBudget] ?? 0),
            EvidenceSetId = context[ChatContextKeys.EvidenceSetId] as String,
        };
        if (context[TurnOutcome.ContextKey] is TurnOutcome outcome && outcome.Warnings.Count > 0)
            meta.ValidationWarnings = [.. outcome.Warnings];
        if (context[TurnOutcome.ContextKey] is TurnOutcome outcomeWithItems && outcomeWithItems.Items.Count > 0)
            meta.ValidationItems = new Dictionary<String, Object?>(outcomeWithItems.Items, StringComparer.OrdinalIgnoreCase);
        if (context is MessageFlowContext flowContext && flowContext.Profile != null)
        {
            meta.TurnProfileName = flowContext.Profile.Name;
            meta.TurnProfileSummary = flowContext.Profile.ToString();
        }

#if STARCHAT
        // 分段来源：StarChat 的 PromptAssemblyLog 记录技能/记忆/知识等取舍
        var decisions = NewLife.StarChat.Services.Evolution.PromptAssemblyLog.Read(context);
        if (decisions.Count > 0)
        {
            var segments = new List<PromptSegment>(decisions.Count);
            foreach (var item in decisions)
            {
                segments.Add(new PromptSegment
                {
                    Kind = item.Kind,
                    Source = item.Source,
                    Placement = item.Placement,
                    Selected = item.Selected,
                    Reason = item.Reason,
                    Chars = item.Chars,
                });
            }
            meta.Segments = segments;
        }
#endif

        return meta;
    }

    /// <summary>计算文本指纹。SHA256 前 16 位，空文本返回 null</summary>
    /// <param name="text">文本</param>
    /// <returns>十六进制指纹</returns>
    private static String? Hash(String? text)
    {
        if (text.IsNullOrEmpty()) return null;

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(hash).ToLowerInvariant()[..16];
    }

    /// <summary>将用量统计写入 AI 回复消息实体（不保存）</summary>
    /// <param name="msg">消息实体</param>
    /// <param name="usage">用量统计</param>
    /// <param name="hasError">是否有错误</param>
    /// <param name="errorDetail">错误详情。已本地化的可见错误块（原因+建议+折叠的原始报错）</param>
    private static void ApplyUsageToMessage(DbChatMessage msg, UsageDetails? usage, Boolean hasError, String? errorDetail = null)
    {
        if (msg.Content.IsNullOrEmpty())
        {
            // 空内容兜底：无论是否携带思考内容都写入可见提示，避免用户看到空白消息。
            // 思考内容已在上方从 ThinkingBuilder 写入 ThinkingContent，此处不覆盖；
            // 历史缺陷：Content 为空 + 无错误 + ThinkingContent 非空时 Content 保持空，导致消息落库为空白
            if (hasError)
                msg.Content = errorDetail.IsNullOrEmpty() ? "[生成失败]" : ChatErrorExplainService.AppendErrorBlock(null, errorDetail);
            else
                msg.Content = "[已中断]";
        }
        else if (hasError && !errorDetail.IsNullOrEmpty())
        {
            // 保留已生成的半截正文，把错误块追加到末尾；隐藏标记用于刷新去重与上下文字段剥离
            msg.Content = ChatErrorExplainService.AppendErrorBlock(msg.Content, errorDetail);
        }

        // 出错时标记完成原因，DTO 据此回传 Error 状态，刷新后仍显示错误样式
        if (hasError) msg.FinishReason = "error";

        // 仅当 LLM 返回有效 Token 数据时才写入，避免用全零 UsageDetails 覆盖消息已有数据
        // （全零 UsageDetails 通常来自异常路径中 lastUsage ??= new UsageDetails() 创建的虚假对象）
        if (usage is { TotalTokens: > 0 })
        {
            msg.InputTokens = usage.InputTokens;
            msg.OutputTokens = usage.OutputTokens;
            msg.TotalTokens = usage.TotalTokens;
            msg.ElapsedMs = usage.ElapsedMs;
        }
    }

    /// <summary>合并审批恢复前后的分段用量，只生成新对象。</summary>
    private static UsageDetails? CombineUsage(UsageDetails? prior, UsageDetails? current)
    {
        if (prior == null) return current;
        if (current == null) return prior;
        return prior.Add(current);
    }

    /// <summary>将请求参数写入消息实体（不保存）</summary>
    /// <param name="msg">消息实体</param>
    /// <param name="modelConfig">模型配置</param>
    /// <param name="context">对话上下文</param>
    private static void ApplyRequestParams(IChatMessage msg, IModelConfig modelConfig, IChatContext context)
    {
        msg.ModelName = modelConfig.Code;
        if (context.Options.MaxTokens > 0) msg.MaxTokens = context.Options.MaxTokens.Value;
        if (context.Options.Temperature != null) msg.Temperature = context.Options.Temperature.Value;
        if (!context.FinishReason.IsNullOrEmpty()) msg.FinishReason = context.FinishReason;
    }

    /// <summary>合并本轮消息的技能到会话级技能列表，去重</summary>
    private static void MergeConversationSkillNames(IChatContext context, Conversation conversation)
    {
        //// 收集本轮用户消息的 SkillNames
        //var newSkills = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        //if (context.UserMessage is DbChatMessage userMsg && !userMsg.SkillNames.IsNullOrEmpty())
        //{
        //    foreach (var s in userMsg.SkillNames!.Split(','))
        //    {
        //        var trimmed = s.Trim();
        //        if (!trimmed.IsNullOrEmpty()) newSkills.Add(trimmed);
        //    }
        //}

        //if (newSkills.Count == 0) return;

        //// 合并会话已有 SkillNames
        //if (!conversation.SkillNames.IsNullOrEmpty())
        //{
        //    foreach (var s in conversation.SkillNames!.Split(','))
        //    {
        //        var trimmed = s.Trim();
        //        if (!trimmed.IsNullOrEmpty()) newSkills.Add(trimmed);
        //    }
        //}

        //conversation.SkillNames = String.Join(",", newSkills);
        if (conversation.SkillName.IsNullOrEmpty() && context.UserMessage is DbChatMessage userMsg)
        {
            conversation.SkillName = userMsg.SkillNames?.Split(',').FirstOrDefault();
        }
    }
}
