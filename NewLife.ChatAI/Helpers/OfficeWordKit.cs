using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using NewLife.ChatAI.Models;

namespace NewLife.ChatAI.Helpers;

/// <summary>Word 表格类型。Data=数据表；Metrics=一排浅底 KPI 卡片；Callout/Quote=带对称内边距的提示卡</summary>
public enum WordTableKind
{
    /// <summary>数据表</summary>
    Data,

    /// <summary>指标卡组</summary>
    Metrics,

    /// <summary>提示框（左侧色条 + 浅色背景）</summary>
    Callout,

    /// <summary>引用块（左侧品牌线 + 柔底斜体）</summary>
    Quote,
}

/// <summary>Word 表格后处理计划。由 <see cref="OfficeWordKit.Polish"/> 按文档中表格顺序应用</summary>
public sealed class WordTablePlan
{
    /// <summary>表格类型</summary>
    public WordTableKind Kind { get; set; }

    /// <summary>各列宽度（twips），空表示均分</summary>
    public Int32[] ColumnWidths { get; set; } = [];

    /// <summary>各列是否数字列（右对齐），仅数据表有效</summary>
    public Boolean[] NumericColumns { get; set; } = [];

    /// <summary>指标卡趋势（up/down/flat），仅 Metrics 有效</summary>
    public String?[] Trends { get; set; } = [];

    /// <summary>显式表头底色（可选），空则用调色板墨色</summary>
    public String? HeaderFill { get; set; }

    /// <summary>显式表头文字色（可选），空则用白色</summary>
    public String? HeaderFontColor { get; set; }

    /// <summary>显式斑马纹底色（可选），空则用调色板 RowStripe</summary>
    public String? StripeFill { get; set; }

    /// <summary>提示框/引用块的小标题（可选）</summary>
    public String? Title { get; set; }

    /// <summary>提示框/引用块正文</summary>
    public String? Text { get; set; }

    /// <summary>引用来源（可选，仅 Quote 使用）</summary>
    public String? Source { get; set; }

    /// <summary>提示框左侧色条颜色/小标题颜色</summary>
    public String? AccentColor { get; set; }

    /// <summary>提示框/引用块底色</summary>
    public String? FillColor { get; set; }

    /// <summary>正文文字色（可选）</summary>
    public String? TextColor { get; set; }

    /// <summary>正文是否加粗</summary>
    public Boolean Bold { get; set; }

    /// <summary>正文是否斜体</summary>
    public Boolean Italic { get; set; }

    /// <summary>正文是否下划线</summary>
    public Boolean Underline { get; set; }

    /// <summary>正文字号（磅，可选）</summary>
    public Single? FontSize { get; set; }
}

/// <summary>Word 文档收尾工具。补足 WordWriter 表格 API 无法直接表达的细节：表头/斑马纹/横向细线、数字列右对齐、单元格内边距、KPI 卡片组</summary>
public static class OfficeWordKit
{
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly Regex _numberRegex = new(@"^[+\-−]?[¥￥$€]?\s*\d[\d,]*(\.\d+)?\s*(%|％|万元|亿元|元|万|亿|pt|个百分点|人|个|天|次|ms|s)?$", RegexOptions.Compiled);

    /// <summary>判断文本是否像数字（支持千分位、百分比、常见金额/数量单位）</summary>
    /// <param name="text">单元格文本</param>
    /// <returns>是否为数字文本</returns>
    public static Boolean LooksNumeric(String? text)
    {
        if (text.IsNullOrWhiteSpace()) return false;
        return _numberRegex.IsMatch(text!.Trim());
    }

    /// <summary>按列推断是否为数字列（非空单元格中数字占比达到 60% 且至少一个数字）</summary>
    /// <param name="headers">表头</param>
    /// <param name="rows">数据行</param>
    /// <returns>与列数等长的布尔数组</returns>
    public static Boolean[] InferNumericColumns(String[]? headers, String[][]? rows)
    {
        var count = headers?.Length ?? 0;
        if (rows != null)
        {
            foreach (var row in rows)
                if (row != null && row.Length > count) count = row.Length;
        }
        var result = new Boolean[count];
        if (count == 0 || rows == null || rows.Length == 0) return result;

        for (var c = 0; c < count; c++)
        {
            var nonEmpty = 0;
            var numeric = 0;
            foreach (var row in rows)
            {
                if (row == null || c >= row.Length) continue;
                var text = row[c];
                if (text.IsNullOrWhiteSpace()) continue;
                nonEmpty++;
                if (LooksNumeric(text)) numeric++;
            }
            result[c] = nonEmpty > 0 && numeric > 0 && numeric * 10 >= nonEmpty * 6;
        }
        return result;
    }

    /// <summary>后处理 docx：按表格顺序应用数据表/KPI 卡样式，返回新字节</summary>
    /// <param name="docxBytes">WordWriter.Save 生成的 docx 字节</param>
    /// <param name="plans">与文档中表格顺序一致的样式计划</param>
    /// <param name="palette">办公文档调色板</param>
    /// <returns>处理后的 docx 字节</returns>
    public static Byte[] Polish(Byte[] docxBytes, IReadOnlyList<WordTablePlan> plans, OfficePalette palette)
    {
        if (docxBytes == null || docxBytes.Length == 0) return docxBytes ?? [];
        if (palette == null) throw new ArgumentNullException(nameof(palette));
        plans ??= [];

        using var copy = new MemoryStream();
        copy.Write(docxBytes, 0, docxBytes.Length);
        copy.Position = 0;
        using (var zip = new ZipArchive(copy, ZipArchiveMode.Update, leaveOpen: true))
        {
            var entry = zip.GetEntry("word/document.xml");
            if (entry == null) return docxBytes;
            String xml;
            using (var reader = new StreamReader(entry.Open(), Encoding.UTF8))
                xml = reader.ReadToEnd();

            var doc = XDocument.Parse(xml, LoadOptions.PreserveWhitespace);
            var body = doc.Root?.Element(W + "body");
            var tables = body?.Elements(W + "tbl").ToList() ?? [];
            for (var i = 0; i < tables.Count && i < plans.Count; i++)
                ApplyTable(tables[i], plans[i], palette);

            var updated = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" + doc.ToString(SaveOptions.DisableFormatting);
            using var stream = entry.Open();
            stream.SetLength(0);
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                writer.Write(updated);

            FixNumbering(zip, palette);
        }
        return copy.ToArray();
    }

    /// <summary>修正列表：补 numbering 关系、替换跨字体不稳定的 Symbol 项目符号，并收紧缩进</summary>
    private static void FixNumbering(ZipArchive zip, OfficePalette palette)
    {
        var numbering = zip.GetEntry("word/numbering.xml");
        if (numbering != null)
        {
            String xml;
            using (var reader = new StreamReader(numbering.Open(), Encoding.UTF8))
                xml = reader.ReadToEnd();
            var doc = XDocument.Parse(xml, LoadOptions.PreserveWhitespace);
            foreach (var lvl in doc.Descendants(W + "lvl"))
            {
                var format = lvl.Element(W + "numFmt")?.Attribute(W + "val")?.Value;
                var isBullet = format == "bullet";
                var lvlText = lvl.Element(W + "lvlText");
                if (lvlText != null && isBullet)
                {
                    lvlText.SetAttributeValue(W + "val", "•");
                    var rPr = lvl.Element(W + "rPr");
                    if (rPr == null)
                    {
                        rPr = new XElement(W + "rPr");
                        lvl.Add(rPr);
                    }
                    var fonts = rPr.Element(W + "rFonts");
                    if (fonts == null)
                    {
                        fonts = new XElement(W + "rFonts");
                        rPr.Add(fonts);
                    }
                    fonts.SetAttributeValue(W + "ascii", "Arial");
                    fonts.SetAttributeValue(W + "hAnsi", "Arial");
                    fonts.SetAttributeValue(W + "eastAsia", palette.ChineseFont);
                    fonts.Attributes(W + "hint").Remove();
                }
                var pPr = lvl.Element(W + "pPr");
                var ind = pPr?.Element(W + "ind");
                if (ind != null)
                {
                    ind.SetAttributeValue(W + "left", isBullet ? 420 : 460);
                    ind.SetAttributeValue(W + "hanging", isBullet ? 220 : 280);
                }
            }
            WriteEntry(numbering, "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" + doc.ToString(SaveOptions.DisableFormatting));
        }

        var relsEntry = zip.GetEntry("word/_rels/document.xml.rels");
        if (relsEntry == null) return;
        String relsXml;
        using (var reader = new StreamReader(relsEntry.Open(), Encoding.UTF8))
            relsXml = reader.ReadToEnd();
        if (relsXml.Contains("numbering.xml", StringComparison.OrdinalIgnoreCase)) return;
        const String relNs = "http://schemas.openxmlformats.org/package/2006/relationships";
        var relsDoc = XDocument.Parse(relsXml, LoadOptions.PreserveWhitespace);
        if (relsDoc.Root == null) return;
        relsDoc.Root.Add(new XElement(XName.Get("Relationship", relNs),
            new XAttribute("Id", "rNumbering"),
            new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/numbering"),
            new XAttribute("Target", "numbering.xml")));
        WriteEntry(relsEntry, "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" + relsDoc.ToString(SaveOptions.DisableFormatting));
    }

    private static void WriteEntry(ZipArchiveEntry entry, String content)
    {
        using var stream = entry.Open();
        stream.SetLength(0);
        using var writer = new StreamWriter(stream, new UTF8Encoding(false));
        writer.Write(content);
    }

    private static void ApplyTable(XElement table, WordTablePlan plan, OfficePalette palette)
    {
        if (plan.Kind is WordTableKind.Callout or WordTableKind.Quote)
        {
            ApplyCardTable(table, plan, palette);
            return;
        }

        var rows = table.Elements(W + "tr").ToList();
        if (rows.Count == 0) return;
        var colCount = rows.Max(r => r.Elements(W + "tc").Count());
        if (colCount == 0) return;

        var widths = BuildWidths(plan.ColumnWidths, colCount, 9072);
        var total = widths.Sum();
        var isMetrics = plan.Kind == WordTableKind.Metrics;

        // tblPr：完整重建，保证子元素符合 OOXML 顺序（tblW → tblBorders → tblLayout → tblCellMar）
        table.Element(W + "tblPr")?.Remove();
        var tblPr = new XElement(W + "tblPr");
        tblPr.Add(new XElement(W + "tblW", new XAttribute(W + "w", total), new XAttribute(W + "type", "dxa")));
        var borders = new XElement(W + "tblBorders");
        if (isMetrics)
        {
            foreach (var edge in new[] { "top", "left", "bottom", "right", "insideH", "insideV" })
                borders.Add(new XElement(W + edge, new XAttribute(W + "val", "nil")));
        }
        else
        {
            borders.Add(NilOrLine("top", palette.Hairline));
            borders.Add(NilOrLine("left", null));
            borders.Add(NilOrLine("bottom", palette.Hairline));
            borders.Add(NilOrLine("right", null));
            borders.Add(NilOrLine("insideH", palette.Hairline));
            borders.Add(NilOrLine("insideV", null));
        }
        tblPr.Add(borders);
        tblPr.Add(new XElement(W + "tblLayout", new XAttribute(W + "type", "fixed")));
        var margins = new XElement(W + "tblCellMar");
        var (marTop, marBottom, marLeft, marRight) = isMetrics ? (140, 140, 150, 150) : (70, 70, 130, 130);
        margins.Add(Margin("top", marTop));
        margins.Add(Margin("left", marLeft));
        margins.Add(Margin("bottom", marBottom));
        margins.Add(Margin("right", marRight));
        tblPr.Add(margins);
        table.AddFirst(tblPr);

        // tblGrid
        table.Element(W + "tblGrid")?.Remove();
        var grid = new XElement(W + "tblGrid");
        foreach (var w in widths)
            grid.Add(new XElement(W + "gridCol", new XAttribute(W + "w", w)));
        table.Element(W + "tblPr")!.AddAfterSelf(grid);

        for (var r = 0; r < rows.Count; r++)
        {
            var tr = rows[r];
            var trPr = tr.Element(W + "trPr");
            if (trPr == null)
            {
                trPr = new XElement(W + "trPr");
                tr.AddFirst(trPr);
            }
            // 行高：表头更高，数据行留呼吸感，禁止行内跨页断裂
            trPr.Element(W + "cantSplit")?.Remove();
            trPr.Element(W + "trHeight")?.Remove();
            trPr.Element(W + "tblHeader")?.Remove();
            var height = isMetrics
                ? (r == 0 ? 760 : r == 1 ? 290 : 330)
                : (r == 0 ? 520 : 400);
            trPr.Add(new XElement(W + "cantSplit"));
            trPr.Add(new XElement(W + "trHeight", new XAttribute(W + "val", height), new XAttribute(W + "hRule", "atLeast")));
            if (!isMetrics && r == 0)
                trPr.Add(new XElement(W + "tblHeader"));

            var cells = tr.Elements(W + "tc").ToList();
            var firstText = cells.Count > 0 ? cells[0].Value.Trim() : String.Empty;
            var isTotalRow = !isMetrics && r > 0 && firstText is "合计" or "总计" or "小计" or "Total" or "TOTAL";
            for (var c = 0; c < cells.Count; c++)
            {
                var tc = cells[c];
                var tcPr = tc.Element(W + "tcPr");
                if (tcPr == null)
                {
                    tcPr = new XElement(W + "tcPr");
                    tc.AddFirst(tcPr);
                }
                tcPr.Element(W + "tcW")?.Remove();
                tcPr.Element(W + "tcBorders")?.Remove();
                tcPr.Element(W + "shd")?.Remove();
                tcPr.Element(W + "vAlign")?.Remove();
                tcPr.Add(new XElement(W + "tcW", new XAttribute(W + "w", widths[Math.Min(c, widths.Length - 1)]), new XAttribute(W + "type", "dxa")));
                if (isMetrics && r == 0)
                {
                    var cellBorders = new XElement(W + "tcBorders");
                    cellBorders.Add(new XElement(W + "top", new XAttribute(W + "val", "single"), new XAttribute(W + "sz", "18"), new XAttribute(W + "space", "0"), new XAttribute(W + "color", palette.Primary)));
                    tcPr.Add(cellBorders);
                }
                var headerFill = plan.HeaderFill ?? palette.Ink;
                var stripeFill = plan.StripeFill ?? palette.RowStripe;
                var fill = isMetrics
                    ? palette.SurfaceTint
                    : r == 0
                        ? headerFill
                        : isTotalRow
                            ? palette.SurfaceTint
                            : ((r - 1) % 2 == 1 ? stripeFill : null);
                if (fill != null)
                    tcPr.Add(new XElement(W + "shd", new XAttribute(W + "val", "clear"), new XAttribute(W + "color", "auto"), new XAttribute(W + "fill", fill)));
                tcPr.Add(new XElement(W + "vAlign", new XAttribute(W + "val", "center")));

                foreach (var p in tc.Elements(W + "p"))
                    StyleCellParagraph(p, plan, palette, r, c, isTotalRow);
            }
        }
    }

    /// <summary>
    /// 把提示框/引用块渲染为单格表格：上下内边距严格对称，文字真正居中留白。
    /// 相比段落底纹，表格单元格的 tblCellMar 不会被行距/下伸部吞掉，避免“贴顶、底部空太多”。
    /// </summary>
    private static void ApplyCardTable(XElement table, WordTablePlan plan, OfficePalette palette)
    {
        var row = table.Elements(W + "tr").FirstOrDefault();
        if (row == null) return;

        const Int32 width = 9072;
        var isQuote = plan.Kind == WordTableKind.Quote;
        var accent = OfficeStyleKit.NormalizeColor(plan.AccentColor, palette.Primary);
        var fill = OfficeStyleKit.NormalizeColor(plan.FillColor, isQuote ? palette.RowStripe : palette.SurfaceTint);
        var bodySize = plan.FontSize is > 0 ? (Int32)Math.Round(plan.FontSize.Value * 2) : 20; // 10pt
        var titleSize = Math.Max(18, Math.Min(bodySize, 20));

        // 表级属性：无边框、固定宽度、上下/左右对称内边距
        table.Element(W + "tblPr")?.Remove();
        var tblPr = new XElement(W + "tblPr");
        tblPr.Add(new XElement(W + "tblW", new XAttribute(W + "w", width), new XAttribute(W + "type", "dxa")));
        var borders = new XElement(W + "tblBorders");
        foreach (var edge in new[] { "top", "left", "bottom", "right", "insideH", "insideV" })
            borders.Add(new XElement(W + edge, new XAttribute(W + "val", "nil")));
        tblPr.Add(borders);
        tblPr.Add(new XElement(W + "tblLayout", new XAttribute(W + "type", "fixed")));
        var margins = new XElement(W + "tblCellMar");
        margins.Add(Margin("top", 170));
        margins.Add(Margin("left", 220));
        margins.Add(Margin("bottom", 170));
        margins.Add(Margin("right", 220));
        tblPr.Add(margins);
        table.AddFirst(tblPr);

        table.Element(W + "tblGrid")?.Remove();
        table.Element(W + "tblPr")!.AddAfterSelf(new XElement(W + "tblGrid", new XElement(W + "gridCol", new XAttribute(W + "w", width))));

        var trPr = row.Element(W + "trPr");
        if (trPr == null)
        {
            trPr = new XElement(W + "trPr");
            row.AddFirst(trPr);
        }
        trPr.RemoveNodes();
        trPr.Add(new XElement(W + "cantSplit"));
        trPr.Add(new XElement(W + "trHeight", new XAttribute(W + "val", "400"), new XAttribute(W + "hRule", "atLeast")));

        var tc = row.Elements(W + "tc").FirstOrDefault();
        if (tc == null) return;
        tc.Element(W + "tcPr")?.Remove();
        var tcPr = new XElement(W + "tcPr");
        tcPr.Add(new XElement(W + "tcW", new XAttribute(W + "w", width), new XAttribute(W + "type", "dxa")));
        var cellBorders = new XElement(W + "tcBorders");
        cellBorders.Add(new XElement(W + "top", new XAttribute(W + "val", "nil")));
        cellBorders.Add(new XElement(W + "left", new XAttribute(W + "val", "single"), new XAttribute(W + "sz", isQuote ? "18" : "24"), new XAttribute(W + "space", "0"), new XAttribute(W + "color", accent)));
        cellBorders.Add(new XElement(W + "bottom", new XAttribute(W + "val", "nil")));
        cellBorders.Add(new XElement(W + "right", new XAttribute(W + "val", "nil")));
        tcPr.Add(cellBorders);
        tcPr.Add(new XElement(W + "shd", new XAttribute(W + "val", "clear"), new XAttribute(W + "color", "auto"), new XAttribute(W + "fill", fill)));
        tcPr.Add(new XElement(W + "vAlign", new XAttribute(W + "val", "center")));
        tc.AddFirst(tcPr);

        // 清掉 WordWriter 生成的原始段落，按标题/正文/来源重建，确保字体、颜色和行距可控
        tc.Elements(W + "p").Remove();
        var body = new XElement(W + "p");
        body.Add(ParagraphProperties("left", "280"));
        if (!plan.Title.IsNullOrWhiteSpace())
            body.Add(TextRun(plan.Title + "  ", titleSize, true, false, false, accent, palette));
        AppendTextWithBreaks(body, plan.Text ?? String.Empty, bodySize, plan.Bold, plan.Italic || isQuote, plan.Underline, plan.TextColor ?? (isQuote ? palette.PaperMutedForeground : palette.PaperForeground), palette);
        tc.Add(body);

        if (!plan.Source.IsNullOrWhiteSpace())
        {
            var source = new XElement(W + "p");
            source.Add(ParagraphProperties("right", "240"));
            source.Add(TextRun("—— " + plan.Source, 18, false, false, false, palette.PaperMutedForeground, palette));
            tc.Add(source);
        }
    }

    private static XElement ParagraphProperties(String align, String line) => new(W + "pPr",
        new XElement(W + "spacing", new XAttribute(W + "before", "0"), new XAttribute(W + "after", "0"), new XAttribute(W + "line", line), new XAttribute(W + "lineRule", "auto")),
        new XElement(W + "jc", new XAttribute(W + "val", align)));

    private static XElement TextRun(String text, Int32 size, Boolean bold, Boolean italic, Boolean underline, String color, OfficePalette palette)
    {
        var rPr = new XElement(W + "rPr",
            new XElement(W + "rFonts",
                new XAttribute(W + "ascii", palette.LatinFont),
                new XAttribute(W + "hAnsi", palette.LatinFont),
                new XAttribute(W + "eastAsia", palette.ChineseFont)));
        if (bold) rPr.Add(new XElement(W + "b"));
        if (italic) rPr.Add(new XElement(W + "i"));
        if (underline) rPr.Add(new XElement(W + "u", new XAttribute(W + "val", "single")));
        rPr.Add(new XElement(W + "color", new XAttribute(W + "val", OfficeStyleKit.NormalizeColor(color, palette.PaperForeground))));
        rPr.Add(new XElement(W + "sz", new XAttribute(W + "val", size)));
        rPr.Add(new XElement(W + "szCs", new XAttribute(W + "val", size)));
        return new XElement(W + "r",
            rPr,
            new XElement(W + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), text));
    }

    private static void AppendTextWithBreaks(XElement paragraph, String text, Int32 size, Boolean bold, Boolean italic, Boolean underline, String color, OfficePalette palette)
    {
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0) paragraph.Add(new XElement(W + "r", new XElement(W + "br")));
            if (lines[i].Length > 0)
                paragraph.Add(TextRun(lines[i], size, bold, italic, underline, color, palette));
        }
    }

    private static void StyleCellParagraph(XElement p, WordTablePlan plan, OfficePalette palette, Int32 row, Int32 col, Boolean isTotalRow)
    {
        var isMetrics = plan.Kind == WordTableKind.Metrics;
        var isHeader = !isMetrics && row == 0;
        String align;
        Int32 size;
        Boolean bold;
        String color;
        if (isMetrics)
        {
            align = "center";
            if (row == 0)
            {
                // 长数值自动降一档字号，避免 4 张卡片时把「6,840 万元」挤成两行
                size = p.Value.Trim().Length > 7 ? 36 : 44;
                bold = true;
                color = palette.Ink;
            }
            else if (row == 1)
            {
                size = 18;
                bold = false;
                color = palette.PaperMutedForeground;
            }
            else
            {
                size = 18;
                bold = true;
                var trend = col < plan.Trends.Length ? plan.Trends[col] : null;
                if (trend.IsNullOrEmpty())
                {
                    var deltaText = p.Value;
                    trend = deltaText.StartsWith("+") || deltaText.StartsWith("▲") || deltaText.StartsWith("↑") || deltaText.Contains("增长")
                        ? "up"
                        : deltaText.StartsWith("-") || deltaText.StartsWith("−") || deltaText.StartsWith("▼") || deltaText.StartsWith("↓") || deltaText.Contains("下降")
                            ? "down"
                            : null;
                }
                color = OfficeStyleKit.GetTrendColor(palette, trend);
            }
        }
        else
        {
            var numeric = col < plan.NumericColumns.Length && plan.NumericColumns[col];
            align = numeric ? "right" : "left";
            size = isHeader ? 19 : 19;
            bold = isHeader || col == 0 || isTotalRow;
            color = isHeader ? (plan.HeaderFontColor ?? "FFFFFF") : (col == 0 || isTotalRow ? palette.Ink : palette.PaperForeground);
        }

        var pPr = p.Element(W + "pPr");
        if (pPr == null)
        {
            pPr = new XElement(W + "pPr");
            p.AddFirst(pPr);
        }
        pPr.Element(W + "spacing")?.Remove();
        pPr.Add(new XElement(W + "spacing", new XAttribute(W + "before", "0"), new XAttribute(W + "after", "0"), new XAttribute(W + "line", isMetrics && row == 0 ? "260" : "240"), new XAttribute(W + "lineRule", "auto")));
        pPr.Element(W + "jc")?.Remove();
        pPr.Add(new XElement(W + "jc", new XAttribute(W + "val", align)));

        foreach (var run in p.Elements(W + "r"))
        {
            var rPr = run.Element(W + "rPr");
            if (rPr == null)
            {
                rPr = new XElement(W + "rPr");
                run.AddFirst(rPr);
            }
            rPr.RemoveNodes();
            rPr.Add(new XElement(W + "rFonts",
                new XAttribute(W + "ascii", palette.LatinFont),
                new XAttribute(W + "hAnsi", palette.LatinFont),
                new XAttribute(W + "eastAsia", palette.ChineseFont)));
            if (bold) rPr.Add(new XElement(W + "b"));
            rPr.Add(new XElement(W + "color", new XAttribute(W + "val", color)));
            rPr.Add(new XElement(W + "sz", new XAttribute(W + "val", size)));
            rPr.Add(new XElement(W + "szCs", new XAttribute(W + "val", size)));
        }
    }

    private static Int32[] BuildWidths(Int32[]? source, Int32 colCount, Int32 fallbackTotal)
    {
        var widths = new Int32[colCount];
        if (source != null && source.Length == colCount && source.All(v => v > 0))
        {
            var srcSum = source.Sum();
            for (var i = 0; i < colCount; i++)
                widths[i] = (Int32)Math.Round((Double)source[i] * fallbackTotal / srcSum);
        }
        else
        {
            var each = fallbackTotal / colCount;
            for (var i = 0; i < colCount; i++)
                widths[i] = each;
            widths[^1] += fallbackTotal - each * colCount;
        }
        return widths;
    }

    private static XElement NilOrLine(String edge, String? color) => color == null
        ? new XElement(W + edge, new XAttribute(W + "val", "nil"))
        : new XElement(W + edge, new XAttribute(W + "val", "single"), new XAttribute(W + "sz", "4"), new XAttribute(W + "space", "0"), new XAttribute(W + "color", color));

    private static XElement Margin(String edge, Int32 value) => new(W + edge, new XAttribute(W + "w", value), new XAttribute(W + "type", "dxa"));
}
