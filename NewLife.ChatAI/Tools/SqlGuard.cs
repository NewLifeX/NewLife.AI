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

        // 先剥离字符串与注释，避免 "from Users" 之类的文本被误判为表名
        var cleaned = StripLiteralsAndComments(sql);

        // 支持 schema.table、[schema].[table]、"schema"."table" 三种写法，只取表名部分。
        // WITH 的 CTE 别名会被当作表名参与权限校验，宁可保守拒绝，也不放过未授权物理表。
        var matches = Regex.Matches(cleaned, @"\b(?:FROM|JOIN|INTO|UPDATE)\s+(?:(?:[\[`""]?(\w+)[\]`""]?)\s*\.\s*)?[\[`""]?(\w+)[\]`""]?",
            RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));

        foreach (Match m in matches)
        {
            var name = m.Groups[2].Value;
            if (!name.IsNullOrEmpty() && !IsSqlKeyword(name))
                tables.Add(name);
        }

        return tables;
    }

    /// <summary>判断SQL是否为只读查询。WITH 开头的语句会继续检查是否夹带写操作</summary>
    /// <param name="sql">SQL语句</param>
    /// <returns>只读查询返回true</returns>
    public static Boolean IsReadOnlyQuery(String? sql)
    {
        try
        {
            EnsureReadOnly(sql);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>提取SQL中出现的写操作关键字。忽略字符串字面量与注释</summary>
    /// <param name="sql">SQL语句</param>
    /// <returns>首个写操作关键字，未发现时返回空字符串</returns>
    /// <remarks>用于识别 <c>WITH ... DELETE</c>、<c>SELECT ... INTO</c> 等以查询关键字开头的写操作。</remarks>
    public static String GetWriteOperation(String? sql)
    {
        if (sql.IsNullOrWhiteSpace()) return String.Empty;

        var cleaned = StripLiteralsAndComments(sql);
        foreach (var keyword in ForbiddenKeywords)
        {
            if (Regex.IsMatch(cleaned, $@"\b{keyword}\b", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)))
                return keyword;
        }

        return String.Empty;
    }

    /// <summary>判断SQL中是否引用了指定标识符。忽略字符串字面量与注释</summary>
    /// <param name="sql">SQL语句</param>
    /// <param name="identifier">标识符，如字段名</param>
    /// <returns>引用返回true</returns>
    public static Boolean ContainsIdentifier(String? sql, String identifier)
    {
        if (sql.IsNullOrWhiteSpace() || identifier.IsNullOrEmpty()) return false;

        var cleaned = StripLiteralsAndComments(sql);
        return Regex.IsMatch(cleaned, $@"(?<![A-Za-z0-9_]){Regex.Escape(identifier)}(?![A-Za-z0-9_])", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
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

    /// <summary>提取SQL中的必填参数名。忽略系统变量 @@name 与注释；字符串字面量中整段就是一个占位符（如 ds='@date'）同样计入</summary>
    /// <param name="sql">SQL语句</param>
    /// <returns>去重后的参数名集合，不含 @ 前缀</returns>
    /// <remarks>
    /// 模板是纯文本替换：字符串参数由模板自己写引号（如 ds='@date'），数字裸写（如 first_id=@first）。
    /// 整段就是一个占位符的字面量必须给值；普通文本里的 @（如 LIKE '%@qq.com'）不算参数。
    /// </remarks>
    public static HashSet<String> FindParameters(String? sql)
    {
        var names = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        if (sql.IsNullOrWhiteSpace()) return names;

        // 引号外的占位符
        var cleaned = StripLiteralsAndComments(sql);
        foreach (Match m in Regex.Matches(cleaned, @"(?<!@)@([A-Za-z_]\w*)", RegexOptions.None, TimeSpan.FromSeconds(1)))
        {
            names.Add(m.Groups[1].Value);
        }

        // 整段就是一个占位符的字符串字面量，如 ds='@date'
        foreach (Match m in _literalRegex.Matches(sql))
        {
            var name = _quotedOnlyRegex.Match(m.Value[1..^1]);
            if (name.Success) names.Add(name.Groups[1].Value);
        }

        return names;
    }

    /// <summary>提取SQL中的全部参数名，含可选条件块与普通文本中的占位符</summary>
    /// <param name="sql">SQL语句</param>
    /// <returns>去重后的参数名集合，不含 @ 前缀</returns>
    public static HashSet<String> FindAllParameters(String? sql)
    {
        var names = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        if (sql.IsNullOrWhiteSpace()) return names;

        foreach (Match m in _paramRegex.Matches(sql))
        {
            names.Add(m.Groups[1].Value);
        }

        return names;
    }

    /// <summary>解析可选条件块，块内参数或变量无值时整块删除</summary>
    /// <param name="sql">SQL模板</param>
    /// <param name="args">模型传入的工具参数，@name 引用</param>
    /// <param name="variables">服务端变量，{{name}} 引用</param>
    /// <returns>处理后的SQL</returns>
    /// <remarks>
    /// 与 Metabase 一致：可选块用双中括号，块内任一参数或变量缺失或为空就整块删除，支持嵌套（由内向外）。
    /// 推荐 where 1=1 [[and a=@a]] [[and dept_id in ({{deptIds}})]]，连接词写在块内，删块不会留下残渣。
    /// </remarks>
    /// <exception cref="InvalidOperationException">可选块缺少配对的 ]]</exception>
    public static String ResolveOptionalBlocks(String? sql, IDictionary<String, Object?>? args, IDictionary<String, Object?>? variables = null)
        => ProcessOptionalBlocks(sql, inner => HasAllValues(inner, args, variables));

    /// <summary>删除全部可选条件块，用于生成参数Schema</summary>
    /// <param name="sql">SQL模板</param>
    /// <returns>删除可选块后的SQL</returns>
    public static String StripOptionalBlocks(String? sql) => ProcessOptionalBlocks(sql, _ => false);

    /// <summary>校验可选条件块是否配对</summary>
    /// <param name="sql">SQL模板</param>
    /// <exception cref="InvalidOperationException">[[ 未闭合，或 ]] 缺少配对的 [[</exception>
    public static void ValidateOptionalBlocks(String? sql)
    {
        if (sql.IsNullOrEmpty()) return;

        var text = ProcessOptionalBlocks(sql, _ => true);
        if (text.Contains("]]", StringComparison.Ordinal))
            throw new InvalidOperationException(Localization.Translate("Optional clause ]] is missing its opening [[ in the SQL template"));
    }

    /// <summary>把 @name 占位符按参数值做文本替换</summary>
    /// <param name="sql">SQL语句</param>
    /// <param name="args">参数值</param>
    /// <returns>替换后的SQL</returns>
    /// <remarks>
    /// 值一律按文本插入，单引号翻倍转义，引号由模板自己写，不再经过数据库参数化。
    /// 一次正则回调替换，避免参数值里的 @xxx 被二次替换。
    /// </remarks>
    public static String ApplyParameters(String? sql, IDictionary<String, Object?>? args)
    {
        if (sql.IsNullOrWhiteSpace() || args == null || args.Count == 0) return sql ?? String.Empty;
        if (sql.IndexOf('@') < 0) return sql;

        return _paramRegex.Replace(sql, m =>
        {
            if (!args.TryGetValue(m.Groups[1].Value, out var value) || value == null) return m.Value;

            return FormatParameterValue(value);
        });
    }

    /// <summary>提取SQL中引用的服务端变量名，{{name}} 形式</summary>
    /// <param name="sql">SQL语句</param>
    /// <returns>去重后的变量名集合</returns>
    public static HashSet<String> GetVariableNames(String? sql)
    {
        var names = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        if (sql.IsNullOrWhiteSpace()) return names;

        foreach (Match m in _variableRegex.Matches(sql))
        {
            names.Add(m.Groups[1].Value);
        }

        return names;
    }

    /// <summary>把 {{name}} 服务端变量按值做文本替换</summary>
    /// <param name="sql">SQL语句</param>
    /// <param name="variables">变量值</param>
    /// <returns>替换后的SQL</returns>
    /// <remarks>变量值来自服务端，模型不可见；值同样按文本插入、单引号翻倍，集合按逗号展开。</remarks>
    public static String ApplyVariables(String? sql, IDictionary<String, Object?>? variables)
    {
        if (sql.IsNullOrWhiteSpace() || variables == null || variables.Count == 0) return sql ?? String.Empty;
        if (sql.IndexOf("{{", StringComparison.Ordinal) < 0) return sql;

        return _variableRegex.Replace(sql, m =>
        {
            if (!variables.TryGetValue(m.Groups[1].Value, out var value) || value == null) return m.Value;

            return FormatParameterValue(value);
        });
    }

    /// <summary>判断可选块内的参数与变量是否都有值</summary>
    private static Boolean HasAllValues(String inner, IDictionary<String, Object?>? args, IDictionary<String, Object?>? variables)
    {
        foreach (var name in FindAllParameters(inner))
        {
            if (!HasValue(args, name)) return false;
        }

        foreach (Match m in _variableRegex.Matches(inner))
        {
            if (!HasValue(variables, m.Groups[1].Value)) return false;
        }

        return true;
    }

    /// <summary>判断参数是否有值。缺失、null、空串与空集合都算没有值</summary>
    /// <param name="args">参数值</param>
    /// <param name="name">参数名</param>
    /// <returns>有值返回true</returns>
    public static Boolean HasValue(IDictionary<String, Object?>? args, String name)
    {
        if (args == null || !args.TryGetValue(name, out var value) || value == null) return false;

        return value switch
        {
            String str => str.Length > 0,
            System.Collections.ICollection collection => collection.Count > 0,
            _ => true,
        };
    }

    #endregion

    #region 参数扫描
    /// <summary>单引号字符串字面量，'' 为转义</summary>
    private static readonly Regex _literalRegex = new(@"'(?:[^']|'')*'", RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    /// <summary>字面量内容整段就是一个占位符，如 ds='@date'</summary>
    private static readonly Regex _quotedOnlyRegex = new(@"^@([A-Za-z_]\w*)$", RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    /// <summary>参数占位符，排除 @@ 系统变量与标识符内部的 @</summary>
    private static readonly Regex _paramRegex = new(@"(?<![A-Za-z0-9_@])@([A-Za-z_]\w*)", RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    /// <summary>服务端变量占位符，{{name}} 形式</summary>
    private static readonly Regex _variableRegex = new(@"\{\{\s*([A-Za-z_]\w*)\s*\}\}", RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    /// <summary>处理可选条件块，keep 返回false时删除整块；由内向外，天然支持嵌套</summary>
    private static String ProcessOptionalBlocks(String? sql, Func<String, Boolean> keep)
    {
        if (sql.IsNullOrEmpty()) return sql ?? String.Empty;

        var text = sql!;
        while (true)
        {
            var start = text.LastIndexOf("[[", StringComparison.Ordinal);
            if (start < 0) return text;

            var end = text.IndexOf("]]", start + 2, StringComparison.Ordinal);
            if (end < 0) throw new InvalidOperationException(Localization.Translate("Optional clause [[ is not closed with ]] in the SQL template"));

            var inner = text[(start + 2)..end];
            text = keep(inner) ? text[..start] + inner + text[(end + 2)..] : text[..start] + text[(end + 2)..];
        }
    }

    /// <summary>把参数值格式化为SQL文本。集合按逗号展开，字符串项自动加引号</summary>
    private static String FormatParameterValue(Object? value) => value switch
    {
        null or DBNull => "",
        Boolean b => b ? "true" : "false",
        DateTime dt => dt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
        DateTimeOffset dto => dto.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
        Byte[] bytes => "0x" + BitConverter.ToString(bytes).Replace("-", null),
        String s => s.Replace("'", "''"),
        System.Collections.IEnumerable list => String.Join(",", list.Cast<Object?>().Select(FormatListItem)),
        _ => (Convert.ToString(value, CultureInfo.InvariantCulture) ?? "").Replace("'", "''"),
    };

    /// <summary>把集合项格式化为SQL文本。字符串与日期加引号，数字裸写</summary>
    private static String FormatListItem(Object? item) => item switch
    {
        null or DBNull => "NULL",
        Boolean b => b ? "true" : "false",
        DateTime dt => "'" + dt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "'",
        DateTimeOffset dto => "'" + dto.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "'",
        String s => "'" + s.Replace("'", "''") + "'",
        _ => Convert.ToString(item, CultureInfo.InvariantCulture) ?? "",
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
