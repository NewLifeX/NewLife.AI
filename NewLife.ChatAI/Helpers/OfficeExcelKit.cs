using System.Globalization;
using NewLife.ChatAI.Models;
using NewLife.Office.Excel;

namespace NewLife.ChatAI.Helpers;

/// <summary>Excel 报表看板排版工具。把 <see cref="ExcelSheetModel"/> 组合为“星语 · 纸感卡片”风格的品牌化工作簿</summary>
/// <remarks>
/// 版式：墨色标题带（可选副标题）→ 可选 KPI 卡片 → 浅品牌表头 → 数据行（极浅斑马纹、自动汇总行）→ 可选品牌图表 → 脚注。
/// AI 传入的 conditionalFormats / autoFilter / dropdowns 区域均以“表头为第 1 行的逻辑表”为准，由本工具按顶部装饰行数统一下移。
/// 自动图表放在内容下方并空出一行；显式 AnchorRow / AnchorCol 为最终工作表的 0 基绝对坐标。
/// </remarks>
public static class OfficeExcelKit
{
    #region 版式常量
    private const Double TitleHeight = 40;
    private const Double SubtitleHeight = 24;
    private const Double HeaderHeight = 24;
    private const Double DataHeight = 22;
    private const Double SummaryHeight = 26;
    private const Double KpiLabelHeight = 20;
    private const Double KpiValueHeight = 36;
    private const Double KpiTagHeight = 18;
    private const Double SpacerHeight = 8;
    private const Double NoteHeight = 20;
    private const Int32 DefaultChartWidth = 660;
    private const Int32 DefaultChartHeight = 320;
    private const Double DefaultRowPixels = 20;
    #endregion

    #region 组合入口
    /// <summary>按主题 Key 组合品牌化 xlsx 字节（解析调色板后交给 <see cref="Compose(ExcelSheetModel[], String, OfficePalette)"/>）</summary>
    /// <param name="sheets">工作表模型</param>
    /// <param name="title">工作簿标题（单表且未指定 <see cref="ExcelSheetModel.Title"/> 时用作标题带文字）</param>
    /// <param name="theme">卡片风格 Key 或内置主题名，空表示品牌默认</param>
    /// <returns>完整的 xlsx 字节，图表系列色已替换为 <see cref="OfficePalette.SeriesColors"/></returns>
    public static Byte[] Compose(ExcelSheetModel[] sheets, String title, String? theme) => Compose(sheets, title, OfficePalette.Resolve(theme));

    /// <summary>把工作表模型组合成品牌化 xlsx 字节（含图表系列色替换），供 build_excel 工具与单元测试共用</summary>
    /// <param name="sheets">工作表模型</param>
    /// <param name="title">工作簿标题（单表且未指定 <see cref="ExcelSheetModel.Title"/> 时用作标题带文字）</param>
    /// <param name="palette">已解析的办公文档调色板</param>
    /// <returns>完整的 xlsx 字节</returns>
    public static Byte[] Compose(ExcelSheetModel[] sheets, String title, OfficePalette palette)
    {
        if (sheets == null || sheets.Length == 0) throw new ArgumentException("sheets cannot be empty", nameof(sheets));
        if (palette == null) throw new ArgumentNullException(nameof(palette));

        using var ms = new MemoryStream();
        using (var writer = new ExcelWriter(ms))
        {
            writer.DefaultFontName = palette.ChineseFont;
            writer.DefaultFontSize = 11;

            foreach (var sheet in sheets)
                ComposeSheet(writer, sheet, title, palette, sheets.Length);

            writer.Save();
        }

        return OfficeStyleKit.RecolorExcelCharts(ms.ToArray(), palette);
    }
    #endregion

    #region 单表组合
    private static void ComposeSheet(ExcelWriter writer, ExcelSheetModel model, String workbookTitle, OfficePalette palette, Int32 sheetCount)
    {
        var sheetName = String.IsNullOrWhiteSpace(model.Name) ? "Sheet1" : model.Name.Trim();
        writer.SetSheetTabColor(sheetName, palette.Primary);
        writer.SetGridlines(sheetName, false);

        var headers = model.Headers ?? [];
        var rows = model.Rows ?? [];
        var kpiItems = (model.Kpis ?? []).Where(k => k != null).ToArray();

        // 是否存在真正的表格（表头或数据行）；只有 KPI 的看板没有表格列，显式列宽仍可用来定义卡片网格
        var hasTable = headers.Length > 0;
        if (!hasTable)
        {
            foreach (var r in rows)
            {
                if (r != null && r.Length > 0) { hasTable = true; break; }
            }
        }

        // 数据列数：表头、数据行、显式列宽三者取最大
        var dataCols = 0;
        if (hasTable)
        {
            dataCols = headers.Length;
            foreach (var r in rows)
            {
                if (r != null) dataCols = Math.Max(dataCols, r.Length);
            }
            if (model.ColumnWidths is { Length: > 0 }) dataCols = Math.Max(dataCols, model.ColumnWidths.Length);
        }

        // 有 KPI 时按卡片数量扩展网格：无表格用“2 列卡 + 1 列间隔”，有表格则至少 2 列/卡
        var colCount = dataCols;
        if (kpiItems.Length > 0) colCount = dataCols == 0 ? 3 * kpiItems.Length - 1 : Math.Max(dataCols, 2 * kpiItems.Length);
        if (colCount < 1) colCount = 1;

        var columns = BuildColumnPlans(model, rows, dataCols, colCount);
        var widths = ResolveWidths(model, headers, rows, columns, dataCols, colCount, kpiItems.Length);
        var kpiSpans = ResolveKpiSpans(kpiItems.Length, colCount, widths, dataCols);
        for (var c = 0; c < colCount; c++)
            writer.SetColumnWidth(sheetName, c, widths[c]);

        var row = 0; // 0 基，下一行写入位置

        // ---- 墨色标题带：左对齐白字，跨全部列
        var sheetTitle = !String.IsNullOrWhiteSpace(model.Title)
            ? model.Title!.Trim()
            : (sheetCount > 1 ? sheetName : workbookTitle);
        if (String.IsNullOrWhiteSpace(sheetTitle)) sheetTitle = sheetName;

        writer.WriteRow(sheetName, [sheetTitle], OfficeStyleKit.CreateExcelTitleFormat(palette));
        if (colCount > 1) writer.MergeCell(sheetName, row, 0, row, colCount - 1);
        writer.SetRowHeight(sheetName, row + 1, TitleHeight);
        row++;

        // ---- 副标题：灰色小字 + 极浅纸面底
        if (!String.IsNullOrWhiteSpace(model.Subtitle))
        {
            var text = model.Subtitle!.Trim();
            var lines = EstimateLines(text, TotalWidth(widths) - 4);
            var subtitleFormat = new CellFormat
            {
                FontName = palette.ChineseFont,
                FontSize = 10,
                FontColor = palette.PaperMutedForeground,
                BackgroundColor = palette.Canvas,
                HAlign = HorizontalAlignment.Left,
                VAlign = VerticalAlignment.Center,
                Indent = 1,
                WrapText = lines > 1,
                Border = BorderStyle.None,
                BottomBorder = BorderStyle.Thin,
                BottomBorderColor = palette.Hairline,
            };
            writer.WriteRow(sheetName, [text], subtitleFormat);
            if (colCount > 1) writer.MergeCell(sheetName, row, 0, row, colCount - 1);
            writer.SetRowHeight(sheetName, row + 1, lines > 1 ? Math.Max(SubtitleHeight, lines * 15 + 6) : SubtitleHeight);
            row++;
        }

        // ---- KPI 卡片：浅品牌底，标签 / 大数字 / 趋势标签三行
        if (kpiItems.Length > 0)
        {
            var hasTag = kpiItems.Any(k => !String.IsNullOrWhiteSpace(k.Tag));
            WriteKpiRow(writer, sheetName, row++, colCount, kpiSpans, kpiItems, palette, KpiRowKind.Label, false);
            WriteKpiRow(writer, sheetName, row++, colCount, kpiSpans, kpiItems, palette, KpiRowKind.Value, !hasTag);
            if (hasTag) WriteKpiRow(writer, sheetName, row++, colCount, kpiSpans, kpiItems, palette, KpiRowKind.Tag, false);

            writer.WriteRow(sheetName, [], new CellFormat());
            writer.SetRowHeight(sheetName, row + 1, SpacerHeight);
            row++;
        }

        // 逻辑表第 1 行（表头）在最终工作表的 0 基行号；所有区域引用都按它下移
        var topOffset = row;

        // ---- 表头：浅品牌底 + 墨色字 + 底部品牌细线；AI 显式传色仍优先
        if (headers.Length > 0)
        {
            var headerFormat = OfficeStyleKit.CreateExcelHeaderFormat(palette);
            if (model.Style != null)
            {
                if (!String.IsNullOrWhiteSpace(model.Style.HeaderBgColor))
                {
                    headerFormat.BackgroundColor = model.Style.HeaderBgColor;
                    if (String.IsNullOrWhiteSpace(model.Style.HeaderFontColor))
                        headerFormat.FontColor = OfficeStyleKit.Luma(model.Style.HeaderBgColor) < 160 ? "FFFFFF" : "262626";
                }
                if (!String.IsNullOrWhiteSpace(model.Style.HeaderFontColor))
                    headerFormat.FontColor = model.Style.HeaderFontColor;
            }
            writer.WriteHeader(sheetName, headers, headerFormat);
            writer.SetRowHeight(sheetName, row + 1, HeaderHeight);
            row++;
        }

        // ---- 数据行：极浅斑马纹、按列格式与对齐、自动汇总行
        var normalIndex = 0;
        for (var ri = 0; ri < rows.Length; ri++)
        {
            var raw = rows[ri] ?? [];
            if (raw.Length == 0)
            {
                writer.WriteRow(sheetName, [], new CellFormat());
                row++;
                continue;
            }

            var summary = IsSummaryRow(raw);
            var stripe = !summary && normalIndex % 2 == 1;
            if (!summary) normalIndex++;

            // 文本按列宽估算换行行数，数字列不换行
            var lines = 1;
            for (var c = 0; c < raw.Length && c < colCount; c++)
            {
                var text = raw[c];
                if (String.IsNullOrEmpty(text) || columns[c].Numeric) continue;
                var usable = Math.Max(4d, widths[c] - 1);
                var n = (Int32)Math.Ceiling(OfficeStyleKit.DisplayWidth(text) / usable);
                if (n > lines) lines = n;
            }
            var wrap = lines > 1 && !summary;

            // 按列格式把数字字符串规范成数值（"12.8%" → 0.128，"+32.4%" → 0.324），其余保持文本
            var values = new Object[raw.Length];
            for (var c = 0; c < raw.Length; c++)
            {
                var text = raw[c];
                var plan = c < colCount ? columns[c] : null;
                if (plan != null && plan.Numeric && TryParseNumber(text, plan.Format, out var number))
                    values[c] = number;
                else
                    values[c] = text ?? String.Empty;
            }

            var baseFormat = summary
                ? OfficeStyleKit.CreateExcelSummaryFormat(palette)
                : OfficeStyleKit.CreateExcelDataFormat(palette, stripe);
            writer.WriteRow(sheetName, values, baseFormat);

            for (var c = 0; c < values.Length; c++)
            {
                var plan = c < colCount ? columns[c] : null;
                writer.SetCellFormat(sheetName, row, c, BuildDataCellFormat(palette, model, plan, summary, stripe, wrap));
            }

            writer.SetRowHeight(sheetName, row + 1, summary ? SummaryHeight : wrap ? Math.Max(DataHeight, lines * 14 + 8) : DataHeight);
            row++;
        }

        // ---- 条件格式：未显式传色时走低饱和主题色
        if (model.ConditionalFormats is { Length: > 0 })
        {
            foreach (var cf in model.ConditionalFormats)
            {
                if (cf == null || String.IsNullOrWhiteSpace(cf.Range) || String.IsNullOrWhiteSpace(cf.Type)) continue;
                var type = cf.Type.Trim().ToLowerInvariant() switch
                {
                    "databar" => ConditionalFormatValues.DataBar,
                    "colorscale" => ConditionalFormatValues.ColorScale,
                    "greaterthan" => ConditionalFormatValues.GreaterThan,
                    "lessthan" => ConditionalFormatValues.LessThan,
                    "equal" => ConditionalFormatValues.Equal,
                    "between" => ConditionalFormatValues.Between,
                    "notequal" => ConditionalFormatValues.NotEqual,
                    "notbetween" => ConditionalFormatValues.NotBetween,
                    _ => ConditionalFormatValues.GreaterThan,
                };
                writer.AddConditionalFormat(sheetName, ShiftRange(cf.Range!.Trim(), topOffset), type, cf.Value, ResolveConditionalColor(palette, type, cf.Color));
            }
        }

        // ---- 冻结窗格：默认保留表头及其上方所有装饰行（纯 KPI 看板没有表头，不冻结）
        if (hasTable && model.FreezeRows is > 0)
            writer.FreezePane(sheetName, model.FreezeRows.Value + topOffset, 0);

        if (!String.IsNullOrWhiteSpace(model.AutoFilter))
            writer.SetAutoFilter(sheetName, ShiftRange(model.AutoFilter.Trim(), topOffset));

        if (model.Dropdowns != null)
        {
            foreach (var dd in model.Dropdowns)
            {
                if (dd == null || dd.Items is not { Length: > 0 }) continue;
                writer.AddDropdownValidation(sheetName, ShiftRange(dd.Range ?? "A2:A1000", topOffset), dd.Items);
            }
        }

        // ---- 图表：显式锚点为最终表 0 基绝对坐标；缺省自动放在内容下方（空 1 行）
        var chartBottom = -1;
        var autoAnchor = row + 1;
        if (model.Charts is { Length: > 0 })
        {
            foreach (var chartModel in model.Charts)
            {
                if (chartModel == null) continue;
                var width = chartModel.WidthPx is > 0 ? chartModel.WidthPx.Value : DefaultChartWidth;
                var height = chartModel.HeightPx is > 0 ? chartModel.HeightPx.Value : DefaultChartHeight;
                var anchorRow = chartModel.AnchorRow is >= 0 ? chartModel.AnchorRow.Value : autoAnchor;
                var anchorCol = chartModel.AnchorCol is >= 0 ? chartModel.AnchorCol.Value : 0;

                var chart = new ExcelChart
                {
                    Type = String.IsNullOrWhiteSpace(chartModel.Type) ? "bar" : chartModel.Type.Trim(),
                    Title = chartModel.Title,
                    Categories = chartModel.Categories,
                    AnchorRow = anchorRow,
                    AnchorCol = anchorCol,
                    WidthPx = width,
                    HeightPx = height,
                };
                if (chartModel.Series != null)
                {
                    foreach (var s in chartModel.Series)
                    {
                        if (s?.Data == null) continue;
                        chart.Series.Add(new ExcelChartSeries { Name = s.Name, Data = s.Data });
                    }
                }
                writer.AddChart(sheetName, chart);

                var bottom = anchorRow + EstimateChartRows(height);
                if (bottom > chartBottom) chartBottom = bottom;
                if (anchorRow >= autoAnchor) autoAnchor = Math.Max(autoAnchor, bottom + 1);
            }
        }

        // ---- 脚注：位于全部内容与图表下方，小号灰字 + 顶部发丝线
        if (!String.IsNullOrWhiteSpace(model.Note))
        {
            var noteText = model.Note!.Trim();
            if (!noteText.StartsWith("注", StringComparison.Ordinal) && !noteText.StartsWith("Note", StringComparison.OrdinalIgnoreCase)
                && !noteText.StartsWith("来源", StringComparison.Ordinal) && !noteText.StartsWith("Source", StringComparison.OrdinalIgnoreCase))
                noteText = "注：" + noteText;

            var noteRow = Math.Max(row, chartBottom + 1) + 1;
            AdvanceRows(writer, sheetName, ref row, noteRow);

            var lines = EstimateLines(noteText, TotalWidth(widths) - 4);
            var noteFormat = new CellFormat
            {
                FontName = palette.ChineseFont,
                FontSize = 9,
                FontColor = palette.PaperMutedForeground,
                HAlign = HorizontalAlignment.Left,
                VAlign = VerticalAlignment.Center,
                Indent = 1,
                WrapText = lines > 1,
                Border = BorderStyle.None,
                TopBorder = BorderStyle.Thin,
                TopBorderColor = palette.Hairline,
            };
            writer.WriteRow(sheetName, [noteText], noteFormat);
            if (colCount > 1) writer.MergeCell(sheetName, noteRow, 0, noteRow, colCount - 1);
            writer.SetRowHeight(sheetName, noteRow + 1, lines > 1 ? Math.Max(NoteHeight, lines * 14 + 6) : NoteHeight);
            row = noteRow + 1;
        }

        // ---- 打印：A4 横向、窄边距、打印区域与表头重复行；截图/打开即为完整报表
        var lastRow = Math.Max(row, chartBottom);
        if (lastRow < 1) lastRow = 1;
        writer.SetPageSetup(sheetName, PageOrientation.Landscape, PaperSize.A4);
        writer.SetPageMargins(sheetName, 0.5, 0.5, 0.5, 0.5);
        writer.SetPrintArea(sheetName, $"A1:{ColumnName(colCount - 1)}{lastRow}");
        if (headers.Length > 0) writer.SetPrintTitleRows(sheetName, topOffset + 1, topOffset + 1);
    }
    #endregion

    #region 列规划
    /// <summary>单列的排版规划</summary>
    private sealed class ColumnPlan
    {
        public String? Format { get; set; }

        public Boolean Numeric { get; set; }

        public HorizontalAlignment Align { get; set; } = HorizontalAlignment.Left;
    }

    /// <summary>KPI 卡片行的三种角色</summary>
    private enum KpiRowKind
    {
        Label = 0,

        Value = 1,

        Tag = 2,
    }

    /// <summary>判断数据行是否为汇总行（首个非空单元格以 合计/总计/小计/Total/Subtotal 开头）</summary>
    /// <param name="row">数据行</param>
    /// <returns>是否汇总行</returns>
    public static Boolean IsSummaryRow(String[]? row)
    {
        if (row == null) return false;
        foreach (var cell in row)
        {
            if (String.IsNullOrWhiteSpace(cell)) continue;
            var text = cell!.Trim();
            return text.StartsWith("合计", StringComparison.Ordinal) || text.StartsWith("总计", StringComparison.Ordinal)
                || text.StartsWith("小计", StringComparison.Ordinal) || text.StartsWith("Total", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith("Subtotal", StringComparison.OrdinalIgnoreCase);
        }
        return false;
    }

    /// <summary>按列规划数字格式、数值列与对齐方式</summary>
    private static ColumnPlan[] BuildColumnPlans(ExcelSheetModel model, String[][] rows, Int32 dataCols, Int32 colCount)
    {
        var plans = new ColumnPlan[colCount];
        for (var c = 0; c < colCount; c++)
        {
            var plan = new ColumnPlan();
            plans[c] = plan;
            if (c >= dataCols) continue;

            // 推断只用普通数据行，汇总行里的“合计”“100.0%”不参与列类型判断
            var values = new List<String>();
            foreach (var row in rows)
            {
                if (row == null || IsSummaryRow(row) || c >= row.Length) continue;
                if (!String.IsNullOrWhiteSpace(row[c])) values.Add(row[c]!);
            }

            var explicitFormat = model.ColumnFormats != null && c < model.ColumnFormats.Length ? model.ColumnFormats[c]?.Trim() : null;
            if (explicitFormat?.Length == 0) explicitFormat = null;

            if (explicitFormat == "@")
            {
                // 文本列
                plan.Format = "@";
                continue;
            }
            if (explicitFormat != null)
            {
                plan.Format = explicitFormat;
                plan.Numeric = true;
                plan.Align = HorizontalAlignment.Right;
                continue;
            }

            var numeric = values.Count > 0 && values.All(LooksNumeric);
            if (!String.IsNullOrWhiteSpace(model.NumberFormat))
            {
                plan.Format = model.NumberFormat!.Trim();
                plan.Numeric = numeric;
                plan.Align = numeric ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            }
            else if (numeric)
            {
                plan.Format = InferNumberFormat(values);
                plan.Numeric = true;
                plan.Align = HorizontalAlignment.Right;
            }
        }
        return plans;
    }

    /// <summary>解析列宽：显式优先；KPI 专用网格用卡宽 11 / 间隔 2；普通表按表头与格式化后的数据显示宽度估算</summary>
    private static Double[] ResolveWidths(ExcelSheetModel model, String[] headers, String[][] rows, ColumnPlan[] columns, Int32 dataCols, Int32 colCount, Int32 kpiCount)
    {
        var widths = new Double[colCount];
        var spec = model.ColumnWidths is { Length: > 0 } ? model.ColumnWidths : null;
        var kpiOnly = kpiCount > 0 && dataCols == 0;

        if (spec != null)
        {
            for (var c = 0; c < colCount; c++)
            {
                if (c < spec.Length && spec[c] > 0) widths[c] = spec[c];
                else widths[c] = kpiOnly ? (c % 3 == 2 ? 2 : 11) : 10;
            }
            return widths;
        }

        if (kpiOnly)
        {
            for (var c = 0; c < colCount; c++) widths[c] = c % 3 == 2 ? 2 : 11;
            return widths;
        }

        var headerTexts = new String[dataCols];
        for (var c = 0; c < dataCols; c++) headerTexts[c] = c < headers.Length ? headers[c] ?? String.Empty : String.Empty;
        var estimated = OfficeStyleKit.EstimateColumnWidths(headerTexts, rows);
        for (var c = 0; c < colCount; c++) widths[c] = c < dataCols ? estimated[c] : 10;

        // 数字列按格式化后的显示宽度补足，避免出现 ####
        for (var c = 0; c < dataCols; c++)
        {
            if (columns[c].Format == null) continue;
            var max = 0d;
            foreach (var r in rows)
            {
                if (r == null || c >= r.Length) continue;
                var w = EstimateFormattedWidth(r[c], columns[c]);
                if (w > max) max = w;
            }
            var need = Math.Ceiling(max) + 3;
            if (need > widths[c]) widths[c] = Math.Min(need, 40);
        }
        return widths;
    }

    /// <summary>把列按累计宽度均分成若干个 KPI 卡片分组（数据区无 KPI 时按 2 列一卡 + 1 列间隔的网格）</summary>
    private static (Int32 Start, Int32 End)[] ResolveKpiSpans(Int32 kpiCount, Int32 colCount, Double[] widths, Int32 dataCols)
    {
        if (kpiCount <= 0) return [];
        var spans = new (Int32 Start, Int32 End)[kpiCount];
        if (dataCols == 0)
        {
            for (var i = 0; i < kpiCount; i++) spans[i] = (i * 3, i * 3 + 1);
            return spans;
        }

        // 按累计宽度最近的切分点分组，尽量让各卡片等宽；同时给后面的卡片留足列
        var cumulative = new Double[colCount + 1];
        for (var i = 0; i < colCount; i++) cumulative[i + 1] = cumulative[i] + widths[i];
        var total = cumulative[colCount];
        var c0 = 0;
        for (var i = 0; i < kpiCount - 1; i++)
        {
            var remaining = kpiCount - i - 1;
            var target = total * (i + 1) / kpiCount;
            var minEnd = c0 + 1;
            var maxEnd = colCount - remaining;
            var best = minEnd;
            var bestDiff = Double.MaxValue;
            for (var e = minEnd; e <= maxEnd; e++)
            {
                var diff = Math.Abs(cumulative[e] - target);
                if (diff < bestDiff)
                {
                    bestDiff = diff;
                    best = e;
                }
            }
            spans[i] = (c0, best - 1);
            c0 = best;
        }
        spans[kpiCount - 1] = (c0, colCount - 1);
        return spans;
    }

    private static CellFormat BuildDataCellFormat(OfficePalette palette, ExcelSheetModel model, ColumnPlan? plan, Boolean summary, Boolean stripe, Boolean wrap)
    {
        var align = plan?.Align ?? HorizontalAlignment.Left;
        var format = plan?.Format;
        if (summary)
        {
            var fmt = OfficeStyleKit.CreateExcelSummaryFormat(palette);
            fmt.HAlign = align;
            fmt.NumberFormat = format;
            fmt.WrapText = false;
            return fmt;
        }

        var data = OfficeStyleKit.CreateExcelDataFormat(palette, stripe, format, wrap, align);
        if (stripe && model.Style != null && !String.IsNullOrWhiteSpace(model.Style.StripeColor))
            data.BackgroundColor = model.Style.StripeColor;
        return data;
    }
    #endregion

    #region KPI 卡片
    private static void WriteKpiRow(ExcelWriter writer, String sheetName, Int32 row, Int32 colCount, (Int32 Start, Int32 End)[] spans, ExcelKpi[] kpis, OfficePalette palette, KpiRowKind kind, Boolean bottomLine)
    {
        var values = new Object[colCount];
        var numberFormats = new String?[kpis.Length];
        for (var i = 0; i < kpis.Length; i++)
        {
            var kpi = kpis[i] ?? new ExcelKpi();
            var (start, end) = spans[i];
            Object cellValue;
            switch (kind)
            {
                case KpiRowKind.Label:
                    cellValue = kpi.Label ?? String.Empty;
                    break;
                case KpiRowKind.Value:
                    cellValue = NormalizeKpiNumber(kpi.Value, out numberFormats[i]);
                    break;
                default:
                    cellValue = NormalizeKpiNumber(BuildKpiTag(kpi), out numberFormats[i]);
                    break;
            }
            values[start] = cellValue;
            // 合并区内其余单元格写入一个空格：Excel 只显示左上角文本，但这能让 LibreOffice 的“已用区域”把合并区末列算进去，避免最右卡片被裁切
            for (var c = start + 1; c <= end && c < colCount; c++) values[c] = " ";
        }

        writer.WriteRow(sheetName, values, new CellFormat());

        for (var i = 0; i < kpis.Length; i++)
        {
            var (start, end) = spans[i];
            var format = CreateKpiFormat(palette, kind, kpis[i] ?? new ExcelKpi(), bottomLine);
            if (numberFormats[i] != null) format.NumberFormat = numberFormats[i];
            for (var c = start; c <= end && c < colCount; c++)
                writer.SetCellFormat(sheetName, row, c, format);
            if (end > start) writer.MergeCell(sheetName, row, start, row, end);
        }

        writer.SetRowHeight(sheetName, row + 1, kind switch
        {
            KpiRowKind.Label => KpiLabelHeight,
            KpiRowKind.Value => KpiValueHeight,
            _ => KpiTagHeight,
        });
    }

    /// <summary>KPI 的数值/趋势文本若本身是可解析的带格式数字（如 "128,400"、"12.8%"），转成数值并带上对应数字格式，避免 ExcelWriter 自动转换后丢失格式</summary>
    private static Object NormalizeKpiNumber(String? text, out String? numberFormat)
    {
        numberFormat = null;
        if (String.IsNullOrEmpty(text)) return String.Empty;
        if (!TryParseNumber(text, null, out var number)) return text!;
        numberFormat = InferNumberFormat(new[] { text! });
        return number;
    }

    private static CellFormat CreateKpiFormat(OfficePalette palette, KpiRowKind kind, ExcelKpi kpi, Boolean bottomLine)
    {
        var fmt = new CellFormat
        {
            FontName = palette.ChineseFont,
            BackgroundColor = palette.SurfaceTint,
            HAlign = HorizontalAlignment.Left,
            VAlign = VerticalAlignment.Center,
            Indent = 1,
            Border = BorderStyle.None,
            // 白色左右边线让相邻卡片自然分开（无间隔列时也能看清边界）
            LeftBorder = BorderStyle.Thin,
            LeftBorderColor = palette.Surface,
            RightBorder = BorderStyle.Thin,
            RightBorderColor = palette.Surface,
        };
        switch (kind)
        {
            case KpiRowKind.Label:
                fmt.FontSize = 10;
                fmt.FontColor = palette.PaperMutedForeground;
                fmt.TopBorder = BorderStyle.Thin;
                fmt.TopBorderColor = palette.Primary;
                break;
            case KpiRowKind.Value:
                fmt.FontSize = 20;
                fmt.Bold = true;
                fmt.FontColor = palette.Ink;
                if (bottomLine)
                {
                    fmt.BottomBorder = BorderStyle.Thin;
                    fmt.BottomBorderColor = palette.Hairline;
                }
                break;
            default:
                fmt.FontSize = 10;
                fmt.FontColor = OfficeStyleKit.GetTrendColor(palette, kpi.Trend);
                fmt.BottomBorder = BorderStyle.Thin;
                fmt.BottomBorderColor = palette.Hairline;
                break;
        }
        return fmt;
    }

    private static String BuildKpiTag(ExcelKpi kpi)
    {
        var tag = kpi.Tag?.Trim() ?? String.Empty;
        if (tag.Length == 0) return tag;
        switch (kpi.Trend?.Trim().ToLowerInvariant())
        {
            case "up" or "positive" or "increase" or "▲" or "+":
                if (!tag.StartsWith("▲", StringComparison.Ordinal)) tag = "▲ " + tag;
                break;
            case "down" or "negative" or "decrease" or "▼" or "-":
                if (!tag.StartsWith("▼", StringComparison.Ordinal)) tag = "▼ " + tag;
                break;
        }
        return tag;
    }
    #endregion

    #region 数字格式推断
    private static Boolean TryParseNumber(String? raw, String? format, out Decimal value)
    {
        value = 0;
        if (String.IsNullOrWhiteSpace(raw)) return false;

        var text = raw!.Trim();
        var percent = text.EndsWith("%", StringComparison.Ordinal);
        var cleaned = CleanNumberText(text);
        if (cleaned.Length == 0) return false;
        if (cleaned[0] == '+') cleaned = cleaned[1..];
        if (cleaned.Length == 0) return false;
        if (!Decimal.TryParse(cleaned, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value)) return false;

        if (percent) value /= 100m;
        // "12.8" + 0.0% 这类百分比格式：数值大于 1 时按“百分点”理解（12.8 → 12.8%）
        else if (format != null && format.Contains('%') && Math.Abs(value) > 1m) value /= 100m;
        return true;
    }

    private static Boolean LooksNumeric(String? raw)
    {
        if (String.IsNullOrWhiteSpace(raw)) return false;
        var cleaned = CleanNumberText(raw!.Trim());
        if (cleaned.Length == 0) return false;
        if (cleaned[0] is '+' or '-') cleaned = cleaned[1..];
        if (cleaned.Length == 0) return false;
        // 保留前导零的编号（如 00312）按文本处理
        if (cleaned.Length > 1 && cleaned[0] == '0' && cleaned[1] is >= '0' and <= '9') return false;
        return Decimal.TryParse(cleaned, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out _);
    }

    private static String CleanNumberText(String text)
    {
        var s = text.Trim();
        if (s.EndsWith("%", StringComparison.Ordinal)) s = s[..^1].TrimEnd();
        foreach (var ch in "¥￥$€£,， 元") s = s.Replace(ch.ToString(), String.Empty);
        return s;
    }

    private static String? InferNumberFormat(IReadOnlyList<String> values)
    {
        if (values.Count == 0) return null;

        var percent = values.Where(v => v.TrimEnd().EndsWith("%", StringComparison.Ordinal)).ToArray();
        if (percent.Length > 0)
        {
            var decimals = percent.Max(v => DecimalCount(v.TrimEnd().TrimEnd('%')));
            var zeros = decimals > 0 ? "." + new String('0', decimals) : String.Empty;
            var signed = percent.Any(v => v.TrimStart().StartsWith("+", StringComparison.Ordinal));
            return signed ? $"+0{zeros}%;-0{zeros}%;0{zeros}%" : $"0{zeros}%";
        }

        var currency = values.FirstOrDefault(v => v.IndexOfAny(['¥', '￥', '$', '€', '£']) >= 0);
        if (currency != null)
        {
            var symbol = currency.First(ch => "¥￥$€£".Contains(ch));
            var decimals = values.Max(DecimalCount);
            var zeros = decimals > 0 ? "." + new String('0', decimals) : String.Empty;
            return symbol + "#,##0" + zeros;
        }

        if (values.Any(v => v.Contains(',')))
        {
            var decimals = values.Max(DecimalCount);
            var zeros = decimals > 0 ? "." + new String('0', decimals) : String.Empty;
            return "#,##0" + zeros;
        }

        return null;
    }

    private static Int32 DecimalCount(String text)
    {
        var index = text.IndexOf('.');
        if (index < 0) return 0;
        var count = 0;
        for (var i = index + 1; i < text.Length; i++)
        {
            if (text[i] >= '0' && text[i] <= '9') count++;
            else break;
        }
        return Math.Min(count, 6);
    }

    /// <summary>估算数字按格式显示后的文本宽度（仅用于列宽，不用于最终值）</summary>
    private static Double EstimateFormattedWidth(String? raw, ColumnPlan plan)
    {
        if (String.IsNullOrEmpty(raw)) return 0;
        if (plan.Numeric && TryParseNumber(raw, plan.Format, out var number))
        {
            var preview = PreviewNumber(number, plan.Format);
            if (preview.Length > 0) return OfficeStyleKit.DisplayWidth(preview);
        }
        return OfficeStyleKit.DisplayWidth(raw);
    }

    private static String PreviewNumber(Decimal value, String? format)
    {
        if (String.IsNullOrWhiteSpace(format)) return value.ToString(CultureInfo.InvariantCulture);

        var section = format!.Split(';')[0];
        var percent = section.Contains('%');
        var v = percent ? value * 100m : value;

        var placeholder = section.IndexOfAny(['0', '#']);
        var prefix = placeholder > 0 ? section[..placeholder] : String.Empty;
        prefix = prefix.Replace("+", String.Empty).Replace("\"", String.Empty).Replace("\\", String.Empty);

        var decimals = 0;
        var dot = section.IndexOf('.');
        if (dot >= 0)
        {
            for (var i = dot + 1; i < section.Length; i++)
            {
                if (section[i] is '0' or '#') decimals++;
                else break;
            }
        }

        var text = section.Contains(',')
            ? v.ToString("N" + decimals, CultureInfo.InvariantCulture)
            : v.ToString("F" + decimals, CultureInfo.InvariantCulture);
        if (v >= 0 && section.StartsWith("+", StringComparison.Ordinal)) text = "+" + text;
        return prefix + text + (percent ? "%" : String.Empty);
    }
    #endregion

    #region 版式辅助
    private static Double TotalWidth(Double[] widths)
    {
        var total = 0d;
        foreach (var w in widths) total += w;
        return total;
    }

    private static Int32 EstimateLines(String text, Double usableWidth)
    {
        if (String.IsNullOrEmpty(text)) return 1;
        if (usableWidth < 4) usableWidth = 4;
        return Math.Max(1, (Int32)Math.Ceiling(OfficeStyleKit.DisplayWidth(text) / usableWidth));
    }

    private static Int32 EstimateChartRows(Int32 heightPx) => Math.Max(3, (Int32)Math.Ceiling(heightPx / DefaultRowPixels) + 1);

    private static void AdvanceRows(ExcelWriter writer, String sheetName, ref Int32 row, Int32 target)
    {
        while (row < target)
        {
            writer.WriteRow(sheetName, [], new CellFormat());
            row++;
        }
    }

    /// <summary>把 0 基列序号转成 Excel 列名（0→A，25→Z，26→AA）</summary>
    private static String ColumnName(Int32 index)
    {
        var name = String.Empty;
        index++;
        while (index > 0)
        {
            var rem = (index - 1) % 26;
            name = (Char)('A' + rem) + name;
            index = (index - 1) / 26;
        }
        return name;
    }

    private static String ResolveConditionalColor(OfficePalette palette, ConditionalFormatValues type, String? explicitColor)
    {
        var color = OfficeStyleKit.TryNormalizeColor(explicitColor);
        if (color != null) return color;

        return type switch
        {
            ConditionalFormatValues.DataBar => OfficeStyleKit.Tint(palette.Primary, 0.35),
            ConditionalFormatValues.ColorScale => OfficeStyleKit.Tint(palette.Primary, 0.45),
            _ => OfficeStyleKit.Tint(palette.Primary, 0.14),
        };
    }

    /// <summary>把区域引用整体下移若干行（如 "A1:E5" → "A3:E7"），用于标题带/副标题/KPI 占位后的区域修正</summary>
    /// <param name="range">区域引用（单元格或区域）</param>
    /// <param name="rows">下移行数</param>
    /// <returns>修正后的区域引用</returns>
    private static String ShiftRange(String range, Int32 rows)
    {
        if (rows == 0 || String.IsNullOrEmpty(range)) return range;

        var parts = range.Split(':');
        for (var i = 0; i < parts.Length; i++)
            parts[i] = ShiftCellRef(parts[i], rows);
        return String.Join(":", parts);
    }

    /// <summary>把单元格引用下移若干行（保留列名与绝对引用符号；整列引用保持原样）</summary>
    private static String ShiftCellRef(String cellRef, Int32 rows)
    {
        var i = 0;
        while (i < cellRef.Length && (cellRef[i] < '0' || cellRef[i] > '9')) i++;
        if (i >= cellRef.Length || !Int32.TryParse(cellRef[i..], out var row)) return cellRef;
        return cellRef[..i] + (row + rows);
    }
    #endregion
}
