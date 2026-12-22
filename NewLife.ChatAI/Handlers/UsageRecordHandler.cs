using NewLife.AI.Handlers;
using NewLife.AI.Turns;

namespace NewLife.ChatAI.Handlers;

/// <summary>用量入库处理器。轮次完成后通过 <see cref="UsageService"/> 记录 Token 使用、调用次数等度量</summary>
/// <param name="usageService">用量服务（可为 null）</param>
public class UsageRecordHandler(UsageService? usageService) : ITurnCompletedHandler, ITurnSourceScope
{
    /// <inheritdoc/>
    public ChatFlowSource SupportedSources => ChatFlowSource.Web | ChatFlowSource.Channel | ChatFlowSource.Schedule | ChatFlowSource.SubAgent;

    ///// <inheritdoc/>
    //public Task OnBefore(IChatContext context, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>轮次完成副作用：在结果保存后写入用量。处理 Web、渠道、定时任务与子智能体来源，网关用量仍由网关出口记录。</summary>
    /// <param name="completed">本轮完成信息</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    public ValueTask HandleAsync(TurnCompleted completed, CancellationToken cancellationToken = default)
    {
        if (usageService == null || completed.Usage == null) return ValueTask.CompletedTask;

        if (completed.Usage.FinishReason.IsNullOrEmpty()) completed.Usage.FinishReason = completed.FinishReason;
        usageService.Record(completed.Conversation, completed.AssistantMessage, null, completed.ModelConfig, completed.Usage, "Chat");

        //// 子流程用量（Sandwich/Title 等）——Before 阶段同步子流程积累的用量，独立落库
        //foreach (var (source, subUsage) in context.SubFlowUsages)
        //{
        //    usageService.Record(context.Conversation, context.AssistantMessage, context.ModelConfig, subUsage, source);
        //}

        return ValueTask.CompletedTask;
    }
}
