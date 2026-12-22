using NewLife.Log;

namespace NewLife.AI.Tools;

/// <summary>工具执行器。负责把一次工具调用路由到提供者并返回统一结果。</summary>
/// <remarks>默认实现包含权限三档、熔断、参数校验与异常收口；步骤循环只调用本接口，不直接访问提供者。</remarks>
public interface IToolExecutor
{
    /// <summary>执行一次工具调用</summary>
    /// <param name="request">本次调用所需的名称、参数、上下文与配置</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结构化工具结果；失败时返回错误结果</returns>
    Task<IToolResult> ExecuteAsync(ToolExecutionRequest request, CancellationToken cancellationToken = default);
}

/// <summary>一次工具执行的请求与依赖快照</summary>
public sealed class ToolExecutionRequest
{
    /// <summary>工具名称</summary>
    public String ToolName { get; init; } = String.Empty;

    /// <summary>参数 JSON 字符串（模型原文）</summary>
    public String? ArgumentsJson { get; init; }

    /// <summary>工具调用上下文</summary>
    public ToolCallContext Context { get; init; } = new();

    /// <summary>当前请求可见工具的路由表（工具名 → 提供者）</summary>
    public IReadOnlyDictionary<String, IToolProvider> ToolMap { get; init; } = new Dictionary<String, IToolProvider>(StringComparer.OrdinalIgnoreCase);

    /// <summary>全部工具提供者，用于目录外工具的兜底路由</summary>
    public IReadOnlyList<IToolProvider> Providers { get; init; } = [];

    /// <summary>父级埋点，用于挂载工具执行的子埋点</summary>
    public ISpan? ParentSpan { get; init; }

    /// <summary>是否已经通过审批（恢复待审批调用时使用）</summary>
    public Boolean Approved { get; init; }

    /// <summary>提供者声称可用但实际未找到工具时是否重新抛出，供 call_tool 按顺序尝试下一个提供者</summary>
    internal Boolean RethrowNotFound { get; init; }

    /// <summary>步骤审批策略；非空时优先于审批提供者</summary>
    public IStepToolApprovalPolicy? ApprovalPolicy { get; init; }

    /// <summary>传统审批提供者；未设置策略时使用</summary>
    public IToolApprovalProvider? ApprovalProvider { get; init; }

    /// <summary>单 Provider 熔断失败阈值</summary>
    public Int32 FailureThreshold { get; init; } = 5;

    /// <summary>熔断冷却秒数</summary>
    public Int32 CooldownSeconds { get; init; } = 60;

    /// <summary>工具执行完成回调</summary>
    public Func<ToolCallEventArgs, Task>? OnToolExecuted { get; init; }

    /// <summary>追踪器</summary>
    public ITracer? Tracer { get; init; }

    /// <summary>日志</summary>
    public ILog Log { get; init; } = Logger.Null;
}
