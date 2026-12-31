using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using System.Threading.Tasks;
using System.Web;
using System.Web.Script.Serialization;
using System.Xml;
using System.Xml.Serialization;
using NewLife;
using NewLife.Data;
using NewLife.Log;
using NewLife.Model;
using NewLife.Reflection;
using NewLife.Threading;
using NewLife.Web;
using XCode;
using XCode.Cache;
using XCode.Configuration;
using XCode.DataAccessLayer;
using XCode.Membership;
using XCode.Shards;

namespace NewLife.ChatAI.Entity;

public partial class DbTableSchema : Entity<DbTableSchema>
{
    #region 对象操作
    // 控制最大缓存数量，Find/FindAll查询方法在表行数小于该值时走实体缓存
    private static Int32 MaxCacheCount = 1000;

    static DbTableSchema()
    {
        // 累加字段，生成 Update xx Set Count=Count+1234 Where xxx
        //var df = Meta.Factory.AdditionalFields;
        //df.Add(nameof(ConfigId));

        // 过滤器 UserFilter、TimeFilter、IPFilter
        Meta.Filters.Add(new UserFilter { AllowEmpty = false });
        Meta.Filters.Add<TimeFilter>();
        Meta.Filters.Add(new IPFilter { AllowEmpty = false });

        // 元数据表数据量小且不频繁修改，实体缓存 300 秒
        var ec = Meta.Cache;
        ec.Expire = 300;
    }

    /// <summary>验证并修补数据，返回验证结果，或者通过抛出异常的方式提示验证失败。</summary>
    /// <param name="method">添删改方法</param>
    public override Boolean Valid(DataMethod method)
    {
        if (!HasDirty) return true;

        if (!base.Valid(method)) return false;

        TableName = TableName?.Trim();
        if (ConfigId <= 0) throw new InvalidOperationException(Localization.Translate("A database connection is required"));
        var config = DbAccessConfig.FindById(ConfigId);
        if (config == null) throw new InvalidOperationException(Localization.Translate("Database connector #{0} does not exist", ConfigId));

        if (Xml.IsNullOrWhiteSpace())
            throw new InvalidOperationException(Localization.Translate("Table structure XML cannot be empty"));

        var tables = ParseXml(Xml!);
        if (tables.Count != 1)
            throw new InvalidOperationException(Localization.Translate("Table structure XML must contain exactly one table"));

        var table = tables[0];
        var tableName = table.TableName ?? table.Name;
        if (tableName.IsNullOrEmpty())
            throw new InvalidOperationException(Localization.Translate("The table name in the XML cannot be empty"));
        if (TableName.IsNullOrEmpty())
            TableName = tableName;
        else if (!TableName.EqualIgnoreCase(tableName))
            throw new InvalidOperationException(Localization.Translate("XML table name [{0}] does not match record table name [{1}]", tableName, TableName));

        table.TableName = tableName;
        table.ConnName = config.ConnName;
        // 列表说明字段限长 1000，数据库注释可能更长，完整内容仍保留在 XML
        Description = table.Description is { Length: > 1000 } desc ? desc[..1000] : table.Description;
        DisplayName = NormalizeDisplayName(DisplayName);
        if (method == DataMethod.Insert && DisplayName.IsNullOrEmpty()) DisplayName = ExtractDisplayName(Description);
        UsageGuide = UsageGuide.IsNullOrWhiteSpace() ? null : UsageGuide.Trim();
        SqlExample = SqlExample.IsNullOrWhiteSpace() ? null : SqlExample.Trim();
        Xml = DAL.Export(tables);

        if (method == DataMethod.Insert && !Dirtys[nameof(Enable)]) Enable = true;
        if (MaxRows < 0) MaxRows = 0;
        if (Timeout < 0) Timeout = 0;

        WhiteColumns = NormalizeColumnList(WhiteColumns);
        BlackColumns = NormalizeColumnList(BlackColumns);
        ValidateColumnList(WhiteColumns, table);
        ValidateColumnList(BlackColumns, table);
        if (!WhiteColumns.IsNullOrEmpty() && !table.Columns.Any(e => MatchColumnList(WhiteColumns, e.Name)))
            throw new InvalidOperationException(Localization.Translate("The field whitelist does not match any field in the table structure"));

        var exist = FindByConfigIdAndTableName(ConfigId, TableName);
        if (exist != null && exist.Id != Id)
            throw new InvalidOperationException(Localization.Translate("Table [{0}] already has metadata under connector #{1}", TableName, ConfigId));

        if (Dirtys[nameof(Xml)]) _parsedTables.TryRemove(Id, out var removedEntry);

        return true;
    }

    ///// <summary>首次连接数据库时初始化数据，仅用于实体类重载，用户不应该调用该方法</summary>
    //[EditorBrowsable(EditorBrowsableState.Never)]
    //protected override void InitData()
    //{
    //    // InitData一般用于当数据表没有数据时添加一些默认数据，该实体类的任何第一次数据库操作都会触发该方法，默认异步调用
    //    if (Meta.Session.Count > 0) return;

    //    if (XTrace.Debug) XTrace.WriteLine("开始初始化DbTableSchema[数据库表元数据]数据……");

    //    var entity = new DbTableSchema();
    //    entity.ConfigId = 0;
    //    entity.TableName = "abc";
    //    entity.Description = "abc";
    //    entity.Xml = "abc";
    //    entity.RoleIds = "abc";
    //    entity.WhiteColumns = "abc";
    //    entity.BlackColumns = "abc";
    //    entity.MaxRows = 0;
    //    entity.Timeout = 0;
    //    entity.SyncTime = DateTime.Now;
    //    entity.Enable = true;
    //    entity.Sort = 0;
    //    entity.Insert();

    //    if (XTrace.Debug) XTrace.WriteLine("完成初始化DbTableSchema[数据库表元数据]数据！");
    //}

    ///// <summary>已重载。基类先调用Valid(true)验证数据，然后在事务保护内调用OnInsert</summary>
    ///// <returns></returns>
    //public override Int32 Insert()
    //{
    //    return base.Insert();
    //}

    ///// <summary>已重载。在事务保护范围内处理业务，位于Valid之后</summary>
    ///// <returns></returns>
    //protected override Int32 OnDelete()
    //{
    //    return base.OnDelete();
    //}
    #endregion

    #region 扩展属性
    #endregion

    #region 高级查询

    // Select Count(Id) as Id,Category From DbTableSchema Where CreateTime>'2020-01-24 00:00:00' Group By Category Order By Id Desc limit 20
    //static readonly FieldCache<DbTableSchema> _CategoryCache = new(nameof(Category))
    //{
    //Where = _.CreateTime > DateTime.Today.AddDays(-30) & Expression.Empty
    //};

    ///// <summary>获取类别列表，字段缓存10分钟，分组统计数据最多的前20种，用于魔方前台下拉选择</summary>
    ///// <returns></returns>
    //public static IDictionary<String, String> GetCategoryList() => _CategoryCache.FindAllName();
    #endregion

    #region 业务操作
    private static readonly ConcurrentDictionary<Int32, (DateTime UpdateTime, Int32 Length, IDataTable Table)> _parsedTables = new();

    /// <summary>解析表结构 XML。支持 Tables、Table 片段和 EntityModel 三种输入</summary>
    /// <param name="xml">XML文本</param>
    /// <returns>表结构列表</returns>
    public static IList<IDataTable> ParseXml(String xml)
    {
        var text = xml.Trim();

        // 允许带 XML 声明的单表片段
        var decl = "";
        if (text.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase))
        {
            var end = text.IndexOf("?>", StringComparison.Ordinal);
            if (end > 0)
            {
                decl = text[..(end + 2)];
                text = text[(end + 2)..].TrimStart();
            }
        }

        if (text.StartsWith("<Table", StringComparison.OrdinalIgnoreCase))
            text = decl + $"<Tables>{text}</Tables>";

        try
        {
            return DAL.Import(text) ?? [];
        }
        catch when (text.Contains("<EntityModel", StringComparison.OrdinalIgnoreCase))
        {
            var doc = new XmlDocument();
            doc.LoadXml(text);
            var nodes = doc.SelectNodes("//*[local-name()='Table']");
            if (nodes == null || nodes.Count == 0) throw;

            var sb = new StringBuilder("<Tables>");
            foreach (XmlNode node in nodes) sb.Append(node.OuterXml);
            sb.Append("</Tables>");

            return DAL.Import(sb.ToString()) ?? [];
        }
    }

    /// <summary>获取解析后的表结构。解析结果按 UpdateTime 缓存</summary>
    /// <returns>表结构，XML无效时返回null</returns>
    public IDataTable? GetDataTable()
    {
        if (Xml.IsNullOrWhiteSpace()) return null;

        if (Id > 0 && _parsedTables.TryGetValue(Id, out var cached) && cached.UpdateTime == UpdateTime && cached.Length == Xml.Length)
            return cached.Table;

        var tables = ParseXml(Xml!);
        if (tables.Count != 1) return null;

        var table = tables[0];
        if (Id > 0) _parsedTables[Id] = (UpdateTime, Xml.Length, table);

        return table;
    }

    /// <summary>获取按字段白/黑名单裁剪后的表结构</summary>
    /// <returns>表结构，XML无效时返回null</returns>
    public IDataTable? GetFilteredTable()
    {
        var table = GetDataTable();
        if (table == null) return null;
        if (WhiteColumns.IsNullOrEmpty() && BlackColumns.IsNullOrEmpty()) return table;

        var clone = (IDataTable)table.Clone();
        var removed = clone.Columns.Where(e => !IsColumnAllowed(e.Name)).Select(e => e.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (removed.Count > 0)
        {
            clone.Columns.RemoveAll(e => removed.Contains(e.Name));
            clone.Indexes.RemoveAll(e => e.Columns.Any(c => removed.Contains(c)));
        }

        return clone;
    }

    /// <summary>判断字段是否允许返回给大模型</summary>
    /// <param name="name">字段名</param>
    /// <returns>允许返回true</returns>
    public Boolean IsColumnAllowed(String name)
    {
        if (name.IsNullOrEmpty()) return false;
        if (MatchColumnList(BlackColumns, name)) return false;
        if (!WhiteColumns.IsNullOrEmpty()) return MatchColumnList(WhiteColumns, name);

        return true;
    }

    /// <summary>判断当前用户角色是否可以使用该表</summary>
    /// <param name="roleIds">用户角色ID集合</param>
    /// <returns>允许返回true</returns>
    public Boolean IsRoleAllowed(Int32[]? roleIds) => DbAccessConfig.HasRole(RoleIds, roleIds);

    /// <summary>获取表字段名列表，供后台字段边界页使用</summary>
    /// <returns>字段名列表</returns>
    public IList<String> GetColumnNames() => GetDataTable()?.Columns.Select(e => e.Name).ToList() ?? [];

    /// <summary>统计连接下的表元数据数量</summary>
    /// <param name="configId">连接器编号</param>
    /// <returns>数量</returns>
    public static Int32 CountByConfigId(Int32 configId)
    {
        if (configId <= 0) return 0;
        if (Meta.Session.Count < MaxCacheCount) return Meta.Cache.FindAll(e => e.ConfigId == configId).Count;

        return (Int32)FindCount(_.ConfigId == configId);
    }

    /// <summary>获取连接下启用的表元数据，按排序返回</summary>
    /// <param name="configId">连接器编号</param>
    /// <returns>表元数据列表</returns>
    public static IList<DbTableSchema> FindAllEnabledByConfigId(Int32 configId)
        => FindAllByConfigId(configId).Where(e => e.Enable).OrderByDescending(e => e.Sort).ThenBy(e => e.Id).ToList();

    /// <summary>规范化中文名，去掉首尾空白并只保留一行，最长 100 个字符</summary>
    /// <param name="value">原始中文名</param>
    /// <returns>规范化后的中文名；为空时返回 null</returns>
    public static String? NormalizeDisplayName(String? value)
    {
        if (value.IsNullOrWhiteSpace()) return null;

        var text = value.Trim();
        var index = text.IndexOfAny(['\r', '\n']);
        if (index >= 0) text = text[..index].Trim();

        return text.IsNullOrEmpty() ? null : text.Length > 100 ? text[..100] : text;
    }

    /// <summary>从表说明提取中文名候选。取第一个句号、分号、逗号或换行前的短句，且必须包含中文</summary>
    /// <param name="description">表说明</param>
    /// <returns>中文名候选；无法提取时返回 null</returns>
    public static String? ExtractDisplayName(String? description)
    {
        if (description.IsNullOrWhiteSpace()) return null;

        var text = description.Trim();
        var end = text.IndexOfAny(['。', '；', ';', '，', ',', '\r', '\n']);
        if (end >= 0) text = text[..end];

        text = NormalizeDisplayName(text);
        return text.IsNullOrEmpty() || !ContainsChinese(text) ? null : text;
    }

    private static Boolean ContainsChinese(String value)
    {
        foreach (var ch in value)
        {
            if (ch >= '\u4e00' && ch <= '\u9fff') return true;
        }

        return false;
    }

    private static String? NormalizeColumnList(String? value)
    {
        if (value.IsNullOrWhiteSpace()) return null;

        var list = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(e => !e.IsNullOrEmpty())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return list.Length > 0 ? String.Join(",", list) : null;
    }

    private static void ValidateColumnList(String? value, IDataTable table)
    {
        if (value.IsNullOrEmpty()) return;

        var names = new HashSet<String>(table.Columns.Select(e => e.Name), StringComparer.OrdinalIgnoreCase);
        foreach (var item in value.Split(','))
        {
            var name = item.Trim();
            if (name.IsNullOrEmpty() || name.Contains('*') || name.Contains('?')) continue;
            if (!names.Contains(name))
                throw new InvalidOperationException(Localization.Translate("Field [{0}] does not exist in the table structure", name));
        }
    }

    private static Boolean MatchColumnList(String? patterns, String name)
    {
        if (patterns.IsNullOrEmpty()) return false;

        foreach (var item in patterns.Split(','))
        {
            var pattern = item.Trim();
            if (!pattern.IsNullOrEmpty() && pattern.IsMatch(name, StringComparison.OrdinalIgnoreCase)) return true;
        }

        return false;
    }
    #endregion
}
