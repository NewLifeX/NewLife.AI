using NewLife.AI.Tools;

namespace NewLife.ChatAI.Tools;

/// <summary>外部工具描述。应用层把自定义工具表投影为统一结构，供工具提供者与触发词匹配使用</summary>
public class ToolDescriptor
{
    /// <summary>编号</summary>
    public Int32 Id { get; set; }

    /// <summary>工具名</summary>
    public String? Name { get; set; }

    /// <summary>显示名称</summary>
    public String? DisplayName { get; set; }

    /// <summary>给模型看的说明</summary>
    public String? Description { get; set; }

    /// <summary>参数Schema。JSON格式</summary>
    public String? Parameters { get; set; }

    /// <summary>触发词。逗号分隔</summary>
    public String? Triggers { get; set; }

    /// <summary>助手触发词。逗号分隔</summary>
    public String? AssistantTriggers { get; set; }

    /// <summary>排序。越大越靠前</summary>
    public Int32 Sort { get; set; }

    /// <summary>角色组。逗号分隔角色ID列表</summary>
    public String? RoleIds { get; set; }

    /// <summary>部门组。逗号分隔部门ID列表</summary>
    public String? DepartmentIds { get; set; }

    /// <summary>项目组。逗号分隔项目ID列表</summary>
    public String? ProjectIds { get; set; }

    /// <summary>执行载荷。由来源实现解释，工具提供者不直接使用</summary>
    public Object? Payload { get; set; }
}

/// <summary>外部工具来源。由应用层实现，自定义工具表通过该接口接入工具提供者与触发词匹配</summary>
public interface ICustomToolSource
{
    /// <summary>获取所有启用的外部工具</summary>
    /// <returns>工具描述列表</returns>
    IList<ToolDescriptor> GetEnabledTools();

    /// <summary>判断工具对指定用户是否可见</summary>
    /// <param name="tool">工具描述</param>
    /// <param name="userId">用户编号，0表示匿名</param>
    /// <returns>可见返回true</returns>
    Boolean IsVisibleTo(ToolDescriptor tool, Int32 userId);

    /// <summary>执行外部工具</summary>
    /// <param name="tool">工具描述</param>
    /// <param name="arguments">参数JSON</param>
    /// <param name="context">工具调用上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结果文本</returns>
    Task<String> ExecuteAsync(ToolDescriptor tool, String? arguments, ToolCallContext? context, CancellationToken cancellationToken = default);
}
