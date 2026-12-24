using System.ComponentModel;

namespace NewLife.ChatAI.Models;

/// <summary>Excel 工作表数据描述</summary>
public class ExcelSheetModel
{
    [Description("Worksheet name, e.g. Q2 Data")]
    public String Name { get; set; } = "Sheet1";

    [Description("Optional title band text (white 16pt bold on an ink band). Defaults to the sheet name for multi-sheet workbooks, or to the workbook title for a single sheet")]
    public String? Title { get; set; }

    [Description("Optional subtitle shown right below the title band (small muted text). Omit to skip its row")]
    public String? Subtitle { get; set; }

    [Description("Column header array, e.g. [\"Date\",\"Revenue\",\"MoM\"]")]
    public String[]? Headers { get; set; }

    [Description("Data rows (2-D array); each row is an array of cell values, e.g. [[\"Alice\",\"85\"],[\"Bob\",\"92\"]]. A row whose first non-empty cell is 合计/总计/小计/Total is rendered as the summary row automatically")]
    public String[][]? Rows { get; set; }

    [Description("KPI cards rendered between the subtitle and the table/chart (dashboard style), e.g. [{label:\"年度营收\",value:\"6,840 万元\",tag:\"+32.4%\",trend:\"up\"}]. 3-4 items are recommended; trend=up/down/flat colors the tag with the semantic palette")]
    public ExcelKpi[]? Kpis { get; set; }

    [Description("Per-column number formats aligned with Headers, e.g. [\"@\",\"#,##0\",\"¥#,##0.00\",\"0.0%\",\"+0.0%;-0.0%;0.0%\"]. Empty/null leaves the column to numberFormat or automatic inference; \"@\" marks a text column. Takes precedence over numberFormat")]
    public String[]? ColumnFormats { get; set; }

    [Description("Legacy sheet-wide number format fallback for columns without a ColumnFormats entry, e.g. \"#,##0.00\" or \"yyyy-MM-dd\"")]
    public String? NumberFormat { get; set; }

    [Description("Column width array (optional), e.g. [12, 20, 15]; values are approximate character widths. When omitted, widths are estimated from the headers and the formatted values")]
    public Int32[]? ColumnWidths { get; set; }

    [Description("Footnote/source line rendered below the table and charts (small muted text), e.g. \"示例数据\"")]
    public String? Note { get; set; }

    [Description("Legacy style overrides (optional): headerBgColor / headerFontColor override the light brand header (hint: prefer the default palette), stripeColor overrides the faint zebra fill")]
    public TableStyle? Style { get; set; }

    [Description("Conditional format array (optional). Fields of each item: range (relative to the logical table whose header is row 1 and first data row is 2, e.g. \"D2:D6\"), type (dataBar/colorScale/greaterThan/lessThan/equal/between/notEqual/notBetween), color (hex RGB; optional — when omitted a soft low-saturation palette tint is used), value (threshold; required for threshold types)")]
    public ConditionalFormat[]? ConditionalFormats { get; set; }

    [Description("Chart definition array (optional): type (bar/line/pie/doughnut/area/scatter) + title + categories + series, plus optional anchorRow/anchorCol (0-based absolute coordinates in the final sheet) and widthPx/heightPx. Series colors are recolored from the theme palette automatically")]
    public ExcelChartModel[]? Charts { get; set; }

    [Description("Number of frozen top rows (0 = none; 1 = keep the header row and all decorative rows above it in view; default 1)")]
    public Int32? FreezeRows { get; set; } = 1;

    [Description("Auto filter range relative to the logical table (header = row 1, e.g. \"A1:F6\" covering the header and data rows); the title band / subtitle / KPI rows are added automatically")]
    public String? AutoFilter { get; set; }

    [Description("Dropdown validation array (optional); ranges are relative to the logical table and shifted below the title band automatically")]
    public ExcelDropdownModel[]? Dropdowns { get; set; }
}

/// <summary>Excel KPI 卡片。位于标题带/副标题下方，使用浅品牌底卡片呈现标签、大数字与趋势标签</summary>
public class ExcelKpi
{
    [Description("KPI label shown on the card, e.g. 年度营收")]
    public String? Label { get; set; }

    [Description("KPI value shown as the large number, e.g. \"6,840 万元\" or \"12.8%\"")]
    public String? Value { get; set; }

    [Description("Trend tag text, e.g. \"+32.4%\" or \"+2.4pt\"")]
    public String? Tag { get; set; }

    [Description("Trend direction used for the tag color: up / down / flat")]
    public String? Trend { get; set; }
}

/// <summary>条件格式定义（数据条/色阶/阈值规则）</summary>
public class ConditionalFormat
{
    [Description("Applied range relative to the logical table (header = row 1, first data row = 2), e.g. \"D2:D6\"")]
    public String? Range { get; set; }

    [Description("Condition type: dataBar / colorScale / greaterThan / lessThan / equal / between / notEqual / notBetween")]
    public String? Type { get; set; }

    [Description("Color (hex RGB, e.g. 2563EB) used for data bars, color scales, or highlighting. Optional — when omitted a soft low-saturation theme tint is used")]
    public String? Color { get; set; }

    [Description("Threshold or formula (e.g. 1000 or =AVERAGE(D2:D6)); required for threshold types, optional for dataBar/colorScale")]
    public String? Value { get; set; }
}

/// <summary>Excel 图表定义</summary>
public class ExcelChartModel
{
    [Description("Chart type: bar / line / pie / doughnut / area / scatter")]
    public String Type { get; set; } = "bar";

    [Description("Chart title (optional)")]
    public String? Title { get; set; }

    [Description("Category axis label array, e.g. [\"Q1\",\"Q2\",\"Q3\"]")]
    public String[]? Categories { get; set; }

    [Description("Data series array; each item has name and data")]
    public ChartSeries[]? Series { get; set; }

    [Description("Optional 0-based absolute row anchor in the FINAL worksheet (title band / subtitle / KPI rows are already counted; e.g. 7 means Excel row 8). When omitted the chart is placed below the content automatically")]
    public Int32? AnchorRow { get; set; }

    [Description("Optional 0-based absolute column anchor in the final worksheet (0 = column A); defaults to 0")]
    public Int32? AnchorCol { get; set; }

    [Description("Reserved chart width hint in pixels (default 660); the current writer sizes charts by anchor span, so leave unset")]
    public Int32? WidthPx { get; set; }

    [Description("Reserved chart height hint in pixels (default 320); the current writer sizes charts by anchor span, so leave unset")]
    public Int32? HeightPx { get; set; }
}

/// <summary>Excel 下拉验证</summary>
public class ExcelDropdownModel
{
    [Description("Applied range (e.g. \"A2:A100\"); relative to the logical table whose header is row 1")]
    public String? Range { get; set; }

    [Description("Dropdown option array")]
    public String[]? Items { get; set; }
}

/// <summary>build_excel 工具结果 JSON</summary>
public sealed record ExcelResult(
    String BuildId,
    String Title,
    Int32 SheetCount,
    String[] SheetNames,
    String DownloadUrl,
    Int64 AttachmentId,
    Int64 FileSize,
    String? Theme);
