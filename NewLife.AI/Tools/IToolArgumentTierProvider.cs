namespace NewLife.AI.Tools;

/// <summary>可选接口：支持按工具参数细化权限档位的审批策略/提供者。未实现时回退到 <see cref="IToolTierProvider"/></summary>
public interface IToolArgumentTierProvider
{
    /// <summary>按工具名与实际参数 JSON 查询权限档位</summary>
    /// <param name="toolName">工具名称</param>
    /// <param name="argumentsJson">模型传入的参数 JSON；可能为空</param>
    /// <returns>权限档位</returns>
    ToolApprovalTier GetToolTier(String toolName, String? argumentsJson);
}
