using System.ComponentModel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;
using NewLife;
using NewLife.ChatAI.Services;
using NewLife.Cube;
using NewLife.Cube.Models;
using NewLife.Cube.ViewModels;
using NewLife.Log;
using NewLife.Remoting;
using NewLife.ChatAI.Entity;
using NewLife.Web;
using XCode.Membership;
using static NewLife.ChatAI.Entity.DbTableSchema;
using ILog = NewLife.Log.ILog;

namespace NewLife.ChatAI.Areas.Tools.Controllers;

/// <summary>数据库表元数据。按连接维护每张表的整理后结构，优先于代码实体与数据库反向工程</summary>
[Menu(0, false, Icon = "fa-table", LastUpdate = "20261204")]
[ToolsArea]
public class DbTableSchemaController(DbSchemaService schemaService, TableMetadataOrganizeService organizeService, ILog log) : EntityController<DbTableSchema>
{
    static DbTableSchemaController()
    {
        // 表结构 XML 体积大，LogOnChange 会把截断后的 XML 写入日志备注；改用 WriteAudit 记录简短摘要
        LogOnChange = false;

        ListFields.RemoveField("Id", "Xml", "WhiteColumns", "BlackColumns");
        ListFields.RemoveCreateField().RemoveUpdateField().RemoveRemarkField();

        AddFormFields.RemoveField("Xml", "Description", "SyncTime", "UsageGuide", "SqlExample");
        EditFormFields.RemoveField("Description", "SyncTime");
        if (EditFormFields.GetField("Xml") == null) EditFormFields.AddField("Xml");
        if (EditFormFields.GetField("UsageGuide") is FormField guideField) guideField.ReadOnly = true;
        if (EditFormFields.GetField("SqlExample") is FormField sqlField) sqlField.ReadOnly = true;

        if (ListFields.GetField("ConfigId") is ListField cf)
        {
            cf.Header = "连接";
            cf.GetValue = e => ((DbTableSchema)e).Config?.ConnName;
        }
        if (ListFields.GetField("UsageGuide") is ListField guideList)
        {
            guideList.Header = "使用说明";
            guideList.GetValue = e => FormatPreview(((DbTableSchema)e).UsageGuide, 80);
        }
        if (ListFields.GetField("SqlExample") is ListField sqlList)
        {
            sqlList.Header = "SQL示例";
            sqlList.GetValue = e => FormatPreview(((DbTableSchema)e).SqlExample, 80);
        }

        {
            var df = ListFields.AddListField("Columns", null, "Enable");
            df.DisplayName = "字段边界";
            df.Url = "/Tools/DbTableSchema/Columns?id={Id}";
            df.GetValue = e => Localization.Translate("Manage");
        }
        {
            var df = ListFields.AddListField("Sync", null, "Enable");
            df.DisplayName = "刷新结构";
            df.Url = "/Tools/DbTableSchema/SyncRow?id={Id}&overwriteDescriptions=false";
            df.DataAction = "action";
            df.GetValue = e => Localization.Translate("Sync");
        }
        {
            var df = ListFields.AddListField("Organize", null, "Enable");
            df.DisplayName = "AI整理";
            df.Url = "/Tools/DbTableSchema/OrganizeRow?id={Id}&overwriteExisting=false";
            df.DataAction = "action";
            df.GetValue = e => Localization.Translate("Organize");
        }
        {
            var df = ListFields.AddListField("Audit", null, "Enable");
            df.DisplayName = "审计日志";
            df.Url = "/Admin/Log?category=" + Uri.EscapeDataString(Localization.Translate(DbTableSchema.Meta.Table.DataTable.DisplayName)) + "&linkid={Id}";
        }
    }

    /// <summary>高级搜索。列表页查询、导出Excel、导出Json、分享页等使用</summary>
    /// <param name="p">分页器。包含分页排序参数，以及Http请求参数</param>
    /// <returns></returns>
    protected override IEnumerable<DbTableSchema> Search(Pager p)
    {
        var configId = p["configId"].ToInt(-1);
        var enable = p["enable"]?.ToBoolean();
        var isLocked = p["isLocked"]?.ToBoolean();

        var start = p["dtStart"].ToDateTime();
        var end = p["dtEnd"].ToDateTime();

        return DbTableSchema.Search(configId, enable, isLocked, start, end, p["Q"], p);
    }

    /// <summary>新增时如果只填了表名，自动从数据库导入结构 XML</summary>
    /// <param name="entity">待插入实体</param>
    /// <returns>受影响行数</returns>
    protected override Int32 OnInsert(DbTableSchema entity)
    {
        if (entity.Xml.IsNullOrWhiteSpace() && !entity.TableName.IsNullOrWhiteSpace())
        {
            var cfg = DbAccessConfig.FindById(entity.ConfigId);
            if (cfg == null) throw new InvalidOperationException(Localization.Translate("A database connection is required"));

            entity.Xml = schemaService.ExportTableXml(cfg.ConnName, entity.TableName);
            if (entity.Xml.IsNullOrWhiteSpace())
                throw new InvalidOperationException(Localization.Translate("Table [{0}] does not exist in connection [{1}]", entity.TableName, cfg.ConnName));
        }

        var rs = base.OnInsert(entity);
        if (rs > 0) TableMetadataAuditService.WriteInsert(entity);
        return rs;
    }

    /// <summary>修改后记录审计摘要</summary>
    /// <param name="entity">待更新实体</param>
    /// <returns>受影响行数</returns>
    protected override Int32 OnUpdate(DbTableSchema entity)
    {
        var oldValues = TableMetadataAuditService.CaptureChanges(entity);
        var rs = base.OnUpdate(entity);
        if (rs > 0) TableMetadataAuditService.WriteUpdate(entity, "修改", oldValues);
        return rs;
    }

    /// <summary>删除后记录审计摘要</summary>
    /// <param name="entity">待删除实体</param>
    /// <returns>受影响行数</returns>
    protected override Int32 OnDelete(DbTableSchema entity)
    {
        var oldValues = TableMetadataAuditService.Snapshot(entity);
        var id = entity.Id;
        var rs = base.OnDelete(entity);
        if (rs > 0) TableMetadataAuditService.WriteDelete(entity, "删除", oldValues, linkId: id);
        return rs;
    }

    /// <summary>批量删除选中表元数据</summary>
    /// <returns></returns>
    [EntityAuthorize(PermissionFlags.Delete)]
    public override ActionResult DeleteSelect()
    {
        var keys = SelectKeys;
        var rows = keys?.Where(e => !e.IsNullOrEmpty())
            .Select(e => DbTableSchema.FindById(e.ToInt()))
            .Where(e => e != null)
            .Cast<DbTableSchema>()
            .DistinctBy(e => e.Id)
            .ToList() ?? [];
        var snapshots = rows.ToDictionary(e => e.Id, e => TableMetadataAuditService.Snapshot(e));
        var rs = base.DeleteSelect();
        foreach (var row in rows)
        {
            TableMetadataAuditService.WriteDelete(row, "删除", snapshots[row.Id], "批量删除");
        }

        return rs;
    }

    /// <summary>删除全部表元数据</summary>
    /// <returns></returns>
    [EntityAuthorize(PermissionFlags.Delete)]
    public override ActionResult DeleteAll()
    {
        var before = DbTableSchema.FindCount();
        var rs = base.DeleteAll();
        var count = before - DbTableSchema.FindCount();
        if (count > 0) TableMetadataAuditService.WriteAudit("删除全部", $"删除 {count} 张表的元数据");

        return rs;
    }

    /// <summary>批量启用或禁用表元数据，并逐表写入字段级审计</summary>
    /// <param name="isEnable">是否启用</param>
    /// <param name="reason">操作原因</param>
    /// <returns>成功更新的行数</returns>
    protected override Int32 EnableOrDisableSelect(Boolean isEnable, String? reason)
    {
        var keys = StringHelper.SplitAsInt(GetRequest("keys"), []);
        if (keys.Length == 0)
            throw new ApiException((Int32)CubeCode.ParamError, Localization.Translate("Please select table metadata first!"));

        var count = 0;
        foreach (var key in keys)
        {
            var entity = DbTableSchema.FindById(key);
            if (entity == null || !OnSetField(entity, nameof(DbTableSchema.Enable), isEnable)) continue;

            var oldValues = TableMetadataAuditService.CaptureChanges(entity);
            var rs = entity.Update();
            if (rs > 0)
            {
                count += rs;
                TableMetadataAuditService.WriteUpdate(entity, isEnable ? "批量启用" : "批量禁用", oldValues, reason.IsNullOrWhiteSpace() ? null : "原因：" + reason.Trim());
            }
        }

        return count;
    }

    /// <summary>批量锁定选中的表元数据，锁定后 AI 整理跳过这些表</summary>
    /// <returns>操作结果</returns>
    [EntityAuthorize(PermissionFlags.Update)]
    public ActionResult LockSelect() => SetLockSelect(true);

    /// <summary>批量解锁选中的表元数据</summary>
    /// <returns>操作结果</returns>
    [EntityAuthorize(PermissionFlags.Update)]
    public ActionResult UnlockSelect() => SetLockSelect(false);

    /// <summary>批量修改表元数据的 AI 锁定状态并逐表写入审计</summary>
    /// <param name="isLocked">是否锁定</param>
    /// <returns>操作结果</returns>
    private ActionResult SetLockSelect(Boolean isLocked)
    {
        var ids = SelectKeys;
        if (ids == null || ids.Length == 0) return JsonRefresh(Localization.Translate("Please select table metadata first!"));

        var count = 0;
        foreach (var id in ids.Distinct())
        {
            var entity = DbTableSchema.FindById(id.ToInt());
            if (entity == null || entity.IsLocked == isLocked) continue;

            var oldValues = TableMetadataAuditService.Snapshot(entity);
            entity.IsLocked = isLocked;
            var rs = entity.Update();
            if (rs > 0)
            {
                count += rs;
                TableMetadataAuditService.WriteUpdate(entity, isLocked ? "批量锁定" : "批量解锁", oldValues);
            }
        }

        var message = isLocked ? Localization.Translate("Locked {0} tables", count) : Localization.Translate("Unlocked {0} tables", count);
        return JsonRefresh(message);
    }

    /// <summary>拦截会绕过字段校验和审计的批量导入</summary>
    /// <param name="file">上传文件</param>
    /// <returns>拒绝导入的结果</returns>
    [HttpPost]
    [EntityAuthorize(PermissionFlags.Insert)]
    public override IActionResult ImportFile(IFormFile file)
        => Json(500, Localization.Translate("Table metadata does not support bulk import; use structure sync or AI organize"));

    /// <summary>拦截已过时的 Excel 导入入口</summary>
    /// <param name="file">上传文件</param>
    /// <returns>拒绝导入的结果</returns>
    [HttpPost]
    [EntityAuthorize(PermissionFlags.Insert)]
    [Obsolete("=>ImportFile")]
    public override ActionResult ImportExcel(IFormFile file)
        => Json(500, Localization.Translate("Table metadata does not support bulk import; use structure sync or AI organize"));

    /// <summary>拦截会绕过校验和审计的清空与还原操作</summary>
    /// <param name="act">高级动作</param>
    /// <returns>动作结果</returns>
    public override async Task<ActionResult> Develop(String act)
    {
        if (act.EqualIgnoreCase("Clear") || act.EqualIgnoreCase("Restore"))
            return Json(500, Localization.Translate("Table metadata does not support clearing or restoring; use structure sync or AI organize"));

        return await base.Develop(act);
    }

    #region 同步
    /// <summary>刷新单张表的结构</summary>
    /// <param name="id">元数据编号</param>
    /// <param name="overwriteDescriptions">是否覆盖已有说明</param>
    /// <returns></returns>
    [EntityAuthorize(PermissionFlags.Update)]
    public ActionResult SyncRow(Int32 id, Boolean overwriteDescriptions = false)
    {
        var entity = DbTableSchema.FindById(id);
        if (entity == null) return JsonRefresh(Localization.Translate("Table metadata does not exist"));

        var result = schemaService.SyncRows([entity], overwriteDescriptions);

        return JsonRefresh(result.ToString());
    }

    /// <summary>批量刷新选中的表结构</summary>
    /// <param name="overwriteDescriptions">是否覆盖已有说明</param>
    /// <returns></returns>
    [EntityAuthorize(PermissionFlags.Update)]
    public ActionResult SyncSelect(Boolean overwriteDescriptions = false)
    {
        var ids = SelectKeys;
        if (ids == null || ids.Length == 0) return JsonRefresh(Localization.Translate("Please select table metadata first!"));
        if (ids.Length > 20) return JsonRefresh(Localization.Translate("Please select no more than 20 tables at a time"));

        var rows = ids.Select(e => DbTableSchema.FindById(e.ToInt())).Where(e => e != null).Cast<DbTableSchema>().ToList();
        var result = schemaService.SyncRows(rows, overwriteDescriptions);

        return JsonRefresh(result.ToString());
    }

    /// <summary>同步连接下的全部表结构</summary>
    /// <param name="configId">连接器编号</param>
    /// <param name="overwriteDescriptions">是否覆盖已有说明</param>
    /// <returns></returns>
    [EntityAuthorize(PermissionFlags.Update)]
    public ActionResult SyncConnection(Int32 configId, Boolean overwriteDescriptions = false)
    {
        SyncTableResult result;
        try
        {
            result = schemaService.SyncTableMetadata(configId, null, overwriteDescriptions);
        }
        catch (Exception ex)
        {
            return JsonRefresh(ex.Message);
        }

        return JsonRefresh(result.ToString());
    }

    #endregion

    #region AI整理
    /// <summary>AI整理单张表的说明</summary>
    /// <param name="id">元数据编号</param>
    /// <param name="overwriteExisting">是否重写已有说明</param>
    /// <returns></returns>
    [EntityAuthorize(PermissionFlags.Update)]
    public async Task<ActionResult> OrganizeRow(Int32 id, Boolean overwriteExisting = false)
    {
        var entity = DbTableSchema.FindById(id);
        if (entity == null) return JsonRefresh(Localization.Translate("Table metadata does not exist"));
        if (entity.IsLocked) return JsonRefresh(Localization.Translate("Table metadata is locked; AI organize skipped"));
        if (entity.Xml.IsNullOrWhiteSpace()) return JsonRefresh(Localization.Translate("Table structure XML cannot be empty"));

        TableOrganizeResult result;
        try
        {
            var connector = DbAccessConfig.FindById(entity.ConfigId);
            result = await organizeService.OrganizeAsync(entity.Xml!, overwriteExisting, displayName: entity.DisplayName, databaseType: connector?.DbType, connectionExperience: connector?.Experience).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return JsonRefresh(ex.Message);
        }
        if (!result.Success) return JsonRefresh(result.Error ?? Localization.Translate("AI organize failed"));

        var oldValues = TableMetadataAuditService.Snapshot(entity);
        var (guideChanged, sqlChanged, sqlValid, sqlError) = ApplyOrganizeResult(entity, result);
        try
        {
            entity.Update();
        }
        catch (Exception ex)
        {
            return JsonRefresh(ex.Message);
        }
        TableMetadataAuditService.WriteUpdate(entity, "AI整理", oldValues, BuildOrganizeAuditNote(overwriteExisting, sqlValid, sqlError));

        if (!sqlValid)
            return JsonRefresh(Localization.Translate("AI organize completed; {0} descriptions changed; SQL example was not saved: {1}", result.ChangedDescriptions, sqlError ?? ""));

        var managedChanged = result.DisplayNameChanged || guideChanged || sqlChanged;
        return JsonRefresh(managedChanged
            ? Localization.Translate("AI organize completed; {0} descriptions changed, AI-maintained fields updated", result.ChangedDescriptions)
            : Localization.Translate("AI organize completed; {0} descriptions changed", result.ChangedDescriptions));
    }

    /// <summary>批量AI整理选中的表说明</summary>
    /// <param name="overwriteExisting">是否重写已有说明</param>
    /// <returns></returns>
    [EntityAuthorize(PermissionFlags.Update)]
    public async Task<ActionResult> OrganizeSelect(Boolean overwriteExisting = false)
    {
        var ids = SelectKeys;
        if (ids == null || ids.Length == 0) return JsonRefresh(Localization.Translate("Please select table metadata first!"));
        if (ids.Length > 20) return JsonRefresh(Localization.Translate("Please select no more than 20 tables at a time"));

        var success = 0;
        var failed = 0;
        var skipped = 0;
        var errors = new List<String>();
        foreach (var id in ids)
        {
            var entity = DbTableSchema.FindById(id.ToInt());
            if (entity == null)
            {
                failed++;
                continue;
            }
            if (entity.IsLocked)
            {
                skipped++;
                continue;
            }
            if (entity.Xml.IsNullOrWhiteSpace())
            {
                failed++;
                continue;
            }

            TableOrganizeResult result;
            try
            {
                var connector = DbAccessConfig.FindById(entity.ConfigId);
                result = await organizeService.OrganizeAsync(entity.Xml!, overwriteExisting, displayName: entity.DisplayName, databaseType: connector?.DbType, connectionExperience: connector?.Experience).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                failed++;
                errors.Add($"{entity.TableName}: {ex.Message}");
                continue;
            }
            if (!result.Success)
            {
                failed++;
                errors.Add($"{entity.TableName}: {result.Error}");
                continue;
            }

            var oldValues = TableMetadataAuditService.Snapshot(entity);
            var (guideChanged, sqlChanged, sqlValid, sqlError) = ApplyOrganizeResult(entity, result);
            try
            {
                entity.Update();
            }
            catch (Exception ex)
            {
                failed++;
                errors.Add($"{entity.TableName}: {ex.Message}");
                continue;
            }
            success++;
            TableMetadataAuditService.WriteUpdate(entity, "AI整理", oldValues, BuildOrganizeAuditNote(overwriteExisting, sqlValid, sqlError, true));
        }

        var summary = skipped > 0
            ? Localization.Translate("AI organize completed: {0} succeeded, {1} failed, {2} skipped because locked", success, failed, skipped)
            : Localization.Translate("AI organize completed: {0} succeeded, {1} failed", success, failed);
        if (failed > 0)
            TableMetadataAuditService.WriteAudit("AI整理失败", summary + (errors.Count > 0 ? "；" + errors.Join("；") : ""), 0, false);

        return JsonRefresh(summary);
    }
    #endregion

    #region 字段边界
    /// <summary>字段边界设置页</summary>
    /// <param name="id">元数据编号</param>
    /// <returns></returns>
    [EntityAuthorize(PermissionFlags.Detail)]
    public ActionResult Columns(Int32 id)
    {
        var entity = DbTableSchema.FindById(id);
        if (entity == null) return NotFound();

        return View(BuildColumnsModel(entity));
    }

    /// <summary>保存字段边界</summary>
    /// <param name="id">元数据编号</param>
    /// <param name="mode">模式：all/white/black</param>
    /// <param name="columns">勾选字段</param>
    /// <returns></returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [EntityAuthorize(PermissionFlags.Update)]
    public ActionResult SaveColumns(Int32 id, String? mode, String[]? columns)
    {
        var entity = DbTableSchema.FindById(id);
        if (entity == null) return NotFound();

        var list = columns?.Where(e => !e.IsNullOrEmpty()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray() ?? [];
        if (mode == "white" && list.Length == 0)
        {
            ViewBag.Error = Localization.Translate("Select at least one field for the whitelist");
            return View("Columns", BuildColumnsModel(entity));
        }

        var oldValues = TableMetadataAuditService.Snapshot(entity);
        switch (mode)
        {
            case "white":
                entity.WhiteColumns = String.Join(",", list);
                entity.BlackColumns = null;
                break;
            case "black":
                entity.BlackColumns = list.Length > 0 ? String.Join(",", list) : null;
                entity.WhiteColumns = null;
                break;
            default:
                entity.WhiteColumns = null;
                entity.BlackColumns = null;
                break;
        }

        try
        {
            entity.Update();
        }
        catch (Exception ex)
        {
            ViewBag.Error = ex.Message;
            return View("Columns", BuildColumnsModel(entity));
        }

        TableMetadataAuditService.WriteUpdate(entity, "字段边界", oldValues);

        return RedirectToAction("Index", new { configId = entity.ConfigId });
    }

    private static IList<String> SplitColumns(String? value)
        => value.IsNullOrEmpty() ? [] : value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static DbTableSchemaColumnsModel BuildColumnsModel(DbTableSchema entity) => new()
    {
        Entity = entity,
        Columns = entity.GetDataTable()?.Columns.Select(e => new DbTableSchemaColumnInfo { Name = e.Name, Description = e.Description }).ToList() ?? [],
        WhiteColumns = SplitColumns(entity.WhiteColumns),
        BlackColumns = SplitColumns(entity.BlackColumns),
    };

    #endregion

    #region 辅助
    private (Boolean GuideChanged, Boolean SqlChanged, Boolean SqlValid, String? SqlError) ApplyOrganizeResult(DbTableSchema entity, TableOrganizeResult result)
    {
        var guide = result.UsageGuide?.Trim();
        var sql = result.SqlExample?.Trim();
        var validation = sql.IsNullOrEmpty()
            ? (Success: true, Rows: 0, Error: (String?)null)
            : schemaService.ValidateSqlExample(entity.ConfigId, entity.TableName ?? "", sql);
        var guideChanged = !String.Equals(entity.UsageGuide ?? "", guide ?? "", StringComparison.Ordinal);
        var sqlChanged = validation.Success && !sql.IsNullOrEmpty() && !String.Equals(entity.SqlExample ?? "", sql, StringComparison.Ordinal);

        entity.Xml = result.Xml;
        entity.DisplayName = result.DisplayName;
        if (!guide.IsNullOrEmpty()) entity.UsageGuide = guide;
        if (validation.Success && !sql.IsNullOrEmpty()) entity.SqlExample = sql;

        return (guideChanged, sqlChanged, validation.Success, validation.Error);
    }

    private static String BuildOrganizeAuditNote(Boolean overwriteExisting, Boolean sqlValid, String? sqlError, Boolean batch = false)
    {
        var parts = new List<String>();
        if (batch) parts.Add("批量AI整理");
        parts.Add(overwriteExisting ? "重写已有说明" : "仅补空说明");
        if (!sqlValid) parts.Add("SQL示例未保存：" + (sqlError ?? "校验失败"));
        return String.Join("；", parts);
    }

    private static String FormatPreview(String? value, Int32 maxLength)
    {
        if (value.IsNullOrWhiteSpace()) return "";

        var text = value.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');
        while (text.Contains("  ")) text = text.Replace("  ", " ");
        text = text.Trim();

        return text.Length <= maxLength ? text : text[..maxLength] + "…";
    }

    #endregion
}

/// <summary>字段边界页模型</summary>
public class DbTableSchemaColumnsModel
{
    /// <summary>表元数据</summary>
    public DbTableSchema Entity { get; set; } = null!;

    /// <summary>全部字段</summary>
    public IList<DbTableSchemaColumnInfo> Columns { get; set; } = [];

    /// <summary>白名单字段</summary>
    public IList<String> WhiteColumns { get; set; } = [];

    /// <summary>黑名单字段</summary>
    public IList<String> BlackColumns { get; set; } = [];
}

/// <summary>字段边界页字段信息</summary>
public class DbTableSchemaColumnInfo
{
    /// <summary>字段名</summary>
    public String Name { get; set; } = null!;

    /// <summary>字段说明</summary>
    public String? Description { get; set; }
}
