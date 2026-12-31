using System.Xml;
using NewLife;
using NewLife.AI.Clients;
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
}

/// <summary>表元数据 AI 整理服务。只允许修改表和字段的说明、补充中文名，结构必须保持不变</summary>
/// <param name="modelService">模型服务</param>
/// <param name="log">日志</param>
public class TableMetadataOrganizeService(ModelService modelService, ILog log)
{
    private const String SystemPrompt = """
你是数据库文档整理助手。输入是一张表的 XCode 结构 XML 和当前中文名。
只允许修改 Table 和 Column 的 Description 属性，并在 Table 元素上补充或优化 DisplayName 属性。
DisplayName 是给人和AI快速识别表的简短中文名，建议 2–12 个汉字、最多 50 个字符，不要写句号或整段说明。
禁止修改表名、字段名、数据类型、长度、精度、可空、主键、自增、默认值、索引、映射等任何结构信息。
保留已有的合适中文名；只有输入为空或确实需要优化时才改写 DisplayName。
只输出 XML，不要输出解释，不要使用 Markdown 代码块；在 Table 元素上写入 DisplayName 属性。
""";

    /// <summary>整理单张表的元数据说明</summary>
    /// <param name="xml">原始表结构 XML</param>
    /// <param name="overwriteExisting">是否用 AI 结果覆盖已有非空说明</param>
    /// <param name="modelCode">模型编码，为空时取第一个可用模型</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <param name="displayName">当前中文名。</param>
    /// <returns>整理结果</returns>
    public async Task<TableOrganizeResult> OrganizeAsync(String xml, Boolean overwriteExisting = false, String? modelCode = null, CancellationToken cancellationToken = default, String? displayName = null)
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

        var overwriteHint = overwriteExisting ? "可在有充分依据时优化已有说明和中文名。" : "只补全空缺内容，不要改写已有说明和中文名。";
        var messages = new List<ChatMessage>
        {
            new() { Role = "system", Content = SystemPrompt },
            new() { Role = "user", Content = $"当前中文名：{currentDisplayName ?? "（未设置）"}\n{overwriteHint}\n请整理以下表结构 XML，并在 Table 元素上写入或保留 DisplayName 属性：\n\n" + DAL.Export([original]) },
        };
        var options = new ChatOptions { Temperature = 0.2, EnableThinking = false };

        log.Info("[TableMetadataOrganize] table={0}, overwrite={1}, model={2}", original.TableName, overwriteExisting, config.Code);

        var response = await client.GetResponseAsync(messages, options, cancellationToken).ConfigureAwait(false);
        var text = response?.Text;
        if (text.IsNullOrWhiteSpace()) return new TableOrganizeResult { Error = Localization.Translate("AI returned an empty draft") };

        IDataTable organized;
        String? suggestedDisplayName;
        try
        {
            var xmlText = ExtractXml(text);
            suggestedDisplayName = ParseDisplayName(xmlText);
            organized = ParseSingle(xmlText);
        }
        catch (Exception ex)
        {
            return new TableOrganizeResult { Error = Localization.Translate("AI returned invalid table XML: {0}", ex.Message) };
        }

        var error = ValidateStructure(original, organized);
        if (!error.IsNullOrEmpty()) return new TableOrganizeResult { Error = error };

        var changed = ApplyDescriptions(original, organized, overwriteExisting);
        var resultDisplayName = ApplyDisplayName(currentDisplayName, suggestedDisplayName, overwriteExisting, original.Description);
        var displayNameChanged = !String.Equals(currentDisplayName ?? "", resultDisplayName ?? "", StringComparison.Ordinal);

        return new TableOrganizeResult
        {
            Success = true,
            Xml = DAL.Export([original]),
            ChangedDescriptions = changed,
            DisplayName = resultDisplayName,
            DisplayNameChanged = displayNameChanged,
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

    private static String? ParseDisplayName(String xml)
    {
        var doc = new XmlDocument();
        doc.LoadXml(xml);
        var node = doc.SelectSingleNode("//*[local-name()='Table']");
        if (node?.Attributes == null) return null;

        foreach (XmlAttribute attr in node.Attributes)
        {
            if (attr.Name.EqualIgnoreCase("DisplayName")) return attr.Value;
        }

        return null;
    }
    #endregion
}
