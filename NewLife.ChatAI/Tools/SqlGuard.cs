using System.Text.RegularExpressions;
using NewLife;

namespace NewLife.ChatAI.Tools;

/// <summary>SQL只读校验器。自定义数据工具与 run_sql 共用同一套判定，避免两处规则漂移</summary>
/// <remarks>
/// 校验顺序：剥离字符串字面量与注释 → 拒绝可执行注释 → 拒绝多语句 → 首关键字必须是 SELECT/WITH → 扫描写操作关键字。
/// 剥离字面量是为了让 <c>'update'</c> 这类普通文本不被误判，同时让 <c>--</c> 注释无法藏匿关键字。
/// </remarks>
public static class SqlGuard
{
    #region 判定
    /// <summary>判断SQL是否为查询类语句（SELECT / WITH）</summary>
    /// <param name="sql">SQL语句</param>
    /// <returns>查询类返回true</returns>
    public static Boolean IsQuery(String? sql)
    {
        if (sql.IsNullOrWhiteSpace()) return false;

        var trimmed = sql.TrimStart();
        return trimmed.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) ||
               trimmed.StartsWith("WITH", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>提取SQL的首个操作关键字</summary>
    /// <param name="sql">SQL语句</param>
    /// <returns>大写操作关键字，无法解析时返回空字符串</returns>
    public static String GetOperation(String? sql)
    {
        if (sql.IsNullOrWhiteSpace()) return String.Empty;

        var cleaned = StripLiteralsAndComments(sql);
        var trimmed = cleaned.TrimStart();
        if (trimmed.IsNullOrEmpty()) return String.Empty;

        var idx = trimmed.IndexOfAny([' ', '\t', '\r', '\n', '(']);
        return idx < 0 ? trimmed.ToUpperInvariant() : trimmed[..idx].ToUpperInvariant();
    }

    /// <summary>提取SQL中出现的表名。用于表级权限校验</summary>
    /// <param name="sql">SQL语句</param>
    /// <returns>去重后的表名集合</returns>
    public static HashSet<String> ExtractTableNames(String? sql)
    {
        var tables = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        if (sql.IsNullOrWhiteSpace()) return tables;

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

    /// <summary>确保SQL是单条只读查询。不满足时抛出异常</summary>
    /// <param name="sql">待校验SQL</param>
    /// <exception cref="InvalidOperationException">SQL为空、含多条语句、非查询或含写操作关键字</exception>
    public static void EnsureReadOnly(String? sql)
    {
        if (sql.IsNullOrWhiteSpace())
            throw new InvalidOperationException(Localization.Translate("SQL statement is empty"));

        // MySQL 可执行注释 /*! ... */ 与优化器提示 /*+ ... */ 可能绕过关键字扫描，直接拒绝
        if (sql.Contains("/*!") || sql.Contains("/*+"))
            throw new InvalidOperationException(Localization.Translate("SQL comments with execution semantics are not allowed"));

        var cleaned = StripLiteralsAndComments(sql);

        // 去掉末尾一个分号后仍存在分号，说明是多条语句
        var body = cleaned.TrimEnd();
        if (body.EndsWith(';')) body = body[..^1].TrimEnd();
        if (body.Contains(';'))
            throw new InvalidOperationException(Localization.Translate("Only a single SQL statement is allowed"));

        var operation = GetOperation(body);
        if (operation is not ("SELECT" or "WITH"))
            throw new InvalidOperationException(Localization.Translate("Only SELECT/WITH queries are allowed, current statement starts with [{0}]", operation));

        foreach (var keyword in ForbiddenKeywords)
        {
            if (Regex.IsMatch(body, $@"\b{keyword}\b", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)))
                throw new InvalidOperationException(Localization.Translate("Write keyword [{0}] is not allowed in a read-only tool", keyword));
        }
    }

    /// <summary>判断标识符是否为SQL关键字</summary>
    /// <param name="word">待判断的词</param>
    /// <returns>关键字返回true</returns>
    public static Boolean IsSqlKeyword(String word) => word.ToUpperInvariant() switch
    {
        "SELECT" or "SET" or "WHERE" or "VALUES" or "AS" or "ON" or "LATERAL" => true,
        _ => false,
    };

    /// <summary>提取SQL中的参数名。忽略系统变量 @@name 与字符串字面量中的内容</summary>
    /// <param name="sql">SQL语句</param>
    /// <returns>去重后的参数名集合，不含 @ 前缀</returns>
    public static HashSet<String> FindParameters(String? sql)
    {
        var names = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        if (sql.IsNullOrWhiteSpace()) return names;

        var cleaned = StripLiteralsAndComments(sql);
        foreach (Match m in Regex.Matches(cleaned, @"(?<!@)@([A-Za-z_]\w*)", RegexOptions.None, TimeSpan.FromSeconds(1)))
        {
            names.Add(m.Groups[1].Value);
        }

        return names;
    }

    #endregion

    #region 辅助
    private static readonly String[] ForbiddenKeywords =
    [
        "INSERT", "UPDATE", "DELETE", "REPLACE", "MERGE", "UPSERT",
        "CREATE", "ALTER", "DROP", "TRUNCATE", "RENAME",
        "GRANT", "REVOKE", "EXEC", "EXECUTE", "CALL",
        "INTO", "OUTFILE", "DUMPFILE", "LOAD_FILE",
        "OPENROWSET", "OPENQUERY", "XP_CMDSHELL",
    ];

    /// <summary>剥离字符串字面量与注释，保留其余文本结构</summary>
    /// <param name="sql">原始SQL</param>
    /// <returns>剥离后的文本</returns>
    private static String StripLiteralsAndComments(String sql)
    {
        // 单引号字符串：'' 为转义，逐字符处理避免正则回溯
        var sb = new System.Text.StringBuilder(sql.Length);
        for (var i = 0; i < sql.Length; i++)
        {
            var ch = sql[i];

            if (ch == '\'')
            {
                sb.Append("''");
                i++;
                while (i < sql.Length)
                {
                    if (sql[i] == '\'')
                    {
                        if (i + 1 < sql.Length && sql[i + 1] == '\'')
                        {
                            i += 2;
                            continue;
                        }
                        break;
                    }
                    i++;
                }
                continue;
            }

            if (ch == '-' && i + 1 < sql.Length && sql[i + 1] == '-')
            {
                while (i < sql.Length && sql[i] is not ('\r' or '\n')) i++;
                sb.Append(' ');
                continue;
            }

            if (ch == '/' && i + 1 < sql.Length && sql[i + 1] == '*')
            {
                i += 2;
                while (i + 1 < sql.Length && !(sql[i] == '*' && sql[i + 1] == '/')) i++;
                i++;
                sb.Append(' ');
                continue;
            }

            sb.Append(ch);
        }

        return sb.ToString();
    }
    #endregion
}
