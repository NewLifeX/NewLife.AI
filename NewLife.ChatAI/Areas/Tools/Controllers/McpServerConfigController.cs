using Microsoft.AspNetCore.Mvc;
using NewLife.ChatAI.Entity;
using NewLife;
using System.ComponentModel;
using NewLife.Cube;
using NewLife.Cube.Extensions;
using NewLife.Cube.ViewModels;
using NewLife.Log;
using NewLife.Web;
using XCode;
using XCode.Membership;
using static NewLife.ChatAI.Entity.McpServerConfig;
using NewLife.AI.Models;

namespace NewLife.ChatAI.Areas.Tools.Controllers;

/// <summary>MCP服务配置。MCP Server列表及工具发现信息</summary>
[Menu(590, true, Icon = "fa-table", LastUpdate = "20261231")]
[ToolsArea]
public class McpServerConfigController : EntityController<McpServerConfig>
{
    static McpServerConfigController()
    {
        LogOnChange = true;

        //ListFields.RemoveField("Id", "Creator");
        ListFields.RemoveCreateField().RemoveRemarkField();

        {
            var df = ListFields.AddListField("Audit", null, "Enable");
            df.DisplayName = "审计日志";
            df.Url = "/Admin/Log?category=" + Uri.EscapeDataString(Localization.Translate(McpServerConfig.Meta.Table.DataTable.DisplayName)) + "&linkid={Id}";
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
        //    df.DataVisible = e => (e as McpServerConfig).Devices > 0;
        //    df.Target = "_frame";
        //}
        //{
        //    var df = ListFields.GetField("Kind") as ListField;
        //    df.GetValue = e => ((Int32)(e as McpServerConfig).Kind).ToString("X4");
        //}
        //ListFields.TraceUrl("TraceId");
    }

    //private readonly ITracer _tracer;

    //public McpServerConfigController(ITracer tracer)
    //{
    //    _tracer = tracer;
    //}

    /// <summary>保存前校验。编辑时令牌留空则沿用原值</summary>
    /// <param name="entity">实体</param>
    /// <param name="type">操作类型</param>
    /// <param name="post">是否提交阶段</param>
    /// <returns></returns>
    protected override Boolean Valid(McpServerConfig entity, DataObjectMethodType type, Boolean post)
    {
        if (post && type == DataObjectMethodType.Update && entity.AuthToken.IsNullOrEmpty())
        {
            var old = McpServerConfig.FindById(entity.Id);
            if (old != null) entity.AuthToken = old.AuthToken;
        }

        return base.Valid(entity, type, post);
    }

    /// <summary>高级搜索。列表页查询、导出Excel、导出Json、分享页等使用</summary>
    /// <param name="p">分页器。包含分页排序参数，以及Http请求参数</param>
    /// <returns></returns>
    protected override IEnumerable<McpServerConfig> Search(Pager p)
    {
        var transportType = (McpTransportType)p["transportType"].ToInt(-1);
        var enable = p["enable"]?.ToBoolean();

        var start = p["dtStart"].ToDateTime();
        var end = p["dtEnd"].ToDateTime();

        return McpServerConfig.Search(transportType, enable, start, end, p["Q"], p);
    }
}