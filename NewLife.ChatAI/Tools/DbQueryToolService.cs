using System.ComponentModel;
using System.Data;
using System.Text;
using System.Text.RegularExpressions;
using NewLife.AI.Tools;
using NewLife.Data;
using NewLife.Log;
using NewLife.Serialization;
using XCode;
using XCode.DataAccessLayer;

namespace NewLife.ChatAI.Tools;

/// <summary>数据库查询工具服务。提供 search_table 和 run_sql 两个 AI 工具</summary>
/// <remarks>
/// 工具1 search_table：按关键字搜索匹配的数据库表结构
/// 工具2 run_sql：传入连接名和SQL，执行查询或写操作后返回 JSON 结果集
/// </remarks>
/// <param name="schemaService">架构信息服务</param>
/// <param name="chatSetting">对话配置（读取 QuerySqlAllowedOperations 控制非查询操作权限）</param>
/// <param name="log">日志</param>
public class DbQueryToolService(DbSchemaService schemaService, IChatSetting chatSetting, ILog log)
{
    #region 工具方法

    /// <summary>根据关键字搜索匹配的数据库表结构</summary>
    /// <param name="keywords">搜索关键字</param>
    /// <param name="connName">限定连接名</param>
    /// <param name="context">工具调用上下文</param>
    /// <returns>匹配的表结构列表</returns>
    [ToolDescription("search_table", Category = "数据", IsSystem = false,
        Triggers = "table schema,database tables,table fields",
        AssistantTriggers = "database tables,table schema,search_table")]
    [DisplayName("Search Database Tables")]
    [Description("Search database table schemas by keyword. The result has two parts: (1) a table-to-connection mapping (a Markdown table that makes clear which connection each table belongs to; same-named tables under different connections are listed separately); (2) the table schema XML for each connection. Later run_sql calls must use the connection name given in the mapping table")]
    public String SearchTable(
        [Description("Search keywords, separated by commas or spaces")] String keywords,
        [Description("Restrict to a connection name; empty searches all connections")] String? connName = null,
        ToolCallContext? context = null)
    {
        if (keywords.IsNullOrEmpty()) throw new ArgumentNullException(nameof(keywords), Localization.Translate("keywords cannot be empty"));

        log.Info("[SearchTable] keywords={0}, connName={1}", keywords, connName);

        var roleIds = GetRoleIds(context);
        var failures = new List<String>();

        // 访问控制在排序截取前过滤，避免不可访问的表挤占返回配额后误报"全部被过滤"
        var blocked = 0;
        var groupedTables = schemaService.SearchTables(keywords, connName, failures: failures, filter: table =>
        {
            if (DbAccessConfig.IsTableAllowed(table.ConnName ?? "", table.TableName ?? "", roleIds)) return true;

            blocked++;
            return false;
        });

        var totalAllowed = groupedTables.Sum(kv => kv.Value.Count);
        log.Info("[SearchTable] Matched {0} tables ({1} allowed, {2} blocked)", totalAllowed + blocked, totalAllowed, blocked);

        // 匹配但全部被权限过滤时，区分提示，避免误报"未找到"
        var matchedButBlocked = blocked > 0 && groupedTables.Count == 0;

        return BuildGroupedResult(groupedTables, connName, roleIds, failures, matchedButBlocked);
    }

    /// <summary>在指定数据库连接上执行SQL语句，返回结果集</summary>
    /// <param name="connName">数据库连接名（来自 search_table 的'所属连接'列）</param>
    /// <param name="sql">SQL语句。SELECT/WITH 查询返回结果集；INSERT/UPDATE/DELETE 等非查询操作返回受影响行数</param>
    /// <param name="context">工具调用上下文</param>
    /// <returns>查询或执行结果（JSON格式）</returns>
    [ToolDescription("run_sql", Category = "数据", IsSystem = false,
        Triggers = "sql,run sql,execute sql,sql query",
        AssistantTriggers = "sql query,run query,run_sql")]
    [DisplayName("Run SQL")]
    [Description("Execute a SQL statement on the given database connection. SELECT/WITH queries return data rows; non-query statements such as INSERT/UPDATE/DELETE return the affected row count. connName must match the connection column returned by search_table")]
    public String QuerySql(
        [Description("Database connection name (from the connection column of search_table)")] String connName,
        [Description("SQL statement. SELECT/WITH returns a result set; non-query statements return the affected row count")] String sql,
        ToolCallContext? context = null)
    {
        if (connName.IsNullOrEmpty()) throw new ArgumentNullException(nameof(connName), Localization.Translate("connName cannot be empty"));
        if (sql.IsNullOrEmpty()) throw new ArgumentNullException(nameof(sql), Localization.Translate("sql cannot be empty"));

        log.Info("[QuerySql] connName={0}, sql.length={1}", connName, sql.Length);

        // 1. SQL 安全检查 — 由 ChatSetting.QuerySqlAllowedOperations 控制允许的非查询操作
        ValidateSql(sql);

        // 2. 表权限校验
        var tableNames = SqlGuard.ExtractTableNames(sql);
        var roleIds = GetRoleIds(context);

        // 连接本身也必须启用且角色匹配；否则 SELECT 1 之类的无表语句可以绕过连接级限制
        var cfg = DbAccessConfig.FindEnabledByConnName(connName);
        if (cfg == null)
        {
            var available = GetAvailableConnNames(null, roleIds);
            var hint = Localization.Translate(", available connections: {0}", available.Count > 0 ? String.Join(", ", available) : "无");
            throw new InvalidOperationException(Localization.Translate("Cannot open database connection [{0}]; check the connection settings{1}", connName, hint));
        }
        if (cfg.OpenMode == DbOpenModes.Closed)
            throw new InvalidOperationException(Localization.Translate("Database connection [{0}] is closed", connName));
        if (!DbAccessConfig.HasRole(cfg.RoleIds, roleIds))
            throw new InvalidOperationException(Localization.Translate("Access to database connection [{0}] is denied", connName));

        foreach (var tableName in tableNames)
        {
            if (!DbAccessConfig.IsTableAllowed(connName, tableName, roleIds))
                throw new InvalidOperationException(Localization.Translate("Access to table [{0}] is denied for connection {1}", tableName, connName));
        }

        // 3. 字段边界与行数/超时
        var columnAccess = schemaService.GetTableColumnAccess(connName, tableNames);
        ValidateColumnAccess(sql, columnAccess);
        var limits = schemaService.GetTableLimits(connName, tableNames);
        var descriptions = schemaService.GetColumnDescriptions(connName, tableNames);

        // 4. 获取 DAL
        var dal = GetDal(connName);
        if (dal == null)
        {
            var available = GetAvailableConnNames(null, roleIds);
            var hint = Localization.Translate(", available connections: {0}", available.Count > 0 ? String.Join(", ", available) : "无");
            throw new InvalidOperationException(Localization.Translate("Cannot open database connection [{0}]; check the connection settings{1}", connName, hint));
        }

        // 5. 执行SQL — 查询类走 Query，其他走 Execute
        try
        {
            if (SqlGuard.IsReadOnlyQuery(sql))
            {
                var table = QueryWithTimeout(dal, sql, limits.Timeout);

                if (table == null)
                    return new { rows = Array.Empty<Object>(), columns = Array.Empty<Object>(), total = 0 }.ToJson();

                const Int32 defaultMaxRows = 1000;
                var maxRows = limits.MaxRows > 0 ? limits.MaxRows : defaultMaxRows;
                var rowCount = table.Rows?.Count ?? 0;
                var displayRows = Math.Min(rowCount, maxRows);
                var blocked = BuildBlockedColumns(columnAccess);

                // 构建列信息，剔除字段白/黑名单禁止的列
                var columns = new List<Object>();
                var indexes = new List<Int32>();
                for (var i = 0; i < table.Columns.Length; i++)
                {
                    var name = table.Columns[i];
                    if (blocked.Contains(name)) continue;

                    indexes.Add(i);
                    var dataType = table.Types?[i].Name ?? "String";
                    var item = new Dictionary<String, Object> { ["name"] = name, ["dataType"] = dataType };
                    if (descriptions.TryGetValue(name, out var desc) && !desc.IsNullOrEmpty()) item["description"] = desc;
                    columns.Add(item);
                }

                // 构建行数据
                var rows = new List<Object>();
                for (var i = 0; i < displayRows; i++)
                {
                    var row = new Dictionary<String, Object?>();
                    var values = table.Rows[i];
                    foreach (var index in indexes)
                    {
                        var val = values[index];
                        row[table.Columns[index]] = val == DBNull.Value ? null : val;
                    }
                    rows.Add(row);
                }

                if (rowCount > maxRows)
                    log.Warn("[QuerySql] Result has {0} rows, truncated to {1}", rowCount, maxRows);

                log.Info("[QuerySql] Returned {0} rows, {1} columns", displayRows, columns.Count);

                return new { rows = rows.ToArray(), columns = columns.ToArray(), total = rowCount, type = "query" }.ToJson();
            }
            else
            {
                var affected = limits.Timeout > 0 ? dal.Execute(sql, limits.Timeout) : dal.Execute(sql);

                log.Info("[QuerySql] Executed, {0} rows affected", affected);

                return new { success = true, rowsAffected = affected, type = "execute" }.ToJson();
            }
        }
        catch (Exception ex) when (ex is not InvalidOperationException)
        {
            log.Error("[QuerySql] SQL execution failed: {0}", ex.Message);
            throw new InvalidOperationException(Localization.Translate("SQL execution failed: {0}", ex.Message), ex);
        }
    }

    #endregion

    #region SQL安全

    /// <summary>验证SQL安全性。SELECT/WITH 始终允许；其他操作须在 IChatSetting.QuerySqlAllowedOperations 白名单中</summary>
    private void ValidateSql(String sql)
    {
        // 只读查询直接放行；WITH 开头但夹带 DELETE/UPDATE/INTO 的语句不能当成查询
        if (SqlGuard.IsReadOnlyQuery(sql)) return;

        if (sql.Contains("/*!") || sql.Contains("/*+"))
            throw new InvalidOperationException(Localization.Translate("SQL comments with execution semantics are not allowed"));

        var operation = SqlGuard.GetWriteOperation(sql);
        if (operation.IsNullOrEmpty()) operation = SqlGuard.GetOperation(sql);
        var allowed = chatSetting.QuerySqlAllowedOperations;
        if (allowed.IsNullOrEmpty())
            throw new InvalidOperationException(Localization.Translate("Non-query operation [{0}] is forbidden (QuerySqlAllowedOperations is empty); only SELECT/WITH queries are allowed", operation));

        var ops = allowed.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var allowedSet = new HashSet<String>(ops, StringComparer.OrdinalIgnoreCase);

        if (!allowedSet.Contains(operation))
            throw new InvalidOperationException(Localization.Translate("Non-query operation [{0}] is not allowed. Allowed operations: {1}; only SELECT/WITH queries are allowed", operation, allowed));
    }

    #endregion

    #region 数据库连接

    private static DAL? GetDal(String connName) => DbConnections.Resolve(connName);

    #endregion

    #region 辅助

    /// <summary>带超时执行查询</summary>
    private static DbTable QueryWithTimeout(DAL dal, String sql, Int32 timeout)
    {
        if (timeout <= 0) return dal.Query(sql);

        using var cmd = dal.Session.CreateCommand(sql, CommandType.Text);
        cmd.CommandTimeout = timeout;

        var ds = dal.Session.Query(cmd);
        var table = new DbTable();
        if (ds != null && ds.Tables.Count > 0) table.Read(ds.Tables[0]);

        return table;
    }

    /// <summary>校验SQL是否显式引用了字段白/黑名单禁止的字段</summary>
    private static void ValidateColumnAccess(String sql, IList<TableColumnAccess> access)
    {
        if (access.Count == 0) return;

        var text = sql;
        try
        {
            var builder = new SelectBuilder();
            if (builder.Parse(sql))
            {
                text = String.Join(" ", new[] { builder.Column, builder.Table, builder.Where, builder.GroupBy, builder.Having, builder.OrderBy, builder.Join }
                    .Where(e => !e.IsNullOrEmpty()));
            }
        }
        catch
        {
            // 解析器不支持该语法时回退到整条 SQL 扫描，最终仍由结果列裁剪兜底
        }

        foreach (var item in access)
        {
            foreach (var column in item.DisallowedColumns)
            {
                if (SqlGuard.ContainsIdentifier(text, column))
                    throw new InvalidOperationException(Localization.Translate("Column [{0}] is not allowed for table [{1}]", column, item.TableName));
            }
        }
    }

    /// <summary>汇总所有被禁止的字段名，用于裁剪结果列</summary>
    private static HashSet<String> BuildBlockedColumns(IList<TableColumnAccess> access)
    {
        var set = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in access)
        {
            foreach (var column in item.DisallowedColumns) set.Add(column);
        }

        return set;
    }

    /// <summary>获取用户角色ID列表</summary>
    private static Int32[] GetRoleIds(ToolCallContext? context)
    {
        var userId = context?.Request?.UserId.ToInt() ?? 0;
        if (userId <= 0) return [];

        try
        {
            var user = XCode.Membership.ManageProvider.Provider.FindByID(userId);
            if (user == null) return [];

            // 反射获取角色ID字段，兼容不同版本的 IManageUser
            var roleProp = user.GetType().GetProperty("RoleIDs")
                           ?? user.GetType().GetProperty("RoleIds");
            if (roleProp == null) return [];

            var val = roleProp.GetValue(user) as String;
            if (val.IsNullOrEmpty()) return [];

            return val.Split(',').Select(s => s.ToInt()).Where(id => id > 0).ToArray();
        }
        catch
        {
            return [];
        }
    }

    /// <summary>收集可用连接名列表</summary>
    /// <param name="connName">限定连接名，为空则收集所有</param>
    /// <param name="roleIds">角色ID列表</param>
    /// <returns>去重排序后的连接名列表</returns>
    private static List<String> GetAvailableConnNames(String? connName, Int32[] roleIds)
    {
        var names = new HashSet<String>(StringComparer.OrdinalIgnoreCase);

        if (!connName.IsNullOrEmpty())
        {
            names.Add(connName);
            return [.. names.OrderBy(n => n)];
        }

        // 从 DbAccessConfig 获取（按角色过滤，关闭的连接不提示）
        var configs = DbAccessConfig.FindAllByRole(roleIds);
        foreach (var cfg in configs)
        {
            if (cfg.OpenMode == DbOpenModes.Closed) continue;
            if (!cfg.ConnName.IsNullOrEmpty())
                names.Add(cfg.ConnName);
        }

        return [.. names.OrderBy(n => n)];
    }

    /// <summary>构建单个连接的头信息</summary>
    /// <param name="connName">连接名</param>
    /// <returns>连接头文本</returns>
    private static String BuildConnectionHeader(String connName)
    {
        try
        {
            var dal = DAL.Create(connName);
            var dbType = dal.DbType + "";
            var version = dal.Db?.ServerVersion ?? "-";
            var mode = DbAccessConfig.FindEnabledByConnName(connName)?.OpenMode switch
            {
                DbOpenModes.MetadataOnly => ", 仅整理元数据",
                DbOpenModes.OpenAll => ", 全部表",
                DbOpenModes.Closed => ", 已关闭",
                _ => "",
            };
            return $"## 连接: {connName} ({dbType}, {version}{mode})";
        }
        catch
        {
            return $"## 连接: {connName} (不可用)";
        }
    }

    /// <summary>按连接分组构建表结构搜索结果</summary>
    /// <param name="groupedTables">已按连接名分组的表字典（key=连接名, value=该连接下的表列表）</param>
    /// <param name="connName">限定连接名</param>
    /// <param name="roleIds">角色ID列表</param>
    /// <returns>分组后的搜索结果文本</returns>
    private static String BuildGroupedResult(IDictionary<String, IList<TableSchemaInfo>> groupedTables, String? connName, Int32[] roleIds, IList<String>? failures = null, Boolean matchedButBlocked = false)
    {
        if (groupedTables.Count == 0)
        {
            var availableConns = GetAvailableConnNames(connName, roleIds);
            var connList = availableConns.Count > 0
                ? "可用连接: " + String.Join(", ", availableConns)
                : "无可用连接";

            var msg = new StringBuilder();
            if (matchedButBlocked)
                msg.Append("匹配到表但均被访问控制过滤（白名单/黑名单/角色权限）。");
            else
                msg.Append("未找到匹配表。");

            // 连接级失败原因透出，避免 AI 盲目重试
            if (failures is { Count: > 0 })
            {
                msg.AppendLine();
                msg.AppendLine("部分连接表结构获取失败：");
                foreach (var f in failures)
                    msg.AppendLine($"- {f}");
                msg.Append("建议：检查连接配置；或对可用连接调用 run_sql 查询 INFORMATION_SCHEMA.TABLES 以确认表清单");
            }
            else
            {
                msg.Append(connList);
            }

            return msg.ToString();
        }

        // 保持 SearchTables 的全局排序（精确匹配的连接在前，模糊匹配在后）
        var groups = groupedTables.ToList();

        var sb = new StringBuilder();

        // 1. 表→连接映射摘要（AI 后续调用 run_sql 时据此选择正确连接）
        // 表顺序与 SearchTables 返回一致：精确匹配优先，同级按相关度降序
        sb.AppendLine("## 表→连接映射");
        sb.AppendLine("| 表名 | 中文名 | 所属连接 | 数据库类型 | 元数据 | 说明 |");
        sb.AppendLine("|------|--------|---------|-----------|--------|------|");
        foreach (var kv in groups)
        {
            var cn = kv.Key;
            var dbType = GetConnectionDbType(cn);
            foreach (var info in kv.Value)
            {
                var table = info.Table;
                var tableName = (table.TableName ?? "").Replace("|", "\\|");
                var displayName = (info.DisplayName ?? "").Replace("|", "\\|");
                if (displayName.IsNullOrEmpty()) displayName = "—";
                var desc = (table.Description ?? "").Replace("|", "\\|");
                sb.AppendLine($"| {tableName} | {displayName} | {cn} | {dbType} | {info.SourceName} | {desc} |");
            }
        }
        sb.AppendLine();

        // 2. 连接经验（只带出本次匹配到表的连接，表级说明优先于连接经验）
        var connExperiences = new List<(String ConnName, String Experience)>();
        foreach (var kv in groups)
        {
            var experience = DbAccessConfig.FindEnabledByConnName(kv.Key)?.Experience?.Trim();
            if (!experience.IsNullOrEmpty()) connExperiences.Add((kv.Key, experience!));
        }
        var shownExperiences = connExperiences.Take(3).ToList();
        if (shownExperiences.Count > 0)
        {
            sb.AppendLine("## 连接经验");
            sb.AppendLine("> 连接经验是该数据库的通用查询约定，仅作参考；表使用说明中的具体规则优先，实际权限、字段边界和行数限制仍由系统执行。");
            foreach (var (conn, experience) in shownExperiences)
            {
                sb.AppendLine($"### {conn}");
                sb.AppendLine(experience);
                sb.AppendLine();
            }
            if (connExperiences.Count > shownExperiences.Count)
                sb.AppendLine($"其余 {connExperiences.Count - shownExperiences.Count} 个连接的连接经验因每次最多展示 3 个而省略。");
        }

        // 3. 使用说明与 SQL 示例（仅整理元数据且 AI 已生成时返回）
        var usage = new List<(String ConnName, TableSchemaInfo Info)>();
        foreach (var kv in groups)
        {
            foreach (var info in kv.Value)
            {
                if (!info.UsageGuide.IsNullOrWhiteSpace() || !info.SqlExample.IsNullOrWhiteSpace())
                    usage.Add((kv.Key, info));
            }
        }
        var shownUsage = usage.Take(3).ToList();
        if (shownUsage.Count > 0)
        {
            sb.AppendLine("## 表使用说明与SQL示例");
            sb.AppendLine("> 以下内容由AI整理，仅作参考；请以当前表结构、权限和实际数据为准。SQL示例为只读查询，执行前可按需调整筛选条件。");
            foreach (var (conn, info) in shownUsage)
            {
                var name = info.Table.TableName ?? info.Table.Name ?? "";
                sb.AppendLine($"### {name}（连接：{conn}）");
                if (!info.UsageGuide.IsNullOrWhiteSpace())
                {
                    sb.AppendLine("#### 使用说明");
                    sb.AppendLine(info.UsageGuide.Trim());
                }
                if (!info.SqlExample.IsNullOrWhiteSpace())
                {
                    sb.AppendLine("#### SQL示例");
                    sb.AppendLine("```sql");
                    sb.AppendLine(info.SqlExample.Trim());
                    sb.AppendLine("```");
                }
                sb.AppendLine();
            }
            if (usage.Count > shownUsage.Count)
                sb.AppendLine($"其余 {usage.Count - shownUsage.Count} 张表的使用说明与SQL示例因每次最多展示 3 张而省略。");
        }

        // 4. 分隔：详细表结构 XML
        sb.AppendLine("---");

        // 5. 每个连接的表结构详情
        foreach (var kv in groups)
        {
            var header = BuildConnectionHeader(kv.Key);
            sb.AppendLine(header);

            var xml = DAL.Export(kv.Value.Select(e => e.Table));
            if (!xml.IsNullOrEmpty())
                sb.AppendLine(xml);
        }

        return sb.ToString();
    }

    /// <summary>获取连接的数据库类型（仅名称，不含版本）</summary>
    private static String GetConnectionDbType(String connName)
    {
        try
        {
            var dal = DAL.Create(connName);
            return dal.DbType + "";
        }
        catch
        {
            return "-";
        }
    }

    #endregion

    #region 日志

    private ILog Log { get; } = log;

    #endregion
}
