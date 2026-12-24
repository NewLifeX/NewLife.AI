using System.ComponentModel;
using System.Text.Json;
using NewLife;
using NewLife.AI.Tools;
using NewLife.ChatAI.Helpers;
using NewLife.ChatAI.Models;
using NewLife.Collections;
using NewLife.Log;
using NewLife.Serialization;
using Attachment = NewLife.Cube.Entity.Attachment;

namespace NewLife.ChatAI.Tools;

/// <summary>Excel 生成工具服务。接收结构化表格 JSON，用 ExcelWriter 生成品牌化 .xlsx 并归档到附件表</summary>
/// <param name="log">日志</param>
public class BuildExcelToolService(ILog log)
{
    #region 工具方法

    /// <summary>生成 Excel 电子表格（.xlsx）并归档到附件表，返回下载链接</summary>
    [ToolDescription("build_excel", Category = "办公", IsSystem = false,
        Triggers = "excel,build excel,excel sheet,spreadsheet",
        AssistantTriggers = "excel,xlsx,spreadsheet,report table,build_excel",
        ReadOnly = false)]
    [DisplayName("Excel Workbook")]
    [Description("Generate a styled Excel workbook (.xlsx) and return a download link. The workbook follows the StarChat report design: ink title band, optional subtitle, light brand header, subtle zebra rows, automatic summary row, KPI cards, footnote, theme-colored charts and softly tinted conditional formats. Supports multiple worksheets, KPI dashboards (kpis), per-column number formats (columnFormats), column widths, conditional formats, frozen panes, auto filters, dropdown validation and explicit chart anchors. The theme parameter accepts a card style key (e.g. enterprise-blue) or a built-in name (blue/dark/corporate/warm/green/minimal); when omitted the conversation style or brand default is used. Design tips: one idea per sheet; short title + one-sentence subtitle; 3-4 KPI cards with a short label, value and tag; numbers right-aligned and text left-aligned automatically; mark the total row with 合计/总计/Total; prefer columnFormats over a sheet-wide numberFormat; omit colors so the theme palette is used")]
    public async Task<ToolResult> BuildExcel(
        [Description("Workbook title (up to 30 characters), e.g. Q2 Revenue Report")] String title,
        [Description(@"Worksheet array (JSON). Fields per sheet: name; title (optional title band text — defaults to the sheet name for multi-sheet workbooks, or the workbook title for a single sheet); subtitle (optional muted line under the title band); headers (header array); rows (2-D array of cell values, e.g. [[""Alice"",""85""],[""Bob"",""92""]]; a row whose first non-empty cell is 合计/总计/小计/Total is rendered as the summary row automatically); kpis (array of {label,value,tag,trend}; trend=up/down/flat; 3-4 cards recommended, e.g. [{""label"":""年度营收"",""value"":""6,840 万元"",""tag"":""+32.4%"",""trend"":""up""}]); columnFormats (per-column Excel number formats aligned with headers, e.g. [""@"",""#,##0"",""¥#,##0.00"",""0.0%"",""+0.0%;-0.0%;0.0%""]; empty/"""" leaves automatic inference, ""@"" marks a text column; takes precedence over numberFormat); numberFormat (legacy sheet-wide fallback); columnWidths (e.g. [12,20,15]); note (footnote shown below the content, e.g. ""示例数据""); style ({headerBgColor,headerFontColor,stripeColor} legacy overrides); conditionalFormats (array of {range,type,color?,value?}; range is relative to the logical table whose header is row 1 and first data row is 2, e.g. ""D2:D6""; type dataBar/colorScale/greaterThan/lessThan/equal/between/notEqual/notBetween; omit color to use a soft low-saturation theme tint); charts (array of {type,title,categories,series:[{name,data}],anchorRow?,anchorCol?}; type=bar/line/pie/doughnut/area/scatter; anchorRow/anchorCol are optional 0-based ABSOLUTE coordinates in the final sheet — omit them to place the chart below the content automatically; widthPx/heightPx are reserved hints and should be omitted); freezeRows (frozen rows below the title band; default 1 keeps the header visible); autoFilter (range relative to the logical table, e.g. ""A1:F6""); dropdowns (array of {range,items}; range relative to the logical table). Design tips: prefer a short title + takeaway subtitle, 3-4 KPI cards, 4-7 columns per table, one columnFormats entry per column, low-saturation defaults, and charts without explicit anchors unless a dashboard needs a fixed position")] ExcelSheetModel[]? sheets,
        [Description("Theme (optional): a card style key (e.g. enterprise-blue) or a built-in name (blue/dark/corporate/warm/green/minimal) that controls the palette; when omitted, the conversation style or brand default is used")] String? theme = null,
        ToolCallContext? context = null)
    {
        if (title.IsNullOrEmpty())
            throw new ToolException("Invalid parameter: title cannot be empty", "Provide a workbook title and try again.");

        if (sheets == null || sheets.Length == 0)
            throw new ToolException("Invalid parameter: sheets cannot be empty", "Provide a sheet array and try again, or reply to the user that the Excel file cannot be generated.");
        var sheetList = sheets;
        var conversationId = context?.Request?.ConversationId.ToLong() ?? 0;

        // 主题解析：显式传参 > 会话卡片风格 > 品牌默认
        var themeKey = OfficeStyleKit.ResolveTheme(theme, context?.Request?.ConversationId);
        log.Info("[BuildExcel] Generating: {0}, {1} sheets, theme: {2}", title, sheetList.Length, themeKey ?? "default");

        // 品牌化排版：标题带/副标题/KPI/浅品牌表头/汇总行/图表/脚注统一由 OfficeExcelKit 组合
        var xlsxBytes = OfficeExcelKit.Compose(sheetList, title, themeKey);
        var archiveResult = await ArchiveFileAsync(xlsxBytes, title,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", ".xlsx", "Excel", conversationId);
        // 生成即入制品库（会话内可编辑副本）；观察者与后续调用记录扫描提供幂等补登记
        OfficeStyleKit.TryRegisterGeneratedArtifact(conversationId, archiveResult.AttachmentId, log);

        log.Info("[BuildExcel] Generated: {0}, {1} bytes, URL: {2}", title, xlsxBytes.Length, archiveResult.Url);

        var buildId = context?.ToolCallId ?? $"xlsx_{Guid.NewGuid():N}";
        var sheetNames = sheetList.Select(s => s.Name).ToArray();
        var result = new ExcelResult(buildId, title, sheetList.Length, sheetNames,
            archiveResult.Url, archiveResult.AttachmentId, xlsxBytes.Length, themeKey);

        // 从 JsonSerializerOptions.Default 派生以携带 TypeInfoResolver，避免序列化触发 MakeReadOnly 抛错
        var resultJson = JsonSerializer.Serialize(result, new JsonSerializerOptions(JsonSerializerOptions.Default) { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        return ToolResult.ForAudiences(resultJson, $"[已生成{sheetList.Length}张工作表：{title}]");
    }

    #endregion

    #region 归档

    private static async Task<ArchiveResult> ArchiveFileAsync(Byte[] fileBytes, String title,
        String contentType, String extension, String kind, Int64 conversationId)
    {
        var safeTitle = CleanFileName(title);
        var fileName = $"{safeTitle}-{DateTime.Now:yyyyMMddHHmmssfff}{extension}";
        var att = new Attachment { Category = "StarChat", ContentType = contentType, Size = fileBytes.Length, Enable = true, UploadTime = DateTime.Now };
        try { att.Remark = OfficeStyleKit.BuildGeneratedRemark(conversationId, kind, title); } catch { }
        await using var ms = new MemoryStream(fileBytes);
        if (!await att.SaveFile(ms, null, fileName)) throw new InvalidOperationException(Localization.Translate("{0} archiving failed", kind));
        return new ArchiveResult(att.Id, $"/cube/file?id={att.Id}{extension}");
    }

    private static String CleanFileName(String name)
    {
        if (name.IsNullOrEmpty()) return "未命名";

        var invalid = Path.GetInvalidFileNameChars();
        var sb = Pool.StringBuilder.Get();
        foreach (var c in name) { if (Array.IndexOf(invalid, c) < 0 && sb.Length < 30) sb.Append(c); }
        return sb.Return(true).Trim();
    }

    private sealed record ArchiveResult(Int64 AttachmentId, String Url);

    #endregion

    #region 日志

    #endregion
}
