using System.Globalization;
using NewLife;
using NewLife.Log;
using XCode;
using XCode.Membership;

namespace NewLife.ChatAI.Services;

/// <summary>数据库连接审计。把连接配置与经验的变化写入 Membership.Log，只记录字段级摘要，不记录连接字符串</summary>
public static class ConnectionMetadataAuditService
{
    private const Int32 MaxRemarkLength = 2000;
    private const Int32 TextPreviewLength = 100;

    private static readonly (String Name, String Label)[] _fields =
    [
        (nameof(DbAccessConfig.ConnName), "连接名"),
        (nameof(DbAccessConfig.DbType), "数据库类型"),
        (nameof(DbAccessConfig.WhiteTables), "表白名单"),
        (nameof(DbAccessConfig.BlackTables), "表黑名单"),
        (nameof(DbAccessConfig.RoleIds), "角色组"),
        (nameof(DbAccessConfig.OpenMode), "开放级别"),
        (nameof(DbAccessConfig.Enable), "启用"),
        (nameof(DbAccessConfig.EnableLearning), "自动学习"),
        (nameof(DbAccessConfig.Experience), "连接经验"),
        (nameof(DbAccessConfig.Sort), "排序"),
        (nameof(DbAccessConfig.Remark), "备注"),
    ];

    /// <summary>抓取可审计字段的当前值</summary>
    /// <param name="entity">数据库连接</param>
    /// <returns>字段名到旧值的字典</returns>
    public static IDictionary<String, Object?> Snapshot(DbAccessConfig entity)
    {
        if (entity == null) throw new ArgumentNullException(nameof(entity));

        return new Dictionary<String, Object?>(StringComparer.OrdinalIgnoreCase)
        {
            [nameof(DbAccessConfig.ConnName)] = entity.ConnName,
            [nameof(DbAccessConfig.DbType)] = entity.DbType,
            [nameof(DbAccessConfig.WhiteTables)] = entity.WhiteTables,
            [nameof(DbAccessConfig.BlackTables)] = entity.BlackTables,
            [nameof(DbAccessConfig.RoleIds)] = entity.RoleIds,
            [nameof(DbAccessConfig.OpenMode)] = (Int32)entity.OpenMode,
            [nameof(DbAccessConfig.Enable)] = entity.Enable,
            [nameof(DbAccessConfig.EnableLearning)] = entity.EnableLearning,
            [nameof(DbAccessConfig.Experience)] = entity.Experience,
            [nameof(DbAccessConfig.Sort)] = entity.Sort,
            [nameof(DbAccessConfig.Remark)] = entity.Remark,
        };
    }

    /// <summary>读取实体脏数据里记录的旧值</summary>
    /// <param name="entity">已加载并被修改的连接</param>
    /// <returns>脏字段的旧值字典</returns>
    public static IDictionary<String, Object?> CaptureChanges(DbAccessConfig entity)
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

    /// <summary>构造字段级变更摘要，不输出连接字符串</summary>
    /// <param name="entity">修改后的连接</param>
    /// <param name="oldValues">修改前的旧值</param>
    /// <returns>用分号分隔的变更摘要；无变化时返回空字符串</returns>
    public static String BuildChangeSummary(DbAccessConfig entity, IDictionary<String, Object?>? oldValues)
    {
        if (entity == null) throw new ArgumentNullException(nameof(entity));
        if (oldValues == null || oldValues.Count == 0) return "";

        var parts = new List<String>();
        foreach (var (name, label) in _fields)
        {
            if (!oldValues.TryGetValue(name, out var oldValue)) continue;
            var newValue = GetFieldValue(entity, name);
            if (ValueEquals(oldValue, newValue)) continue;
            parts.Add($"{label}：{FormatFieldValue(name, oldValue)} → {FormatFieldValue(name, newValue)}");
        }

        return String.Join("；", parts);
    }

    /// <summary>记录新增连接</summary>
    /// <param name="entity">新增后的连接</param>
    /// <param name="action">操作名</param>
    /// <param name="note">附加说明</param>
    public static void WriteInsert(DbAccessConfig entity, String action = "新增", String? note = null)
    {
        if (entity == null || entity.Id <= 0) return;

        var values = Snapshot(entity);
        var parts = new List<String>();
        if (!entity.DbType.IsNullOrWhiteSpace()) parts.Add($"数据库类型 {entity.DbType}");
        parts.Add(entity.Enable ? "启用" : "停用");
        if (entity.EnableLearning) parts.Add("开启自动学习");
        if (!entity.Experience.IsNullOrWhiteSpace()) parts.Add($"连接经验{QuotePreview(entity.Experience, 80)}");
        var detail = $"{BuildHeader(entity)}：{BuildNote(note)}{String.Join("；", parts)}";
        WriteAudit(action, detail, entity.Id);
    }

    /// <summary>记录实际发生字段变化的修改；没有变化时不写日志</summary>
    /// <param name="entity">修改后的连接</param>
    /// <param name="action">操作名</param>
    /// <param name="oldValues">修改前的旧值</param>
    /// <param name="note">附加说明</param>
    /// <returns>是否记录了审计日志</returns>
    public static Boolean WriteUpdate(DbAccessConfig entity, String action, IDictionary<String, Object?>? oldValues, String? note = null)
    {
        if (entity == null || entity.Id <= 0) return false;

        var summary = BuildChangeSummary(entity, oldValues);
        if (summary.IsNullOrEmpty()) return false;

        WriteAudit(action, $"{BuildHeader(entity)}：{BuildNote(note)}{summary}", entity.Id);
        return true;
    }

    /// <summary>记录删除连接</summary>
    /// <param name="entity">删除前的连接</param>
    /// <param name="action">操作名</param>
    /// <param name="oldValues">删除前的字段快照</param>
    public static void WriteDelete(DbAccessConfig entity, String action = "删除", IDictionary<String, Object?>? oldValues = null)
    {
        if (entity == null) return;

        var id = entity.Id;
        if (id <= 0) return;

        var values = oldValues ?? Snapshot(entity);
        var connName = GetValue(values, nameof(DbAccessConfig.ConnName))?.ToString() ?? entity.ConnName;
        var parts = new List<String>();
        var dbType = GetValue(values, nameof(DbAccessConfig.DbType))?.ToString();
        if (!dbType.IsNullOrWhiteSpace()) parts.Add($"数据库类型 {dbType}");
        if (Utility.ToBoolean(GetValue(values, nameof(DbAccessConfig.Enable)))) parts.Add("启用");
        if (Utility.ToBoolean(GetValue(values, nameof(DbAccessConfig.EnableLearning)))) parts.Add("开启自动学习");
        var experience = GetValue(values, nameof(DbAccessConfig.Experience)) as String;
        if (!experience.IsNullOrWhiteSpace()) parts.Add($"连接经验{QuotePreview(experience, 80)}");
        var detail = $"连接 {(connName.IsNullOrWhiteSpace() ? "（未命名）" : connName)}（#{id}）：已删除{(parts.Count > 0 ? "；" + String.Join("；", parts) : "")}";
        WriteAudit(action, detail, id);
    }

    /// <summary>写入一条 Membership.Log 审计记录</summary>
    /// <param name="action">操作名</param>
    /// <param name="detail">变更摘要</param>
    /// <param name="linkId">关联的连接编号</param>
    /// <param name="success">是否成功</param>
    public static void WriteAudit(String action, String detail, Int64 linkId = 0, Boolean success = true)
    {
        try
        {
            var provider = LogProvider.Provider;
            if (provider == null || !provider.Enable) return;

            var category = Localization.Translate(DbAccessConfig.Meta.Table.DataTable.DisplayName);
            var entity = provider.CreateLog(category, action, success, FitRemark(detail));
            entity.LinkId = linkId;
            entity.Insert();
        }
        catch (Exception ex)
        {
            XTrace.WriteLine("[DbAccessConfig] write audit log failed: {0}", ex.Message);
        }
    }

    private static Object? GetFieldValue(DbAccessConfig entity, String name) => name switch
    {
        nameof(DbAccessConfig.ConnName) => entity.ConnName,
        nameof(DbAccessConfig.DbType) => entity.DbType,
        nameof(DbAccessConfig.WhiteTables) => entity.WhiteTables,
        nameof(DbAccessConfig.BlackTables) => entity.BlackTables,
        nameof(DbAccessConfig.RoleIds) => entity.RoleIds,
        nameof(DbAccessConfig.OpenMode) => (Int32)entity.OpenMode,
        nameof(DbAccessConfig.Enable) => entity.Enable,
        nameof(DbAccessConfig.EnableLearning) => entity.EnableLearning,
        nameof(DbAccessConfig.Experience) => entity.Experience,
        nameof(DbAccessConfig.Sort) => entity.Sort,
        nameof(DbAccessConfig.Remark) => entity.Remark,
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
            case nameof(DbAccessConfig.OpenMode):
                return (DbOpenModes)Utility.ToInt(value) switch
                {
                    DbOpenModes.Closed => "关闭",
                    DbOpenModes.MetadataOnly => "仅整理元数据",
                    DbOpenModes.OpenAll => "全部表",
                    _ => Utility.ToInt(value).ToString(CultureInfo.InvariantCulture),
                };
            case nameof(DbAccessConfig.Enable):
            case nameof(DbAccessConfig.EnableLearning):
                return Utility.ToBoolean(value) ? "是" : "否";
            case nameof(DbAccessConfig.Sort):
                return Utility.ToInt(value).ToString(CultureInfo.InvariantCulture);
            default:
                return QuotePreview(value?.ToString());
        }
    }

    private static String QuotePreview(String? value, Int32 maxLength = TextPreviewLength)
    {
        if (value.IsNullOrWhiteSpace()) return "（空）";

        var text = value.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ').Trim();
        while (text.Contains("  ")) text = text.Replace("  ", " ");
        if (text.Length > maxLength) text = text[..maxLength] + $"…（{value.Length} 字）";

        return $"“{text}”";
    }

    private static String BuildHeader(DbAccessConfig entity)
        => $"连接 {(entity.ConnName.IsNullOrWhiteSpace() ? "（未命名）" : entity.ConnName)}（#{entity.Id}）";

    private static String BuildNote(String? note)
        => note.IsNullOrWhiteSpace() ? "" : note.Trim() + "；";

    private static String FitRemark(String? detail)
    {
        var text = detail?.Trim() ?? "";
        return text.Length > MaxRemarkLength ? text[..(MaxRemarkLength - 1)] + "…" : text;
    }
}
