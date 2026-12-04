using System.Globalization;
﻿using System.Text.RegularExpressions;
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

    /// <summary>提取SQL中的参数名。忽略系统变量 @@name 与注释；字符串字面量中整段就是一个占位符（如 ds='@date'）同样计入</summary>
    /// <param name="sql">SQL语句</param>
    /// <returns>去重后的参数名集合，不含 @ 前缀</returns>
    /// <remarks>
    /// 驱动绑定参数时会跳过引号内容，<c>ds='@date'</c> 不会被替换成值，只会静默查到 0 行。
    /// 因此把整段占位符也当作参数，执行前由 <see cref="ExpandLiteralParameters"/> 按模板插值补齐。
    /// </remarks>
    public static HashSet<String> FindParameters(String? sql)
    {
        var names = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        if (sql.IsNullOrWhiteSpace()) return names;

        var text = sql!;
        foreach (var token in ScanParameters(text))
        {
            if (!token.InLiteral || token.IsExact) names.Add(token.Name);
        }

        return names;
    }

    /// <summary>把字符串字面量内的 @name 占位符按参数值插值</summary>
    /// <param name="sql">SQL模板</param>
    /// <param name="args">参数值。只替换提供了值的占位符</param>
    /// <returns>插值后的SQL；没有可替换内容时返回原SQL</returns>
    /// <remarks>
    /// 只处理单引号字符串字面量，值按SQL文本转义（单引号翻倍），与 XCode 拼接SQL的规则一致。
    /// 未提供值的占位符保持原样，避免把 <c>LIKE '%@qq.com'</c> 这类普通文本误当参数替换。
    /// </remarks>
    public static String ExpandLiteralParameters(String? sql, IDictionary<String, Object?>? args)
    {
        if (sql.IsNullOrWhiteSpace() || args == null || args.Count == 0) return sql ?? String.Empty;

        var text = sql!;
        if (text.IndexOf('@') < 0) return text;

        var sb = new System.Text.StringBuilder(text.Length + 16);
        var index = 0;
        foreach (var token in ScanParameters(text))
        {
            if (!token.InLiteral || !args.TryGetValue(token.Name, out var value)) continue;

            sb.Append(text, index, token.Start - index);
            sb.Append(FormatLiteralValue(value));
            index = token.End;
        }

        // 没有任何替换时原样返回，避免无谓的字符串拷贝
        if (index == 0) return text;

        sb.Append(text, index, text.Length - index);
        return sb.ToString();
    }

    #endregion

    #region 参数扫描
    /// <summary>参数占位符。Start/End 为 @name 在原始SQL中的位置</summary>
    private readonly record struct ParameterToken(String Name, Int32 Start, Int32 End, Boolean InLiteral, Boolean IsExact);

    /// <summary>扫描 @name 占位符，区分引号内外；跳过注释与双引号标识符</summary>
    private static List<ParameterToken> ScanParameters(String sql)
    {
        var tokens = new List<ParameterToken>();
        if (sql.IndexOf('@') < 0) return tokens;

        var index = 0;
        while (index < sql.Length)
        {
            var ch = sql[index];

            if (ch == '\'')
            {
                var (end, closed) = FindLiteralEnd(sql, index);
                ScanLiteral(sql, index + 1, closed ? end - 1 : end, tokens);
                index = end;
                continue;
            }

            // 双引号标识符（表名/列名），内部 @ 不作为参数
            if (ch == '"')
            {
                index = FindQuotedIdentifierEnd(sql, index);
                continue;
            }

            // 行注释
            if (ch == '-' && index + 1 < sql.Length && sql[index + 1] == '-')
            {
                while (index < sql.Length && sql[index] is not ('\r' or '\n')) index++;
                continue;
            }

            // 块注释，Presto/Trino 支持嵌套
            if (ch == '/' && index + 1 < sql.Length && sql[index + 1] == '*')
            {
                index = FindBlockCommentEnd(sql, index);
                continue;
            }

            if (ch == '@' && IsParameterStart(sql, index, sql.Length))
            {
                var end = ReadNameEnd(sql, index + 1, sql.Length);
                tokens.Add(new ParameterToken(sql[(index + 1)..end], index, end, false, false));
                index = end;
                continue;
            }

            index++;
        }

        return tokens;
    }

    /// <summary>扫描字面量内容中的占位符，整段内容就是一个占位符时标记为模板变量</summary>
    private static void ScanLiteral(String sql, Int32 start, Int32 end, List<ParameterToken> tokens)
    {
        var index = start;
        while (index < end)
        {
            var ch = sql[index];
            if (ch == '\'')
            {
                // 双写单引号是转义，继续留在字面量内
                index += index + 1 < end && sql[index + 1] == '\'' ? 2 : 1;
                continue;
            }

            if (ch == '@' && IsParameterStart(sql, index, end))
            {
                var nameEnd = ReadNameEnd(sql, index + 1, end);
                var isExact = index == start && nameEnd == end;
                tokens.Add(new ParameterToken(sql[(index + 1)..nameEnd], index, nameEnd, true, isExact));
                index = nameEnd;
                continue;
            }

            index++;
        }
    }

    private static (Int32 End, Boolean Closed) FindLiteralEnd(String sql, Int32 start)
    {
        var index = start + 1;
        while (index < sql.Length)
        {
            if (sql[index] == '\'')
            {
                // 双写单引号是转义，仍在字面量内
                if (index + 1 < sql.Length && sql[index + 1] == '\'') { index += 2; continue; }

                return (index + 1, true);
            }
            index++;
        }

        return (sql.Length, false);
    }

    private static Int32 FindQuotedIdentifierEnd(String sql, Int32 start)
    {
        var index = start + 1;
        while (index < sql.Length)
        {
            if (sql[index] == '"')
            {
                if (index + 1 < sql.Length && sql[index + 1] == '"') { index += 2; continue; }

                return index + 1;
            }
            index++;
        }

        return sql.Length;
    }

    private static Int32 FindBlockCommentEnd(String sql, Int32 start)
    {
        var depth = 0;
        var index = start;
        while (index < sql.Length)
        {
            if (index + 1 < sql.Length && sql[index] == '/' && sql[index + 1] == '*') { depth++; index += 2; continue; }
            if (index + 1 < sql.Length && sql[index] == '*' && sql[index + 1] == '/')
            {
                depth--;
                index += 2;
                if (depth <= 0) return index;
                continue;
            }
            index++;
        }

        return sql.Length;
    }

    private static Boolean IsParameterStart(String sql, Int32 index, Int32 limit)
    {
        if (index + 1 >= limit || !IsNameStart(sql[index + 1])) return false;

        // 参数前必须是分隔符；标识符内部或 @@ 转义都不按参数处理
        if (index == 0) return true;

        var previous = sql[index - 1];
        return !IsNamePart(previous) && previous != '@';
    }

    private static Int32 ReadNameEnd(String sql, Int32 start, Int32 limit)
    {
        var index = start;
        while (index < limit && IsNamePart(sql[index])) index++;
        return index;
    }

    private static Boolean IsNameStart(Char ch) => ch == '_' || (ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z');

    private static Boolean IsNamePart(Char ch) => IsNameStart(ch) || (ch >= '0' && ch <= '9');

    /// <summary>把参数值格式化为字面量内的SQL文本</summary>
    private static String FormatLiteralValue(Object? value) => value switch
    {
        null or DBNull => "NULL",
        Boolean b => b ? "true" : "false",
        DateTime dt => dt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
        DateTimeOffset dto => dto.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
        _ => (Convert.ToString(value, CultureInfo.InvariantCulture) ?? "").Replace("'", "''"),
    };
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
