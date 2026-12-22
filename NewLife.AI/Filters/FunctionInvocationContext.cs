namespace NewLife.AI.Filters;

/// <summary>函数调用过滤器上下文。在工具调用前后传递上下文信息</summary>
public class FunctionInvocationContext
{
    /// <summary>被调用的函数名称</summary>
    public String FunctionName { get; set; } = String.Empty;

    /// <summary>调用参数（JSON 字符串）。过滤器可改写</summary>
    public String? Arguments { get; set; }

    /// <summary>函数执行结果（JSON 字符串）。After 阶段由过滤器读取或覆写</summary>
    public String? Result { get; set; }

    /// <summary>附加数据</summary>
    public Dictionary<String, Object?> ExtraData { get; set; } = [];
}
