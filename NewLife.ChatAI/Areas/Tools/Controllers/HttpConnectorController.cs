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
using static NewLife.ChatAI.Entity.HttpConnector;

namespace NewLife.ChatAI.Areas.Tools.Controllers;

/// <summary>HTTP连接。外部WebAPI服务的连接配置，供自定义工具调用</summary>
[Menu(570, true, Icon = "fa-table", LastUpdate = "20261231")]
[ToolsArea]
public class HttpConnectorController : EntityController<HttpConnector>
{
    static HttpConnectorController()
    {
        //LogOnChange = true;

        //ListFields.RemoveField("Id", "Creator");
        ListFields.RemoveCreateField().RemoveRemarkField();

        //{
        //    var df = ListFields.GetField("Code") as ListField;
        //    df.Url = "?code={Code}";
        //    df.Target = "_blank";
        //}
        //{
        //    var df = ListFields.AddListField("devices", null, "Onlines");
        //    df.DisplayName = "查看设备";
        //    df.Url = "Device?groupId={Id}";
        //    df.DataVisible = e => (e as HttpConnector).Devices > 0;
        //    df.Target = "_frame";
        //}
        //{
        //    var df = ListFields.GetField("Kind") as ListField;
        //    df.GetValue = e => ((Int32)(e as HttpConnector).Kind).ToString("X4");
        //}
        //ListFields.TraceUrl("TraceId");
    }

    //private readonly ITracer _tracer;

    //public HttpConnectorController(ITracer tracer)
    //{
    //    _tracer = tracer;
    //}

    /// <summary>保存前校验。编辑时令牌留空则沿用原值</summary>
    /// <param name="entity">实体</param>
    /// <param name="type">操作类型</param>
    /// <param name="post">是否提交阶段</param>
    /// <returns></returns>
    protected override Boolean Valid(HttpConnector entity, DataObjectMethodType type, Boolean post)
    {
        if (post && type == DataObjectMethodType.Update && entity.AuthToken.IsNullOrEmpty())
        {
            var old = HttpConnector.FindById(entity.Id);
            if (old != null) entity.AuthToken = old.AuthToken;
        }

        return base.Valid(entity, type, post);
    }

    /// <summary>高级搜索。列表页查询、导出Excel、导出Json、分享页等使用</summary>
    /// <param name="p">分页器。包含分页排序参数，以及Http请求参数</param>
    /// <returns></returns>
    protected override IEnumerable<HttpConnector> Search(Pager p)
    {
        var enable = p["enable"]?.ToBoolean();
        var networkPolicy = p["networkPolicy"]?.ToBoolean();

        var start = p["dtStart"].ToDateTime();
        var end = p["dtEnd"].ToDateTime();

        return HttpConnector.Search(enable, networkPolicy, start, end, p["Q"], p);
    }
}