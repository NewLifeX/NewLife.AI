using NewLife.AI.Turns;
using NewLife.Log;

namespace NewLife.ChatAI.Handlers;

/// <summary>自学习处理器。属于知识进化层，事前注入记忆上下文，事后异步触发自学习分析</summary>
/// <remarks>
/// 记忆注入与学习分析通过轮次贡献者、完成处理器两个窄插件位接入。
/// <list type="bullet">
/// <item><description>贡献者：从 MemoryService 注入用户记忆到系统提示词</description></item>
/// <item><description>完成处理器：触发 ConversationAnalysisService 自学习分析（火焰即忘）</description></item>
/// </list>
/// 注册顺序：应位于 SkillActivation / TitleGeneration 之后，位于 UsageRecord / PersistMessage 之前，
/// 确保记忆上下文覆盖在技能提示词之后，同时分析时已有完整响应。
/// </remarks>
/// <param name="analysisService">对话分析与记忆服务</param>
/// <param name="chatSetting">配置</param>
/// <param name="log">日志</param>
public class LearningHandler(ConversationAnalysisService analysisService, ChatSetting chatSetting, ILog log) : ITurnContributor, ITurnCompletedHandler
{
    /// <summary>轮次完成副作用：触发自学习分析（火焰即忘）</summary>
    /// <param name="completed">本轮完成信息</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    public ValueTask HandleAsync(TurnCompleted completed, CancellationToken cancellationToken = default)
    {
        // 只从成功完成的轮次学习，失败/取消/进行中的半截输出不触发分析。
        if (!completed.Succeeded) return ValueTask.CompletedTask;
        if (completed.Context != null)
            return new ValueTask(RunAfterAsync(completed.Context, cancellationToken));
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    public ValueTask ContributeAsync(TurnDraft draft, CancellationToken cancellationToken = default)
    {
        if (!chatSetting.EnableAutoLearning) return ValueTask.CompletedTask;
        if (draft.Context is not IChatContext context) return ValueTask.CompletedTask;
        // 网关密钥关闭记忆注入时不读记忆
        if (!MessageFlowForGateway.IsCapabilityEnabled(context, MessageFlowForGateway.EnableMemoryItemKey)) return ValueTask.CompletedTask;

        var userId = context.UserId;
        if (userId > 0)
            InjectMemoryContext(context, draft, userId);

        return ValueTask.CompletedTask;
    }

    /// <summary>轮次完成后触发自学习分析，并按配置与状态决定是否跳过</summary>
    /// <param name="context">本轮上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    private Task RunAfterAsync(IChatContext context, CancellationToken cancellationToken)
    {
        if (!chatSetting.EnableAutoLearning) return Task.CompletedTask;
        // 网关密钥关闭记忆学习时不触发自学习分析
        if (!MessageFlowForGateway.IsCapabilityEnabled(context, MessageFlowForGateway.EnableLearningItemKey)) return Task.CompletedTask;
        // 用户级自学习开关：用户在设置中关闭个人学习后不再触发自动分析（无设置记录默认启用）
        if (!UserSetting.IsLearningEnabled(context.UserId)) return Task.CompletedTask;
        if (context.HasError) return Task.CompletedTask;

        TriggerAnalysisFireAndForget(context, "Chat");
        return Task.CompletedTask;
    }

    #region 辅助

    /// <summary>将用户记忆注入到上下文消息的系统提示词中</summary>
    /// <param name="context">对话上下文</param>
    /// <param name="userId">用户编号</param>
    private void InjectMemoryContext(IChatContext context, TurnDraft draft, Int32 userId)
    {
        try
        {
            var memoryContext = analysisService.MemoryService.BuildContextForUser(userId);
            if (memoryContext.IsNullOrEmpty()) return;

            // 记忆随当前 query 预过滤，可能每轮变化，放尾部动态段
            draft.TailSegments.Add(memoryContext);
        }
        catch (Exception ex)
        {
            log?.Error("[Learning] Failed to inject the memory context: {0}", ex.Message);
        }
    }

    /// <summary>触发自学习分析（火焰即忘）</summary>
    /// <param name="context">对话上下文</param>
    /// <param name="triggerReason">触发来源标识</param>
    private void TriggerAnalysisFireAndForget(IChatContext context, String triggerReason)
    {
        var userId = context.UserId;
        if (userId <= 0) return;

        var conversationId = context.Conversation?.Id ?? 0L;
        var requestMessages = context.ContextMessages.ToList();  // 捕获快照，避免外部修改

        var assistantText = context.ContentBuilder.ToString();
        if (assistantText.IsNullOrEmpty()) return;

        var response = new ChatResponse();
        response.Add(assistantText);
        response.Usage = context.Usage;

        _ = Task.Run(async () =>
        {
            try
            {
                await analysisService.AnalyzeAsync(userId, conversationId, requestMessages, response, triggerReason).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                log?.Error("[Learning] Self-learning analysis task failed: {0}", ex.Message);
            }
        });
    }

    #endregion

    #region 日志
    #endregion
}
