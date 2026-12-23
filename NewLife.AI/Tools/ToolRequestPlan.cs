using NewLife.AI.Models;

namespace NewLife.AI.Tools;

/// <summary>单次工具循环请求的工具目录、路由与请求选项快照</summary>
internal sealed class ToolRequestPlan
{
    /// <summary>合并后提交给模型的工具定义（已本地化）</summary>
    public List<ChatTool> MergedTools { get; init; } = [];

    /// <summary>当前 SelectedTools 可见工具的路由表</summary>
    public Dictionary<String, IToolProvider> ToolMap { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>允许的 Provider 工具名：已排除 HiddenToolNames 与仅客户端声明的同名工具（不受 SelectedTools 过滤，供按需装载）</summary>
    public HashSet<String> ProviderToolNames { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>入口声明隐藏的 Provider 工具名集合。这些名字不注入、不进入可装载范围，也不算客户端工具，调用时走工具执行器返回不可用错误；
    /// 客户端在 options.Tools 中显式声明的同名工具按客户端工具透传，不计入本集合</summary>
    public ISet<String> HiddenToolNames { get; init; } = new HashSet<String>(StringComparer.OrdinalIgnoreCase);

    /// <summary>调用方通过 options.Tools 声明且没有服务端提供者的客户端工具名集合</summary>
    public ISet<String> ClientToolNames { get; init; } = new HashSet<String>(StringComparer.OrdinalIgnoreCase);

    /// <summary>合并工具定义后的请求选项</summary>
    public ChatOptions Options { get; init; } = new();

    /// <summary>工具 schema 的 Token 估算，循环外计算一次</summary>
    public Int32 ToolsTokens { get; init; }

    /// <summary>判断本轮工具调用是否包含客户端工具（非任何 StarChat Provider 注册、仅客户端定义）。含任一客户端工具时整轮透传</summary>
    /// <param name="toolCalls">本轮工具调用列表</param>
    /// <returns>true=含客户端工具，需整轮透传</returns>
    public Boolean HasClientToolCalls(IList<ToolCall> toolCalls)
        => toolCalls.Any(tc => tc.Function?.Name != null
            && ClientToolNames.Contains(tc.Function.Name)
            && !HiddenToolNames.Contains(tc.Function.Name));
}
