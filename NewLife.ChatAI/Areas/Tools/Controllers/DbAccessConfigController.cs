using Microsoft.AspNetCore.Mvc;
using NewLife.ChatAI.Entity;
using NewLife;
using NewLife.Cube;
using NewLife.Cube.Extensions;
using NewLife.Cube.ViewModels;
using NewLife.Log;
using NewLife.Web;
using XCode.Membership;
using static NewLife.ChatAI.Entity.DbAccessConfig;

namespace NewLife.ChatAI.Areas.Tools.Controllers;

/// <summary>数据库访问配置。控制AI工具可访问的数据库表，支持白名单/黑名单和按角色授权</summary>
[Menu(580, true, Icon = "fa-table", LastUpdate = "20261231")]
[ToolsArea]
public class DbAccessConfigController : EntityController<DbAccessConfig>
{
    static DbAccessConfigController()
    {
        LogOnChange = true;

        //ListFields.RemoveField("Id", "Creator");
        ListFields.RemoveCreateField().RemoveRemarkField();
        ListFields.RemoveField("ConnString");
        SearchFields.RemoveField("ConnString");

        SearchFields.AddField("OpenMode");

        {
            var df = ListFields.AddListField("TableSchemas", null, "Enable");
            df.DisplayName = "表元数据";
            df.Url = "/Tools/DbTableSchema?configId={Id}";
            df.GetValue = e => Localization.Translate("Manage");
        }
        {
            var df = ListFields.AddListField("SyncSchemas", null, "Enable");
            df.DisplayName = "同步表结构";
            df.Url = "/Tools/DbTableSchema/SyncConnection?configId={Id}";
            df.DataAction = "action";
            df.GetValue = e => Localization.Translate("Sync");
        }
        {
            var df = ListFields.AddListField("Audit", null, "Enable");
            df.DisplayName = "审计日志";
            df.Url = "/Admin/Log?category=" + Uri.EscapeDataString(Localization.Translate(DbAccessConfig.Meta.Table.DataTable.DisplayName)) + "&linkid={Id}";
        }

        //{
        //    var df = ListFields.GetField("Code") as ListField;
        //    df.Url = "?code={Code}";
        //    df.Target = "_blank";
        //}
        //{
        //    var df = ListFields.AddListField("devices", null, "Onlines");
        //    df.DisplayName = "查看设备";
        //    df.Url = "Device?groupId={Id}";
        //    df.DataVisible = e => (e as DbAccessConfig).Devices > 0;
        //    df.Target = "_frame";
        //}
        //{
        //    var df = ListFields.GetField("Kind") as ListField;
        //    df.GetValue = e => ((Int32)(e as DbAccessConfig).Kind).ToString("X4");
        //}
        //ListFields.TraceUrl("TraceId");
    }

    //private readonly ITracer _tracer;

    //public DbAccessConfigController(ITracer tracer)
    //{
    //    _tracer = tracer;
    //}

    /// <summary>高级搜索。列表页查询、导出Excel、导出Json、分享页等使用</summary>
    /// <param name="p">分页器。包含分页排序参数，以及Http请求参数</param>
    /// <returns></returns>
    protected override IEnumerable<DbAccessConfig> Search(Pager p)
    {
        var enable = p["enable"]?.ToBoolean();
        var openMode = p["openMode"].ToInt(-1);

        var start = p["dtStart"].ToDateTime();
        var end = p["dtEnd"].ToDateTime();

        return DbAccessConfig.Search(enable, openMode >= 0 ? (DbOpenModes)openMode : null, start, end, p["Q"], p);
    }
}