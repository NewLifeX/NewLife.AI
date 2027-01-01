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
        // 连接字符串等敏感字段不进入默认变更日志，改用字段级摘要审计
        LogOnChange = false;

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

    /// <summary>新增后记录连接配置审计摘要</summary>
    /// <param name="entity">新增后的连接</param>
    /// <returns>受影响行数</returns>
    protected override Int32 OnInsert(DbAccessConfig entity)
    {
        var rs = base.OnInsert(entity);
        if (rs > 0) ConnectionMetadataAuditService.WriteInsert(entity);
        return rs;
    }

    /// <summary>修改后记录字段级审计摘要，不记录连接字符串</summary>
    /// <param name="entity">修改后的连接</param>
    /// <returns>受影响行数</returns>
    protected override Int32 OnUpdate(DbAccessConfig entity)
    {
        var oldValues = ConnectionMetadataAuditService.CaptureChanges(entity);
        var rs = base.OnUpdate(entity);
        if (rs > 0) ConnectionMetadataAuditService.WriteUpdate(entity, "修改", oldValues);
        return rs;
    }

    /// <summary>删除后记录连接配置审计摘要</summary>
    /// <param name="entity">被删除的连接</param>
    /// <returns>受影响行数</returns>
    protected override Int32 OnDelete(DbAccessConfig entity)
    {
        var oldValues = ConnectionMetadataAuditService.Snapshot(entity);
        var rs = base.OnDelete(entity);
        if (rs > 0) ConnectionMetadataAuditService.WriteDelete(entity, "删除", oldValues);
        return rs;
    }

    /// <summary>批量启用或停用数据库连接，并逐连接写入审计摘要</summary>
    /// <param name="isEnable">是否启用</param>
    /// <param name="reason">操作原因</param>
    /// <returns>成功更新的行数</returns>
    protected override Int32 EnableOrDisableSelect(Boolean isEnable, String? reason)
    {
        var keys = StringHelper.SplitAsInt(GetRequest("keys"), []);
        var count = 0;
        foreach (var key in keys)
        {
            var entity = DbAccessConfig.FindById(key);
            if (entity == null || entity.Enable == isEnable) continue;

            var oldValues = ConnectionMetadataAuditService.Snapshot(entity);
            entity.Enable = isEnable;
            var rs = entity.Update();
            if (rs > 0)
            {
                count += rs;
                ConnectionMetadataAuditService.WriteUpdate(entity, isEnable ? "批量启用" : "批量停用", oldValues, reason.IsNullOrWhiteSpace() ? null : "原因：" + reason.Trim());
            }
        }

        return count;
    }

    /// <summary>批量删除连接，并逐连接写入删除审计</summary>
    /// <returns></returns>
    [EntityAuthorize(PermissionFlags.Delete)]
    public override ActionResult DeleteSelect()
    {
        var keys = SelectKeys;
        var rows = keys?.Where(e => !e.IsNullOrEmpty())
            .Select(e => DbAccessConfig.FindById(e.ToInt()))
            .Where(e => e != null)
            .Cast<DbAccessConfig>()
            .DistinctBy(e => e.Id)
            .ToList() ?? [];
        var snapshots = rows.ToDictionary(e => e.Id, e => ConnectionMetadataAuditService.Snapshot(e));
        var rs = base.DeleteSelect();
        foreach (var row in rows)
            ConnectionMetadataAuditService.WriteDelete(row, "删除", snapshots[row.Id]);
        return rs;
    }

    /// <summary>删除全部连接，并记录数量摘要</summary>
    /// <returns></returns>
    [EntityAuthorize(PermissionFlags.Delete)]
    public override ActionResult DeleteAll()
    {
        var before = DbAccessConfig.FindCount();
        var rs = base.DeleteAll();
        var count = before - DbAccessConfig.FindCount();
        if (count > 0) ConnectionMetadataAuditService.WriteAudit("删除全部", $"删除 {count} 个数据库连接");
        return rs;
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
        var enableLearning = p["enableLearning"]?.ToBoolean();

        var start = p["dtStart"].ToDateTime();
        var end = p["dtEnd"].ToDateTime();

        return DbAccessConfig.Search(enable, (DbOpenModes)openMode, enableLearning, start, end, p["Q"], p);
    }
}