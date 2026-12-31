using System.Xml;
using System.Text.RegularExpressions;
using NewLife;
using NewLife.AI.Clients;
using NewLife.ChatAI.Tools;
using NewLife.Log;
using XCode.DataAccessLayer;
using ChatMessage = NewLife.AI.Models.ChatMessage;
using ChatOptions = NewLife.AI.Models.ChatOptions;

namespace NewLife.ChatAI.Services;

/// <summary>表元数据 AI 整理结果</summary>
public class TableOrganizeResult
{
    /// <summary>是否成功</summary>
    public Boolean Success { get; set; }

    /// <summary>整理后的 XML</summary>
    public String? Xml { get; set; }

    /// <summary>错误信息</summary>
    public String? Error { get; set; }

    /// <summary>变更的说明数量</summary>
    public Int32 ChangedDescriptions { get; set; }

    /// <summary>整理后的中文名。已有名称且未允许覆盖时保持原值</summary>
    public String? DisplayName { get; set; }

    /// <summary>中文名是否发生变化</summary>
    public Boolean DisplayNameChanged { get; set; }

    /// <summary>AI 生成的使用说明</summary>
    public String? UsageGuide { get; set; }

    /// <summary>AI 生成并校验通过的只读 SQL 示例</summary>
    public String? SqlExample { get; set; }
}

/// <summary>表元数据 AI 整理服务。允许修改表和字段说明、补充中文名、使用说明和 SQL 示例，结构必须保持不变</summary>
/// <param name="modelService">模型服务</param>
/// <param name="log">日志</param>
public class TableMetadataOrganizeService(ModelService modelService, ILog log)
{
    private static readonly Regex _rowLimitRegex = new(@"\b(LIMIT|TOP|FETCH|ROWNUM)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private const String SystemPrompt = """
你是数据库文档整理助手。输入是一张表的 XCode 结构 XML、当前中文名、当前数据库类型和整理要求。
只允许修改 Table 和 Column 的 Description 属性，并生成显示名、使用说明和 SQL 示例；结构必须保持不变。
输出必须是一个根元素为 TableOrganizeResult 的 XML，结构如下：
<TableOrganizeResult>
  <DisplayName>简短中文名</DisplayName>
  <UsageGuide><![CDATA[使用说明，可分条]]></UsageGuide>
  <SqlExample><![CDATA[单条只读 SELECT]]></SqlExample>
  <Tables>整理后的 XCode 表结构 XML，只能包含一张 Table</Tables>
</TableOrganizeResult>
要求：
1. DisplayName：给人和AI快速识别表的简短中文名，建议 2–12 个汉字、最多 50 个字符，不写句号。已有合适中文名时保留。
2. UsageGuide：给AI和开发者看的简短使用说明，不超过 1000 个字符；写查询约定、关键字段区别、默认过滤和常见误区，不要重复整段字段清单，不要编造字段含义。
3. SqlExample：查询本表数据的一条只读 SQL，不超过 1000 个字符；必须从 SELECT 开始、只有一条语句、只引用当前表真实存在的字段、不包含写操作或其他表、不包含参数占位符。按当前数据库类型使用常见过滤、排序和行数限制（如 LIMIT 10、TOP 10 或 FETCH FIRST 10 ROWS ONLY），在表有数据时应能返回结果，不要故意查空。
4. 禁止修改表名、字段名、数据类型、长度、精度、可空、主键、自增、默认值、索引、映射等任何结构信息；Description 只用于整理表与字段说明。
5. Tables 中返回完整整理后的表结构。只输出 XML，不要输出解释，不要使用 Markdown 代码块。
""";

    /// <summary>整理单张表的元数据说明</summary>
    /// <param name="xml">原始表结构 XML</param>
    /// <param name="overwriteExisting">是否用 AI 结果覆盖已有非空说明</param>
    /// <param name="modelCode">模型编码，为空时取第一个可用模型</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <param name="displayName">当前中文名</param>
    /// <param name="databaseType">当前数据库类型，用于生成合适的行数限制写法</param>
    /// <param name="connectionExperience">当前连接经验，只作参考，不能改写</param>
    /// <returns>整理结果</returns>
    public async Task<TableOrganizeResult> OrganizeAsync(String xml, Boolean overwriteExisting = false, String? modelCode = null, CancellationToken cancellationToken = default, String? displayName = null, String? databaseType = null, String? connectionExperience = null)
    {
        if (xml.IsNullOrWhiteSpace()) throw new ArgumentNullException(nameof(xml));

        var original = ParseSingle(xml);
        var currentDisplayName = DbTableSchema.NormalizeDisplayName(displayName);

        ModelConfig config;
        try
        {
            config = ResolveModel(modelCode);
        }
        catch (Exception ex)
        {
            return new TableOrganizeResult { Error = ex.Message };
        }

        using var client = modelService.CreateClient(config);
        if (client == null) return new TableOrganizeResult { Error = Localization.Translate("No available model is configured") };

        var overwriteHint = overwriteExisting ? "允许优化已有说明和中文名。" : "只补全空缺说明，不要改写已有说明和中文名。";
        var dbType = databaseType.IsNullOrWhiteSpace() ? "未知" : databaseType.Trim();
        var experience = connectionExperience?.Trim();
        var experienceSection = experience.IsNullOrEmpty()
            ? "当前连接经验：（空）"
            : "当前连接经验（只读参考，表级规则优先，不要改写连接经验）：\n" + experience[..Math.Min(experience.Length, 2000)];
        var messages = new List<ChatMessage>
        {
            new() { Role = "system", Content = SystemPrompt },
            new() { Role = "user", Content = $"当前数据库类型：{dbType}\n当前中文名：{currentDisplayName ?? "（未设置）"}\n{experienceSection}\n{overwriteHint}\n请按约定输出 TableOrganizeResult XML，并重新生成使用说明和 SQL 示例：\n\n" + DAL.Export([original]) },
        };
        var options = new ChatOptions { Temperature = 0.2, EnableThinking = false };

        log.Info("[TableMetadataOrganize] table={0}, overwrite={1}, model={2}", original.TableName, overwriteExisting, config.Code);

        var response = await client.GetResponseAsync(messages, options, cancellationToken).ConfigureAwait(false);
        var text = response?.Text;
        if (text.IsNullOrWhiteSpace()) return new TableOrganizeResult { Error = Localization.Translate("AI returned an empty draft") };

        IDataTable organized;
        TableOrganizeDraft draft;
        try
        {
            draft = ParseDraft(text);
            organized = ParseSingle(draft.TableXml);
        }
        catch (Exception ex)
        {
            return new TableOrganizeResult { Error = Localization.Translate("AI returned invalid table XML: {0}", ex.Message) };
        }

        var error = ValidateStructure(original, organized);
        if (!error.IsNullOrEmpty()) return new TableOrganizeResult { Error = error };

        var usageGuide = draft.UsageGuide?.Trim();
        if (usageGuide.IsNullOrEmpty() || draft.SqlExample.IsNullOrWhiteSpace())
            return new TableOrganizeResult { Error = Localization.Translate("AI returned incomplete metadata: missing usage guide or SQL example") };

        String sqlExample;
        try
        {
            sqlExample = ValidateSqlExample(draft.SqlExample, original.TableName ?? original.Name ?? "");
        }
        catch (Exception ex)
        {
            return new TableOrganizeResult { Error = Localization.Translate("AI returned an invalid SQL example: {0}", ex.Message) };
        }

        var changed = ApplyDescriptions(original, organized, overwriteExisting);
        var resultDisplayName = ApplyDisplayName(currentDisplayName, draft.DisplayName, overwriteExisting, original.Description);
        var displayNameChanged = !String.Equals(currentDisplayName ?? "", resultDisplayName ?? "", StringComparison.Ordinal);

        return new TableOrganizeResult
        {
            Success = true,
            Xml = DAL.Export([original]),
            ChangedDescriptions = changed,
            DisplayName = resultDisplayName,
            DisplayNameChanged = displayNameChanged,
            UsageGuide = usageGuide,
            SqlExample = sqlExample,
        };
    }

    /// <summary>校验整理后的结构与原结构一致，只允许 Description 变化</summary>
    /// <param name="original">原结构</param>
    /// <param name="organized">整理后结构</param>
    /// <returns>错误信息，结构一致时返回null</returns>
    public static String? ValidateStructure(IDataTable original, IDataTable organized)
    {
        if (!original.Name.EqualIgnoreCase(organized.Name))
            return Localization.Translate("AI changed the entity name from [{0}] to [{1}]", original.Name, organized.Name);

        var originalName = original.TableName ?? original.Name;
        var organizedName = organized.TableName ?? organized.Name;
        if (!originalName.EqualIgnoreCase(organizedName))
            return Localization.Translate("AI changed the table name from [{0}] to [{1}]", originalName, organizedName);

        if (original.Columns.Count != organized.Columns.Count)
            return Localization.Translate("AI changed the column count from {0} to {1}", original.Columns.Count, organized.Columns.Count);

        var map = organized.Columns.ToDictionary(e => e.Name, StringComparer.OrdinalIgnoreCase);
        foreach (var column in original.Columns)
        {
            if (!map.TryGetValue(column.Name, out var other))
                return Localization.Translate("AI removed or renamed column [{0}]", column.Name);

            if (column.DataType != other.DataType)
                return Localization.Translate("AI changed the data type of column [{0}]", column.Name);
            if (column.Length != other.Length || column.Precision != other.Precision || column.Scale != other.Scale)
                return Localization.Translate("AI changed the length or precision of column [{0}]", column.Name);
            if (column.Nullable != other.Nullable || column.PrimaryKey != other.PrimaryKey || column.Identity != other.Identity)
                return Localization.Translate("AI changed the key or nullability of column [{0}]", column.Name);
            if (!column.DefaultValue.EqualIgnoreCase(other.DefaultValue))
                return Localization.Translate("AI changed the default value of column [{0}]", column.Name);
            if (!column.ItemType.EqualIgnoreCase(other.ItemType) || !column.Map.EqualIgnoreCase(other.Map))
                return Localization.Translate("AI changed the mapping of column [{0}]", column.Name);
        }

        if (original.Indexes.Count != organized.Indexes.Count)
            return Localization.Translate("AI changed the index count");

        var originalIndexes = original.Indexes.Select(e => $"{String.Join(",", e.Columns.OrderBy(c => c, StringComparer.OrdinalIgnoreCase))}|{e.Unique}").OrderBy(e => e).ToArray();
        var organizedIndexes = organized.Indexes.Select(e => $"{String.Join(",", e.Columns.OrderBy(c => c, StringComparer.OrdinalIgnoreCase))}|{e.Unique}").OrderBy(e => e).ToArray();
        if (!originalIndexes.SequenceEqual(organizedIndexes))
            return Localization.Translate("AI changed the indexes");

        return null;
    }

    /// <summary>把整理后的说明合并回原结构</summary>
    /// <param name="original">原结构</param>
    /// <param name="organized">整理后结构</param>
    /// <param name="overwriteExisting">是否覆盖已有非空说明</param>
    /// <returns>变更数量</returns>
    public static Int32 ApplyDescriptions(IDataTable original, IDataTable organized, Boolean overwriteExisting)
    {
        var changed = 0;

        if (!organized.Description.IsNullOrEmpty() && (overwriteExisting || original.Description.IsNullOrEmpty()) && !organized.Description.EqualIgnoreCase(original.Description))
        {
            original.Description = organized.Description;
            changed++;
        }

        var map = organized.Columns.ToDictionary(e => e.Name, StringComparer.OrdinalIgnoreCase);
        foreach (var column in original.Columns)
        {
            if (!map.TryGetValue(column.Name, out var other)) continue;
            if (other.Description.IsNullOrEmpty()) continue;
            if (!overwriteExisting && !column.Description.IsNullOrEmpty()) continue;
            if (other.Description.EqualIgnoreCase(column.Description)) continue;

            column.Description = other.Description;
            changed++;
        }

        return changed;
    }

    /// <summary>合并中文名。已有中文名默认保留；输入为空时用 AI 建议，仍为空则取表说明首句</summary>
    /// <param name="current">当前中文名</param>
    /// <param name="suggested">AI 建议的中文名</param>
    /// <param name="overwriteExisting">是否允许覆盖已有中文名</param>
    /// <param name="description">整理后的表说明，用于兜底提取</param>
    /// <returns>合并后的中文名</returns>
    public static String? ApplyDisplayName(String? current, String? suggested, Boolean overwriteExisting, String? description = null)
    {
        var oldName = DbTableSchema.NormalizeDisplayName(current);
        var newName = DbTableSchema.NormalizeDisplayName(suggested);

        if (!oldName.IsNullOrEmpty() && !overwriteExisting) return oldName;
        if (!newName.IsNullOrEmpty()) return newName;
        if (!oldName.IsNullOrEmpty()) return oldName;

        return DbTableSchema.ExtractDisplayName(description);
    }

    /// <summary>校验 AI 生成的 SQL 示例：单条只读 SELECT、只查当前表、带行数限制且没有参数占位符</summary>
    /// <param name="sql">AI 返回的 SQL</param>
    /// <param name="tableName">目标表名</param>
    /// <returns>规范化后的 SQL</returns>
    internal static String ValidateSqlExample(String? sql, String tableName)
    {
        if (sql.IsNullOrWhiteSpace()) throw new InvalidOperationException(Localization.Translate("SQL example must be a single SELECT query"));

        var text = sql.Trim();
        SqlGuard.EnsureReadOnly(text);
        if (!SqlGuard.GetOperation(text).EqualIgnoreCase("SELECT"))
            throw new InvalidOperationException(Localization.Translate("SQL example must be a single SELECT query"));

        var targetName = tableName;
        var tables = SqlGuard.ExtractTableNames(text);
        if (targetName.IsNullOrEmpty() || tables.Count != 1 || !tables.Contains(targetName))
            throw new InvalidOperationException(Localization.Translate("SQL example must query only table [{0}]", targetName));

        if (text.Contains('?') || SqlGuard.FindParameters(text).Count > 0)
            throw new InvalidOperationException(Localization.Translate("SQL example cannot contain parameters or placeholders"));

        if (!_rowLimitRegex.IsMatch(text))
            throw new InvalidOperationException(Localization.Translate("SQL example must include a row limit, such as LIMIT 10 or TOP 10"));

        return text;
    }

    #region 辅助
    private ModelConfig ResolveModel(String? modelCode)
    {
        if (!modelCode.IsNullOrEmpty() && modelService.ResolveModelByCode(modelCode) is { } specified) return specified;

        var config = modelService.ResolveModelOrDefault(0);
        if (config == null) throw new InvalidOperationException(Localization.Translate("No available model is configured"));

        return config;
    }

    private static IDataTable ParseSingle(String xml)
    {
        var tables = DbTableSchema.ParseXml(xml);
        if (tables.Count != 1) throw new InvalidOperationException(Localization.Translate("Table structure XML must contain exactly one table"));

        return tables[0];
    }

    private static String ExtractXml(String text)
    {
        var body = text.Trim();
        if (body.StartsWith("```"))
        {
            var idx = body.IndexOf('\n');
            if (idx > 0) body = body[(idx + 1)..];
            var end = body.LastIndexOf("```", StringComparison.Ordinal);
            if (end > 0) body = body[..end];
        }

        var start = body.IndexOf('<');
        var last = body.LastIndexOf('>');
        if (start < 0 || last <= start) throw new InvalidOperationException(Localization.Translate("AI draft is not valid XML"));

        return body[start..(last + 1)];
    }

    internal static TableOrganizeDraft ParseDraft(String text)
    {
        var xml = ExtractXml(text);
        var doc = new XmlDocument();
        doc.LoadXml(xml);

        var tableNode = doc.SelectSingleNode("//*[local-name()='Table']");
        if (tableNode == null) throw new InvalidOperationException(Localization.Translate("AI draft is not valid XML"));

        var tablesNode = doc.SelectSingleNode("//*[local-name()='Tables']");
        var tableXml = tablesNode?.OuterXml ?? "<Tables>" + tableNode.OuterXml + "</Tables>";
        var displayName = GetElementValue(doc, "DisplayName");
        if (displayName.IsNullOrEmpty() && tableNode.Attributes != null)
        {
            foreach (XmlAttribute attr in tableNode.Attributes)
            {
                if (attr.Name.EqualIgnoreCase("DisplayName"))
                {
                    displayName = attr.Value;
                    break;
                }
            }
        }

        return new TableOrganizeDraft
        {
            DisplayName = displayName,
            UsageGuide = GetElementValue(doc, "UsageGuide"),
            SqlExample = GetElementValue(doc, "SqlExample"),
            TableXml = tableXml,
        };
    }

    private static String? GetElementValue(XmlDocument doc, String name)
    {
        var node = doc.SelectSingleNode($"//*[local-name()='{name}']");
        var value = node?.InnerText?.Trim();
        return value.IsNullOrEmpty() ? null : value;
    }
    #endregion
}

/// <summary>AI 整理返回的文档草稿</summary>
internal sealed class TableOrganizeDraft
{
    /// <summary>中文名</summary>
    public String? DisplayName { get; set; }

    /// <summary>使用说明</summary>
    public String? UsageGuide { get; set; }

    /// <summary>SQL 示例</summary>
    public String? SqlExample { get; set; }

    /// <summary>整理后的表结构 XML</summary>
    public String TableXml { get; set; } = "";
}
