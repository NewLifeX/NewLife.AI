using Microsoft.AspNetCore.Mvc;
using NewLife.AI.Tools;
using NewLife.Cube;
using NewLife.Cube.ViewModels;
using NewLife.Log;
using NewLife.Web;
using XCode.Membership;

namespace NewLife.ChatAI.Areas.Tools.Controllers;

/// <summary>内置工具。系统内置的.NET工具函数，启动时自动扫描注册，管理员可在后台管理</summary>
[Menu(600, true, Icon = "fa-table", LastUpdate = "20261231")]
[ToolsArea]
public class NativeToolController(ToolRegistry registry) : EntityController<NativeTool>
{
    static NativeToolController()
    {
        LogOnChange = true;

        ListFields.RemoveField("ClassName", "RoleIds", "DepartmentIds", "Providers", "Endpoint", "ApiKey", "AssistantTriggers");
        ListFields.RemoveCreateField().RemoveRemarkField();

        // 展示期翻译：数据库持久化英文源文（DisplayName 同时是 @引用 的匹配键），列表按当前语言渲染
        {
            var df = ListFields.GetField("DisplayName") as ListField;
            if (df != null) df.GetValue = e => Localization.Translate((e as NativeTool)?.DisplayName);
        }
        {
            var df = ListFields.GetField("Description") as ListField;
            if (df != null) df.GetValue = e => Localization.Translate((e as NativeTool)?.Description);
        }

        {
            var df = ListFields.AddListField("Audit", null, "Enable");
            df.DisplayName = "审计日志";
            df.Url = "/Admin/Log?category=" + Uri.EscapeDataString(Localization.Translate(NativeTool.Meta.Table.DataTable.DisplayName)) + "&linkid={Id}";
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
        //    df.DataVisible = e => (e as NativeTool).Devices > 0;
        //    df.Target = "_frame";
        //}
        //{
        //    var df = ListFields.GetField("Kind") as ListField;
        //    df.GetValue = e => ((Int32)(e as NativeTool).Kind).ToString("X4");
        //}
        //ListFields.TraceUrl("TraceId");
    }

    //private readonly ITracer _tracer;

    //public NativeToolController(ITracer tracer)
    //{
    //    _tracer = tracer;
    //}

    /// <summary>重新扫描并同步所有内置工具元数据到数据库。可在修改工具代码后手动触发，无需重启应用</summary>
    /// <returns></returns>
    [EntityAuthorize(PermissionFlags.Update)]
    public ActionResult Resync()
    {
        var count = registry.SyncNativeTools(NativeTool.FindByName, static e => e.Save(), XTrace.WriteException);
        XTrace.WriteLine("Manual built-in tool rescan triggered, {0} tools processed", count);
        return JsonRefresh(Localization.Translate("Rescan completed, {0} tools processed", count));
    }

    /// <summary>高级搜索。列表页查询、导出Excel、导出Json、分享页等使用</summary>
    /// <param name="p">分页器。包含分页排序参数，以及Http请求参数</param>
    /// <returns></returns>
    protected override IEnumerable<NativeTool> Search(Pager p)
    {
        var enable = p["enable"]?.ToBoolean();
        var isSystem = p["isSystem"]?.ToBoolean();
        var isLocked = p["isLocked"]?.ToBoolean();

        var start = p["dtStart"].ToDateTime();
        var end = p["dtEnd"].ToDateTime();

        return NativeTool.Search(p["category"], enable, isSystem, isLocked, start, end, p["Q"], p);
    }
}