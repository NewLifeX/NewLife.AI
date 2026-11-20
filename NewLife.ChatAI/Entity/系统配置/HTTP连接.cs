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

/// <summary>HTTP连接。外部WebAPI服务的连接配置，供自定义工具调用</summary>
[Serializable]
[DataObject]
[Description("HTTP连接。外部WebAPI服务的连接配置，供自定义工具调用")]
[BindIndex("IU_HttpConnector_Name", true, "Name")]
[BindIndex("IX_HttpConnector_Enable", false, "Enable")]
[BindTable("HttpConnector", Description = "HTTP连接。外部WebAPI服务的连接配置，供自定义工具调用", ConnName = "ChatAI", DbType = DatabaseType.None)]
public partial class HttpConnector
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
    /// <summary>连接名。工具引用的唯一标识，如 erp_api</summary>
    [DisplayName("连接名")]
    [Description("连接名。工具引用的唯一标识，如 erp_api")]
    [DataObjectField(false, false, true, 50)]
    [BindColumn("Name", "连接名。工具引用的唯一标识，如 erp_api", "", Master = true)]
    public String? Name { get => _Name; set { if (OnPropertyChanging("Name", value)) { _Name = value; OnPropertyChanged("Name"); } } }

    private String? _DisplayName;
    /// <summary>显示名称</summary>
    [DisplayName("显示名称")]
    [Description("显示名称")]
    [DataObjectField(false, false, true, 50)]
    [BindColumn("DisplayName", "显示名称", "")]
    public String? DisplayName { get => _DisplayName; set { if (OnPropertyChanging("DisplayName", value)) { _DisplayName = value; OnPropertyChanged("DisplayName"); } } }

    private String? _BaseUrl;
    /// <summary>基础地址。如 https://erp.example.com/api</summary>
    [DisplayName("基础地址")]
    [Description("基础地址。如 https://erp.example.com/api")]
    [DataObjectField(false, false, true, 500)]
    [BindColumn("BaseUrl", "基础地址。如 https://erp.example.com/api", "", ItemType = "url")]
    public String? BaseUrl { get => _BaseUrl; set { if (OnPropertyChanging("BaseUrl", value)) { _BaseUrl = value; OnPropertyChanged("BaseUrl"); } } }

    private String? _AuthType;
    /// <summary>认证类型。None/Bearer/ApiKey/Basic</summary>
    [DisplayName("认证类型")]
    [Description("认证类型。None/Bearer/ApiKey/Basic")]
    [DataObjectField(false, false, true, 50)]
    [BindColumn("AuthType", "认证类型。None/Bearer/ApiKey/Basic", "")]
    public String? AuthType { get => _AuthType; set { if (OnPropertyChanging("AuthType", value)) { _AuthType = value; OnPropertyChanged("AuthType"); } } }

    private String? _AuthToken;
    /// <summary>认证令牌。按认证类型组装到请求头；加密存储，编辑时留空沿用原值，列表与搜索不显示</summary>
    [DisplayName("认证令牌")]
    [Description("认证令牌。按认证类型组装到请求头；加密存储，编辑时留空沿用原值，列表与搜索不显示")]
    [DataObjectField(false, false, true, 1000)]
    [BindColumn("AuthToken", "认证令牌。按认证类型组装到请求头；加密存储，编辑时留空沿用原值，列表与搜索不显示", "", ShowIn = "Auto,-List,-Search")]
    public String? AuthToken { get => _AuthToken; set { if (OnPropertyChanging("AuthToken", value)) { _AuthToken = value; OnPropertyChanged("AuthToken"); } } }

    private String? _Headers;
    /// <summary>公共请求头。JSON格式，值支持 {name} 参数占位与 {auth} 连接器令牌占位</summary>
    [DisplayName("公共请求头")]
    [Description("公共请求头。JSON格式，值支持 {name} 参数占位与 {auth} 连接器令牌占位")]
    [DataObjectField(false, false, true, -1)]
    [BindColumn("Headers", "公共请求头。JSON格式，值支持 {name} 参数占位与 {auth} 连接器令牌占位", "", ItemType = "json", ShowIn = "Auto,-List,-Search")]
    public String? Headers { get => _Headers; set { if (OnPropertyChanging("Headers", value)) { _Headers = value; OnPropertyChanged("Headers"); } } }

    private Int32 _Timeout;
    /// <summary>超时。单位秒</summary>
    [DisplayName("超时")]
    [Description("超时。单位秒")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("Timeout", "超时。单位秒", "", DefaultValue = "15")]
    public Int32 Timeout { get => _Timeout; set { if (OnPropertyChanging("Timeout", value)) { _Timeout = value; OnPropertyChanged("Timeout"); } } }

    private Boolean _NetworkPolicy;
    /// <summary>网络策略。启用时受URL安全策略约束，禁止访问内网与回环地址</summary>
    [DisplayName("网络策略")]
    [Description("网络策略。启用时受URL安全策略约束，禁止访问内网与回环地址")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("NetworkPolicy", "网络策略。启用时受URL安全策略约束，禁止访问内网与回环地址", "", DefaultValue = "true")]
    public Boolean NetworkPolicy { get => _NetworkPolicy; set { if (OnPropertyChanging("NetworkPolicy", value)) { _NetworkPolicy = value; OnPropertyChanged("NetworkPolicy"); } } }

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
            "Name" => _Name,
            "DisplayName" => _DisplayName,
            "BaseUrl" => _BaseUrl,
            "AuthType" => _AuthType,
            "AuthToken" => _AuthToken,
            "Headers" => _Headers,
            "Timeout" => _Timeout,
            "NetworkPolicy" => _NetworkPolicy,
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
                case "Name": _Name = Convert.ToString(value); break;
                case "DisplayName": _DisplayName = Convert.ToString(value); break;
                case "BaseUrl": _BaseUrl = Convert.ToString(value); break;
                case "AuthType": _AuthType = Convert.ToString(value); break;
                case "AuthToken": _AuthToken = Convert.ToString(value); break;
                case "Headers": _Headers = Convert.ToString(value); break;
                case "Timeout": _Timeout = value.ToInt(); break;
                case "NetworkPolicy": _NetworkPolicy = value.ToBoolean(); break;
                case "Enable": _Enable = value.ToBoolean(); break;
                case "Sort": _Sort = value.ToInt(); break;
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
    public static HttpConnector? FindById(Int32 id)
    {
        if (id < 0) return null;

        // 实体缓存
        if (Meta.Session.Count < MaxCacheCount) return Meta.Cache.Find(e => e.Id == id);

        // 单对象缓存
        return Meta.SingleCache[id];

        //return Find(_.Id == id);
    }

    /// <summary>根据连接名查找</summary>
    /// <param name="name">连接名</param>
    /// <returns>实体对象</returns>
    public static HttpConnector? FindByName(String? name)
    {
        if (name == null) return null;

        // 实体缓存
        if (Meta.Session.Count < MaxCacheCount) return Meta.Cache.Find(e => e.Name.EqualIgnoreCase(name));

        // 单对象缓存
        return Meta.SingleCache.GetItemWithSlaveKey(name) as HttpConnector;

        //return Find(_.Name == name);
    }
    #endregion

    #region 高级查询
    /// <summary>高级查询</summary>
    /// <param name="enable">启用</param>
    /// <param name="networkPolicy">网络策略。启用时受URL安全策略约束，禁止访问内网与回环地址</param>
    /// <param name="start">更新时间开始</param>
    /// <param name="end">更新时间结束</param>
    /// <param name="key">关键字</param>
    /// <param name="page">分页参数信息。可携带统计和数据权限扩展查询等信息</param>
    /// <returns>实体列表</returns>
    public static IList<HttpConnector> Search(Boolean? enable, Boolean? networkPolicy, DateTime start, DateTime end, String key, PageParameter page)
    {
        var exp = new WhereExpression();

        if (enable != null) exp &= _.Enable == enable;
        if (networkPolicy != null) exp &= _.NetworkPolicy == networkPolicy;
        exp &= _.UpdateTime.Between(start, end);
        if (!key.IsNullOrEmpty()) exp &= SearchWhereByKeys(key);

        return FindAll(exp, page);
    }
    #endregion

    #region 字段名
    /// <summary>取得HTTP连接字段信息的快捷方式</summary>
    public partial class _
    {
        /// <summary>编号</summary>
        public static readonly Field Id = FindByName("Id");

        /// <summary>连接名。工具引用的唯一标识，如 erp_api</summary>
        public static readonly Field Name = FindByName("Name");

        /// <summary>显示名称</summary>
        public static readonly Field DisplayName = FindByName("DisplayName");

        /// <summary>基础地址。如 https://erp.example.com/api</summary>
        public static readonly Field BaseUrl = FindByName("BaseUrl");

        /// <summary>认证类型。None/Bearer/ApiKey/Basic</summary>
        public static readonly Field AuthType = FindByName("AuthType");

        /// <summary>认证令牌。按认证类型组装到请求头；加密存储，编辑时留空沿用原值，列表与搜索不显示</summary>
        public static readonly Field AuthToken = FindByName("AuthToken");

        /// <summary>公共请求头。JSON格式，值支持 {name} 参数占位与 {auth} 连接器令牌占位</summary>
        public static readonly Field Headers = FindByName("Headers");

        /// <summary>超时。单位秒</summary>
        public static readonly Field Timeout = FindByName("Timeout");

        /// <summary>网络策略。启用时受URL安全策略约束，禁止访问内网与回环地址</summary>
        public static readonly Field NetworkPolicy = FindByName("NetworkPolicy");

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

    /// <summary>取得HTTP连接字段名称的快捷方式</summary>
    public partial class __
    {
        /// <summary>编号</summary>
        public const String Id = "Id";

        /// <summary>连接名。工具引用的唯一标识，如 erp_api</summary>
        public const String Name = "Name";

        /// <summary>显示名称</summary>
        public const String DisplayName = "DisplayName";

        /// <summary>基础地址。如 https://erp.example.com/api</summary>
        public const String BaseUrl = "BaseUrl";

        /// <summary>认证类型。None/Bearer/ApiKey/Basic</summary>
        public const String AuthType = "AuthType";

        /// <summary>认证令牌。按认证类型组装到请求头；加密存储，编辑时留空沿用原值，列表与搜索不显示</summary>
        public const String AuthToken = "AuthToken";

        /// <summary>公共请求头。JSON格式，值支持 {name} 参数占位与 {auth} 连接器令牌占位</summary>
        public const String Headers = "Headers";

        /// <summary>超时。单位秒</summary>
        public const String Timeout = "Timeout";

        /// <summary>网络策略。启用时受URL安全策略约束，禁止访问内网与回环地址</summary>
        public const String NetworkPolicy = "NetworkPolicy";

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
