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
    /// <param name="variables">服务端变量，同样 @name 引用</param>
    /// <returns>处理后的SQL</returns>
    /// <remarks>
    /// 与 Metabase 一致：可选块用双中括号，块内任一参数或变量缺失或为空就整块删除，支持嵌套（由内向外）。
    /// 推荐 where 1=1 [[and a=@a]] [[and dept_id in (@deptIds)]], 连接词写在块内，删块不会留下残渣。
    /// </remarks>
    /// <exception cref="InvalidOperationException">可选块缺少配对的 ]]</exception>
    public static String ResolveOptionalBlocks(String? sql, IDictionary<String, Object?>? args, IDictionary<String, Object?>? variables = null)
        => ProcessOptionalBlocks(sql, inner => HasAllValues(inner, args, variables));

    /// <summary>删除全部可选条件块，用于生成参数Schema</summary>
    /// <param name="sql">SQL模板</param>
    /// <returns>删除可选块后的SQL</returns>
    public static String StripOptionalBlocks(String? sql) => ProcessOptionalBlocks(sql, _ => false);

    /// <summary>解析模板分支指令。支持 switch/case 与 if/else if/else 两类：按变量值选出命中分支；模板不含分支指令时原样返回</summary>
    /// <param name="sql">SQL模板</param>
    /// <param name="args">模型传入的工具参数</param>
    /// <param name="variables">服务端变量</param>
    /// <returns>展开后的SQL</returns>
    /// <remarks>
    /// 分支只作用于整条 SQL 语句（不提供“只换一个 SELECT 片段”这种局部写法），模板里最多一个顶层分支。
    /// 语法：${#if @level == 'city'} <整条SQL> ${#else} <整条SQL> ${/if}；switch 为 ${#switch @level} ${#case 'city'} <整条SQL> ${/switch}。
    /// 指令用 ${...} 包起来；条件支持 == / != / in / not in 与真值判断，变量统一写成 @name。
    /// </remarks>
    /// <exception cref="InvalidOperationException">分支指令不成对或含未知指令</exception>
    public static String ResolveBranches(String? sql, IDictionary<String, Object?>? args, IDictionary<String, Object?>? variables = null)
    {
        if (sql.IsNullOrEmpty() || (sql.IndexOf("${#", StringComparison.Ordinal) < 0 && sql.IndexOf("${/", StringComparison.Ordinal) < 0))
            return sql ?? String.Empty;

        return ProcessBranches(sql!, args, variables, true);
    }

    /// <summary>提取模板分支/switch 条件里引用的变量名（@参数），用于生成参数Schema</summary>
    /// <param name="sql">SQL模板</param>
    /// <returns>参数名集合，不含 @ 前缀</returns>
    public static HashSet<String> FindBranchVariables(String? sql) => FindAllBranchVariables(sql);

    /// <summary>提取模板分支/switch 条件里引用的全部变量名（@参数）</summary>
    /// <param name="sql">SQL模板</param>
    /// <returns>变量名集合，不含 @ 前缀</returns>
    public static HashSet<String> FindAllBranchVariables(String? sql)
    {
        var names = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        if (sql.IsNullOrEmpty()) return names;

        foreach (var directive in FindDirectiveBodies(sql))
        {
            foreach (Match m in Regex.Matches(directive, @"(?<![A-Za-z0-9_@])@([A-Za-z_]\w*)", RegexOptions.None, TimeSpan.FromSeconds(1)))
                names.Add(m.Groups[1].Value);
        }

        return names;
    }

    private static List<(Int32 Start, Int32 End, String Inner)> ScanDirectives(String sql)
    {
        var directives = new List<(Int32 Start, Int32 End, String Inner)>();
        var i = 0;
        while (i < sql.Length - 1)
        {
            if (sql[i] == '$' && sql[i + 1] == '{')
            {
                var end = sql.IndexOf('}', i + 2);
                if (end > i)
                {
                    var body = sql[(i + 2)..end].Trim();
                    if (IsDirective(body)) directives.Add((i, end, body));
                    i = end + 1;
                    continue;
                }
            }
            i++;
        }

        return directives;
    }

    private static IEnumerable<String> FindDirectiveBodies(String sql) => ScanDirectives(sql).Select(d => d.Inner);

    /// <summary>删除模板分支/switch 指令，保留全部分支正文，用于生成参数Schema</summary>
    /// <param name="sql">SQL模板</param>
    /// <returns>删除指令后的SQL</returns>
    public static String StripBranches(String? sql)
    {
        if (sql.IsNullOrEmpty() || (sql.IndexOf("${#", StringComparison.Ordinal) < 0 && sql.IndexOf("${/", StringComparison.Ordinal) < 0))
            return sql ?? String.Empty;

        var sb = new System.Text.StringBuilder(sql.Length);
        var i = 0;
        while (i < sql.Length)
        {
            if (sql[i] == '$' && i + 1 < sql.Length && sql[i + 1] == '{')
            {
                var end = sql.IndexOf('}', i + 2);
                if (end > i && IsDirective(sql[(i + 2)..end].Trim()))
                {
                    i = end + 1;
                    continue;
                }
            }

            sb.Append(sql[i]);
            i++;
        }

        return sb.ToString();
    }

    /// <summary>校验模板分支/switch 指令是否配对</summary>
    /// <param name="sql">SQL模板</param>
    /// <exception cref="InvalidOperationException">指令不配对或含未知指令</exception>
    public static void ValidateBranches(String? sql)
    {
        if (sql.IsNullOrEmpty()) return;
        if (sql.IndexOf("${#", StringComparison.Ordinal) < 0 && sql.IndexOf("${/", StringComparison.Ordinal) < 0) return;

        ProcessBranches(sql!, null, null, false);
    }

    private static Boolean IsDirective(String inner) =>
        inner.StartsWith("#if", StringComparison.Ordinal)
        || inner.StartsWith("#else", StringComparison.Ordinal)
        || inner.StartsWith("/if", StringComparison.Ordinal)
        || inner.StartsWith("#switch", StringComparison.Ordinal)
        || inner.StartsWith("#case", StringComparison.Ordinal)
        || inner.StartsWith("#default", StringComparison.Ordinal)
        || inner.StartsWith("/switch", StringComparison.Ordinal);

    private static String ProcessBranches(String sql, IDictionary<String, Object?>? args, IDictionary<String, Object?>? variables, Boolean resolve)
    {
        // 分支只能作用于“整条 SQL 语句”：一条模板只允许一个顶层分支，且只能出现在模板最外层。
        var directives = ScanDirectives(sql);
        if (directives.Count == 0) return sql;
        if (!resolve) return ValidateWholeStatement(sql, directives);

        return ExpandWholeStatement(sql, directives, args, variables);
    }

    private static String ValidateWholeStatement(String sql, List<(Int32 Start, Int32 End, String Inner)> directives)
    {
        var openers = directives.Where(d => d.Inner.StartsWith("#if", StringComparison.Ordinal) || d.Inner.StartsWith("#switch", StringComparison.Ordinal)).ToList();
        var closers = directives.Where(d => d.Inner.StartsWith("/if", StringComparison.Ordinal) || d.Inner.StartsWith("/switch", StringComparison.Ordinal)).ToList();
        if (openers.Count == 0 && closers.Count == 0) throw new InvalidOperationException(Localization.Translate("Unknown template branch directive"));
        if (openers.Count != 1 || closers.Count != 1)
            throw new InvalidOperationException(Localization.Translate("A template can contain only one top-level branch"));

        var first = directives[0];
        var last = directives[^1];
        if (first.Start != 0 || last.End != sql.Length - 1)
            throw new InvalidOperationException(Localization.Translate("Branch directives must be the outermost construct of the whole SQL statement"));

        var open = openers[0].Inner;
        var close = closers[0].Inner;
        var isIfOpen = open.StartsWith("#if", StringComparison.Ordinal);
        var isIfClose = close.StartsWith("/if", StringComparison.Ordinal);
        if (isIfOpen != isIfClose)
            throw new InvalidOperationException(Localization.Translate("Template branch directives are not paired"));
        if (!isIfOpen && !open.StartsWith("#switch", StringComparison.Ordinal))
            throw new InvalidOperationException(Localization.Translate("Unknown template branch directive"));

        if (isIfOpen && open[3..].Trim().Length == 0)
            throw new InvalidOperationException(Localization.Translate("Template branch directive ${#if} requires a condition"));
        if (!isIfOpen && open[7..].Trim().Length == 0)
            throw new InvalidOperationException(Localization.Translate("Template directive ${#switch} requires a variable"));

        // 中间指令只允许属于当前分支，且不能嵌套；#else if 之后不能再出现普通 #else 之外的非法顺序
        var hasElse = false;
        foreach (var d in directives.Skip(1).Take(directives.Count - 2))
        {
            var isElse = d.Inner == "#else";
            var isElseIf = d.Inner.StartsWith("#else if", StringComparison.Ordinal);
            var isCase = d.Inner.StartsWith("#case", StringComparison.Ordinal);
            var isDefault = d.Inner.StartsWith("#default", StringComparison.Ordinal);
            var ok = isIfOpen ? isElse || isElseIf : isCase || isDefault;
            if (!ok) throw new InvalidOperationException(Localization.Translate("Nested branch directives are not supported; branch must be a whole SQL statement"));
            if (isElseIf && d.Inner[8..].Trim().Length == 0)
                throw new InvalidOperationException(Localization.Translate("Template branch directive ${#else if} requires a condition"));
            if (isCase && d.Inner[5..].Trim().Length == 0)
                throw new InvalidOperationException(Localization.Translate("Template directive ${#case} requires a value"));
            if (isIfOpen && hasElse) throw new InvalidOperationException(Localization.Translate("Template directive ${#else if} must appear before ${#else}"));
            if (!isIfOpen && hasElse && isCase) throw new InvalidOperationException(Localization.Translate("Template directive ${#case} must appear before ${#default}"));
            if (isElse || isDefault) hasElse = true;
        }

        // 只允许纯 SQL：模板中除指令外的正文必须是整条 SQL，不能出现其它 ${...} 指令
        return "";
    }

    private static String ExpandWholeStatement(String sql, List<(Int32 Start, Int32 End, String Inner)> directives, IDictionary<String, Object?>? args, IDictionary<String, Object?>? variables)
    {
        ValidateWholeStatement(sql, directives);

        var open = directives[0].Inner;
        var isIf = open.StartsWith("#if", StringComparison.Ordinal);
        var segments = new List<(Boolean IsBranch, String Condition, String Body)>();
        String? currentCondition = isIf ? open[3..].Trim() : "\u0000init";
        var bodyStart = directives[0].End + 1;

        for (var k = 1; k < directives.Count - 1; k++)
        {
            var d = directives[k];
            if (d.Inner.StartsWith("#else", StringComparison.Ordinal))
            {
                if (!isIf) throw new InvalidOperationException(Localization.Translate("Template directive ${#else} must be inside ${#if}"));
                segments.Add((true, currentCondition ?? "", sql[bodyStart..d.Start]));
                currentCondition = d.Inner == "#else" ? "\u0000else" : d.Inner[8..].Trim();
                bodyStart = d.End + 1;
            }
            else if (d.Inner.StartsWith("#case", StringComparison.Ordinal))
            {
                if (isIf) throw new InvalidOperationException(Localization.Translate("Template directive ${#case} must be inside ${#switch}"));
                segments.Add((true, currentCondition ?? "", sql[bodyStart..d.Start]));
                currentCondition = d.Inner[5..].Trim();
                bodyStart = d.End + 1;
            }
            else if (d.Inner.StartsWith("#default", StringComparison.Ordinal))
            {
                if (isIf) throw new InvalidOperationException(Localization.Translate("Template directive ${#default} must be inside ${#switch}"));
                segments.Add((true, currentCondition ?? "", sql[bodyStart..d.Start]));
                currentCondition = "\u0000default";
                bodyStart = d.End + 1;
            }
            else
            {
                throw new InvalidOperationException(Localization.Translate("Nested branch directives are not supported; branch must be a whole SQL statement"));
            }
        }

        segments.Add((true, currentCondition ?? "", sql[bodyStart..directives[^1].Start]));

        foreach (var seg in segments)
        {
            var trimmed = seg.Body.Trim();
            if (trimmed.Length == 0) continue;
            if (trimmed.Contains("${", StringComparison.Ordinal))
                throw new InvalidOperationException(Localization.Translate("Branch directives must be the outermost construct of the whole SQL statement"));
        }

        if (isIf)
        {
            foreach (var seg in segments)
            {
                if (!seg.IsBranch) continue;
                if (seg.Condition == "\u0000else") return seg.Body;
                if (Evaluate(seg.Condition, args, variables)) return seg.Body;
            }
            return string.Empty;
        }

        var switchExpr = directives[0].Inner[7..].Trim();
        var switchValue = GetBranchValue(switchExpr, args, variables)?.ToString() ?? "";

        String? defaultBody = null;
        foreach (var seg in segments)
        {
            if (!seg.IsBranch) continue;
            if (seg.Condition == "\u0000default") { defaultBody ??= seg.Body; continue; }
            if (seg.Condition == "\u0000init") continue;
            foreach (var item in SplitCaseValues(seg.Condition))
            {
                var candidate = item.StartsWith("@", StringComparison.Ordinal)
                    ? GetBranchValue(item, args, variables)?.ToString() ?? ""
                    : item;
                if (String.Equals(switchValue, candidate, StringComparison.OrdinalIgnoreCase)) return seg.Body;
            }
        }

        return defaultBody ?? string.Empty;
    }

    private static Boolean Evaluate(String expr, IDictionary<String, Object?>? args, IDictionary<String, Object?>? variables)
    {
        if (expr.IsNullOrEmpty()) return false;

        // 支持 in 与 not in：@level in 'city,county' / @level in ('city','county')
        var lower = expr.ToLowerInvariant();
        var inIdx = lower.IndexOf(" not in ", StringComparison.Ordinal);
        var negateIn = false;
        if (inIdx < 0)
        {
            inIdx = lower.IndexOf(" in ", StringComparison.Ordinal);
            if (inIdx > 0) negateIn = false;
        }
        else
        {
            negateIn = true;
        }

        if (inIdx > 0 && !expr.Contains("==", StringComparison.Ordinal) && !expr.Contains("!=", StringComparison.Ordinal))
        {
            var left = GetBranchValue(expr[..inIdx].Trim(), args, variables)?.ToString() ?? "";
            var right = expr[(inIdx + (negateIn ? 8 : 4))..].Trim();
            if (right.Length >= 2 && right[0] == '(' && right[^1] == ')') right = right[1..^1];
            var hit = false;
            foreach (var item in SplitCaseValues(right))
            {
                if (String.Equals(left, item, StringComparison.OrdinalIgnoreCase)) { hit = true; break; }
            }

            return negateIn ? !hit : hit;
        }

        var neq = false;
        var opIdx = expr.IndexOf("==", StringComparison.Ordinal);
        if (opIdx < 0)
        {
            opIdx = expr.IndexOf("!=", StringComparison.Ordinal);
            neq = opIdx >= 0;
        }

        if (opIdx < 0)
        {
            if (expr.StartsWith("!", StringComparison.Ordinal))
            {
                var notValue = GetBranchValue(expr[1..].Trim(), args, variables);
                return notValue == null || (notValue is Boolean nb ? !nb : String.IsNullOrEmpty(notValue.ToString()));
            }

            var value = GetBranchValue(expr.Trim(), args, variables);
            if (value is Boolean b) return b;
            return value != null && (value.ToString() ?? "").Length > 0;
        }

        var leftRaw = GetBranchValue(expr[..opIdx].Trim(), args, variables);
        var rightValue = expr[(opIdx + 2)..].Trim();
        if (rightValue.Length >= 2 && ((rightValue[0] == '\'' && rightValue[^1] == '\'') || (rightValue[0] == '"' && rightValue[^1] == '"')))
            rightValue = rightValue[1..^1];

        // 变量缺失或为 null 时，与任何字符串都不相等（包括空串）
        var equal = leftRaw != null && String.Equals(leftRaw.ToString(), rightValue, StringComparison.OrdinalIgnoreCase);
        return neq ? !equal : equal;
    }

    private static IEnumerable<String> SplitCaseValues(String text)
    {
        if (text.IsNullOrEmpty()) yield break;
        foreach (var part in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var item = part.Trim();
            if (item.Length >= 2 && ((item[0] == '\'' && item[^1] == '\'') || (item[0] == '"' && item[^1] == '"')))
                item = item[1..^1];
            if (item.Length > 0) yield return item;
        }
    }

    private static Object? GetBranchValue(String token, IDictionary<String, Object?>? args, IDictionary<String, Object?>? variables)
    {
        var name = token.Trim();
        if (name.Length == 0) return null;

        if (name[0] == '@') name = name[1..];

        if (args != null && args.TryGetValue(name, out var arg) && arg != null) return arg;
        if (variables != null && variables.TryGetValue(name, out var value) && value != null) return value;

        return null;
    }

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

    /// <summary>把 @name 占位符按“工具参数优先、服务端变量其次”做文本替换</summary>
    /// <param name="sql">SQL语句</param>
    /// <param name="args">模型传入的工具参数</param>
    /// <param name="variables">服务端变量</param>
    /// <returns>替换后的SQL</returns>
    /// <remarks>
    /// 统一占位符：@name 先查工具参数，再查服务端变量；工具参数不得与系统变量同名（由上层校验）。
    /// 值一律按文本插入，单引号翻倍转义，引号由模板自己写，不再经过数据库参数化。
    /// 一次正则回调替换，避免参数值里的 @xxx 被二次替换。
    /// </remarks>
    public static String ApplyParameters(String? sql, IDictionary<String, Object?>? args, IDictionary<String, Object?>? variables = null)
    {
        if (sql.IsNullOrWhiteSpace()) return sql ?? String.Empty;
        if (sql.IndexOf('@') < 0) return sql;

        return _paramRegex.Replace(sql, m =>
        {
            var name = m.Groups[1].Value;
            if (args != null && args.TryGetValue(name, out var arg) && arg != null) return FormatParameterValue(arg);
            if (variables != null && variables.TryGetValue(name, out var variable) && variable != null) return FormatParameterValue(variable);
            return m.Value;
        });
    }

    /// <summary>提取SQL模板里引用的全部 @变量名（模型参数与服务端变量共用），用于数据范围校验</summary>
    /// <param name="sql">SQL语句</param>
    /// <returns>去重后的变量名集合</returns>
    public static HashSet<String> GetVariableNames(String? sql)
    {
        var names = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        if (sql.IsNullOrWhiteSpace()) return names;

        foreach (Match m in _paramRegex.Matches(sql))
        {
            names.Add(m.Groups[1].Value);
        }

        return names;
    }

    /// <summary>把 @name 服务端变量按值做文本替换。兼容旧调用：参数值里只传 variables</summary>
    /// <param name="sql">SQL语句</param>
    /// <param name="variables">变量值</param>
    /// <returns>替换后的SQL</returns>
    /// <remarks>新写法的 SQL 模板已统一用 @name，由 ApplyParameters 统一替换；此方法保留给仅传服务端变量的场景。</remarks>
    public static String ApplyVariables(String? sql, IDictionary<String, Object?>? variables)
    {
        if (sql.IsNullOrWhiteSpace() || variables == null || variables.Count == 0) return sql ?? String.Empty;

        return _paramRegex.Replace(sql, m =>
        {
            if (!variables.TryGetValue(m.Groups[1].Value, out var value) || value == null) return m.Value;

            return FormatParameterValue(value);
        });
    }

    /// <summary>判断可选块内的 @参数 与 @变量 是否都有值（参数优先、服务端变量其次）</summary>
    private static Boolean HasAllValues(String inner, IDictionary<String, Object?>? args, IDictionary<String, Object?>? variables)
    {
        foreach (var name in FindAllParameters(inner))
        {
            if (!HasValue(args, name) && !HasValue(variables, name)) return false;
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
