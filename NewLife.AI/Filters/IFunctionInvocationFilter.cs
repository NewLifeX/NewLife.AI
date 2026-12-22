namespace NewLife.AI.Filters;

/// <summary>函数调用过滤器接口。在工具函数执行前后注入自定义逻辑</summary>
public interface IFunctionInvocationFilter
{
    /// <summary>执行函数调用过滤逻辑</summary>
    /// <param name="context">函数调用上下文</param>
    /// <param name="next">调用链中的下一个处理器</param>
    /// <param name="cancellationToken">取消令牌</param>
    Task OnFunctionInvocationAsync(FunctionInvocationContext context, Func<FunctionInvocationContext, CancellationToken, Task> next, CancellationToken cancellationToken = default);
}
