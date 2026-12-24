using NewLife.AI.Models;

namespace NewLife.AI.Tools;

/// <summary>追加式上下文使用的固定工具面。只暴露入口明确允许的常驻系统工具，不按当前问题排名。</summary>
public static class StableToolSet
{
    /// <summary>从提供者读取系统工具并去重，保持提供者顺序和各自返回顺序。</summary>
    /// <param name="providers">工具提供者</param>
    /// <param name="hidden">本轮隐藏的工具名称</param>
    /// <param name="includeDefinitionLoader">没有资源检索入口时是否保留只装载定义的工具</param>
    /// <returns>固定有序的工具列表</returns>
    public static IReadOnlyList<ChatTool> Build(IEnumerable<IToolProvider> providers, ISet<String>? hidden = null, Boolean includeDefinitionLoader = false)
    {
        var list = new List<ChatTool>();
        var names = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        var empty = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        foreach (var provider in providers)
        {
            foreach (var tool in provider.GetTools(empty) ?? [])
            {
                var name = tool.Function?.Name;
                if (name.IsNullOrEmpty() || hidden?.Contains(name) == true || !names.Add(name)) continue;
                list.Add(tool);
            }
        }
        if (includeDefinitionLoader && !names.Contains(ToolDefinitionProvider.ToolName))
        {
            foreach (var provider in providers.OfType<ToolDefinitionProvider>())
            {
                foreach (var tool in provider.GetTools(empty) ?? [])
                {
                    var name = tool.Function?.Name;
                    if (name.IsNullOrEmpty() || hidden?.Contains(name) == true || !names.Add(name)) continue;
                    list.Add(tool);
                }
            }
        }
        return list;
    }
}
