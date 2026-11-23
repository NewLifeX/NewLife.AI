using NewLife.AI.Interfaces;
using NewLife.Serialization;

namespace NewLife.ChatAI.Handlers;

/// <summary>消息持久化处理器。事后将 <see cref="IChatContext"/> 收集器中的内容写入 DbChatMessage / Conversation</summary>
/// <remarks>
/// <para>事后职责：从 <see cref="IChatContext.ContentBuilder"/>、<see cref="IChatContext.ThinkingBuilder"/>、
/// <see cref="IChatContext.ToolCalls"/>、<see cref="IChatContext.Usage"/> 等收集字段读取最终结果，
/// 写入 <c>flow.AssistantMessage</c> / <c>flow.UserMessage</c> / <c>flow.Conversation</c> 实体。</para>
/// <para>注意：UsageService.Record 由 <c>UsageRecordHandler</c> 负责，本处理器仅写入消息/会话字段。</para>
/// </remarks>
[ChatHandlerOrder(9999)]
public class PersistMessageHandler(ChatSetting setting) : ChatHandlerBase, IChatHandlerScope
{
    /// <inheritdoc/>
    /// <remarks>持久化处理器适用于所有来源</remarks>
    public ChatFlowSource SupportedSources => ChatFlowSource.All;

    /// <inheritdoc/>
    /// <remarks>持久化是核心能力，始终保留在链中</remarks>
    public ChatHandlerTier Tier => ChatHandlerTier.Core;

    ///// <inheritdoc/>
    //public ChatHandlerCapabilities Capabilities => ChatHandlerCapabilities.Before | ChatHandlerCapabilities.After;

    /// <inheritdoc/>
    public override Task OnBefore(IChatContext context, CancellationToken cancellationToken)
    {
        // 未开启持久化时跳过数据库写入（网关场景：领域模式开启且密钥记录开关开启才记录；渠道场景：领域模式开启才持久化）
        if (context.Source.HasFlag(ChatFlowSource.Web) ||
            context.Source.HasFlag(ChatFlowSource.Gateway) && setting.EnableGatewayDomainMode
                && MessageFlowForGateway.IsCapabilityEnabled(context, MessageFlowForGateway.EnableRecordingItemKey)
#if STARCHAT
            || context.Source.HasFlag(ChatFlowSource.Channel) && setting.EnableChannelDomainMode
#endif
            )
        {
            // 用户消息
            if (context.UserMessage is DbChatMessage userMessage)
            {
                // 提取最终 system 消息全文：与 FlushSystemSegments 逻辑对齐，
                // 拼接 ContextMessages[首个system] + SystemSegments + TailSegments，完整还原发给 LLM 的内容
                userMessage.ThinkingContent = BuildSystemSnapshot(context);
                // Before 阶段 AvailableToolNames 尚未填充（由 BuildPipelineClient 在 Core 阶段填充），
                // 此处保存用户 @引用的工具（SelectedTools），After 阶段再覆盖为实际注入 LLM 的工具
                if (context.SelectedTools.Count > 0)
                    userMessage.ToolNames = String.Join(",", context.SelectedTools);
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

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task OnAfter(IChatContext context, CancellationToken cancellationToken)
    {
        // 未开启持久化时跳过数据库写入（网关场景：领域模式开启且密钥记录开关开启才记录；渠道场景：领域模式开启才持久化）
        if (context.Source.HasFlag(ChatFlowSource.Web) ||
            context.Source.HasFlag(ChatFlowSource.Gateway) && setting.EnableGatewayDomainMode
                && MessageFlowForGateway.IsCapabilityEnabled(context, MessageFlowForGateway.EnableRecordingItemKey)
#if STARCHAT
            || context.Source.HasFlag(ChatFlowSource.Channel) && setting.EnableChannelDomainMode
#endif
            )
        {

            // 助手消息
            if (context.AssistantMessage is DbChatMessage assistantMsg)
            {
                // 写入消息内容
                assistantMsg.Content = context.ContentBuilder.ToString();
                assistantMsg.ThinkingContent = context.ThinkingBuilder.ToString();
                var toolCalls = context.ToolCalls;
                if (toolCalls.Count > 0)
                {
                    // 工具信息序列化跳过 null 值字段（未执行的入参/出参等省略），存储与解析均更精简
                    assistantMsg.ToolCalls = toolCalls.ToJson(new JsonOptions { IgnoreNullValues = true });
                    assistantMsg.ToolNames = toolCalls.Select(t => t.Name).Distinct().Join();
                }

                // 记录本轮激活的非系统技能（Loop 过程中可能变化，覆盖 Before 快照）
                var activatedSkills = context.ActivatedSkills
                    .Where(s => !s.IsSystem && !s.Name.IsNullOrEmpty())
                    .Select(s => s.Name)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                if (activatedSkills.Count > 0)
                    assistantMsg.SkillNames = String.Join(",", activatedSkills);

                // 用量与请求参数（不记录到 UsageService，仅写入消息字段）
                ApplyUsageToMessage(assistantMsg, context.Usage, context.HasError, (context as MessageFlowContext)?.DeferredError?.Message);
                ApplyRequestParams(assistantMsg, context.ModelConfig, context);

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
                    var checkpoint = NewLife.StarChat.Entity.AgentTaskCheckpoint.FindByTaskId($"conv_{assistantMsg.ConversationId}_msg_{assistantMsg.Id}");
                    if (checkpoint != null)
                    {
                        checkpoint.Status = context.HasError ? 3 : 2;
                        checkpoint.Update();
                    }
                }
#endif
            }

            // 用户消息
            if (context.UserMessage is DbChatMessage userMessage)
            {
                userMessage.ThinkingContent = BuildSystemSnapshot(context);
                userMessage.ToolNames = context.AvailableToolNames?.Join();
                userMessage.Update();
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

        return Task.CompletedTask;
    }

    /// <summary>构建本轮 system 上下文快照。首条 system（稳定头）+ SystemSegments/TailSegments（动态段），用于调试与重生成一致性</summary>
    /// <param name="context">对话上下文</param>
    /// <returns>完整 system 上下文文本</returns>
    private static String? BuildSystemSnapshot(IChatContext context)
    {
        var systemContent = context.ContextMessages?.FirstOrDefault(m => m.Role == "system")?.Content as String;
        if (context.SystemSegments.Count == 0 && context.TailSegments.Count == 0) return systemContent;

        var parts = new List<String>(context.SystemSegments.Count + context.TailSegments.Count);
        foreach (var s in context.SystemSegments)
            parts.Add(s);
        foreach (var s in context.TailSegments)
            parts.Add(s);

        var extra = String.Join("\n\n", parts);
        return systemContent.IsNullOrEmpty() ? extra : systemContent + "\n\n" + extra;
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
