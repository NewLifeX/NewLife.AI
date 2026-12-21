using NewLife.AI.Turns;

namespace NewLife.ChatAI.Handlers;

/// <summary>用量入库处理器。事后通过 <see cref="UsageService"/> 记录 Token 使用、调用次数等度量</summary>
/// <param name="usageService">用量服务（可为 null）</param>
[ChatHandlerOrder(After = 9000)]
[ChatPlugin(true, Group = "Core")]
public class UsageRecordHandler(UsageService? usageService) : ChatHandlerBase, IChatHandlerScope, ITurnCompletedHandler
{
    /// <inheritdoc/>
    /// <remarks>网关用量由网关出口适配器记录，此处只覆盖 Web 与渠道</remarks>
    public ChatFlowSource SupportedSources => ChatFlowSource.Web | ChatFlowSource.Channel;

    /// <inheritdoc/>
    /// <remarks>用量属于核心运营能力，精简链模式下仍需执行</remarks>
    public ChatHandlerTier Tier => ChatHandlerTier.Core;

    /// <inheritdoc/>
    public override ChatHandlerCapabilities Capabilities => ChatHandlerCapabilities.After;

    ///// <inheritdoc/>
    //public Task OnBefore(IChatContext context, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc/>
    public override Task OnAfter(IChatContext context, CancellationToken cancellationToken)
    {
        if (usageService == null) return Task.CompletedTask;
        //if (context is not MessageFlowContext flow) return Task.CompletedTask;

        // 主流程用量（Source=Chat）。渠道来源暂由本 Handler 记录（渠道适配器侧暂无独立用量记录点）
        if (context.Usage != null)
        {
            if (context.Usage.FinishReason.IsNullOrEmpty()) context.Usage.FinishReason = context.FinishReason;
            usageService.Record(context.Conversation, context.AssistantMessage, null, context.ModelConfig, context.Usage, "Chat");
        }

        //// 子流程用量（Sandwich/Title 等）——Before 阶段同步子流程积累的用量，独立落库
        //foreach (var (source, subUsage) in context.SubFlowUsages)
        //{
        //    usageService.Record(context.Conversation, context.AssistantMessage, context.ModelConfig, subUsage, source);
        //}

        return Task.CompletedTask;
    }

    /// <summary>轮次完成副作用：在结果保存后写入用量。仅处理 Web 与渠道来源，网关用量仍由网关出口记录。</summary>
    /// <param name="completed">本轮完成信息</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    public ValueTask HandleAsync(TurnCompleted completed, CancellationToken cancellationToken = default)
    {
        if (usageService == null || completed.Usage == null) return ValueTask.CompletedTask;
        if (!completed.Source.HasFlag(ChatFlowSource.Web) && !completed.Source.HasFlag(ChatFlowSource.Channel)) return ValueTask.CompletedTask;

        if (completed.Usage.FinishReason.IsNullOrEmpty()) completed.Usage.FinishReason = completed.FinishReason;
        usageService.Record(completed.Conversation, completed.AssistantMessage, null, completed.ModelConfig, completed.Usage, "Chat");
        return ValueTask.CompletedTask;
    }
}
