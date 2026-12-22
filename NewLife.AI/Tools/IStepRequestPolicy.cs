using NewLife.AI.Clients;
using NewLife.AI.Models;

namespace NewLife.AI.Tools;

/// <summary>步骤请求整形策略。每次模型调用前只在本次发送副本上执行，不修改共享历史与已持久化消息。</summary>
public interface IStepRequestPolicy
{
    /// <summary>整理本次模型调用的发送副本</summary>
    /// <param name="context">本次步骤请求上下文；可直接改写 <see cref="StepRequestContext.Request"/></param>
    /// <param name="cancellationToken">取消令牌</param>
    Task ApplyAsync(StepRequestContext context, CancellationToken cancellationToken = default);
}

/// <summary>步骤请求整形上下文。承载本次模型调用的发送请求、原始请求与步骤位置。</summary>
public sealed class StepRequestContext
{
    /// <summary>本次模型调用的发送请求。策略可改写其消息、工具或参数；该请求与共享历史隔离</summary>
    public IChatRequest Request { get; set; } = null!;

    /// <summary>步骤循环传入的原始请求，仅用于只读参考模型编码、会话身份等事实</summary>
    public IChatRequest OriginalRequest { get; init; } = null!;

    /// <summary>本次是否流式调用</summary>
    public Boolean IsStreaming { get; init; }

    /// <summary>步骤序号，从 0 开始；首轮为 0，后续工具轮次依次递增</summary>
    public Int32 StepIndex { get; init; }

    /// <summary>是否首轮请求</summary>
    public Boolean IsFirstStep => StepIndex == 0;

    /// <summary>发送消息列表。等价于 <see cref="Request"/> 的 Messages，便于策略直接读写</summary>
    public IList<ChatMessage> Messages
    {
        get => Request.Messages;
        set => Request.Messages = value;
    }

    /// <summary>用户编号。转发本次发送请求上的身份标识</summary>
    public String? UserId
    {
        get => Request.UserId;
        set => Request.UserId = value;
    }

    /// <summary>会话编号。转发本次发送请求上的身份标识</summary>
    public String? ConversationId
    {
        get => Request.ConversationId;
        set => Request.ConversationId = value;
    }
}
