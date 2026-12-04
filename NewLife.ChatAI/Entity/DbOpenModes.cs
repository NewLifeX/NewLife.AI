using System.ComponentModel;

namespace NewLife.ChatAI.Entity;

/// <summary>数据库连接开放级别</summary>
public enum DbOpenModes
{
    /// <summary>关闭。不对 AI 暴露任何表</summary>
    [Description("关闭")]
    Closed = 0,

    /// <summary>仅整理元数据。只开放 DbTableSchema 中启用的整理表</summary>
    [Description("仅整理元数据")]
    MetadataOnly = 1,

    /// <summary>全部表。整理元数据优先，其次代码实体，最后数据库反向工程</summary>
    [Description("全部表")]
    OpenAll = 2,
}
