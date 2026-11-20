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
        var groupedTables = schemaService.SearchTables(keywords, connName, failures: failures);

        // 访问控制过滤：对每个连接下的表列表逐表检查
        var filtered = new Dictionary<String, IList<IDataTable>>(StringComparer.OrdinalIgnoreCase);
        var totalMatched = 0;
        foreach (var kv in groupedTables)
        {
            totalMatched += kv.Value.Count;

            var allowed = new List<IDataTable>();
            foreach (var table in kv.Value)
            {
                if (DbAccessConfig.IsTableAllowed(kv.Key, table.TableName ?? "", roleIds))
                    allowed.Add(table);
            }
            if (allowed.Count > 0)
                filtered[kv.Key] = allowed;
        }

        log.Info("[SearchTable] Matched {0} tables ({1} after filtering)", totalMatched, filtered.Sum(kv => kv.Value.Count));

        // 匹配但全部被权限过滤时，区分提示，避免误报"未找到"
        var matchedButBlocked = groupedTables.Count > 0 && filtered.Count == 0;

        return BuildGroupedResult(filtered, connName, roleIds, failures, matchedButBlocked);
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
        var tableNames = ExtractTableNames(sql);
        var roleIds = GetRoleIds(context);
        foreach (var tableName in tableNames)
        {
            if (!DbAccessConfig.IsTableAllowed(connName, tableName, roleIds))
                throw new InvalidOperationException(Localization.Translate("Access to table [{0}] is denied for connection {1}", tableName, connName));
        }

        // 3. 获取 DAL
        var dal = GetDal(connName);
        if (dal == null)
        {
            var available = GetAvailableConnNames(null, roleIds);
            var hint = available.Count > 0 ? Localization.Translate(", available connections: {0}", String.Join(", ", available)) : "";
            throw new InvalidOperationException(Localization.Translate("Cannot open database connection [{0}]; check the connection settings{1}", connName, hint));
        }

        // 4. 执行SQL — 查询类走 Query，其他走 Execute
        try
        {
            if (IsQuerySql(sql))
            {
                var table = dal.Query(sql);

                if (table == null || table.Rows == null || table.Rows.Count == 0)
                    return new { rows = Array.Empty<Object>(), columns = Array.Empty<Object>(), total = 0 }.ToJson();

                const Int32 maxRows = 1000;
                var rowCount = table.Rows.Count;
                var displayRows = Math.Min(rowCount, maxRows);

                // 构建列信息
                var columns = new List<Object>();
                for (var i = 0; i < table.Columns.Length; i++)
                {
                    var dataType = table.Types?[i].Name ?? "String";
                    columns.Add(new { name = table.Columns[i], dataType });
                }

                // 构建行数据
                var rows = new List<Object>();
                for (var i = 0; i < displayRows; i++)
                {
                    var row = new Dictionary<String, Object?>();
                    var values = table.Rows[i];
                    for (var j = 0; j < table.Columns.Length; j++)
                    {
                        var val = values[j];
                        row[table.Columns[j]] = val == DBNull.Value ? null : val;
                    }
                    rows.Add(row);
                }

                if (rowCount > maxRows)
                    log.Warn("[QuerySql] Result has {0} rows, truncated to {1}", rowCount, maxRows);

                log.Info("[QuerySql] Returned {0} rows, {1} columns", displayRows, table.Columns.Length);

                return new { rows = rows.ToArray(), columns = columns.ToArray(), total = rowCount, type = "query" }.ToJson();
            }
            else
            {
                var affected = dal.Execute(sql);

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

    /// <summary>判断 SQL 是否为查询类语句（SELECT / WITH）</summary>
    private static Boolean IsQuerySql(String sql)
    {
        var trimmed = sql.TrimStart();
        return trimmed.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) ||
               trimmed.StartsWith("WITH", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>提取SQL语句的首个操作关键字（SELECT/INSERT/UPDATE/DELETE/CREATE 等）</summary>
    private static String GetSqlOperation(String sql)
    {
        // 移除字符串字面量和注释，避免误匹配
        var cleaned = Regex.Replace(sql, @"'[^']*'", "''", RegexOptions.None, TimeSpan.FromSeconds(1));
        cleaned = Regex.Replace(cleaned, @"--[^\r\n]*", "", RegexOptions.None, TimeSpan.FromSeconds(1));
        cleaned = Regex.Replace(cleaned, @"/\*[\s\S]*?\*/", "", RegexOptions.None, TimeSpan.FromSeconds(1));

        var trimmed = cleaned.TrimStart();
        var idx = trimmed.IndexOf(' ');
        if (idx < 0) idx = trimmed.Length;

        return trimmed[..idx].ToUpperInvariant();
    }

    /// <summary>验证SQL安全性。SELECT/WITH 始终允许；其他操作须在 IChatSetting.QuerySqlAllowedOperations 白名单中</summary>
    private void ValidateSql(String sql)
    {
        if (IsQuerySql(sql)) return;

        var operation = GetSqlOperation(sql);
        var allowed = chatSetting.QuerySqlAllowedOperations;
        if (allowed.IsNullOrEmpty())
            throw new InvalidOperationException(Localization.Translate("Non-query operation [{0}] is forbidden (QuerySqlAllowedOperations is empty); only SELECT/WITH queries are allowed", operation));

        var ops = allowed.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var allowedSet = new HashSet<String>(ops, StringComparer.OrdinalIgnoreCase);

        if (!allowedSet.Contains(operation))
            throw new InvalidOperationException(Localization.Translate("Non-query operation [{0}] is not allowed. Allowed operations: {1}; only SELECT/WITH queries are allowed", operation, allowed));
    }

    /// <summary>提取SQL中的表名</summary>
    private static HashSet<String> ExtractTableNames(String sql)
    {
        var tables = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        var matches = Regex.Matches(sql, @"\b(?:FROM|JOIN|INTO|UPDATE)\s+[\[`""]?(\w+)",
            RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));

        foreach (Match m in matches)
        {
            var name = m.Groups[1].Value;
            if (!name.IsNullOrEmpty() && !IsSqlKeyword(name))
                tables.Add(name);
        }

        return tables;
    }

    private static Boolean IsSqlKeyword(String word)
    {
        return word.Equals("SELECT", StringComparison.OrdinalIgnoreCase) ||
               word.Equals("SET", StringComparison.OrdinalIgnoreCase) ||
               word.Equals("WHERE", StringComparison.OrdinalIgnoreCase) ||
               word.Equals("VALUES", StringComparison.OrdinalIgnoreCase) ||
               word.Equals("AS", StringComparison.OrdinalIgnoreCase) ||
               word.Equals("ON", StringComparison.OrdinalIgnoreCase);
    }

    #endregion

    #region 数据库连接

    /// <summary>获取指定连接名的 DAL，支持从 DbAccessConfig 动态添加连接</summary>
    /// <param name="connName">连接名</param>
    /// <returns>DAL 实例，若无法找到则返回 null</returns>
    private static DAL? GetDal(String connName)
    {
        // 优先查 DbAccessConfig 数据表（运行时可能修改连接字符串）
        var cfg = DbAccessConfig.FindEnabledByConnName(connName);
        if (cfg != null)
        {
            // 有自定义连接字符串时动态注册
            if (!cfg.ConnString.IsNullOrEmpty())
            {
                var dbType = !cfg.DbType.IsNullOrEmpty() ? cfg.DbType : "SQLite";
                DAL.AddConnStr(connName, cfg.ConnString, null, dbType);
            }
            return DAL.Create(connName);
        }

        // 回退检查 DAL.ConnStrs
        if (DAL.ConnStrs != null && DAL.ConnStrs.ContainsKey(connName))
            return DAL.Create(connName);

        return null;
    }

    #endregion

    #region 辅助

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

        // 从 DbAccessConfig 获取（按角色过滤）
        var configs = DbAccessConfig.FindAllByRole(roleIds);
        foreach (var cfg in configs)
        {
            if (!cfg.ConnName.IsNullOrEmpty())
                names.Add(cfg.ConnName);
        }

        // 补充 DAL.ConnStrs 中未在配置中出现的连接
        if (DAL.ConnStrs != null)
        {
            foreach (var kv in DAL.ConnStrs)
            {
                if (!kv.Key.IsNullOrEmpty())
                    names.Add(kv.Key);
            }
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
            return $"## 连接: {connName} ({dbType}, {version})";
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
    private static String BuildGroupedResult(IDictionary<String, IList<IDataTable>> groupedTables, String? connName, Int32[] roleIds, IList<String>? failures = null, Boolean matchedButBlocked = false)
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
        sb.AppendLine("| 表名 | 所属连接 | 数据库类型 | 说明 |");
        sb.AppendLine("|------|---------|-----------|------|");
        foreach (var kv in groups)
        {
            var cn = kv.Key;
            var dbType = GetConnectionDbType(cn);
            foreach (var table in kv.Value)
            {
                var tableName = table.TableName ?? "";
                var desc = table.Description ?? "";
                sb.AppendLine($"| {tableName} | {cn} | {dbType} | {desc} |");
            }
        }
        sb.AppendLine();

        // 2. 分隔：详细表结构 XML
        sb.AppendLine("---");

        // 3. 每个连接的表结构详情
        foreach (var kv in groups)
        {
            var header = BuildConnectionHeader(kv.Key);
            sb.AppendLine(header);

            var xml = DAL.Export(kv.Value);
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
