using NewLife.AI.Handlers;

namespace NewLife.AI.Tools;

/// <summary>工具步骤循环观察者。承接原挂在 ToolStepLoop 委托回调上的业务逻辑（检查点持久化、制品登记等）。</summary>
/// <remarks>观察者异常只记日志，不中断工具循环。宿主配置委托仍保留以兼容旧调用方。</remarks>
public interface IToolLoopObserver
{
    /// <summary>工具开始执行前触发。可向即将传给工具的上下文写入调用元数据</summary>
    /// <param name="chatContext">外层对话上下文，可能为空</param>
    /// <param name="toolName">工具名</param>
    /// <param name="arguments">参数 JSON</param>
    /// <param name="context">即将传给工具的调用上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    ValueTask OnToolStartingAsync(IChatContext? chatContext, String toolName, String? arguments, ToolCallContext context, CancellationToken cancellationToken = default);

    /// <summary>工具执行后触发。参数为工具名、参数 JSON 与原始结构化结果</summary>
    /// <param name="chatContext">外层对话上下文，可能为空</param>
    /// <param name="toolName">工具名</param>
    /// <param name="arguments">参数 JSON</param>
    /// <param name="result">工具执行结果</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    ValueTask OnToolCompletedAsync(IChatContext? chatContext, String toolName, String? arguments, IToolResult result, CancellationToken cancellationToken = default);

    /// <summary>每轮工具执行完成后、下轮模型调用前触发</summary>
    /// <param name="chatContext">外层对话上下文，可能为空</param>
    /// <param name="state">当前迭代状态</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    ValueTask OnLoopIterationAsync(IChatContext? chatContext, ToolLoopState state, CancellationToken cancellationToken = default);

    /// <summary>需要人工审批时触发，供宿主立即保存检查点</summary>
    /// <param name="chatContext">外层对话上下文，可能为空</param>
    /// <param name="run">包含待审批单与工作消息的运行结果</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    ValueTask OnApprovalRequiredAsync(IChatContext? chatContext, ToolRunResult run, CancellationToken cancellationToken = default);
}
