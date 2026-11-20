using System.Diagnostics;
using NewLife;
using NewLife.AI.Tools;
using NewLife.ChatAI.Helpers;
using NewLife.Log;
using XCode.Membership;
using ILog = NewLife.Log.ILog;

namespace NewLife.ChatAI.Tools;

/// <summary>自定义工具服务。负责可见性判定、名称查重、执行分发与测试运行</summary>
/// <remarks>
/// 工具必须挂在连接器下：SQL 工具挂 DbAccessConfig，HTTP 工具挂 HttpConnector。
/// 可见性遵循“工具自身即权限边界”，连接器只提供连接信息，不参与授权。
/// </remarks>
/// <param name="log">日志</param>
/// <param name="httpClientFactory">HTTP客户端工厂</param>
/// <param name="urlSafety">URL安全校验器，用于按数据库策略限制出站地址</param>
public class CustomToolService(ILog log, IHttpClientFactory? httpClientFactory = null, IUrlSafetyValidator? urlSafety = null)
{
    /// <summary>项目ID解析器。由应用层注册，用于判断用户是否属于指定项目；未注册时项目限制视为不满足</summary>
    public static Func<Int32, Int32[]>? ProjectIdResolver { get; set; }

    #region 查询
    /// <summary>获取所有启用的自定义工具</summary>
    /// <returns>工具列表</returns>
    public static IList<CustomTool> FindAllEnabled() => CustomTool.FindAllWithCache().Where(e => e.Enable && !e.Name.IsNullOrEmpty()).OrderByDescending(e => e.Sort).ThenByDescending(e => e.Id).ToList();

    /// <summary>判断工具对指定用户是否可见</summary>
    /// <param name="tool">工具</param>
    /// <param name="userId">用户编号，0表示匿名</param>
    /// <returns>可见返回true</returns>
    public static Boolean IsVisibleTo(CustomTool tool, Int32 userId)
    {
        if (tool == null) return false;

        return IsVisibleTo(userId, tool.RoleIds, tool.DepartmentIds, tool.ProjectIds);
    }

    /// <summary>按角色/部门/项目范围判断是否放行。三项都为空表示不限制，任一命中即放行</summary>
    /// <param name="userId">用户编号，0表示匿名</param>
    /// <param name="roles">角色ID列表，逗号分隔</param>
    /// <param name="depts">部门ID列表，逗号分隔</param>
    /// <param name="projects">项目ID列表，逗号分隔</param>
    /// <returns>可见返回true</returns>
    public static Boolean IsVisibleTo(Int32 userId, String? roles, String? depts, String? projects)
    {
        // 三项都为空表示不限制
        if (roles.IsNullOrWhiteSpace() && depts.IsNullOrWhiteSpace() && projects.IsNullOrWhiteSpace()) return true;

        // 匿名用户无法命中任何限制
        if (userId <= 0) return false;

        var user = ManageProvider.Provider?.FindByID(userId);
        if (user == null) return false;

        var userRoles = GetUserRoleIds(user);
        var userDepts = GetUserDepartmentIds(user);
        var userProjects = ProjectIdResolver?.Invoke(userId) ?? [];

        if (!roles.IsNullOrWhiteSpace() && roles!.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(id => userRoles.Contains(id.ToInt())))
            return true;

        if (!depts.IsNullOrWhiteSpace() && depts!.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(id => userDepts.Contains(id.ToInt())))
            return true;

        if (!projects.IsNullOrWhiteSpace() && projects!.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(id => userProjects.Contains(id.ToInt())))
            return true;

        return false;
    }

    /// <summary>检查工具名是否与其他工具冲突</summary>
    /// <param name="name">工具名</param>
    /// <param name="id">当前工具编号，新增时传0</param>
    /// <returns>无冲突返回null，冲突时返回冲突来源说明</returns>
    public static String? CheckNameConflict(String? name, Int32 id)
    {
        if (name.IsNullOrWhiteSpace()) return Localization.Translate("Tool name cannot be empty");

        var native = NativeTool.FindByName(name);
        if (native != null) return Localization.Translate("Tool name [{0}] is already used by built-in tool #{1}", name, native.Id);

        var custom = CustomTool.FindByName(name);
        if (custom != null && custom.Id != id) return Localization.Translate("Tool name [{0}] is already used by custom tool #{1}", name, custom.Id);

        return null;
    }

    #endregion

    #region 执行
    /// <summary>执行自定义工具</summary>
    /// <param name="tool">工具</param>
    /// <param name="arguments">参数JSON</param>
    /// <param name="context">工具调用上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结果文本</returns>
    public async Task<String> ExecuteAsync(CustomTool tool, String? arguments, ToolCallContext? context, CancellationToken cancellationToken = default)
    {
        var userId = context?.Request?.UserId.ToInt() ?? 0;
        if (!IsVisibleTo(tool, userId))
            throw new InvalidOperationException(Localization.Translate("You are not authorized to use tool [{0}]", tool.Name));

        return tool.ToolType switch
        {
            (Int32)CustomToolTypes.Sql => new SqlToolExecutor(log).Execute(tool, arguments),
            (Int32)CustomToolTypes.Http => await new HttpToolExecutor(log, httpClientFactory).ExecuteAsync(tool, arguments, urlSafety, cancellationToken).ConfigureAwait(false),
            _ => throw new InvalidOperationException(Localization.Translate("Unsupported tool type [{0}]", tool.ToolType)),
        };
    }

    /// <summary>测试运行工具，返回结构化结果而不抛出异常</summary>
    /// <param name="tool">工具</param>
    /// <param name="arguments">参数JSON</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>测试结果</returns>
    public async Task<CustomToolTestResult> TestRunAsync(CustomTool tool, String? arguments, CancellationToken cancellationToken = default)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var text = tool.ToolType switch
            {
                (Int32)CustomToolTypes.Sql => new SqlToolExecutor(log).Execute(tool, arguments),
                (Int32)CustomToolTypes.Http => await new HttpToolExecutor(log, httpClientFactory).ExecuteAsync(tool, arguments, urlSafety, cancellationToken).ConfigureAwait(false),
                _ => throw new InvalidOperationException(Localization.Translate("Unsupported tool type [{0}]", tool.ToolType)),
            };

            sw.Stop();
            return new CustomToolTestResult
            {
                Success = true,
                Elapsed = sw.ElapsedMilliseconds,
                Text = text,
            };
        }
        catch (Exception ex)
        {
            sw.Stop();
            return new CustomToolTestResult
            {
                Success = false,
                Elapsed = sw.ElapsedMilliseconds,
                Error = ex.Message,
            };
        }
    }

    #endregion

    #region 辅助
    private static Int32[] GetUserRoleIds(Object user)
    {
        // 反射读取 RoleIds，兼容不同版本的 IManageUser
        var prop = user.GetType().GetProperty("RoleIDs") ?? user.GetType().GetProperty("RoleIds");
        if (prop?.GetValue(user) is not String text || text.IsNullOrEmpty()) return [];

        return text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(e => e.ToInt()).Where(e => e > 0).ToArray();
    }

    private static Int32[] GetUserDepartmentIds(Object user)
    {
        var prop = user.GetType().GetProperty("DepartmentID") ?? user.GetType().GetProperty("DepartmentId");
        var deptId = prop?.GetValue(user).ToInt() ?? 0;
        if (deptId <= 0) return [];

        return DepartmentHelper.GetDepartmentChain(deptId);
    }
    #endregion
}

/// <summary>自定义工具测试运行结果</summary>
public class CustomToolTestResult
{
    /// <summary>是否成功</summary>
    public Boolean Success { get; set; }

    /// <summary>耗时毫秒</summary>
    public Int64 Elapsed { get; set; }

    /// <summary>结果文本</summary>
    public String? Text { get; set; }

    /// <summary>错误信息</summary>
    public String? Error { get; set; }
}
