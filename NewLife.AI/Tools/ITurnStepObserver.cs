using NewLife.AI.Models;

namespace NewLife.AI.Tools;

/// <summary>模型步骤生命周期观察者。每次实际模型调用开始前与结束后通知，用于记录步骤级过程事件。</summary>
/// <remarks>与 <see cref="NewLife.AI.Turns.ITurnRequestObserver"/> 共用同一注册列表：实现本接口的观察者会收到开始/结束回调；
/// 回调异常只记日志，不影响请求整形、模型调用和结果返回。</remarks>
public interface ITurnStepObserver
{
    /// <summary>模型步骤开始。在步骤请求整形策略执行之前触发</summary>
    /// <param name="context">本次步骤请求上下文；此时请求尚未执行整形</param>
    void OnStepStarting(StepRequestContext context);

    /// <summary>模型步骤结束。在模型返回、失败、取消、流被提前释放或请求整形失败后触发一次</summary>
    /// <param name="context">本次步骤请求上下文</param>
    /// <param name="completion">本步完成事实</param>
    void OnStepCompleted(StepRequestContext context, StepCompletion completion);
}

/// <summary>模型步骤完成事实。由步骤请求中间件在模型调用结束后填写。</summary>
public sealed class StepCompletion
{
    /// <summary>步骤状态：completed / failed / cancelled</summary>
    public String Status { get; init; } = "completed";

    /// <summary>结束原因：成功的模型 finish reason，失败为 error，取消为 cancelled</summary>
    public String? StopReason { get; init; }

    /// <summary>本步模型用量；流式按 chunk 合并，没有返回时为 null</summary>
    public UsageDetails? Usage { get; init; }

    /// <summary>本步耗时（毫秒），包含请求整形与等待完整响应的时间，不含后续工具执行</summary>
    public Int64 ElapsedMs { get; init; }

    /// <summary>失败时的异常类型名</summary>
    public String? ErrorType { get; init; }

    /// <summary>失败时的异常消息</summary>
    public String? ErrorMessage { get; init; }
}
