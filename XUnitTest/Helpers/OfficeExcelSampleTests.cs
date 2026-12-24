using System;
using System.ComponentModel;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using NewLife.ChatAI.Helpers;
using Xunit;

namespace XUnitTest.Helpers;

/// <summary>Excel 看板样张导出与结构核验。输出到 STARCHAT_EXCEL_OUT 或测试目录的“样本文档”</summary>
[DisplayName("Excel 看板样张")]
public class OfficeExcelSampleTests
{
    private static readonly XNamespace Ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    [Fact]
    [DisplayName("样张—星语 2026 年度经营数据看板（3 个工作表 + 品牌图表）")]
    public void Export_AnnualDashboard()
    {
        var bytes = OfficeExcelKit.Compose(OfficeExcelSamples.CreateAnnualDashboard(), OfficeExcelSamples.Title, "blue");

        var dir = Environment.GetEnvironmentVariable("STARCHAT_EXCEL_OUT");
        if (String.IsNullOrWhiteSpace(dir)) dir = Path.Combine(AppContext.BaseDirectory, "样本文档");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, OfficeExcelSamples.FileName);
        File.WriteAllBytes(path, bytes);

        Assert.True(File.Exists(path));
        Assert.True(new FileInfo(path).Length > 8_000);

        using var zip = ZipFile.OpenRead(path);
        var names = zip.Entries.Select(e => e.FullName).ToArray();
        // 3 个工作表 + 1 个图表 + 1 个绘图
        Assert.Equal(3, names.Count(n => n.StartsWith("xl/worksheets/sheet", StringComparison.Ordinal)));
        Assert.Contains("xl/charts/chart1.xml", names);
        Assert.Contains("xl/drawings/drawing1.xml", names);

        var workbook = Read(zip, "xl/workbook.xml");
        foreach (var sheetName in new[] { "经营总览", "渠道明细", "月度明细" })
            Assert.Contains(sheetName, workbook);

        var shared = Read(zip, "xl/sharedStrings.xml");
        foreach (var text in new[] { "星语 · 2026 年度经营数据看板", "年度营收", "6,840 万元", "月活跃用户", "▲ +32.4%", "注：示例数据" })
            Assert.Contains(text, shared);
        // KPI 中的 128,400 / 12.8% 规范成数值 + 列内格式，显示仍与输入一致
        Assert.Contains("<v>128400</v>", Read(zip, "xl/worksheets/sheet1.xml"));
        Assert.Contains("<v>0.128</v>", Read(zip, "xl/worksheets/sheet1.xml"));
        Assert.Contains("formatCode=\"#,##0\"", Read(zip, "xl/styles.xml"));
        Assert.Contains("formatCode=\"0.0%\"", Read(zip, "xl/styles.xml"));

        // 每个工作表标签都用品牌主色
        for (var i = 1; i <= 3; i++)
            Assert.Contains("FF2563EB", Read(zip, $"xl/worksheets/sheet{i}.xml"));

        // 经营总览：KPI 4 张卡 + 图表锚点在 0 基第 7 行（标题 1 + 副标题 1 + KPI 3 + 间隔 1 + 空 1）
        var overview = Read(zip, "xl/worksheets/sheet1.xml");
        Assert.Contains("<mergeCell ref=\"A1:K1\"/>", overview);
        Assert.Contains("<mergeCell ref=\"A4:B4\"/>", overview);
        Assert.Contains("<mergeCell ref=\"J4:K4\"/>", overview);
        var drawing = XDocument.Parse(Read(zip, "xl/drawings/drawing1.xml"));
        var from = drawing.Descendants(XNamespace.Get("http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing") + "from").First();
        Assert.Equal("7", from.Element(XNamespace.Get("http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing") + "row")!.Value);

        // 渠道明细：标题 1 + 副标题 1 + 表头 1 → 冻结 3 行；筛选/条件格式正确下移 2 行；汇总行第 9 行
        var channels = XDocument.Parse(Read(zip, "xl/worksheets/sheet2.xml"));
        Assert.Equal("3", (String?)channels.Descendants(Ns + "pane").First().Attribute("ySplit"));
        Assert.Equal("A3:F8", (String?)channels.Descendants(Ns + "autoFilter").First().Attribute("ref"));
        Assert.Equal(["C4:C8"], channels.Descendants(Ns + "conditionalFormatting").Select(e => (String?)e.Attribute("sqref")).ToArray());
        Assert.Contains("合计", shared);

        // 月度明细：12 个月数据行，筛选 A3:G15
        var monthly = XDocument.Parse(Read(zip, "xl/worksheets/sheet3.xml"));
        Assert.Equal("3", (String?)monthly.Descendants(Ns + "pane").First().Attribute("ySplit"));
        Assert.Equal("A3:G15", (String?)monthly.Descendants(Ns + "autoFilter").First().Attribute("ref"));
        Assert.Equal(["D4:D15"], monthly.Descendants(Ns + "conditionalFormatting").Select(e => (String?)e.Attribute("sqref")).ToArray());

        // 图表系列色：已替换为 blue 主题系列色，不再含 Office 默认旧色
        var chart = Read(zip, "xl/charts/chart1.xml");
        var palette = NewLife.ChatAI.Models.OfficePalette.Resolve("blue");
        foreach (var old in new[] { "4F81BD", "C0504D", "9BBB59", "8064A2", "4BACC6", "F79646" })
            Assert.DoesNotContain(old, chart);
        Assert.Contains($"val=\"{palette.SeriesColors[0]}\"", chart);
        Assert.Contains($"val=\"{palette.SeriesColors[1]}\"", chart);
    }

    [Fact]
    [DisplayName("样张—暖橙主题变体（同一工作簿切换到 warm 卡片主题令牌）")]
    public void Export_WarmThemeVariant()
    {
        var bytes = OfficeExcelKit.Compose(OfficeExcelSamples.CreateAnnualDashboard(), OfficeExcelSamples.Title, "warm");
        var dir = Environment.GetEnvironmentVariable("STARCHAT_EXCEL_OUT");
        if (String.IsNullOrWhiteSpace(dir)) dir = Path.Combine(AppContext.BaseDirectory, "样本文档");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "星语·2026年度经营数据看板-暖橙主题.xlsx");
        File.WriteAllBytes(path, bytes);
        Assert.True(File.Exists(path));

        using var zip = ZipFile.OpenRead(path);
        var chart = Read(zip, "xl/charts/chart1.xml");
        var palette = NewLife.ChatAI.Models.OfficePalette.Resolve("warm");
        Assert.Contains($"val=\"{palette.SeriesColors[0]}\"", chart);
        Assert.DoesNotContain("4F81BD", chart);
    }

    private static String Read(ZipArchive zip, String name)
    {
        using var reader = new StreamReader(zip.GetEntry(name)!.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
