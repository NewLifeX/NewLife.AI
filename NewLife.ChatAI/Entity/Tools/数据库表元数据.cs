using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.Serialization;
using System.Web.Script.Serialization;
using System.Xml.Serialization;
using NewLife;
using NewLife.Data;
using XCode;
using XCode.Cache;
using XCode.Configuration;
using XCode.DataAccessLayer;

namespace NewLife.ChatAI.Entity;

/// <summary>数据库表元数据。按连接维护每张表的整理后结构，优先于代码实体与数据库反向工程</summary>
[Serializable]
[DataObject]
[Description("数据库表元数据。按连接维护每张表的整理后结构，优先于代码实体与数据库反向工程")]
[BindIndex("IU_DbTableSchema_ConfigId_TableName", true, "ConfigId,TableName")]
[BindIndex("IX_DbTableSchema_TableName", false, "TableName")]
[BindIndex("IX_DbTableSchema_Enable", false, "Enable")]
[BindTable("DbTableSchema", Description = "数据库表元数据。按连接维护每张表的整理后结构，优先于代码实体与数据库反向工程", ConnName = "ChatAI", DbType = DatabaseType.None)]
public partial class DbTableSchema
{
    #region 属性
    private Int32 _Id;
    /// <summary>编号</summary>
    [DisplayName("编号")]
    [Description("编号")]
    [DataObjectField(true, true, false, 0)]
    [BindColumn("Id", "编号", "")]
    public Int32 Id { get => _Id; set { if (OnPropertyChanging("Id", value)) { _Id = value; OnPropertyChanged("Id"); } } }

    private Int32 _ConfigId;
    /// <summary>连接器。所属数据库连接</summary>
    [DisplayName("连接器")]
    [Description("连接器。所属数据库连接")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("ConfigId", "连接器。所属数据库连接", "")]
    public Int32 ConfigId { get => _ConfigId; set { if (OnPropertyChanging("ConfigId", value)) { _ConfigId = value; OnPropertyChanged("ConfigId"); } } }

    private String? _TableName;
    /// <summary>表名。数据库物理表名</summary>
    [DisplayName("表名")]
    [Description("表名。数据库物理表名")]
    [DataObjectField(false, false, true, 200)]
    [BindColumn("TableName", "表名。数据库物理表名", "", Master = true)]
    public String? TableName { get => _TableName; set { if (OnPropertyChanging("TableName", value)) { _TableName = value; OnPropertyChanged("TableName"); } } }

    private String? _DisplayName;
    /// <summary>中文名。用于列表、搜索和AI识别，留空表示未设置</summary>
    [DisplayName("中文名")]
    [Description("中文名。用于列表、搜索和AI识别，留空表示未设置")]
    [DataObjectField(false, false, true, 100)]
    [BindColumn("DisplayName", "中文名。用于列表、搜索和AI识别，留空表示未设置", "")]
    public String? DisplayName { get => _DisplayName; set { if (OnPropertyChanging("DisplayName", value)) { _DisplayName = value; OnPropertyChanged("DisplayName"); } } }

    private String? _Description;
    /// <summary>表说明。从XML自动同步，供搜索与列表展示</summary>
    [DisplayName("表说明")]
    [Description("表说明。从XML自动同步，供搜索与列表展示")]
    [DataObjectField(false, false, true, 1000)]
    [BindColumn("Description", "表说明。从XML自动同步，供搜索与列表展示", "")]
    public String? Description { get => _Description; set { if (OnPropertyChanging("Description", value)) { _Description = value; OnPropertyChanged("Description"); } } }

    private String? _UsageGuide;
    /// <summary>使用说明。由AI维护的查询约定、默认过滤、易错点等</summary>
    [DisplayName("使用说明")]
    [Description("使用说明。由AI维护的查询约定、默认过滤、易错点等")]
    [DataObjectField(false, false, true, 1000)]
    [BindColumn("UsageGuide", "使用说明。由AI维护的查询约定、默认过滤、易错点等", "")]
    public String? UsageGuide { get => _UsageGuide; set { if (OnPropertyChanging("UsageGuide", value)) { _UsageGuide = value; OnPropertyChanged("UsageGuide"); } } }

    private String? _SqlExample;
    /// <summary>SQL示例。查询本表数据的一条常用只读SQL，由AI维护</summary>
    [DisplayName("SQL示例")]
    [Description("SQL示例。查询本表数据的一条常用只读SQL，由AI维护")]
    [DataObjectField(false, false, true, 1000)]
    [BindColumn("SqlExample", "SQL示例。查询本表数据的一条常用只读SQL，由AI维护", "")]
    public String? SqlExample { get => _SqlExample; set { if (OnPropertyChanging("SqlExample", value)) { _SqlExample = value; OnPropertyChanged("SqlExample"); } } }

    private Boolean _IsLocked;
    /// <summary>AI锁定。锁定后 AI 整理跳过该表，使用说明、SQL 示例及其他 AI 整理字段不被覆盖；不影响结构同步</summary>
    [DisplayName("AI锁定")]
    [Description("AI锁定。锁定后 AI 整理跳过该表，使用说明、SQL 示例及其他 AI 整理字段不被覆盖；不影响结构同步")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("IsLocked", "AI锁定。锁定后 AI 整理跳过该表，使用说明、SQL 示例及其他 AI 整理字段不被覆盖；不影响结构同步", "", DefaultValue = "false")]
    public Boolean IsLocked { get => _IsLocked; set { if (OnPropertyChanging("IsLocked", value)) { _IsLocked = value; OnPropertyChanged("IsLocked"); } } }

    private String? _Xml;
    /// <summary>表结构XML。单张表的XCode结构，支持字段注释/索引/类型</summary>
    [DisplayName("表结构XML")]
    [Description("表结构XML。单张表的XCode结构，支持字段注释/索引/类型")]
    [DataObjectField(false, false, true, -1)]
    [BindColumn("Xml", "表结构XML。单张表的XCode结构，支持字段注释/索引/类型", "", ItemType = "xml", ShowIn = "Auto,-List,-Search")]
    public String? Xml { get => _Xml; set { if (OnPropertyChanging("Xml", value)) { _Xml = value; OnPropertyChanged("Xml"); } } }

    private String? _RoleIds;
    /// <summary>角色组。逗号分隔角色ID，命中才可使用该表；为空不限制</summary>
    [Category("安全")]
    [DisplayName("角色组")]
    [Description("角色组。逗号分隔角色ID，命中才可使用该表；为空不限制")]
    [DataObjectField(false, false, true, 500)]
    [BindColumn("RoleIds", "角色组。逗号分隔角色ID，命中才可使用该表；为空不限制", "")]
    public String? RoleIds { get => _RoleIds; set { if (OnPropertyChanging("RoleIds", value)) { _RoleIds = value; OnPropertyChanged("RoleIds"); } } }

    private String? _WhiteColumns;
    /// <summary>字段白名单。设置后只返回这些字段，支持*和?通配</summary>
    [Category("安全")]
    [DisplayName("字段白名单")]
    [Description("字段白名单。设置后只返回这些字段，支持*和?通配")]
    [DataObjectField(false, false, true, 2000)]
    [BindColumn("WhiteColumns", "字段白名单。设置后只返回这些字段，支持*和?通配", "")]
    public String? WhiteColumns { get => _WhiteColumns; set { if (OnPropertyChanging("WhiteColumns", value)) { _WhiteColumns = value; OnPropertyChanged("WhiteColumns"); } } }

    private String? _BlackColumns;
    /// <summary>字段黑名单。设置后不返回这些字段，支持*和?通配</summary>
    [Category("安全")]
    [DisplayName("字段黑名单")]
    [Description("字段黑名单。设置后不返回这些字段，支持*和?通配")]
    [DataObjectField(false, false, true, 2000)]
    [BindColumn("BlackColumns", "字段黑名单。设置后不返回这些字段，支持*和?通配", "")]
    public String? BlackColumns { get => _BlackColumns; set { if (OnPropertyChanging("BlackColumns", value)) { _BlackColumns = value; OnPropertyChanged("BlackColumns"); } } }

    private Int32 _MaxRows;
    /// <summary>行数上限。0=使用run_sql默认；多表取最小值</summary>
    [DisplayName("行数上限")]
    [Description("行数上限。0=使用run_sql默认；多表取最小值")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("MaxRows", "行数上限。0=使用run_sql默认；多表取最小值", "", DefaultValue = "0")]
    public Int32 MaxRows { get => _MaxRows; set { if (OnPropertyChanging("MaxRows", value)) { _MaxRows = value; OnPropertyChanged("MaxRows"); } } }

    private Int32 _Timeout;
    /// <summary>超时秒数。0=使用数据库默认；多表取最小值</summary>
    [DisplayName("超时秒数")]
    [Description("超时秒数。0=使用数据库默认；多表取最小值")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("Timeout", "超时秒数。0=使用数据库默认；多表取最小值", "", DefaultValue = "0")]
    public Int32 Timeout { get => _Timeout; set { if (OnPropertyChanging("Timeout", value)) { _Timeout = value; OnPropertyChanged("Timeout"); } } }

    private DateTime _SyncTime;
    /// <summary>同步时间。最近一次从数据库导入结构的时间</summary>
    [DisplayName("同步时间")]
    [Description("同步时间。最近一次从数据库导入结构的时间")]
    [DataObjectField(false, false, true, 0)]
    [BindColumn("SyncTime", "同步时间。最近一次从数据库导入结构的时间", "")]
    public DateTime SyncTime { get => _SyncTime; set { if (OnPropertyChanging("SyncTime", value)) { _SyncTime = value; OnPropertyChanged("SyncTime"); } } }

    private Boolean _Enable;
    /// <summary>启用</summary>
    [DisplayName("启用")]
    [Description("启用")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("Enable", "启用", "", DefaultValue = "true")]
    public Boolean Enable { get => _Enable; set { if (OnPropertyChanging("Enable", value)) { _Enable = value; OnPropertyChanged("Enable"); } } }

    private Int32 _Sort;
    /// <summary>排序。越大越靠前</summary>
    [DisplayName("排序")]
    [Description("排序。越大越靠前")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("Sort", "排序。越大越靠前", "")]
    public Int32 Sort { get => _Sort; set { if (OnPropertyChanging("Sort", value)) { _Sort = value; OnPropertyChanged("Sort"); } } }

    private Int32 _CreateUserID;
    /// <summary>创建用户</summary>
    [Category("扩展")]
    [DisplayName("创建用户")]
    [Description("创建用户")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("CreateUserID", "创建用户", "")]
    public Int32 CreateUserID { get => _CreateUserID; set { if (OnPropertyChanging("CreateUserID", value)) { _CreateUserID = value; OnPropertyChanged("CreateUserID"); } } }

    private String? _CreateIP;
    /// <summary>创建地址</summary>
    [Category("扩展")]
    [DisplayName("创建地址")]
    [Description("创建地址")]
    [DataObjectField(false, false, true, 50)]
    [BindColumn("CreateIP", "创建地址", "")]
    public String? CreateIP { get => _CreateIP; set { if (OnPropertyChanging("CreateIP", value)) { _CreateIP = value; OnPropertyChanged("CreateIP"); } } }

    private DateTime _CreateTime;
    /// <summary>创建时间</summary>
    [Category("扩展")]
    [DisplayName("创建时间")]
    [Description("创建时间")]
    [DataObjectField(false, false, true, 0)]
    [BindColumn("CreateTime", "创建时间", "")]
    public DateTime CreateTime { get => _CreateTime; set { if (OnPropertyChanging("CreateTime", value)) { _CreateTime = value; OnPropertyChanged("CreateTime"); } } }

    private Int32 _UpdateUserID;
    /// <summary>更新用户</summary>
    [Category("扩展")]
    [DisplayName("更新用户")]
    [Description("更新用户")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("UpdateUserID", "更新用户", "")]
    public Int32 UpdateUserID { get => _UpdateUserID; set { if (OnPropertyChanging("UpdateUserID", value)) { _UpdateUserID = value; OnPropertyChanged("UpdateUserID"); } } }

    private String? _UpdateIP;
    /// <summary>更新地址</summary>
    [Category("扩展")]
    [DisplayName("更新地址")]
    [Description("更新地址")]
    [DataObjectField(false, false, true, 50)]
    [BindColumn("UpdateIP", "更新地址", "")]
    public String? UpdateIP { get => _UpdateIP; set { if (OnPropertyChanging("UpdateIP", value)) { _UpdateIP = value; OnPropertyChanged("UpdateIP"); } } }

    private DateTime _UpdateTime;
    /// <summary>更新时间</summary>
    [Category("扩展")]
    [DisplayName("更新时间")]
    [Description("更新时间")]
    [DataObjectField(false, false, true, 0)]
    [BindColumn("UpdateTime", "更新时间", "")]
    public DateTime UpdateTime { get => _UpdateTime; set { if (OnPropertyChanging("UpdateTime", value)) { _UpdateTime = value; OnPropertyChanged("UpdateTime"); } } }

    private String? _Remark;
    /// <summary>备注</summary>
    [Category("扩展")]
    [DisplayName("备注")]
    [Description("备注")]
    [DataObjectField(false, false, true, 500)]
    [BindColumn("Remark", "备注", "")]
    public String? Remark { get => _Remark; set { if (OnPropertyChanging("Remark", value)) { _Remark = value; OnPropertyChanged("Remark"); } } }
    #endregion

    #region 获取/设置 字段值
    /// <summary>获取/设置 字段值</summary>
    /// <param name="name">字段名</param>
    /// <returns></returns>
    public override Object? this[String name]
    {
        get => name switch
        {
            "Id" => _Id,
            "ConfigId" => _ConfigId,
            "TableName" => _TableName,
            "DisplayName" => _DisplayName,
            "Description" => _Description,
            "UsageGuide" => _UsageGuide,
            "SqlExample" => _SqlExample,
            "IsLocked" => _IsLocked,
            "Xml" => _Xml,
            "RoleIds" => _RoleIds,
            "WhiteColumns" => _WhiteColumns,
            "BlackColumns" => _BlackColumns,
            "MaxRows" => _MaxRows,
            "Timeout" => _Timeout,
            "SyncTime" => _SyncTime,
            "Enable" => _Enable,
            "Sort" => _Sort,
            "CreateUserID" => _CreateUserID,
            "CreateIP" => _CreateIP,
            "CreateTime" => _CreateTime,
            "UpdateUserID" => _UpdateUserID,
            "UpdateIP" => _UpdateIP,
            "UpdateTime" => _UpdateTime,
            "Remark" => _Remark,
            _ => base[name]
        };
        set
        {
            switch (name)
            {
                case "Id": _Id = value.ToInt(); break;
                case "ConfigId": _ConfigId = value.ToInt(); break;
                case "TableName": _TableName = value?.ToString(); break;
                case "DisplayName": _DisplayName = value?.ToString(); break;
                case "Description": _Description = value?.ToString(); break;
                case "UsageGuide": _UsageGuide = value?.ToString(); break;
                case "SqlExample": _SqlExample = value?.ToString(); break;
                case "IsLocked": _IsLocked = value.ToBoolean(); break;
                case "Xml": _Xml = value?.ToString(); break;
                case "RoleIds": _RoleIds = value?.ToString(); break;
                case "WhiteColumns": _WhiteColumns = value?.ToString(); break;
                case "BlackColumns": _BlackColumns = value?.ToString(); break;
                case "MaxRows": _MaxRows = value.ToInt(); break;
                case "Timeout": _Timeout = value.ToInt(); break;
                case "SyncTime": _SyncTime = value.ToDateTime(); break;
                case "Enable": _Enable = value.ToBoolean(); break;
                case "Sort": _Sort = value.ToInt(); break;
                case "CreateUserID": _CreateUserID = value.ToInt(); break;
                case "CreateIP": _CreateIP = value?.ToString(); break;
                case "CreateTime": _CreateTime = value.ToDateTime(); break;
                case "UpdateUserID": _UpdateUserID = value.ToInt(); break;
                case "UpdateIP": _UpdateIP = value?.ToString(); break;
                case "UpdateTime": _UpdateTime = value.ToDateTime(); break;
                case "Remark": _Remark = value?.ToString(); break;
                default: base[name] = value; break;
            }
        }
    }
    #endregion

    #region 关联映射
    /// <summary>连接器</summary>
    [XmlIgnore, IgnoreDataMember, ScriptIgnore]
    public DbAccessConfig? Config => Extends.Get(nameof(Config), k => DbAccessConfig.FindById(ConfigId));

    /// <summary>连接器</summary>
    [Map(nameof(ConfigId), typeof(DbAccessConfig), "Id")]
    public String? ConnectorName => Config?.ToString();

    #endregion

    #region 扩展查询
    /// <summary>根据编号查找</summary>
    /// <param name="id">编号</param>
    /// <returns>实体对象</returns>
    public static DbTableSchema? FindById(Int32 id)
    {
        if (id < 0) return null;

        // 实体缓存
        if (Meta.Session.Count < MaxCacheCount) return Meta.Cache.Find(e => e.Id == id);

        // 单对象缓存
        return Meta.SingleCache[id];

        //return Find(_.Id == id);
    }

    /// <summary>根据连接器、表名查找</summary>
    /// <param name="configId">连接器</param>
    /// <param name="tableName">表名</param>
    /// <returns>实体对象</returns>
    public static DbTableSchema? FindByConfigIdAndTableName(Int32 configId, String? tableName)
    {
        if (configId < 0) return null;
        if (tableName == null) return null;

        // 实体缓存
        if (Meta.Session.Count < MaxCacheCount) return Meta.Cache.Find(e => e.ConfigId == configId && e.TableName.EqualIgnoreCase(tableName));

        return Find(_.ConfigId == configId & _.TableName == tableName);
    }

    /// <summary>根据连接器查找</summary>
    /// <param name="configId">连接器</param>
    /// <returns>实体列表</returns>
    public static IList<DbTableSchema> FindAllByConfigId(Int32 configId)
    {
        if (configId < 0) return [];

        // 实体缓存
        if (Meta.Session.Count < MaxCacheCount) return Meta.Cache.FindAll(e => e.ConfigId == configId);

        return FindAll(_.ConfigId == configId);
    }

    /// <summary>根据表名查找</summary>
    /// <param name="tableName">表名</param>
    /// <returns>实体列表</returns>
    public static IList<DbTableSchema> FindAllByTableName(String? tableName)
    {
        if (tableName == null) return [];

        // 实体缓存
        if (Meta.Session.Count < MaxCacheCount) return Meta.Cache.FindAll(e => e.TableName.EqualIgnoreCase(tableName));

        return FindAll(_.TableName == tableName);
    }
    #endregion

    #region 高级查询
    /// <summary>高级查询</summary>
    /// <param name="configId">连接器。所属数据库连接</param>
    /// <param name="enable">启用</param>
    /// <param name="isLocked">AI锁定。锁定后 AI 整理跳过该表，使用说明、SQL 示例及其他 AI 整理字段不被覆盖；不影响结构同步</param>
    /// <param name="start">更新时间开始</param>
    /// <param name="end">更新时间结束</param>
    /// <param name="key">关键字</param>
    /// <param name="page">分页参数信息。可携带统计和数据权限扩展查询等信息</param>
    /// <returns>实体列表</returns>
    public static IList<DbTableSchema> Search(Int32 configId, Boolean? enable, Boolean? isLocked, DateTime start, DateTime end, String key, PageParameter page)
    {
        var exp = new WhereExpression();

        if (configId >= 0) exp &= _.ConfigId == configId;
        if (enable != null) exp &= _.Enable == enable;
        if (isLocked != null) exp &= _.IsLocked == isLocked;
        exp &= _.UpdateTime.Between(start, end);
        if (!key.IsNullOrEmpty()) exp &= SearchWhereByKeys(key);

        return FindAll(exp, page);
    }
    #endregion

    #region 字段名
    /// <summary>取得数据库表元数据字段信息的快捷方式</summary>
    public partial class _
    {
        /// <summary>编号</summary>
        public static readonly Field Id = FindByName("Id");

        /// <summary>连接器。所属数据库连接</summary>
        public static readonly Field ConfigId = FindByName("ConfigId");

        /// <summary>表名。数据库物理表名</summary>
        public static readonly Field TableName = FindByName("TableName");

        /// <summary>中文名。用于列表、搜索和AI识别，留空表示未设置</summary>
        public static readonly Field DisplayName = FindByName("DisplayName");

        /// <summary>表说明。从XML自动同步，供搜索与列表展示</summary>
        public static readonly Field Description = FindByName("Description");

        /// <summary>使用说明。由AI维护的查询约定、默认过滤、易错点等</summary>
        public static readonly Field UsageGuide = FindByName("UsageGuide");

        /// <summary>SQL示例。查询本表数据的一条常用只读SQL，由AI维护</summary>
        public static readonly Field SqlExample = FindByName("SqlExample");

        /// <summary>AI锁定。锁定后 AI 整理跳过该表，使用说明、SQL 示例及其他 AI 整理字段不被覆盖；不影响结构同步</summary>
        public static readonly Field IsLocked = FindByName("IsLocked");

        /// <summary>表结构XML。单张表的XCode结构，支持字段注释/索引/类型</summary>
        public static readonly Field Xml = FindByName("Xml");

        /// <summary>角色组。逗号分隔角色ID，命中才可使用该表；为空不限制</summary>
        public static readonly Field RoleIds = FindByName("RoleIds");

        /// <summary>字段白名单。设置后只返回这些字段，支持*和?通配</summary>
        public static readonly Field WhiteColumns = FindByName("WhiteColumns");

        /// <summary>字段黑名单。设置后不返回这些字段，支持*和?通配</summary>
        public static readonly Field BlackColumns = FindByName("BlackColumns");

        /// <summary>行数上限。0=使用run_sql默认；多表取最小值</summary>
        public static readonly Field MaxRows = FindByName("MaxRows");

        /// <summary>超时秒数。0=使用数据库默认；多表取最小值</summary>
        public static readonly Field Timeout = FindByName("Timeout");

        /// <summary>同步时间。最近一次从数据库导入结构的时间</summary>
        public static readonly Field SyncTime = FindByName("SyncTime");

        /// <summary>启用</summary>
        public static readonly Field Enable = FindByName("Enable");

        /// <summary>排序。越大越靠前</summary>
        public static readonly Field Sort = FindByName("Sort");

        /// <summary>创建用户</summary>
        public static readonly Field CreateUserID = FindByName("CreateUserID");

        /// <summary>创建地址</summary>
        public static readonly Field CreateIP = FindByName("CreateIP");

        /// <summary>创建时间</summary>
        public static readonly Field CreateTime = FindByName("CreateTime");

        /// <summary>更新用户</summary>
        public static readonly Field UpdateUserID = FindByName("UpdateUserID");

        /// <summary>更新地址</summary>
        public static readonly Field UpdateIP = FindByName("UpdateIP");

        /// <summary>更新时间</summary>
        public static readonly Field UpdateTime = FindByName("UpdateTime");

        /// <summary>备注</summary>
        public static readonly Field Remark = FindByName("Remark");

        static Field FindByName(String name) => Meta.Table.FindByName(name)!;
    }

    /// <summary>取得数据库表元数据字段名称的快捷方式</summary>
    public partial class __
    {
        /// <summary>编号</summary>
        public const String Id = "Id";

        /// <summary>连接器。所属数据库连接</summary>
        public const String ConfigId = "ConfigId";

        /// <summary>表名。数据库物理表名</summary>
        public const String TableName = "TableName";

        /// <summary>中文名。用于列表、搜索和AI识别，留空表示未设置</summary>
        public const String DisplayName = "DisplayName";

        /// <summary>表说明。从XML自动同步，供搜索与列表展示</summary>
        public const String Description = "Description";

        /// <summary>使用说明。由AI维护的查询约定、默认过滤、易错点等</summary>
        public const String UsageGuide = "UsageGuide";

        /// <summary>SQL示例。查询本表数据的一条常用只读SQL，由AI维护</summary>
        public const String SqlExample = "SqlExample";

        /// <summary>AI锁定。锁定后 AI 整理跳过该表，使用说明、SQL 示例及其他 AI 整理字段不被覆盖；不影响结构同步</summary>
        public const String IsLocked = "IsLocked";

        /// <summary>表结构XML。单张表的XCode结构，支持字段注释/索引/类型</summary>
        public const String Xml = "Xml";

        /// <summary>角色组。逗号分隔角色ID，命中才可使用该表；为空不限制</summary>
        public const String RoleIds = "RoleIds";

        /// <summary>字段白名单。设置后只返回这些字段，支持*和?通配</summary>
        public const String WhiteColumns = "WhiteColumns";

        /// <summary>字段黑名单。设置后不返回这些字段，支持*和?通配</summary>
        public const String BlackColumns = "BlackColumns";

        /// <summary>行数上限。0=使用run_sql默认；多表取最小值</summary>
        public const String MaxRows = "MaxRows";

        /// <summary>超时秒数。0=使用数据库默认；多表取最小值</summary>
        public const String Timeout = "Timeout";

        /// <summary>同步时间。最近一次从数据库导入结构的时间</summary>
        public const String SyncTime = "SyncTime";

        /// <summary>启用</summary>
        public const String Enable = "Enable";

        /// <summary>排序。越大越靠前</summary>
        public const String Sort = "Sort";

        /// <summary>创建用户</summary>
        public const String CreateUserID = "CreateUserID";

        /// <summary>创建地址</summary>
        public const String CreateIP = "CreateIP";

        /// <summary>创建时间</summary>
        public const String CreateTime = "CreateTime";

        /// <summary>更新用户</summary>
        public const String UpdateUserID = "UpdateUserID";

        /// <summary>更新地址</summary>
        public const String UpdateIP = "UpdateIP";

        /// <summary>更新时间</summary>
        public const String UpdateTime = "UpdateTime";

        /// <summary>备注</summary>
        public const String Remark = "Remark";
    }
    #endregion
}
