using System;
using System.ComponentModel;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;
using NewLife.ChatAI.Helpers;
using NewLife.ChatAI.Models;
using NewLife.Office.Excel;
using Xunit;

namespace XUnitTest.Helpers;

/// <summary>办公文档样式工具测试。覆盖 Word 样式表生成、Excel 样式与列宽估算、颜色工具</summary>
[DisplayName("办公文档样式工具测试")]
public class OfficeStyleKitTests
{
    [Fact]
    [DisplayName("BuildWordStylesXml—输出合法XML且包含品牌样式")]
    public void BuildWordStylesXml_ContainsBrandStyles()
    {
        var palette = OfficePalette.Resolve("blue");
        var xml = OfficeStyleKit.BuildWordStylesXml(palette);

        // XML 合法性（含中文、实体字符处理）
        var doc = new XmlDocument();
        doc.LoadXml(xml);

        // 默认字体与行距/段后
        Assert.Contains("微软雅黑", xml);
        Assert.Contains("<w:spacing w:line=\"348\" w:lineRule=\"auto\" w:after=\"140\"/>", xml);
        // 标题墨色/品牌主色、表格纸面边框
        Assert.Contains($"<w:color w:val=\"{palette.Ink}\"/>", xml);
        Assert.Contains($"<w:color w:val=\"{palette.Primary}\"/>", xml);
        Assert.Contains($"w:color=\"{palette.PaperBorder}\"", xml);
        // 全部被引用 styleId 齐备（缺失会导致段落样式引用断裂）
        Assert.Contains("w:styleId=\"Normal\"", xml);
        Assert.Contains("w:styleId=\"Heading1\"", xml);
        Assert.Contains("w:styleId=\"Heading6\"", xml);
        Assert.Contains("w:styleId=\"TableGrid\"", xml);
    }

    [Fact]
    [DisplayName("BuildWordStylesXml—空参数抛出ArgumentNullException")]
    public void BuildWordStylesXml_Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => OfficeStyleKit.BuildWordStylesXml(null!));
    }

    [Fact]
    [DisplayName("CreateExcelHeaderFormat—浅品牌底配墨色字与品牌底线")]
    public void CreateExcelHeaderFormat_UsesBrandColors()
    {
        var palette = OfficePalette.Resolve("blue");
        var fmt = OfficeStyleKit.CreateExcelHeaderFormat(palette);

        Assert.Equal(palette.SurfaceTint, fmt.BackgroundColor);
        Assert.Equal(palette.Ink, fmt.FontColor);
        Assert.True(fmt.Bold);
        Assert.Equal(HorizontalAlignment.Center, fmt.HAlign);
        Assert.Equal(VerticalAlignment.Center, fmt.VAlign);
        Assert.Equal(BorderStyle.None, fmt.Border);
        Assert.Equal(BorderStyle.Medium, fmt.BottomBorder);
        Assert.Equal(palette.Primary, fmt.BottomBorderColor);
    }

    [Fact]
    [DisplayName("CreateExcelTitleFormat—墨色标题带底配白色左对齐大字")]
    public void CreateExcelTitleFormat_BrandShade()
    {
        var palette = OfficePalette.Resolve("blue");
        var fmt = OfficeStyleKit.CreateExcelTitleFormat(palette);

        Assert.Equal(palette.Ink, fmt.BackgroundColor);
        Assert.Equal("FFFFFF", fmt.FontColor);
        Assert.True(fmt.Bold);
        Assert.Equal(16d, fmt.FontSize);
        Assert.Equal(HorizontalAlignment.Left, fmt.HAlign);
        Assert.Equal(1, fmt.Indent);
    }

    [Fact]
    [DisplayName("CreateExcelDataFormat—极浅行纹、仅底部发丝线且数字格式透传")]
    public void CreateExcelDataFormat_StripeAndFormat()
    {
        var palette = OfficePalette.Resolve("blue");

        var normal = OfficeStyleKit.CreateExcelDataFormat(palette, false, "#,##0.00");
        Assert.Null(normal.BackgroundColor);
        Assert.Equal("#,##0.00", normal.NumberFormat);
        Assert.False(normal.WrapText);
        Assert.Equal(BorderStyle.None, normal.Border);
        Assert.Equal(BorderStyle.Thin, normal.BottomBorder);
        Assert.Equal(palette.Hairline, normal.BottomBorderColor);

        var stripe = OfficeStyleKit.CreateExcelDataFormat(palette, true);
        Assert.Equal(palette.RowStripe, stripe.BackgroundColor);

        var wrap = OfficeStyleKit.CreateExcelDataFormat(palette, false, null, true);
        Assert.True(wrap.WrapText);
    }

    [Fact]
    [DisplayName("Shade与Tint—颜色混合逐通道保留比例")]
    public void Shade_And_Tint_Blend()
    {
        Assert.Equal("EEF3FD", OfficeStyleKit.Tint("2563EB", 0.08));
        Assert.Equal("133276", OfficeStyleKit.Shade("2563EB", 0.5));
        Assert.Equal("808080", OfficeStyleKit.BlendColor("FFFFFF", "000000", 0.5));
        Assert.Equal("808080", OfficeStyleKit.BlendColor("bad", "FFFFFF", 0.5));   // 无效原色回退黑色，不应抛异常
    }

    [Fact]
    [DisplayName("DisplayWidth—中文/全角按2字符计")]
    public void DisplayWidth_CountsWideChars()
    {
        Assert.Equal(5d, OfficeStyleKit.DisplayWidth("中文a"));
        Assert.Equal(0d, OfficeStyleKit.DisplayWidth(null));
    }

    [Fact]
    [DisplayName("EstimateColumnWidths—中文按2字符宽并限制在8~60")]
    public void EstimateColumnWidths_ChineseWide_Clamped()
    {
        var headers = new[] { "序号", "产品名称", "备注" };
        var rows = new[]
        {
            new[] { "1", "无线键盘", "这是一段非常长的中文备注文本用来验证列宽上限被正确截断到六十字符宽度不要再长了真的不要再长了超过上限的部分不会再计入宽度" },
        };
        var widths = OfficeStyleKit.EstimateColumnWidths(headers, rows);

        Assert.Equal(3, widths.Length);
        Assert.Equal(8, widths[0]);       // 过短列 → 下限 8
        Assert.Equal(11, widths[1]);      // "产品名称"宽 8 + 内边距 3
        Assert.Equal(60, widths[2]);      // 超长文本 → 上限 60
    }

    [Fact]
    [DisplayName("EstimateColumnWidths—空数据行时按表头估算")]
    public void EstimateColumnWidths_NullRows_UsesHeaders()
    {
        var widths = OfficeStyleKit.EstimateColumnWidths(["A"], null);

        Assert.Equal(8, widths[0]);
    }

    [Fact]
    [DisplayName("TryNormalizeColor—规范化与无效判定")]
    public void TryNormalizeColor_NormalizesAndRejects()
    {
        Assert.Equal("AABBCC", OfficeStyleKit.TryNormalizeColor("#aabbcc"));
        Assert.Equal("AABBCC", OfficeStyleKit.TryNormalizeColor(" AaBbCc "));
        Assert.Null(OfficeStyleKit.TryNormalizeColor("xyzxyz"));
        Assert.Null(OfficeStyleKit.TryNormalizeColor("12345"));
        Assert.Null(OfficeStyleKit.TryNormalizeColor(null));
        Assert.Equal("FFFFFF", OfficeStyleKit.NormalizeColor(null, "FFFFFF"));
    }

    [Fact]
    [DisplayName("Luma与IsDarkColor—亮度计算与深色判定")]
    public void Luma_And_IsDarkColor()
    {
        Assert.Equal(0, OfficeStyleKit.Luma("000000"));
        Assert.Equal(255, OfficeStyleKit.Luma("FFFFFF"));
        Assert.True(OfficeStyleKit.IsDarkColor("0F172A"));
        Assert.False(OfficeStyleKit.IsDarkColor("FFFFFF"));
        Assert.Equal(128, OfficeStyleKit.Luma("bad"));   // 无效颜色 → 中值
    }

    [Fact]
    [DisplayName("GetCalloutColors—四变体语义色")]
    public void GetCalloutColors_Variants()
    {
        Assert.Equal(("F0FDF4", "22C55E"), OfficeStyleKit.GetCalloutColors("success"));
        Assert.Equal(("FFFBEB", "F59E0B"), OfficeStyleKit.GetCalloutColors("warning"));
        Assert.Equal(("FEF2F2", "EF4444"), OfficeStyleKit.GetCalloutColors("danger"));
        Assert.Equal(("EFF6FF", "3B82F6"), OfficeStyleKit.GetCalloutColors("info"));
        Assert.Equal(("EFF6FF", "3B82F6"), OfficeStyleKit.GetCalloutColors(null));
    }

    [Fact]
    [DisplayName("ResolveTheme—显式传参优先_NAI独立构建无会话回退")]
    public void ResolveTheme_ExplicitWins()
    {
        Assert.Equal("enterprise-blue", OfficeStyleKit.ResolveTheme("enterprise-blue", "12345"));
        Assert.Null(OfficeStyleKit.ResolveTheme(null, "12345"));
        Assert.Null(OfficeStyleKit.ResolveTheme(null, null));
    }

    [Fact]
    [DisplayName("RecolorExcelCharts—替换 ExcelWriter 旧图表色为主题系列色")]
    public void RecolorExcelCharts_ReplacesLegacyColors()
    {
        var palette = OfficePalette.Resolve("blue");
        using var ms = new MemoryStream();
        using (var writer = new ExcelWriter(ms))
        {
            writer.WriteHeader("S", ["季度", "营收"]);
            writer.WriteRow("S", ["Q1", 100]);
            var chart = new ExcelChart { Type = "bar", Title = "营收", Categories = ["Q1", "Q2"], AnchorRow = 3, AnchorCol = 0, WidthPx = 500, HeightPx = 300 };
            chart.Series.Add(new ExcelChartSeries { Name = "营收", Data = [100d, 120d] });
            writer.AddChart("S", chart);
            writer.Save();
        }

        var updated = OfficeStyleKit.RecolorExcelCharts(ms.ToArray(), palette);
        using var zip = new ZipArchive(new MemoryStream(updated), ZipArchiveMode.Read);
        var entry = zip.Entries.First(e => e.FullName.StartsWith("xl/charts/chart", StringComparison.OrdinalIgnoreCase) && e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase));
        using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
        var xml = reader.ReadToEnd();
        Assert.DoesNotContain("4F81BD", xml, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(palette.SeriesColors[0], xml, StringComparison.OrdinalIgnoreCase);
    }
}
