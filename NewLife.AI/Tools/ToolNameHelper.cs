namespace NewLife.AI.Tools;

/// <summary>工具名称归一化辅助。服务端别名只用于路由与审批，不属于客户端工具。</summary>
internal static class ToolNameHelper
{
    /// <summary>把工具别名解析为真实目标名称</summary>
    /// <param name="toolName">模型给出的工具名或别名</param>
    /// <param name="providers">当前工具提供者列表</param>
    /// <returns>命中别名时返回真实工具名，否则返回原名</returns>
    public static String Resolve(String toolName, IEnumerable<IToolProvider>? providers)
    {
        if (toolName.IsNullOrEmpty() || providers == null) return toolName;

        foreach (var provider in providers)
        {
            if (provider is IToolNameResolver resolver)
            {
                var target = resolver.ResolveName(toolName);
                if (!target.IsNullOrEmpty() && !String.Equals(target, toolName, StringComparison.OrdinalIgnoreCase))
                    return target;
            }
        }

        return toolName;
    }
}
