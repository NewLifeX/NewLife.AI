using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using NewLife.ChatAI.Helpers;
using NewLife.ChatAI.Models;
using Xunit;

namespace XUnitTest.Helpers;

/// <summary>Excel 看板排版测试。覆盖标题带/KPI/浅品牌表头/汇总行/列格式与对齐/条件格式/图表配色与锚点/旧字段兼容</summary>
[DisplayName("Excel 看板排版测试")]
public class OfficeExcelComposerTests
{
    private static readonly XNamespace Ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace Xdr = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";
    private static readonly OfficePalette Palette = OfficePalette.Resolve("blue");
    private static readonly String[] OldChartColors = ["4F81BD", "C0504D", "9BBB59", "8064A2", "4BACC6", "F79646"];

    #region 辅助
    private static Dictionary<String, String> ReadBook(Byte[] bytes)
    {
        var map = new Dictionary<String, String>(StringComparer.OrdinalIgnoreCase);
        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        foreach (var entry in zip.Entries)
        {
            if (!entry.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)) continue;
            using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
            map[entry.FullName] = reader.ReadToEnd();
        }
        return map;
    }

    private static XDocument Xml(String text) => XDocument.Parse(text);

    private static XElement Cell(XDocument sheet, String reference) => sheet.Descendants(Ns + "c").First(c => (String?)c.Attribute("r") == reference);

    private static String SharedText(XDocument shared, XElement cell)
    {
        Assert.Equal("s", (String?)cell.Attribute("t"));
        var index = Int32.Parse(cell.Element(Ns + "v")!.Value);
        return shared.Descendants(Ns + "si").ElementAt(index).Value;
    }

    private static String? Attr(XElement element, String name) => (String?)element.Attribute(name);

    /// <summary>把 styles.xml 读成可查样式的小工具</summary>
    private sealed class StyleBook
    {
        private readonly XElement[] _xfs;
        private readonly XElement[] _fonts;
        private readonly XElement[] _fills;
        private readonly XElement[] _borders;
        private readonly Dictionary<Int32, String> _formats = [];

        public String Raw { get; }

        public StyleBook(String xml)
        {
            Raw = xml;
            var root = XDocument.Parse(xml).Root!;
            _xfs = root.Element(Ns + "cellXfs")?.Elements(Ns + "xf").ToArray() ?? [];
            _fonts = root.Element(Ns + "fonts")?.Elements(Ns + "font").ToArray() ?? [];
            _fills = root.Element(Ns + "fills")?.Elements(Ns + "fill").ToArray() ?? [];
            _borders = root.Element(Ns + "borders")?.Elements(Ns + "border").ToArray() ?? [];
            foreach (var nf in root.Element(Ns + "numFmts")?.Elements(Ns + "numFmt") ?? [])
                _formats[Int32.Parse(nf.Attribute("numFmtId")!.Value)] = nf.Attribute("formatCode")!.Value;
        }

        private static XElement At(XElement[] items, XElement xf, String attribute)
        {
            var index = Int32.Parse(xf.Attribute(attribute)?.Value ?? "0");
            return items[index];
        }

        public XElement Xf(XElement cell) => _xfs[Int32.Parse(cell.Attribute("s")?.Value ?? "0")];

        public String? Format(XElement cell)
        {
            var id = Int32.Parse(Xf(cell).Attribute("numFmtId")?.Value ?? "0");
            if (_formats.TryGetValue(id, out var code)) return code;
            return id switch
            {
                0 => "General",
                1 => "0",
                2 => "0.00",
                3 => "#,##0",
                4 => "#,##0.00",
                9 => "0%",
                10 => "0.00%",
                49 => "@",
                _ => id.ToString(),
            };
        }

        public String? Horizontal(XElement cell) => Xf(cell).Element(Ns + "alignment")?.Attribute("horizontal")?.Value;

        public Boolean Bold(XElement cell) => At(_fonts, Xf(cell), "fontId").Element(Ns + "b") != null;

        public String? FontColor(XElement cell) => At(_fonts, Xf(cell), "fontId").Element(Ns + "color")?.Attribute("rgb")?.Value;

        public String? Fill(XElement cell) => At(_fills, Xf(cell), "fillId").Element(Ns + "patternFill")?.Element(Ns + "fgColor")?.Attribute("rgb")?.Value;

        public XElement Border(XElement cell, String side) => At(_borders, Xf(cell), "borderId").Element(Ns + side)!;

        public String? BorderStyle(XElement cell, String side) => Border(cell, side)?.Attribute("style")?.Value;

        public String? BorderColor(XElement cell, String side) => Border(cell, side)?.Element(Ns + "color")?.Attribute("rgb")?.Value;
    }

    private static String Rgb(String color) => "FF" + color;
    #endregion

    [Fact]
    [DisplayName("Compose—KPI/标题带/表头/汇总行/图表/脚注整体结构正确")]
    public void Compose_Dashboard_WritesStyledWorkbook()
    {
        var model = new ExcelSheetModel
        {
            Name = "看板",
            Title = "星语 · 看板",
            Subtitle = "副标题一行",
            Kpis =
            [
                new() { Label = "年度营收", Value = "6,840 万元", Tag = "+32.4%", Trend = "up" },
                new() { Label = "月活跃用户", Value = "128,400", Tag = "+18.6%", Trend = "up" },
                new() { Label = "付费转化率", Value = "12.8%", Tag = "+2.4pt", Trend = "up" },
                new() { Label = "客户留存率", Value = "98.6%", Tag = "+1.2pt", Trend = "up" },
            ],
            Headers = ["渠道", "客户数", "营收（万元）", "同比"],
            Rows =
            [
                ["官网直销", "1,000", "2,360.00", "+28.6%"],
                ["生态合作", "900", "1,850.00", "+41.2%"],
                ["合计", "1,900", "6,840.00", "+32.4%"],
            ],
            ColumnFormats = ["@", "#,##0", "#,##0.00", "+0.0%;-0.0%;0.0%"],
            ConditionalFormats = [new() { Range = "C2:C3", Type = "dataBar" }],
            Charts =
            [
                new()
                {
                    Type = "bar",
                    Title = "季度营收",
                    Categories = ["Q1", "Q2"],
                    Series = [new ChartSeries { Name = "营收", Data = [1200, 1480] }],
                    WidthPx = 600,
                    HeightPx = 300,
                },
            ],
            FreezeRows = 1,
            AutoFilter = "A1:D3",
            Note = "示例数据",
        };

        var parts = ReadBook(OfficeExcelKit.Compose([model], "工作簿", "blue"));
        Assert.Contains("xl/charts/chart1.xml", parts.Keys);
        Assert.Contains("xl/drawings/drawing1.xml", parts.Keys);

        var shared = Xml(parts["xl/sharedStrings.xml"]);
        var strings = shared.Root!.Value;
        foreach (var text in new[] { "星语 · 看板", "副标题一行", "年度营收", "6,840 万元", "▲ +32.4%", "渠道", "合计", "注：示例数据" })
            Assert.Contains(text, strings);

        var sheet = Xml(parts["xl/worksheets/sheet1.xml"]);
        // 标题 1 + 副标题 1 + KPI 3 + 间隔 1 → 表头第 7 行；数据 8-9，汇总 10
        Assert.Equal("渠道", SharedText(shared, Cell(sheet, "A7")));
        Assert.Equal("官网直销", SharedText(shared, Cell(sheet, "A8")));
        Assert.Equal("合计", SharedText(shared, Cell(sheet, "A10")));

        // 顶部偏移：冻结 7 行、筛选 A7:D9、条件格式 C8:C9
        Assert.Equal("7", Attr(sheet.Descendants(Ns + "pane").First(), "ySplit"));
        Assert.Equal("A7:D9", Attr(sheet.Descendants(Ns + "autoFilter").First(), "ref"));
        Assert.Equal("C8:C9", Attr(sheet.Descendants(Ns + "conditionalFormatting").First(), "sqref"));

        // 图表自动锚定在内容下方空 1 行：0 基第 11 行
        var drawing = Xml(parts["xl/drawings/drawing1.xml"]);
        var from = drawing.Descendants(Xdr + "from").First();
        Assert.Equal("11", from.Element(Xdr + "row")!.Value);
        Assert.Equal("0", from.Element(Xdr + "col")!.Value);

        // 图表旧色已替换为主题系列色
        var chart = parts["xl/charts/chart1.xml"];
        foreach (var old in OldChartColors) Assert.DoesNotContain(old, chart);
        Assert.Contains($"val=\"{Palette.SeriesColors[0]}\"", chart);
    }

    [Fact]
    [DisplayName("Compose—图表旧系列色替换为调色板 SeriesColors")]
    public void Compose_RecolorsChartSeries()
    {
        var model = new ExcelSheetModel
        {
            Name = "图表",
            Headers = ["季度", "营收", "利润", "人数"],
            Rows = [["Q1", "1200", "240", "10"]],
            ColumnFormats = ["@", "#,##0", "#,##0", "#,##0"],
            Charts =
            [
                new()
                {
                    Type = "line",
                    Title = "趋势",
                    Categories = ["Q1"],
                    Series =
                    [
                        new ChartSeries { Name = "营收", Data = [1200] },
                        new ChartSeries { Name = "利润", Data = [240] },
                        new ChartSeries { Name = "人数", Data = [10] },
                    ],
                },
            ],
        };

        var parts = ReadBook(OfficeExcelKit.Compose([model], "标题", "blue"));
        var chart = parts["xl/charts/chart1.xml"];
        foreach (var old in OldChartColors) Assert.DoesNotContain(old, chart);
        Assert.Contains($"val=\"{Palette.SeriesColors[0]}\"", chart);
        Assert.Contains($"val=\"{Palette.SeriesColors[1]}\"", chart);
        Assert.Contains($"val=\"{Palette.SeriesColors[2]}\"", chart);
    }

    [Fact]
    [DisplayName("Compose—逐列数字格式、百分比规范与左右对齐")]
    public void Compose_AppliesColumnFormatsAndAlignment()
    {
        var model = new ExcelSheetModel
        {
            Name = "明细",
            Headers = ["渠道", "客户数", "营收", "占比", "同比"],
            Rows =
            [
                ["官网直销", "1,236", "2,360.50", "12.8%", "+32.4%"],
                ["生态合作", "998", "1,850.00", "9.6%", "-3.2%"],
            ],
            ColumnFormats = ["@", "#,##0", "#,##0.00", "0.0%", "+0.0%;-0.0%;0.0%"],
        };

        var parts = ReadBook(OfficeExcelKit.Compose([model], "标题", "blue"));
        var sheet = Xml(parts["xl/worksheets/sheet1.xml"]);
        var styles = new StyleBook(parts["xl/styles.xml"]);
        var shared = Xml(parts["xl/sharedStrings.xml"]);

        // 标题占 1 行 → 表头第 2 行、首条数据第 3 行
        Assert.Equal("官网直销", SharedText(shared, Cell(sheet, "A3")));

        // 文本保持字符串；数字字符串被规范成数值（百分比 ÷100）
        Assert.Equal("s", Attr(Cell(sheet, "A3"), "t"));
        Assert.Equal(1236m, Decimal.Parse(Cell(sheet, "B3").Element(Ns + "v")!.Value, CultureInfo.InvariantCulture));
        Assert.Equal(2360.5m, Decimal.Parse(Cell(sheet, "C3").Element(Ns + "v")!.Value, CultureInfo.InvariantCulture));
        Assert.Equal(0.128m, Decimal.Parse(Cell(sheet, "D3").Element(Ns + "v")!.Value, CultureInfo.InvariantCulture));
        Assert.Equal(0.324m, Decimal.Parse(Cell(sheet, "E3").Element(Ns + "v")!.Value, CultureInfo.InvariantCulture));
        Assert.Equal(-0.032m, Decimal.Parse(Cell(sheet, "E4").Element(Ns + "v")!.Value, CultureInfo.InvariantCulture));
        Assert.Null(Cell(sheet, "D3").Attribute("t"));

        // 按列数字格式
        Assert.Equal("@", styles.Format(Cell(sheet, "A3")));
        Assert.Equal("#,##0", styles.Format(Cell(sheet, "B3")));
        Assert.Equal("#,##0.00", styles.Format(Cell(sheet, "C3")));
        Assert.Equal("0.0%", styles.Format(Cell(sheet, "D3")));
        Assert.Equal("+0.0%;-0.0%;0.0%", styles.Format(Cell(sheet, "E3")));

        // 文本左对齐、数字右对齐
        Assert.Equal("left", styles.Horizontal(Cell(sheet, "A3")));
        Assert.Equal("right", styles.Horizontal(Cell(sheet, "B3")));
        Assert.Equal("right", styles.Horizontal(Cell(sheet, "C3")));
        Assert.Equal("right", styles.Horizontal(Cell(sheet, "D3")));
        Assert.Equal("right", styles.Horizontal(Cell(sheet, "E4")));
    }

    [Fact]
    [DisplayName("Compose—表头/斑马纹/汇总行样式走品牌调色板")]
    public void Compose_StylesHeaderZebraAndSummaryRows()
    {
        var model = new ExcelSheetModel
        {
            Name = "明细",
            Subtitle = "说明",
            Headers = ["项目", "数量"],
            Rows = [["A", "10"], ["B", "20"], ["C", "30"], ["Total", "60"]],
        };

        var parts = ReadBook(OfficeExcelKit.Compose([model], "标题", "blue"));
        var shared = Xml(parts["xl/sharedStrings.xml"]);
        var sheet = Xml(parts["xl/worksheets/sheet1.xml"]);
        var styles = new StyleBook(parts["xl/styles.xml"]);

        // 标题第 1 行、副标题第 2 行、表头第 3 行；数据 4-6，汇总 7
        var header = Cell(sheet, "A3");
        Assert.Equal("项目", SharedText(shared, header));
        Assert.Equal(Rgb(Palette.SurfaceTint), styles.Fill(header));
        Assert.True(styles.Bold(header));
        Assert.Equal(Rgb(Palette.Ink), styles.FontColor(header));
        Assert.Equal("medium", styles.BorderStyle(header, "bottom"));
        Assert.Equal(Rgb(Palette.Primary), styles.BorderColor(header, "bottom"));

        // 斑马纹：第 2 条数据行（第 5 行）铺极浅品牌色，首条数据行保持白底
        Assert.Null(styles.Fill(Cell(sheet, "A4")));
        Assert.Equal(Rgb(Palette.RowStripe), styles.Fill(Cell(sheet, "A5")));
        Assert.Null(styles.Fill(Cell(sheet, "A6")));

        // 汇总行：粗体 + SurfaceTint + 顶部品牌细线；数字右对齐、文本左对齐
        var summary = Cell(sheet, "B7");
        Assert.True(styles.Bold(summary));
        Assert.Equal(Rgb(Palette.SurfaceTint), styles.Fill(summary));
        Assert.Equal("thin", styles.BorderStyle(summary, "top"));
        Assert.Equal(Rgb(Palette.Primary), styles.BorderColor(summary, "top"));
        Assert.Equal("right", styles.Horizontal(summary));
        Assert.Equal("left", styles.Horizontal(Cell(sheet, "A7")));
        Assert.Equal("Total", SharedText(shared, Cell(sheet, "A7")));

        // 行高：标题 40、表头 24、数据 22、汇总 26
        String RowHeight(String row) => sheet.Descendants(Ns + "row").First(r => (String?)r.Attribute("r") == row).Attribute("ht")!.Value;
        Assert.Equal("40", RowHeight("1"));
        Assert.Equal("24", RowHeight("3"));
        Assert.Equal("22", RowHeight("4"));
        Assert.Equal("26", RowHeight("7"));
    }

    [Fact]
    [DisplayName("Compose—兼容旧字段：Style 覆盖、整表 NumberFormat 与旧 JSON")]
    public void Compose_SupportsLegacyFieldsAndJson()
    {
        const String json = """
        [{"name":"旧表","headers":["项目","金额"],"rows":[["A","1,234"],["B","2,345"]],"numberFormat":"#,##0","style":{"headerBgColor":"112233","stripeColor":"F1F5F9"},"autoFilter":"A1:B3","conditionalFormats":[{"range":"B2:B3","type":"dataBar","color":"FF8800"}],"freezeRows":1}]
        """;
        var sheets = JsonSerializer.Deserialize<ExcelSheetModel[]>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        var model = sheets[0];
        Assert.Null(model.Subtitle);
        Assert.Null(model.Kpis);
        Assert.Null(model.ColumnFormats);
        Assert.Null(model.Note);
        Assert.Equal("旧表", model.Name);

        var parts = ReadBook(OfficeExcelKit.Compose(sheets, "旧报表", "blue"));
        var shared = Xml(parts["xl/sharedStrings.xml"]);
        var sheet = Xml(parts["xl/worksheets/sheet1.xml"]);
        var styles = new StyleBook(parts["xl/styles.xml"]);

        // 没有 Title 字段 → 单表用工作簿标题作标题带
        Assert.Equal("旧报表", SharedText(shared, Cell(sheet, "A1")));
        // 表头第 2 行；旧 headerBgColor 覆盖浅品牌底，深底自动配白字
        var header = Cell(sheet, "A2");
        Assert.Equal("FF112233", styles.Fill(header));
        Assert.Equal("FFFFFFFF", styles.FontColor(header));
        // 旧 stripeColor 覆盖第 2 条数据行的斑马纹
        Assert.Equal("FFF1F5F9", styles.Fill(Cell(sheet, "A4")));
        // 旧整表 NumberFormat 仍生效
        Assert.Equal("#,##0", styles.Format(Cell(sheet, "B3")));
        // 区域仍按旧语义下移 1 行（只有标题带）
        Assert.Equal("A2:B4", Attr(sheet.Descendants(Ns + "autoFilter").First(), "ref"));
        Assert.Equal("B3:B4", Attr(sheet.Descendants(Ns + "conditionalFormatting").First(), "sqref"));
        Assert.Equal("2", Attr(sheet.Descendants(Ns + "pane").First(), "ySplit"));
        // 显式颜色保持原样
        Assert.Contains("FFFF8800", parts["xl/worksheets/sheet1.xml"]);
    }

    [Fact]
    [DisplayName("Compose—无 ColumnFormats 时自动推断金额/百分比/同比格式，编号保持文本")]
    public void Compose_InfersNumberFormatsAndKeepsIdsAsText()
    {
        var model = new ExcelSheetModel
        {
            Name = "推断",
            Headers = ["项目", "金额", "占比", "同比", "编号"],
            Rows =
            [
                ["A", "2,360", "12.8%", "+32.4%", "00312"],
                ["B", "1,850", "9.6%", "-3.2%", "00418"],
            ],
        };

        var parts = ReadBook(OfficeExcelKit.Compose([model], "标题", "blue"));
        var shared = Xml(parts["xl/sharedStrings.xml"]);
        var sheet = Xml(parts["xl/worksheets/sheet1.xml"]);
        var styles = new StyleBook(parts["xl/styles.xml"]);

        Assert.Equal("#,##0", styles.Format(Cell(sheet, "B3")));
        Assert.Equal("0.0%", styles.Format(Cell(sheet, "C3")));
        Assert.Equal("+0.0%;-0.0%;0.0%", styles.Format(Cell(sheet, "D3")));
        // 00312 这类带前导零的编号保持文本并左对齐
        Assert.Equal("s", Attr(Cell(sheet, "E3"), "t"));
        Assert.Equal("00312", SharedText(shared, Cell(sheet, "E3")));
        Assert.Equal("left", styles.Horizontal(Cell(sheet, "E3")));
        Assert.Equal("right", styles.Horizontal(Cell(sheet, "B3")));
        Assert.Equal("right", styles.Horizontal(Cell(sheet, "D3")));
    }

    [Fact]
    [DisplayName("Compose—图表显式锚点与自动锚点")]
    public void Compose_PlacesChartsAtExplicitAndAutoAnchors()
    {
        var model = new ExcelSheetModel
        {
            Name = "定位",
            Headers = ["项目", "数值"],
            Rows = [["A", "1"], ["B", "2"]],
            Charts =
            [
                new()
                {
                    Type = "bar",
                    Title = "显式",
                    Categories = ["A"],
                    Series = [new ChartSeries { Name = "S", Data = [1] }],
                    AnchorRow = 2,
                    AnchorCol = 1,
                    WidthPx = 300,
                    HeightPx = 200,
                },
                new()
                {
                    Type = "line",
                    Title = "自动",
                    Categories = ["A"],
                    Series = [new ChartSeries { Name = "S", Data = [1] }],
                    WidthPx = 400,
                    HeightPx = 200,
                },
            ],
        };

        var parts = ReadBook(OfficeExcelKit.Compose([model], "标题", "blue"));
        var drawing = Xml(parts["xl/drawings/drawing1.xml"]);
        var froms = drawing.Descendants(Xdr + "from").ToArray();
        Assert.Equal(2, froms.Length);

        // 显式锚点：最终表 0 基第 2 行、第 1 列
        Assert.Equal("2", froms[0].Element(Xdr + "row")!.Value);
        Assert.Equal("1", froms[0].Element(Xdr + "col")!.Value);

        // 自动图表：标题 1 + 表头 1 + 2 数据行 = 4 行，空 1 行后从 0 基第 5 行开始
        Assert.Equal("5", froms[1].Element(Xdr + "row")!.Value);
        Assert.Equal("0", froms[1].Element(Xdr + "col")!.Value);

        // 两张图都在 drawing 里
        Assert.Equal(2, drawing.Descendants(Xdr + "graphicFrame").Count());
    }

    [Fact]
    [DisplayName("Compose—条件格式缺省色为低饱和主题 Tint，未使用 4472C4")]
    public void Compose_ConditionalFormatsUseSoftThemeColors()
    {
        var model = new ExcelSheetModel
        {
            Name = "条件",
            Headers = ["项目", "数值", "占比"],
            Rows = [["A", "10", "1.0%"], ["B", "20", "2.0%"], ["C", "30", "3.0%"]],
            ColumnFormats = ["@", "#,##0", "0.0%"],
            ConditionalFormats =
            [
                new() { Range = "B2:B4", Type = "dataBar" },
                new() { Range = "C2:C4", Type = "colorScale" },
                new() { Range = "B2:B4", Type = "greaterThan", Value = "15" },
            ],
        };

        var parts = ReadBook(OfficeExcelKit.Compose([model], "标题", "blue"));
        var sheetXml = parts["xl/worksheets/sheet1.xml"];
        var stylesXml = parts["xl/styles.xml"];

        Assert.DoesNotContain("4472C4", sheetXml);
        Assert.Contains($"rgb=\"{Rgb(OfficeStyleKit.Tint(Palette.Primary, 0.35))}\"", sheetXml);
        Assert.Contains($"rgb=\"{Rgb(OfficeStyleKit.Tint(Palette.Primary, 0.45))}\"", sheetXml);
        Assert.Contains($"bgColor rgb=\"{Rgb(OfficeStyleKit.Tint(Palette.Primary, 0.14))}\"", stylesXml);
        Assert.Contains("greaterThan", sheetXml);
    }

    [Theory]
    [DisplayName("IsSummaryRow—仅识别首个非空单元格为合计/总计/小计/Total 的行")]
    [InlineData("合计", true)]
    [InlineData("总计（万元）", true)]
    [InlineData("小计", true)]
    [InlineData("Total", true)]
    [InlineData("Subtotal 2026", true)]
    [InlineData("官网直销", false)]
    [InlineData("渠道合计", false)]
    [InlineData("", false)]
    public void IsSummaryRow_DetectsSummaryLabels(String first, Boolean expected)
    {
        Assert.Equal(expected, OfficeExcelKit.IsSummaryRow([first, "1,000"]));
        Assert.False(OfficeExcelKit.IsSummaryRow(null));
    }

    [Fact]
    [DisplayName("Excel 模型—新增字段可通过 JSON 反序列化，KPI/图表锚点字段齐备")]
    public void Models_NewFieldsDeserializeFromJson()
    {
        const String json = """
        {"name":"看板","subtitle":"副标题","note":"示例数据","kpis":[{"label":"年度营收","value":"6,840 万元","tag":"+32.4%","trend":"up"}],"columnFormats":["@","#,##0"],"charts":[{"type":"bar","title":"T","categories":["Q1"],"series":[{"name":"营收","data":[1]}],"anchorRow":7,"anchorCol":1,"widthPx":600,"heightPx":300}]}
        """;
        var model = JsonSerializer.Deserialize<ExcelSheetModel>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        Assert.Equal("副标题", model.Subtitle);
        Assert.Equal("示例数据", model.Note);
        Assert.Single(model.Kpis!);
        Assert.Equal("年度营收", model.Kpis![0].Label);
        Assert.Equal("+32.4%", model.Kpis[0].Tag);
        Assert.Equal("up", model.Kpis[0].Trend);
        Assert.Equal(["@", "#,##0"], model.ColumnFormats);
        Assert.Equal(7, model.Charts![0].AnchorRow);
        Assert.Equal(1, model.Charts[0].AnchorCol);
        Assert.Equal(600, model.Charts[0].WidthPx);
        Assert.Equal(300, model.Charts[0].HeightPx);
    }
}
