using System.ComponentModel;
using Microsoft.AspNetCore.Mvc;
using NewLife;
using NewLife.ChatAI.Services;
using NewLife.Cube;
using NewLife.Cube.ViewModels;
using NewLife.Log;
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

        var start = p["dtStart"].ToDateTime();
        var end = p["dtEnd"].ToDateTime();

        return DbTableSchema.Search(configId, enable, start, end, p["Q"], p);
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
        if (rs > 0) WriteAudit("新增", $"表 {entity.TableName}", entity.Id);
        return rs;
    }

    /// <summary>修改后记录审计摘要</summary>
    /// <param name="entity">待更新实体</param>
    /// <returns>受影响行数</returns>
    protected override Int32 OnUpdate(DbTableSchema entity)
    {
        var rs = base.OnUpdate(entity);
        if (rs > 0) WriteAudit("修改", $"表 {entity.TableName}", entity.Id);
        return rs;
    }

    /// <summary>删除后记录审计摘要</summary>
    /// <param name="entity">待删除实体</param>
    /// <returns>受影响行数</returns>
    protected override Int32 OnDelete(DbTableSchema entity)
    {
        var rs = base.OnDelete(entity);
        if (rs > 0) WriteAudit("删除", $"表 {entity.TableName}", entity.Id);
        return rs;
    }

    /// <summary>批量删除选中表元数据</summary>
    /// <returns></returns>
    [EntityAuthorize(PermissionFlags.Delete)]
    public override ActionResult DeleteSelect()
    {
        var count = SelectKeys?.Count(e => !e.IsNullOrEmpty()) ?? 0;
        var rs = base.DeleteSelect();
        if (count > 0) WriteAudit("批量删除", $"删除 {count} 张表的元数据");

        return rs;
    }

    /// <summary>删除全部表元数据</summary>
    /// <returns></returns>
    [EntityAuthorize(PermissionFlags.Delete)]
    public override ActionResult DeleteAll()
    {
        var rs = base.DeleteAll();
        WriteAudit("删除全部", "删除全部表元数据");

        return rs;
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
        WriteAudit(overwriteDescriptions ? "同步结构（覆盖说明）" : "同步结构（保留说明）", result.ToString(), entity.Id);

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
        foreach (var row in rows)
        {
            WriteAudit(overwriteDescriptions ? "批量同步（覆盖说明）" : "批量同步（保留说明）", result.ToString(), row.Id);
        }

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

        WriteAudit(overwriteDescriptions ? "同步连接全部表（覆盖说明）" : "同步连接全部表（保留说明）", result.ToString());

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
        if (entity.Xml.IsNullOrWhiteSpace()) return JsonRefresh(Localization.Translate("Table structure XML cannot be empty"));

        TableOrganizeResult result;
        try
        {
            var dbType = DbAccessConfig.FindById(entity.ConfigId)?.DbType;
            result = await organizeService.OrganizeAsync(entity.Xml!, overwriteExisting, displayName: entity.DisplayName, databaseType: dbType).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return JsonRefresh(ex.Message);
        }
        if (!result.Success) return JsonRefresh(result.Error ?? Localization.Translate("AI organize failed"));

        var (guideChanged, sqlChanged, sqlValid, sqlError) = ApplyOrganizeResult(entity, result);
        try
        {
            entity.Update();
        }
        catch (Exception ex)
        {
            return JsonRefresh(ex.Message);
        }
        var changedText = BuildChangeSummary(result, guideChanged, sqlChanged, sqlValid, sqlError);
        WriteAudit(overwriteExisting ? "AI整理（重写说明）" : "AI整理（补空说明）", $"{entity.TableName}：变更 {changedText}", entity.Id);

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
        var errors = new List<String>();
        foreach (var id in ids)
        {
            var entity = DbTableSchema.FindById(id.ToInt());
            if (entity == null || entity.Xml.IsNullOrWhiteSpace())
            {
                failed++;
                continue;
            }

            TableOrganizeResult result;
            try
            {
                var dbType = DbAccessConfig.FindById(entity.ConfigId)?.DbType;
                result = await organizeService.OrganizeAsync(entity.Xml!, overwriteExisting, displayName: entity.DisplayName, databaseType: dbType).ConfigureAwait(false);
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
            var changedText = BuildChangeSummary(result, guideChanged, sqlChanged, sqlValid, sqlError);
            WriteAudit(overwriteExisting ? "批量AI整理（重写说明）" : "批量AI整理（补空说明）", $"{entity.TableName}：变更 {changedText}", entity.Id);
        }

        var summary = Localization.Translate("AI organize completed: {0} succeeded, {1} failed", success, failed);
        if (failed > 0 || success == 0)
            WriteAudit(overwriteExisting ? "批量AI整理（重写说明）" : "批量AI整理（补空说明）", summary + (errors.Count > 0 ? "；" + errors.Join("；") : ""));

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

        WriteAudit("字段边界", $"表 {entity.TableName}：模式 {mode ?? "all"}", entity.Id);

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

    private static String BuildChangeSummary(TableOrganizeResult result, Boolean guideChanged, Boolean sqlChanged, Boolean sqlValid, String? sqlError)
    {
        var parts = new List<String>();
        if (result.ChangedDescriptions > 0) parts.Add($"{result.ChangedDescriptions} 条说明");
        if (result.DisplayNameChanged) parts.Add("中文名");
        if (guideChanged) parts.Add("使用说明");
        if (sqlChanged) parts.Add("SQL示例");

        var summary = parts.Count > 0 ? String.Join("、", parts) : "无变化";
        return sqlValid ? summary : summary + "；SQL示例未保存：" + sqlError;
    }

    private static String FormatPreview(String? value, Int32 maxLength)
    {
        if (value.IsNullOrWhiteSpace()) return "";

        var text = value.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');
        while (text.Contains("  ")) text = text.Replace("  ", " ");
        text = text.Trim();

        return text.Length <= maxLength ? text : text[..maxLength] + "…";
    }

    private void WriteAudit(String action, String detail, Int64 linkId = 0)
    {
        try
        {
            var provider = LogProvider.Provider;
            if (provider == null || !provider.Enable) return;

            var category = Localization.Translate(DbTableSchema.Meta.Table.DataTable.DisplayName);
            var entity = provider.CreateLog(category, action, true, detail);
            entity.LinkId = linkId;
            entity.SaveAsync();
        }
        catch (Exception ex)
        {
            log.Warn("[DbTableSchema] write audit log failed: {0}", ex.Message);
        }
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
