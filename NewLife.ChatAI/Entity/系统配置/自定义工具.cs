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

/// <summary>自定义工具。管理员配置的SQL查询或HTTP接口工具，模型只需填写参数</summary>
[Serializable]
[DataObject]
[Description("自定义工具。管理员配置的SQL查询或HTTP接口工具，模型只需填写参数")]
[BindIndex("IU_CustomTool_Name", true, "Name")]
[BindIndex("IX_CustomTool_Enable", false, "Enable")]
[BindIndex("IX_CustomTool_ConnectorKind_ConnectorId", false, "ConnectorKind,ConnectorId")]
[BindTable("CustomTool", Description = "自定义工具。管理员配置的SQL查询或HTTP接口工具，模型只需填写参数", ConnName = "ChatAI", DbType = DatabaseType.None)]
public partial class CustomTool
{
    #region 属性
    private Int32 _Id;
    /// <summary>编号</summary>
    [DisplayName("编号")]
    [Description("编号")]
    [DataObjectField(true, true, false, 0)]
    [BindColumn("Id", "编号", "")]
    public Int32 Id { get => _Id; set { if (OnPropertyChanging("Id", value)) { _Id = value; OnPropertyChanged("Id"); } } }

    private String? _Name;
    /// <summary>工具名。snake_case，跨内置工具与MCP工具全局唯一</summary>
    [DisplayName("工具名")]
    [Description("工具名。snake_case，跨内置工具与MCP工具全局唯一")]
    [DataObjectField(false, false, true, 50)]
    [BindColumn("Name", "工具名。snake_case，跨内置工具与MCP工具全局唯一", "", Master = true)]
    public String? Name { get => _Name; set { if (OnPropertyChanging("Name", value)) { _Name = value; OnPropertyChanged("Name"); } } }

    private String? _DisplayName;
    /// <summary>显示名称</summary>
    [DisplayName("显示名称")]
    [Description("显示名称")]
    [DataObjectField(false, false, true, 50)]
    [BindColumn("DisplayName", "显示名称", "")]
    public String? DisplayName { get => _DisplayName; set { if (OnPropertyChanging("DisplayName", value)) { _DisplayName = value; OnPropertyChanged("DisplayName"); } } }

    private String? _Description;
    /// <summary>描述。给模型看的用途说明，决定模型是否选择该工具</summary>
    [DisplayName("描述")]
    [Description("描述。给模型看的用途说明，决定模型是否选择该工具")]
    [DataObjectField(false, false, true, 2000)]
    [BindColumn("Description", "描述。给模型看的用途说明，决定模型是否选择该工具", "", ItemType = "markdown")]
    public String? Description { get => _Description; set { if (OnPropertyChanging("Description", value)) { _Description = value; OnPropertyChanged("Description"); } } }

    private Int32 _ConnectorKind;
    /// <summary>连接器类型。1=数据库，2=HTTP接口</summary>
    [DisplayName("连接器类型")]
    [Description("连接器类型。1=数据库，2=HTTP接口")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("ConnectorKind", "连接器类型。1=数据库，2=HTTP接口", "")]
    public Int32 ConnectorKind { get => _ConnectorKind; set { if (OnPropertyChanging("ConnectorKind", value)) { _ConnectorKind = value; OnPropertyChanged("ConnectorKind"); } } }

    private Int32 _ConnectorId;
    /// <summary>连接器编号。指向DbAccessConfig或HttpConnector，不可为空</summary>
    [DisplayName("连接器编号")]
    [Description("连接器编号。指向DbAccessConfig或HttpConnector，不可为空")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("ConnectorId", "连接器编号。指向DbAccessConfig或HttpConnector，不可为空", "")]
    public Int32 ConnectorId { get => _ConnectorId; set { if (OnPropertyChanging("ConnectorId", value)) { _ConnectorId = value; OnPropertyChanged("ConnectorId"); } } }

    private Int32 _ToolType;
    /// <summary>工具类型。1=SQL查询，2=HTTP端点</summary>
    [DisplayName("工具类型")]
    [Description("工具类型。1=SQL查询，2=HTTP端点")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("ToolType", "工具类型。1=SQL查询，2=HTTP端点", "")]
    public Int32 ToolType { get => _ToolType; set { if (OnPropertyChanging("ToolType", value)) { _ToolType = value; OnPropertyChanged("ToolType"); } } }

    private String? _Parameters;
    /// <summary>参数Schema。JSON格式的函数参数定义</summary>
    [DisplayName("参数Schema")]
    [Description("参数Schema。JSON格式的函数参数定义")]
    [DataObjectField(false, false, true, -1)]
    [BindColumn("Parameters", "参数Schema。JSON格式的函数参数定义", "", ItemType = "json")]
    public String? Parameters { get => _Parameters; set { if (OnPropertyChanging("Parameters", value)) { _Parameters = value; OnPropertyChanged("Parameters"); } } }

    private String? _Operation;
    /// <summary>执行配置。按工具类型的专属配置JSON，SQL模板或HTTP方法路径映射</summary>
    [DisplayName("执行配置")]
    [Description("执行配置。按工具类型的专属配置JSON，SQL模板或HTTP方法路径映射")]
    [DataObjectField(false, false, true, -1)]
    [BindColumn("Operation", "执行配置。按工具类型的专属配置JSON，SQL模板或HTTP方法路径映射", "", ItemType = "json", ShowIn = "Auto,-List,-Search")]
    public String? Operation { get => _Operation; set { if (OnPropertyChanging("Operation", value)) { _Operation = value; OnPropertyChanged("Operation"); } } }

    private Boolean _Enable;
    /// <summary>启用。默认关闭，测试运行通过后再开启</summary>
    [DisplayName("启用")]
    [Description("启用。默认关闭，测试运行通过后再开启")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("Enable", "启用。默认关闭，测试运行通过后再开启", "", DefaultValue = "false")]
    public Boolean Enable { get => _Enable; set { if (OnPropertyChanging("Enable", value)) { _Enable = value; OnPropertyChanged("Enable"); } } }

    private Int32 _Sort;
    /// <summary>排序。越大越靠前</summary>
    [DisplayName("排序")]
    [Description("排序。越大越靠前")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("Sort", "排序。越大越靠前", "")]
    public Int32 Sort { get => _Sort; set { if (OnPropertyChanging("Sort", value)) { _Sort = value; OnPropertyChanged("Sort"); } } }

    private String? _Triggers;
    /// <summary>触发词。逗号分隔，消息命中时自动激活该工具</summary>
    [DisplayName("触发词")]
    [Description("触发词。逗号分隔，消息命中时自动激活该工具")]
    [DataObjectField(false, false, true, 500)]
    [BindColumn("Triggers", "触发词。逗号分隔，消息命中时自动激活该工具", "")]
    public String? Triggers { get => _Triggers; set { if (OnPropertyChanging("Triggers", value)) { _Triggers = value; OnPropertyChanged("Triggers"); } } }

    private String? _AssistantTriggers;
    /// <summary>助手触发词。逗号分隔，AI上一轮回复命中时自动激活该工具</summary>
    [DisplayName("助手触发词")]
    [Description("助手触发词。逗号分隔，AI上一轮回复命中时自动激活该工具")]
    [DataObjectField(false, false, true, 500)]
    [BindColumn("AssistantTriggers", "助手触发词。逗号分隔，AI上一轮回复命中时自动激活该工具", "")]
    public String? AssistantTriggers { get => _AssistantTriggers; set { if (OnPropertyChanging("AssistantTriggers", value)) { _AssistantTriggers = value; OnPropertyChanged("AssistantTriggers"); } } }

    private String? _RoleIds;
    /// <summary>角色组。逗号分隔角色ID列表，命中即放行；为空时不限制</summary>
    [Category("安全")]
    [DisplayName("角色组")]
    [Description("角色组。逗号分隔角色ID列表，命中即放行；为空时不限制")]
    [DataObjectField(false, false, true, 500)]
    [BindColumn("RoleIds", "角色组。逗号分隔角色ID列表，命中即放行；为空时不限制", "")]
    public String? RoleIds { get => _RoleIds; set { if (OnPropertyChanging("RoleIds", value)) { _RoleIds = value; OnPropertyChanged("RoleIds"); } } }

    private String? _DepartmentIds;
    /// <summary>部门组。逗号分隔部门ID列表，命中即放行；为空时不限制</summary>
    [Category("安全")]
    [DisplayName("部门组")]
    [Description("部门组。逗号分隔部门ID列表，命中即放行；为空时不限制")]
    [DataObjectField(false, false, true, 500)]
    [BindColumn("DepartmentIds", "部门组。逗号分隔部门ID列表，命中即放行；为空时不限制", "")]
    public String? DepartmentIds { get => _DepartmentIds; set { if (OnPropertyChanging("DepartmentIds", value)) { _DepartmentIds = value; OnPropertyChanged("DepartmentIds"); } } }

    private String? _ProjectIds;
    /// <summary>项目组。逗号分隔项目ID列表，用户在该项目内即放行；为空时不限制</summary>
    [Category("安全")]
    [DisplayName("项目组")]
    [Description("项目组。逗号分隔项目ID列表，用户在该项目内即放行；为空时不限制")]
    [DataObjectField(false, false, true, 500)]
    [BindColumn("ProjectIds", "项目组。逗号分隔项目ID列表，用户在该项目内即放行；为空时不限制", "")]
    public String? ProjectIds { get => _ProjectIds; set { if (OnPropertyChanging("ProjectIds", value)) { _ProjectIds = value; OnPropertyChanged("ProjectIds"); } } }

    private Int32 _Source;
    /// <summary>来源。0=人工配置，1=AI起草后人工确认</summary>
    [DisplayName("来源")]
    [Description("来源。0=人工配置，1=AI起草后人工确认")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("Source", "来源。0=人工配置，1=AI起草后人工确认", "")]
    public Int32 Source { get => _Source; set { if (OnPropertyChanging("Source", value)) { _Source = value; OnPropertyChanged("Source"); } } }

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
            "Name" => _Name,
            "DisplayName" => _DisplayName,
            "Description" => _Description,
            "ConnectorKind" => _ConnectorKind,
            "ConnectorId" => _ConnectorId,
            "ToolType" => _ToolType,
            "Parameters" => _Parameters,
            "Operation" => _Operation,
            "Enable" => _Enable,
            "Sort" => _Sort,
            "Triggers" => _Triggers,
            "AssistantTriggers" => _AssistantTriggers,
            "RoleIds" => _RoleIds,
            "DepartmentIds" => _DepartmentIds,
            "ProjectIds" => _ProjectIds,
            "Source" => _Source,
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
                case "Name": _Name = Convert.ToString(value); break;
                case "DisplayName": _DisplayName = Convert.ToString(value); break;
                case "Description": _Description = Convert.ToString(value); break;
                case "ConnectorKind": _ConnectorKind = value.ToInt(); break;
                case "ConnectorId": _ConnectorId = value.ToInt(); break;
                case "ToolType": _ToolType = value.ToInt(); break;
                case "Parameters": _Parameters = Convert.ToString(value); break;
                case "Operation": _Operation = Convert.ToString(value); break;
                case "Enable": _Enable = value.ToBoolean(); break;
                case "Sort": _Sort = value.ToInt(); break;
                case "Triggers": _Triggers = Convert.ToString(value); break;
                case "AssistantTriggers": _AssistantTriggers = Convert.ToString(value); break;
                case "RoleIds": _RoleIds = Convert.ToString(value); break;
                case "DepartmentIds": _DepartmentIds = Convert.ToString(value); break;
                case "ProjectIds": _ProjectIds = Convert.ToString(value); break;
                case "Source": _Source = value.ToInt(); break;
                case "CreateUserID": _CreateUserID = value.ToInt(); break;
                case "CreateIP": _CreateIP = Convert.ToString(value); break;
                case "CreateTime": _CreateTime = value.ToDateTime(); break;
                case "UpdateUserID": _UpdateUserID = value.ToInt(); break;
                case "UpdateIP": _UpdateIP = Convert.ToString(value); break;
                case "UpdateTime": _UpdateTime = value.ToDateTime(); break;
                case "Remark": _Remark = Convert.ToString(value); break;
                default: base[name] = value; break;
            }
        }
    }
    #endregion

    #region 关联映射
    #endregion

    #region 扩展查询
    /// <summary>根据编号查找</summary>
    /// <param name="id">编号</param>
    /// <returns>实体对象</returns>
    public static CustomTool? FindById(Int32 id)
    {
        if (id < 0) return null;

        // 实体缓存
        if (Meta.Session.Count < MaxCacheCount) return Meta.Cache.Find(e => e.Id == id);

        // 单对象缓存
        return Meta.SingleCache[id];

        //return Find(_.Id == id);
    }

    /// <summary>根据工具名查找</summary>
    /// <param name="name">工具名</param>
    /// <returns>实体对象</returns>
    public static CustomTool? FindByName(String? name)
    {
        if (name == null) return null;

        // 实体缓存
        if (Meta.Session.Count < MaxCacheCount) return Meta.Cache.Find(e => e.Name.EqualIgnoreCase(name));

        // 单对象缓存
        return Meta.SingleCache.GetItemWithSlaveKey(name) as CustomTool;

        //return Find(_.Name == name);
    }

    /// <summary>根据连接器类型、连接器编号查找</summary>
    /// <param name="connectorKind">连接器类型</param>
    /// <param name="connectorId">连接器编号</param>
    /// <returns>实体列表</returns>
    public static IList<CustomTool> FindAllByConnectorKindAndConnectorId(Int32 connectorKind, Int32 connectorId)
    {
        if (connectorKind < 0) return [];
        if (connectorId < 0) return [];

        // 实体缓存
        if (Meta.Session.Count < MaxCacheCount) return Meta.Cache.FindAll(e => e.ConnectorKind == connectorKind && e.ConnectorId == connectorId);

        return FindAll(_.ConnectorKind == connectorKind & _.ConnectorId == connectorId);
    }
    #endregion

    #region 高级查询
    /// <summary>高级查询</summary>
    /// <param name="connectorKind">连接器类型。1=数据库，2=HTTP接口</param>
    /// <param name="connectorId">连接器编号。指向DbAccessConfig或HttpConnector，不可为空</param>
    /// <param name="enable">启用。默认关闭，测试运行通过后再开启</param>
    /// <param name="start">更新时间开始</param>
    /// <param name="end">更新时间结束</param>
    /// <param name="key">关键字</param>
    /// <param name="page">分页参数信息。可携带统计和数据权限扩展查询等信息</param>
    /// <returns>实体列表</returns>
    public static IList<CustomTool> Search(Int32 connectorKind, Int32 connectorId, Boolean? enable, DateTime start, DateTime end, String key, PageParameter page)
    {
        var exp = new WhereExpression();

        if (connectorKind >= 0) exp &= _.ConnectorKind == connectorKind;
        if (connectorId >= 0) exp &= _.ConnectorId == connectorId;
        if (enable != null) exp &= _.Enable == enable;
        exp &= _.UpdateTime.Between(start, end);
        if (!key.IsNullOrEmpty()) exp &= SearchWhereByKeys(key);

        return FindAll(exp, page);
    }
    #endregion

    #region 字段名
    /// <summary>取得自定义工具字段信息的快捷方式</summary>
    public partial class _
    {
        /// <summary>编号</summary>
        public static readonly Field Id = FindByName("Id");

        /// <summary>工具名。snake_case，跨内置工具与MCP工具全局唯一</summary>
        public static readonly Field Name = FindByName("Name");

        /// <summary>显示名称</summary>
        public static readonly Field DisplayName = FindByName("DisplayName");

        /// <summary>描述。给模型看的用途说明，决定模型是否选择该工具</summary>
        public static readonly Field Description = FindByName("Description");

        /// <summary>连接器类型。1=数据库，2=HTTP接口</summary>
        public static readonly Field ConnectorKind = FindByName("ConnectorKind");

        /// <summary>连接器编号。指向DbAccessConfig或HttpConnector，不可为空</summary>
        public static readonly Field ConnectorId = FindByName("ConnectorId");

        /// <summary>工具类型。1=SQL查询，2=HTTP端点</summary>
        public static readonly Field ToolType = FindByName("ToolType");

        /// <summary>参数Schema。JSON格式的函数参数定义</summary>
        public static readonly Field Parameters = FindByName("Parameters");

        /// <summary>执行配置。按工具类型的专属配置JSON，SQL模板或HTTP方法路径映射</summary>
        public static readonly Field Operation = FindByName("Operation");

        /// <summary>启用。默认关闭，测试运行通过后再开启</summary>
        public static readonly Field Enable = FindByName("Enable");

        /// <summary>排序。越大越靠前</summary>
        public static readonly Field Sort = FindByName("Sort");

        /// <summary>触发词。逗号分隔，消息命中时自动激活该工具</summary>
        public static readonly Field Triggers = FindByName("Triggers");

        /// <summary>助手触发词。逗号分隔，AI上一轮回复命中时自动激活该工具</summary>
        public static readonly Field AssistantTriggers = FindByName("AssistantTriggers");

        /// <summary>角色组。逗号分隔角色ID列表，命中即放行；为空时不限制</summary>
        public static readonly Field RoleIds = FindByName("RoleIds");

        /// <summary>部门组。逗号分隔部门ID列表，命中即放行；为空时不限制</summary>
        public static readonly Field DepartmentIds = FindByName("DepartmentIds");

        /// <summary>项目组。逗号分隔项目ID列表，用户在该项目内即放行；为空时不限制</summary>
        public static readonly Field ProjectIds = FindByName("ProjectIds");

        /// <summary>来源。0=人工配置，1=AI起草后人工确认</summary>
        public static readonly Field Source = FindByName("Source");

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

    /// <summary>取得自定义工具字段名称的快捷方式</summary>
    public partial class __
    {
        /// <summary>编号</summary>
        public const String Id = "Id";

        /// <summary>工具名。snake_case，跨内置工具与MCP工具全局唯一</summary>
        public const String Name = "Name";

        /// <summary>显示名称</summary>
        public const String DisplayName = "DisplayName";

        /// <summary>描述。给模型看的用途说明，决定模型是否选择该工具</summary>
        public const String Description = "Description";

        /// <summary>连接器类型。1=数据库，2=HTTP接口</summary>
        public const String ConnectorKind = "ConnectorKind";

        /// <summary>连接器编号。指向DbAccessConfig或HttpConnector，不可为空</summary>
        public const String ConnectorId = "ConnectorId";

        /// <summary>工具类型。1=SQL查询，2=HTTP端点</summary>
        public const String ToolType = "ToolType";

        /// <summary>参数Schema。JSON格式的函数参数定义</summary>
        public const String Parameters = "Parameters";

        /// <summary>执行配置。按工具类型的专属配置JSON，SQL模板或HTTP方法路径映射</summary>
        public const String Operation = "Operation";

        /// <summary>启用。默认关闭，测试运行通过后再开启</summary>
        public const String Enable = "Enable";

        /// <summary>排序。越大越靠前</summary>
        public const String Sort = "Sort";

        /// <summary>触发词。逗号分隔，消息命中时自动激活该工具</summary>
        public const String Triggers = "Triggers";

        /// <summary>助手触发词。逗号分隔，AI上一轮回复命中时自动激活该工具</summary>
        public const String AssistantTriggers = "AssistantTriggers";

        /// <summary>角色组。逗号分隔角色ID列表，命中即放行；为空时不限制</summary>
        public const String RoleIds = "RoleIds";

        /// <summary>部门组。逗号分隔部门ID列表，命中即放行；为空时不限制</summary>
        public const String DepartmentIds = "DepartmentIds";

        /// <summary>项目组。逗号分隔项目ID列表，用户在该项目内即放行；为空时不限制</summary>
        public const String ProjectIds = "ProjectIds";

        /// <summary>来源。0=人工配置，1=AI起草后人工确认</summary>
        public const String Source = "Source";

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
