namespace NewLife.AI.Tools;

/// <summary>工具的副作用与失败重试语义，来自 <see cref="ToolDescriptionAttribute"/> 的 ReadOnly、Destructive、Idempotent 声明</summary>
/// <param name="ReadOnly">只读：不改变外部状态，可安全重试</param>
/// <param name="Destructive">破坏性：可能产生不可逆副作用</param>
/// <param name="Idempotent">幂等：同参数重复调用结果相同</param>
public sealed record ToolExecutionSemantics(Boolean ReadOnly, Boolean Destructive, Boolean Idempotent)
{
    /// <summary>未声明语义时的默认值，与 <see cref="ToolDescriptionAttribute"/> 的默认值一致：可幂等重试</summary>
    public static ToolExecutionSemantics Default { get; } = new(false, false, true);

    /// <summary>失败后是否允许同参数重试。破坏性工具、以及既不只读也不幂等的工具不允许。</summary>
    public Boolean CanRetryAfterFailure => !Destructive && (ReadOnly || Idempotent);
}

/// <summary>工具语义提供者。工具提供者实现后可让工具循环按声明决定同参数失败的有限重试</summary>
public interface IToolSemanticsProvider
{
    /// <summary>获取指定工具的副作用与重试语义；工具不存在或未声明时返回 null</summary>
    /// <param name="toolName">工具名称或服务端别名</param>
    /// <returns>工具语义；未知时返回 null</returns>
    ToolExecutionSemantics? GetToolSemantics(String toolName);
}
