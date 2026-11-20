using System.Data;
using System.Diagnostics;
using NewLife;
using NewLife.Data;
using NewLife.Log;
using NewLife.Serialization;
using XCode.DataAccessLayer;

namespace NewLife.ChatAI.Tools;

/// <summary>SQL自定义工具执行器。只读、参数绑定、限行限时，结果格式化为 Markdown 表格</summary>
/// <param name="log">日志</param>
public class SqlToolExecutor(ILog log)
{
    /// <summary>执行SQL工具</summary>
    /// <param name="tool">工具定义</param>
    /// <param name="argumentsJson">模型传入的参数JSON</param>
    /// <param name="roleIds">调用者角色，仅用于日志</param>
    /// <returns>格式化后的结果文本</returns>
    public String Execute(CustomTool tool, String? argumentsJson, Int32[]? roleIds = null)
    {
        if (tool == null) throw new ArgumentNullException(nameof(tool));

        var op = CustomToolOperation.ParseSql(tool.Operation);
        var args = ParseArguments(argumentsJson);

        // 占位符必须有值，否则直接报错，避免把残缺SQL发给数据库
        var names = SqlGuard.FindParameters(op.Sql);
        var ps = new Dictionary<String, Object>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            if (!args.TryGetValue(name, out var value) || value == null)
                throw new InvalidOperationException(Localization.Translate("Missing required parameter [{0}]", name));

            ps[name] = value;
        }

        var cfg = DbAccessConfig.FindById(tool.ConnectorId);
        if (cfg == null)
            throw new InvalidOperationException(Localization.Translate("Database connector #{0} does not exist; check the connector configuration", tool.ConnectorId));

        var dal = DbConnections.Resolve(cfg.ConnName);
        if (dal == null)
            throw new InvalidOperationException(Localization.Translate("Cannot open database connection [{0}]; check the connection settings", cfg.ConnName));

        log.Info("[CustomTool:{0}] conn={1}, params={2}", tool.Name, cfg.ConnName, ps.Count);

        var sw = Stopwatch.StartNew();
        try
        {
            using var cmd = dal.Session.CreateCommand(op.Sql!, CommandType.Text, dal.Db.CreateParameters(ps));
            if (op.Timeout > 0) cmd.CommandTimeout = op.Timeout;

            var ds = dal.Session.Query(cmd);

            var table = new DbTable();
            if (ds != null && ds.Tables.Count > 0) table.Read(ds.Tables[0]);

            sw.Stop();

            var text = ToolResultFormatter.ToMarkdownTable(table, op.MaxRows);
            log.Info("[CustomTool:{0}] {1} rows in {2}ms", tool.Name, table.Rows.Count, sw.ElapsedMilliseconds);

            return text;
        }
        catch (Exception ex)
        {
            sw.Stop();
            log.Error("[CustomTool:{0}] SQL failed in {1}ms: {2}", tool.Name, sw.ElapsedMilliseconds, ex.Message);
            throw new InvalidOperationException(Localization.Translate("Custom tool execution failed: {0}", ex.Message), ex);
        }
    }

    /// <summary>解析模型传入的参数JSON</summary>
    /// <param name="argumentsJson">参数JSON</param>
    /// <returns>参数字典</returns>
    public static IDictionary<String, Object?> ParseArguments(String? argumentsJson)
    {
        var result = new Dictionary<String, Object?>(StringComparer.OrdinalIgnoreCase);
        if (argumentsJson.IsNullOrWhiteSpace()) return result;

        try
        {
            if (argumentsJson.Trim().ToJsonEntity<Dictionary<String, Object?>>() is { } dic)
            {
                foreach (var kv in dic) result[kv.Key] = kv.Value;
            }
        }
        catch
        {
            // 参数不是合法JSON时按空参数处理，由占位符校验给出明确错误
        }

        return result;
    }

    /// <summary>从SQL模板中提取参数名，供后台自动生成参数Schema</summary>
    /// <param name="sql">SQL模板</param>
    /// <returns>参数名集合</returns>
    public static IList<String> ExtractParameters(String? sql) => [.. SqlGuard.FindParameters(sql).OrderBy(e => e)];
}
