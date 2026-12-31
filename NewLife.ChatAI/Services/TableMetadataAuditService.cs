using System.Globalization;
using NewLife;
using NewLife.Log;
using XCode;
using XCode.DataAccessLayer;
using XCode.Membership;

namespace NewLife.ChatAI.Services;

/// <summary>表元数据审计。把字段级变化写入 Membership.Log，只记录可读摘要，不保存版本或完整旧内容</summary>
public static class TableMetadataAuditService
{
    private const Int32 MaxRemarkLength = 2000;
    private const Int32 TextPreviewLength = 120;

    private static readonly (String Name, String Label)[] _fields =
    [
        (nameof(DbTableSchema.ConfigId), "连接器"),
        (nameof(DbTableSchema.TableName), "表名"),
        (nameof(DbTableSchema.DisplayName), "中文名"),
        (nameof(DbTableSchema.Description), "表说明"),
        (nameof(DbTableSchema.UsageGuide), "使用说明"),
        (nameof(DbTableSchema.SqlExample), "SQL示例"),
        (nameof(DbTableSchema.IsLocked), "AI锁定"),
        (nameof(DbTableSchema.Xml), "表结构"),
        (nameof(DbTableSchema.RoleIds), "角色组"),
        (nameof(DbTableSchema.WhiteColumns), "字段白名单"),
        (nameof(DbTableSchema.BlackColumns), "字段黑名单"),
        (nameof(DbTableSchema.MaxRows), "行数上限"),
        (nameof(DbTableSchema.Timeout), "超时秒数"),
        (nameof(DbTableSchema.Enable), "启用"),
        (nameof(DbTableSchema.Sort), "排序"),
    ];

    /// <summary>抓取全部业务字段的当前值，作为后续比较的旧值</summary>
    /// <param name="entity">表元数据</param>
    /// <returns>字段名到旧值的字典</returns>
    public static IDictionary<String, Object?> Snapshot(DbTableSchema entity)
    {
        if (entity == null) throw new ArgumentNullException(nameof(entity));

        return new Dictionary<String, Object?>(StringComparer.OrdinalIgnoreCase)
        {
            [nameof(DbTableSchema.ConfigId)] = entity.ConfigId,
            [nameof(DbTableSchema.TableName)] = entity.TableName,
            [nameof(DbTableSchema.DisplayName)] = entity.DisplayName,
            [nameof(DbTableSchema.Description)] = entity.Description,
            [nameof(DbTableSchema.UsageGuide)] = entity.UsageGuide,
            [nameof(DbTableSchema.SqlExample)] = entity.SqlExample,
            [nameof(DbTableSchema.IsLocked)] = entity.IsLocked,
            [nameof(DbTableSchema.Xml)] = entity.Xml,
            [nameof(DbTableSchema.RoleIds)] = entity.RoleIds,
            [nameof(DbTableSchema.WhiteColumns)] = entity.WhiteColumns,
            [nameof(DbTableSchema.BlackColumns)] = entity.BlackColumns,
            [nameof(DbTableSchema.MaxRows)] = entity.MaxRows,
            [nameof(DbTableSchema.Timeout)] = entity.Timeout,
            [nameof(DbTableSchema.Enable)] = entity.Enable,
            [nameof(DbTableSchema.Sort)] = entity.Sort,
        };
    }

    /// <summary>读取实体脏数据里记录的旧值。适用于先经过表单绑定、再由控制器保存的修改</summary>
    /// <param name="entity">已加载并被修改的实体</param>
    /// <returns>脏字段的旧值字典</returns>
    public static IDictionary<String, Object?> CaptureChanges(DbTableSchema entity)
    {
        if (entity == null) throw new ArgumentNullException(nameof(entity));

        var dirty = ((IEntity)entity).Dirtys.GetDictionary();
        var values = new Dictionary<String, Object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, _) in _fields)
        {
            if (dirty.TryGetValue(name, out var value)) values[name] = value;
        }

        return values;
    }

    /// <summary>构造字段级变更摘要。只输出实际变化的业务字段，无变化时返回空字符串</summary>
    /// <param name="entity">修改后的实体</param>
    /// <param name="oldValues">修改前抓取的旧值；可以只包含脏字段</param>
    /// <returns>用分号分隔的变更摘要</returns>
    public static String BuildChangeSummary(DbTableSchema entity, IDictionary<String, Object?>? oldValues)
    {
        if (entity == null) throw new ArgumentNullException(nameof(entity));
        if (oldValues == null || oldValues.Count == 0) return "";

        var parts = new List<String>();
        foreach (var (name, label) in _fields)
        {
            if (!oldValues.TryGetValue(name, out var oldValue)) continue;
            var newValue = GetFieldValue(entity, name);
            if (name == nameof(DbTableSchema.Xml))
            {
                if (String.Equals(oldValue as String ?? "", newValue as String ?? "", StringComparison.Ordinal)) continue;

                var xmlSummary = DescribeXmlChange(oldValue as String, newValue as String);
                if (!xmlSummary.IsNullOrEmpty()) parts.Add($"表结构：{xmlSummary}");
                continue;
            }

            if (ValueEquals(oldValue, newValue)) continue;
            parts.Add($"{label}：{FormatFieldValue(name, oldValue)} → {FormatFieldValue(name, newValue)}");
        }

        return String.Join("；", parts);
    }

    /// <summary>记录新增元数据</summary>
    /// <param name="entity">新增后的实体</param>
    /// <param name="action">操作名</param>
    /// <param name="note">附加说明</param>
    public static void WriteInsert(DbTableSchema entity, String action = "新增", String? note = null)
    {
        if (entity == null || entity.Id <= 0) return;

        var values = Snapshot(entity);
        var summary = BuildRecordSummary(values, false);
        if (summary.IsNullOrEmpty()) summary = "新增表元数据";
        var detail = $"{BuildHeader(entity.ConfigId, entity.TableName)}：{BuildNote(note)}{summary}";
        WriteAudit(action, detail, entity.Id);
    }

    /// <summary>记录实际发生字段变化的修改；没有业务字段变化时不写日志</summary>
    /// <param name="entity">修改后的实体</param>
    /// <param name="action">操作名</param>
    /// <param name="oldValues">修改前抓取的旧值；可以只包含脏字段</param>
    /// <param name="note">附加说明</param>
    /// <returns>是否记录了审计日志</returns>
    public static Boolean WriteUpdate(DbTableSchema entity, String action, IDictionary<String, Object?>? oldValues, String? note = null)
    {
        if (entity == null || entity.Id <= 0) return false;

        var summary = BuildChangeSummary(entity, oldValues);
        if (summary.IsNullOrEmpty()) return false;

        var detail = $"{BuildHeader(entity.ConfigId, entity.TableName)}：{BuildNote(note)}{summary}";
        WriteAudit(action, detail, entity.Id);
        return true;
    }

    /// <summary>记录删除元数据</summary>
    /// <param name="entity">被删除的实体；字段值可能已清空，仅用于兜底</param>
    /// <param name="action">操作名</param>
    /// <param name="oldValues">删除前的字段快照</param>
    /// <param name="note">附加说明</param>
    /// <param name="linkId">关联的表元数据编号；为空时取实体编号</param>
    public static void WriteDelete(DbTableSchema entity, String action = "删除", IDictionary<String, Object?>? oldValues = null, String? note = null, Int64? linkId = null)
    {
        if (entity == null) return;

        var id = linkId ?? entity.Id;
        if (id <= 0) return;

        var values = oldValues ?? Snapshot(entity);
        var configId = Utility.ToInt(GetValue(values, nameof(DbTableSchema.ConfigId)));
        var tableName = GetValue(values, nameof(DbTableSchema.TableName))?.ToString();
        var summary = BuildRecordSummary(values, true);
        var detail = $"{BuildHeader(configId, tableName)}：已删除{BuildNote(note, false)}{(summary.IsNullOrEmpty() ? "" : "；" + summary)}";
        WriteAudit(action, detail, id);
    }

    /// <summary>写入一条 Membership.Log 审计记录</summary>
    /// <param name="action">操作名</param>
    /// <param name="detail">变更摘要</param>
    /// <param name="linkId">关联的表元数据编号</param>
    /// <param name="success">是否成功</param>
    public static void WriteAudit(String action, String detail, Int64 linkId = 0, Boolean success = true)
    {
        try
        {
            var provider = LogProvider.Provider;
            if (provider == null || !provider.Enable) return;

            var category = Localization.Translate(DbTableSchema.Meta.Table.DataTable.DisplayName);
            var entity = provider.CreateLog(category, action, success, FitRemark(detail));
            entity.LinkId = linkId;
            entity.Insert();
        }
        catch (Exception ex)
        {
            XTrace.WriteLine("[DbTableSchema] write audit log failed: {0}", ex.Message);
        }
    }

    private static Object? GetFieldValue(DbTableSchema entity, String name) => name switch
    {
        nameof(DbTableSchema.ConfigId) => entity.ConfigId,
        nameof(DbTableSchema.TableName) => entity.TableName,
        nameof(DbTableSchema.DisplayName) => entity.DisplayName,
        nameof(DbTableSchema.Description) => entity.Description,
        nameof(DbTableSchema.UsageGuide) => entity.UsageGuide,
        nameof(DbTableSchema.SqlExample) => entity.SqlExample,
        nameof(DbTableSchema.IsLocked) => entity.IsLocked,
        nameof(DbTableSchema.Xml) => entity.Xml,
        nameof(DbTableSchema.RoleIds) => entity.RoleIds,
        nameof(DbTableSchema.WhiteColumns) => entity.WhiteColumns,
        nameof(DbTableSchema.BlackColumns) => entity.BlackColumns,
        nameof(DbTableSchema.MaxRows) => entity.MaxRows,
        nameof(DbTableSchema.Timeout) => entity.Timeout,
        nameof(DbTableSchema.Enable) => entity.Enable,
        nameof(DbTableSchema.Sort) => entity.Sort,
        _ => null,
    };

    private static Object? GetValue(IDictionary<String, Object?> values, String name)
        => values.TryGetValue(name, out var value) ? value : null;

    private static Boolean ValueEquals(Object? left, Object? right)
    {
        if (left == null) return right == null || right is String { Length: 0 };
        if (right == null) return left is String { Length: 0 };
        if (left is String a && right is String b) return String.Equals(a, b, StringComparison.Ordinal);
        if (left is IComparable && right is IComparable && left.GetType() == right.GetType())
            return left.Equals(right);

        return String.Equals(left.ToString(), right.ToString(), StringComparison.Ordinal);
    }

    private static String FormatFieldValue(String name, Object? value)
    {
        switch (name)
        {
            case nameof(DbTableSchema.ConfigId):
                return FormatConfig(Utility.ToInt(value));
            case nameof(DbTableSchema.Enable):
            case nameof(DbTableSchema.IsLocked):
                return Utility.ToBoolean(value) ? "是" : "否";
            case nameof(DbTableSchema.MaxRows):
            case nameof(DbTableSchema.Timeout):
            case nameof(DbTableSchema.Sort):
                return Utility.ToInt(value).ToString(CultureInfo.InvariantCulture);
            default:
                return QuotePreview(value?.ToString());
        }
    }

    private static String FormatConfig(Int32 configId)
    {
        if (configId <= 0) return "（未设置）";

        var connName = DbAccessConfig.FindById(configId)?.ConnName;
        return connName.IsNullOrEmpty() ? $"#{configId}" : $"#{configId} {connName}";
    }

    private static String QuotePreview(String? value, Int32 maxLength = TextPreviewLength)
    {
        if (value.IsNullOrWhiteSpace()) return "（空）";

        var text = value.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ').Trim();
        while (text.Contains("  ")) text = text.Replace("  ", " ");
        if (text.Length > maxLength) text = text[..maxLength] + $"…（{value.Length} 字）";

        return $"“{text}”";
    }

    private static String BuildHeader(Int32 configId, String? tableName)
        => $"表 {(tableName.IsNullOrWhiteSpace() ? "（未命名）" : tableName)}（连接 {FormatConfig(configId)}）";

    private static String BuildNote(String? note, Boolean appendSeparator = true)
    {
        if (note.IsNullOrWhiteSpace()) return "";

        return appendSeparator ? note.Trim() + "；" : "（" + note.Trim() + "）";
    }

    private static String BuildRecordSummary(IDictionary<String, Object?> values, Boolean includeDetails)
    {
        var parts = new List<String>();
        var table = ParseTable(GetValue(values, nameof(DbTableSchema.Xml)) as String);
        if (table != null) parts.Add($"字段 {table.Columns.Count} 个、索引 {table.Indexes.Count} 个");

        var displayName = GetValue(values, nameof(DbTableSchema.DisplayName)) as String;
        if (!displayName.IsNullOrWhiteSpace()) parts.Add($"中文名{QuotePreview(displayName, 60)}");

        var description = GetValue(values, nameof(DbTableSchema.Description)) as String;
        if (includeDetails && !description.IsNullOrWhiteSpace()) parts.Add($"说明{QuotePreview(description, 80)}");

        var guide = GetValue(values, nameof(DbTableSchema.UsageGuide)) as String;
        if (!guide.IsNullOrWhiteSpace()) parts.Add($"使用说明{QuotePreview(guide, 80)}");

        var sql = GetValue(values, nameof(DbTableSchema.SqlExample)) as String;
        if (!sql.IsNullOrWhiteSpace()) parts.Add($"SQL示例{QuotePreview(sql, 80)}");

        if (Utility.ToBoolean(GetValue(values, nameof(DbTableSchema.IsLocked)))) parts.Add("AI锁定");

        return String.Join("；", parts);
    }

    private static IDataTable? ParseTable(String? xml)
    {
        if (xml.IsNullOrWhiteSpace()) return null;

        try
        {
            var tables = DbTableSchema.ParseXml(xml);
            return tables.Count == 1 ? tables[0] : null;
        }
        catch
        {
            return null;
        }
    }

    private static String? DescribeXmlChange(String? oldXml, String? newXml)
    {
        if (String.Equals(oldXml ?? "", newXml ?? "", StringComparison.Ordinal)) return null;

        var oldTable = ParseTable(oldXml);
        var newTable = ParseTable(newXml);
        if (oldTable == null && newTable == null) return "内容已更新（无法解析）";
        if (oldTable == null) return $"已更新（字段 {newTable!.Columns.Count} 个、索引 {newTable.Indexes.Count} 个）";
        if (newTable == null) return "已清空";

        var oldColumns = oldTable.Columns.ToDictionary(e => e.Name, StringComparer.OrdinalIgnoreCase);
        var newColumns = newTable.Columns.ToDictionary(e => e.Name, StringComparer.OrdinalIgnoreCase);
        var addedColumns = newColumns.Keys.Where(e => !oldColumns.ContainsKey(e)).ToList();
        var removedColumns = oldColumns.Keys.Where(e => !newColumns.ContainsKey(e)).ToList();
        var changedColumns = newColumns.Keys
            .Where(e => oldColumns.TryGetValue(e, out var oldColumn) && !ColumnSignature(oldColumn).EqualIgnoreCase(ColumnSignature(newColumns[e])))
            .ToList();

        var oldIndexes = BuildIndexMap(oldTable.Indexes);
        var newIndexes = BuildIndexMap(newTable.Indexes);
        var addedIndexes = newIndexes.Keys.Where(e => !oldIndexes.ContainsKey(e)).ToList();
        var removedIndexes = oldIndexes.Keys.Where(e => !newIndexes.ContainsKey(e)).ToList();
        var changedIndexes = newIndexes.Keys
            .Where(e => oldIndexes.TryGetValue(e, out var oldIndex) && !IndexSignature(oldIndex).EqualIgnoreCase(IndexSignature(newIndexes[e])))
            .ToList();

        var parts = new List<String>();
        var columnDetails = new List<String>();
        if (addedColumns.Count > 0) columnDetails.Add("新增 " + JoinLimited(addedColumns));
        if (removedColumns.Count > 0) columnDetails.Add("删除 " + JoinLimited(removedColumns));
        if (changedColumns.Count > 0) columnDetails.Add("调整 " + JoinLimited(changedColumns));
        parts.Add($"字段 {oldTable.Columns.Count}→{newTable.Columns.Count}" + (columnDetails.Count > 0 ? "（" + String.Join("，", columnDetails) + "）" : ""));

        var indexDetails = new List<String>();
        if (addedIndexes.Count > 0) indexDetails.Add("新增 " + JoinLimited(addedIndexes));
        if (removedIndexes.Count > 0) indexDetails.Add("删除 " + JoinLimited(removedIndexes));
        if (changedIndexes.Count > 0) indexDetails.Add("调整 " + JoinLimited(changedIndexes));
        if (indexDetails.Count > 0 || oldTable.Indexes.Count != newTable.Indexes.Count)
            parts.Add($"索引 {oldTable.Indexes.Count}→{newTable.Indexes.Count}" + (indexDetails.Count > 0 ? "（" + String.Join("，", indexDetails) + "）" : ""));

        return columnDetails.Count == 0 && indexDetails.Count == 0 && oldTable.Columns.Count == newTable.Columns.Count && oldTable.Indexes.Count == newTable.Indexes.Count
            ? null
            : String.Join("；", parts);
    }

    private static Dictionary<String, IDataIndex> BuildIndexMap(IList<IDataIndex> indexes)
    {
        var map = new Dictionary<String, IDataIndex>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < indexes.Count; i++)
        {
            var index = indexes[i];
            var key = index.Name.IsNullOrEmpty() ? $"({String.Join(",", index.Columns ?? [])})" : index.Name!;
            if (map.ContainsKey(key)) key += $"#{i}";
            map[key] = index;
        }

        return map;
    }

    private static String ColumnSignature(IDataColumn column)
        => $"{column.Name}|{column.DataType?.FullName}|{column.Length}|{column.Precision}|{column.Scale}|{column.Nullable}|{column.Identity}|{column.PrimaryKey}|{column.Master}|{column.Description}|{column.DefaultValue}|{column.DataScale}|{column.RawType}|{column.ItemType}|{column.ShowIn}|{column.Map}";

    private static String IndexSignature(IDataIndex index)
        => $"{index.Name}|{index.Unique}|{index.PrimaryKey}|{String.Join(",", index.Columns ?? [])}";

    private static String JoinLimited(IList<String> names, Int32 max = 6)
    {
        var text = String.Join("、", names.Take(max));
        return names.Count > max ? $"{text} 等 {names.Count} 项" : text;
    }

    private static String FitRemark(String? detail)
    {
        var text = detail?.Trim() ?? "";
        return text.Length > MaxRemarkLength ? text[..(MaxRemarkLength - 1)] + "…" : text;
    }
}
