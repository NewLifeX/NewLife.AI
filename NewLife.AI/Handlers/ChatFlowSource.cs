namespace NewLife.AI.Handlers;

/// <summary>对话消息流来源。标识当前 <see cref="IChatContext"/> 从哪条入口路径进入本轮处理。</summary>
/// <remarks>
/// 入口适配器据此构建本轮 <c>TurnProfile</c>；窄插件位通过 <c>ITurnSourceScope</c> 声明支持的来源。
/// </remarks>
[Flags]
public enum ChatFlowSource
{
    /// <summary>无来源（占位，不应出现在运行时）</summary>
    None = 0,

    /// <summary>Web 主对话（<c>MessagesController</c> → <c>MessageService</c>）</summary>
    Web = 1,

    /// <summary>API 网关（<c>GatewayController</c> → <c>GatewayMessageFlow</c>）</summary>
    Gateway = 2,

    /// <summary>IM/OA 渠道（钉钉/企微/飞书/Webhook → <c>ChannelMessageFlow</c>）</summary>
    Channel = 4,

    /// <summary>定时任务（<c>ChatJobSchedulerService</c> → <c>MessageFlowForSchedule</c>）</summary>
    Schedule = 8,

    /// <summary>子智能体（<c>SubAgentRuntime</c> → <c>MessageFlowForSubAgent</c>）</summary>
    SubAgent = 16,

    /// <summary>所有来源（Web | Gateway | Channel | Schedule | SubAgent）</summary>
    All = Web | Gateway | Channel | Schedule | SubAgent,
}
