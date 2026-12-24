using System;
using System.ComponentModel;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using NewLife.ChatAI.Helpers;
using NewLife.ChatAI.Models;
using NewLife.ChatAI.Tools;
using NewLife.Log;
using NewLife.Office.Word;
using Xunit;

namespace XUnitTest.Helpers;

/// <summary>Word 版式收尾工具测试：数字列推断、编号关系修复、封面/指标卡/表格输出</summary>
public class OfficeWordKitTests
{
    [Fact]
    [DisplayName("InferNumericColumns—识别金额/百分比列并排除日期与文本列")]
    public void InferNumericColumns_DetectsNumbers()
    {
        Assert.True(OfficeWordKit.LooksNumeric("1,234.5"));
        Assert.True(OfficeWordKit.LooksNumeric("+32.4%"));
        Assert.True(OfficeWordKit.LooksNumeric("6,840 万元"));
        Assert.False(OfficeWordKit.LooksNumeric("2026-07"));
        Assert.False(OfficeWordKit.LooksNumeric("北京"));

        var headers = new[] { "渠道", "新增用户", "转化率", "备注" };
        var rows = new[]
        {
            new[] { "官网直销", "42,600", "13.8%", "含企业服务" },
            new[] { "生态合作", "36,900", "9.6%", "—" },
        };
        var numeric = OfficeWordKit.InferNumericColumns(headers, rows);
        Assert.Equal(new[] { false, true, true, false }, numeric);
    }

    [Fact]
    [DisplayName("Polish—补 numbering 关系并把 Symbol 项目符号换为通用圆点")]
    public void Polish_FixesNumbering()
    {
        using var ms = new MemoryStream();
        using (var writer = new WordWriter())
        {
            writer.AppendParagraph("测试列表", ParagraphStyle.Heading1);
            writer.AppendBulletList(["第一条", "第二条"]);
            writer.Save(ms);
        }

        var palette = OfficePalette.Resolve("blue");
        var bytes = OfficeWordKit.Polish(ms.ToArray(), [], palette);
        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        var rels = Read(zip, "word/_rels/document.xml.rels");
        Assert.Contains("numbering.xml", rels);
        var numbering = Read(zip, "word/numbering.xml");
        Assert.Contains("w:val=\"•\"", numbering);
        Assert.Contains("Arial", numbering);
    }

    [Fact]
    [DisplayName("BuildDocxAsync—输出封面、KPI 卡片、表格右对齐与提示框")]
    public async Task BuildDocxAsync_EmitsDesignedLayout()
    {
        var service = new BuildDocToolService(XTrace.Log);
        var sections = new[]
        {
            new DocSectionModel
            {
                Heading = "01 年度摘要",
                Content = "年度营收稳步增长。",
                Elements =
                [
                    new DocElement
                    {
                        Type = "metrics",
                        Metrics =
                        [
                            new DocMetric { Value = "6,840", Label = "年度营收（万元）", Delta = "同比 +32.4%", Trend = "up" },
                            new DocMetric { Value = "12.8%", Label = "付费转化率", Delta = "同比 +2.4pt", Trend = "up" },
                            new DocMetric { Value = "98.6%", Label = "客户留存率", Delta = "同比 +1.2pt", Trend = "up" },
                        ],
                    },
                    new DocElement
                    {
                        Type = "table",
                        Headers = ["渠道", "营收（万元）", "同比"],
                        Rows = [["官网直销", "2,360", "+28.4%"], ["合计", "6,840", "+32.4%"]],
                        Caption = "表 1 · 示例数据",
                    },
                    new DocElement { Type = "callout", Title = "核心判断", Text = "办公交付成为第二增长曲线。", Variant = "success" },
                    new DocElement { Type = "bullet_list", Items = ["版式由后端控制", "模型只提供内容与语义布局"] },
                ],
            },
        };

        var bytes = await service.BuildDocxAsync(sections, "测试年度报告", "enterprise-blue", "副标题：从可用到好用", ["报告期间：2026 年度"]);
        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        var xml = Read(zip, "word/document.xml");
        var palette = OfficePalette.Resolve("enterprise-blue");

        Assert.Contains("测试年度报告", xml);
        Assert.Contains("副标题：从可用到好用", xml);
        Assert.Contains("报告期间：2026 年度", xml);
        Assert.Contains("w:br w:type=\"page\"", xml);
        Assert.Contains($"w:fill=\"{palette.Ink}\"", xml);          // 数据表头/封面墨色
        Assert.Contains($"w:fill=\"{palette.SurfaceTint}\"", xml);  // KPI 卡浅底/汇总行
        Assert.Contains("w:jc w:val=\"right\"", xml);               // 数字列右对齐
        Assert.Contains("核心判断", xml);
        Assert.Contains("w:w=\"170\"", xml);   // 提示卡单元格上下对称内边距
        Assert.Contains("w:sz=\"24\"", xml);    // 提示卡左侧 3pt 品牌色条
        Assert.Contains("w:val=\"•\"", Read(zip, "word/numbering.xml")); // 项目符号修复
        Assert.Contains("numbering.xml", Read(zip, "word/_rels/document.xml.rels"));
        Assert.True(bytes.Length > 4000);
    }

    private static String Read(ZipArchive zip, String name)
    {
        var entry = zip.GetEntry(name);
        Assert.NotNull(entry);
        using var stream = entry!.Open();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
