using System;
using System.ComponentModel;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using NewLife.ChatAI.Helpers;
using NewLife.ChatAI.Models;
using Xunit;

namespace XUnitTest.Helpers;

/// <summary>《星语·2026年度经营汇报》PPT 样张导出与数据一致性测试</summary>
[DisplayName("PPT 星语年度经营汇报样张")]
public class OfficePptSampleTests
{
    private const String ReportTitle = "星语 StarChat · 2026 年度经营汇报";
    private const String ReportFooter = "星语 StarChat · 2026 年度经营汇报（示例数据）";
    private const String DataSource = "数据来源：星语 StarChat 经营分析（示例数据）";
    private static readonly String _outDir = Path.Combine(AppContext.BaseDirectory, "样本文档");

    [Fact]
    [DisplayName("样张—导出星语·2026年度经营汇报（九页纸感卡片）")]
    public void Export_AnnualReportSample()
    {
        Directory.CreateDirectory(_outDir);
        var path = Path.Combine(_outDir, "星语·2026年度经营汇报.pptx");
        var pages = CreateSamplePages();
        var bytes = OfficeDeckKit.BuildPptx(pages, OfficePalette.Resolve("blue"), ReportTitle);
        File.WriteAllBytes(path, bytes);

        // 测试运行时可把样张额外输出到指定交付目录（如 .tmp/office-work/ppt-out）
        var extraDir = Environment.GetEnvironmentVariable("PPT_SAMPLE_DIR");
        if (!String.IsNullOrWhiteSpace(extraDir))
        {
            Directory.CreateDirectory(extraDir!);
            File.Copy(path, Path.Combine(extraDir!, Path.GetFileName(path)), true);
        }

        Assert.True(File.Exists(path));
        Assert.True(new FileInfo(path).Length > 10_000);

        using (var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read))
        {
            var slides = zip.Entries.Where(e => Regex.IsMatch(e.FullName, @"^ppt/slides/slide\d+\.xml$", RegexOptions.IgnoreCase)).ToArray();
            Assert.Equal(9, slides.Length);
        }

        Assert.Equal(["cover", "summary", "metrics", "chart", "table", "cards", "timeline", "comparison", "closing"], pages.Select(p => p.Layout).ToArray());

        using var check = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        String ReadSlide(Int32 index)
        {
            using var reader = new StreamReader(check.GetEntry($"ppt/slides/slide{index}.xml")!.Open());
            return reader.ReadToEnd();
        }
        String TextOf(String xml) => String.Join("\n", XDocument.Parse(xml).Descendants().Where(e => e.Name.LocalName == "t").Select(e => e.Value));

        var firstText = TextOf(ReadSlide(1));
        Assert.Contains("2026 年度经营汇报", firstText);
        Assert.Contains(ReportFooter, firstText);
        Assert.Contains("01 / 09", firstText);

        var lastText = TextOf(ReadSlide(9));
        Assert.Contains("第二增长曲线", lastText);
        Assert.Contains("09 / 09", lastText);

        var allText = String.Join("\n", Enumerable.Range(1, 9).Select(i => TextOf(ReadSlide(i))));
        Assert.Contains("6,840 万元", allText);
        Assert.Contains("128,400 人", allText);
        Assert.Contains("12.8%", allText);
        Assert.Contains("98.6%", allText);
        Assert.Contains("示例数据", allText);
        Assert.Contains("2027 路线图", allText);
        Assert.Contains("自助增长", allText);
        Assert.Contains("企业深耕", allText);
    }

    [Fact]
    [DisplayName("样张数据—年度营收、季度分解、渠道合计与占比一致")]
    public void SampleData_IsConsistent()
    {
        var pages = CreateSamplePages();
        Assert.InRange(pages.Length, 8, 10);

        // 季度营收合计 = 年度营收 6,840 万元
        var chart = pages[3].Elements.Single(e => e.Type == "chart");
        var revenue = chart.Series!.Single(s => s.Name == "营收").Data;
        var profit = chart.Series!.Single(s => s.Name == "经营利润").Data;
        Assert.Equal([1200d, 1480d, 1890d, 2270d], revenue);
        Assert.Equal(6840d, revenue.Sum(), 0);
        Assert.Equal(1640d, profit.Sum(), 0);
        Assert.Equal(24.0, Math.Round(profit.Sum() / revenue.Sum() * 100, 1), 1);
        Assert.Equal(33.2, Math.Round(revenue[3] / revenue.Sum() * 100, 1), 1);
        Assert.Equal(60.8, Math.Round((revenue[2] + revenue[3]) / revenue.Sum() * 100, 1), 1);

        // 渠道营收合计 = 6,840 万元，占比合计 100.0%
        var table = pages[4].Elements.Single(e => e.Type == "table");
        var channelRows = table.Rows!.Take(4).ToArray();
        var channelTotal = channelRows.Sum(r => Double.Parse(r[1].Replace(",", "")));
        var shareTotal = channelRows.Sum(r => Double.Parse(r[2].TrimEnd('%')));
        Assert.Equal(6840d, channelTotal, 2);
        Assert.Equal(100.0, shareTotal, 2);
        Assert.Equal(["2,360", "1,850", "1,180", "1,450"], channelRows.Select(r => r[1]).ToArray());
        var totalRow = table.Rows!.Last();
        Assert.Equal("合计", totalRow[0]);
        Assert.Equal("6,840", totalRow[1]);
        Assert.Equal("100.0%", totalRow[2]);
        Assert.Equal("+32.4%", totalRow[3]);
        Assert.Contains("52.6%", channelRows[3][3]);

        // 指标页四个值覆盖契约口径
        var metricText = String.Join("|", pages[2].Items.Select(i => $"{i.Value}/{i.Title}/{i.Tag}"));
        Assert.Contains("6,840 万元/年度营收/同比 +32.4%", metricText);
        Assert.Contains("128,400 人/月活跃用户/同比 +18.6%", metricText);
        Assert.Contains("12.8%/付费转化率/同比 +2.4 个百分点", metricText);
        Assert.Contains("98.6%/客户留存率/同比 +1.2 个百分点", metricText);

        // 2027 四阶段行动与收尾三个行动项一致
        var timeline = pages[6].Items;
        Assert.Equal(["Q1", "Q2", "Q3", "Q4"], timeline.Select(i => i.Value).ToArray());
        Assert.Contains("模板引擎", timeline[0].Text);
        Assert.Contains("知识库", timeline[1].Text);
        Assert.Contains("协作空间", timeline[2].Text);
        Assert.Contains("行业", timeline[3].Text);
        Assert.Equal(3, pages[8].Items.Length);
        Assert.Contains("模板引擎", pages[8].Items[0].Text);
        Assert.Contains("协作空间", pages[8].Items[1].Title);
        Assert.Contains("行业方案", pages[8].Items[2].Title);

        // 对比页营收占比：自助增长 = 官网直销 + 内容投放；企业深耕 = 企业服务
        var comparison = pages[7].Items;
        Assert.Equal(2, comparison.Length);
        Assert.Equal("51.8%", comparison[0].Value);
        Assert.Equal("21.2%", comparison[1].Value);
        Assert.Equal(51.8, Math.Round((2360d + 1180d) / 6840d * 100, 1), 1);
        Assert.Equal(21.2, Math.Round(1450d / 6840d * 100, 1), 1);
    }

    /// <summary>构建契约第 4 节统一案例的九页样张模型（示例数据）</summary>
    [Fact]
    [DisplayName("样张—暖橙主题变体（同一内容仅切换卡片风格令牌）")]
    public void Export_WarmThemeVariant()
    {
        Directory.CreateDirectory(_outDir);
        var path = Path.Combine(_outDir, "星语·2026年度经营汇报-暖橙主题.pptx");
        var bytes = OfficeDeckKit.BuildPptx(CreateSamplePages(), OfficePalette.Resolve("warm"), ReportTitle);
        File.WriteAllBytes(path, bytes);
        Assert.True(File.Exists(path));
        Assert.True(new FileInfo(path).Length > 10_000);
    }

    public static PptPageModel[] CreateSamplePages() =>
    [
        new PptPageModel
        {
            Layout = "cover",
            Kicker = "STARCHAT · 2026 ANNUAL REVIEW",
            Title = "星语 · 2026 年度经营汇报",
            Subtitle = "从「可用」走向「好用」，AI 办公交付成为第二增长曲线",
            Footer = ReportFooter,
            ShowPageNumber = true,
        },
        new PptPageModel
        {
            Layout = "summary",
            Kicker = "01 · 年度判断",
            Title = "年度判断：从「可用」走向「好用」",
            Subtitle = "AI 办公交付成为第二增长曲线",
            Source = DataSource,
            Footer = ReportFooter,
            ShowPageNumber = true,
            Items =
            [
                new PptItem { Title = "规模跃升", Text = "营收 6,840 万元，同比增长 32.4%。" },
                new PptItem { Title = "质量改善", Text = "付费转化率 12.8%，同比提升 2.4 个百分点。" },
                new PptItem { Title = "第二曲线", Text = "AI 办公交付从试点走向规模化，成为增长新引擎。" },
            ],
        },
        new PptPageModel
        {
            Layout = "metrics",
            Kicker = "02 · 核心指标",
            Title = "四项核心指标，规模与质量同步向好",
            Takeaway = "增长来自付费转化提升与 AI 办公交付放量，经营质量同步改善。",
            Source = DataSource,
            Footer = ReportFooter,
            ShowPageNumber = true,
            Items =
            [
                new PptItem { Value = "6,840 万元", Title = "年度营收", Tag = "同比 +32.4%", Trend = "up" },
                new PptItem { Value = "128,400 人", Title = "月活跃用户", Tag = "同比 +18.6%", Trend = "up" },
                new PptItem { Value = "12.8%", Title = "付费转化率", Tag = "同比 +2.4 个百分点", Trend = "up" },
                new PptItem { Value = "98.6%", Title = "客户留存率", Tag = "同比 +1.2 个百分点", Trend = "up" },
            ],
        },
        new PptPageModel
        {
            Layout = "chart",
            Kicker = "03 · 增长曲线",
            Title = "营收逐季走高，Q4 贡献全年三分之一",
            Takeaway = "营收逐季走高、利润同步改善，全年营收 6,840 万元，同比增长 32.4%。",
            Source = "数据来源：星语 StarChat 经营分析（示例数据）；单位：万元",
            Footer = ReportFooter,
            ShowPageNumber = true,
            Elements =
            [
                new PptElement
                {
                    Type = "chart",
                    ChartType = "bar",
                    Categories = ["Q1", "Q2", "Q3", "Q4"],
                    Series =
                    [
                        new ChartSeries { Name = "营收", Data = [1200, 1480, 1890, 2270] },
                        new ChartSeries { Name = "经营利润", Data = [250, 340, 450, 600] },
                    ],
                },
            ],
            Items =
            [
                new PptItem { Title = "Q4 单季新高", Text = "营收 2,270 万元，占全年 33.2%。" },
                new PptItem { Title = "盈利同步改善", Text = "经营利润 1,640 万元，利润率 24.0%。" },
                new PptItem { Title = "下半年贡献 60.8%", Text = "营收 4,160 万元，增长动能延续。" },
            ],
        },
        new PptPageModel
        {
            Layout = "table",
            Kicker = "04 · 渠道结构",
            Title = "官网直销稳居第一，企业服务增速领跑",
            Takeaway = "企业服务以 52.6% 的增速领跑，成为第二增长曲线的主要增量。",
            Source = DataSource,
            Footer = ReportFooter,
            ShowPageNumber = true,
            Elements =
            [
                new PptElement
                {
                    Type = "table",
                    Headers = ["渠道", "营收（万元）", "占比", "同比"],
                    Rows =
                    [
                        ["官网直销", "2,360", "34.5%", "+24.8%"],
                        ["生态合作", "1,850", "27.0%", "+31.2%"],
                        ["内容投放", "1,180", "17.3%", "+18.5%"],
                        ["企业服务", "1,450", "21.2%", "+52.6%"],
                        ["合计", "6,840", "100.0%", "+32.4%"],
                    ],
                },
            ],
        },
        new PptPageModel
        {
            Layout = "cards",
            Kicker = "05 · 产品能力",
            Title = "四大能力，支撑 AI 办公交付闭环",
            Takeaway = "从内容生产到决策支持，四大能力构成完整的 AI 办公交付闭环。",
            Footer = ReportFooter,
            ShowPageNumber = true,
            Items =
            [
                new PptItem { Value = "01", Tag = "内容生产", Title = "智能写作", Text = "模板化生成周报与方案，统一表达规范。" },
                new PptItem { Value = "02", Tag = "知识理解", Title = "文档解析", Text = "秒级提炼合同与长文档，结构化关键信息。" },
                new PptItem { Value = "03", Tag = "表达交付", Title = "演示生成", Text = "从提纲到高管汇报，一键生成品牌演示。" },
                new PptItem { Value = "04", Tag = "决策支持", Title = "数据洞察", Text = "自然语言查询经营数据，自动生成图表结论。" },
            ],
        },
        new PptPageModel
        {
            Layout = "timeline",
            Kicker = "06 · 2027 路线图",
            Title = "2027 路线图：四步走向规模化",
            Takeaway = "以模板、知识、协作、行业四步走，完成从工具到平台的跃迁。",
            Source = "说明：2027 年路线图为星语 StarChat 年度规划（示例数据）",
            Footer = ReportFooter,
            ShowPageNumber = true,
            Items =
            [
                new PptItem { Value = "Q1", Title = "模板引擎深化", Text = "深化文档模板引擎，提升版式还原度。" },
                new PptItem { Value = "Q2", Title = "知识库与权限", Text = "打通企业知识库与权限，让知识安全流动。" },
                new PptItem { Value = "Q3", Title = "团队协作空间", Text = "上线团队协作空间，支持共创与审阅。" },
                new PptItem { Value = "Q4", Title = "行业方案规模化", Text = "复制行业方案，形成可复用的交付包。" },
            ],
        },
        new PptPageModel
        {
            Layout = "comparison",
            Kicker = "07 · 增长路径",
            Title = "自助增长 vs 企业深耕：两条曲线并进",
            Takeaway = "自助增长稳住规模基本盘，企业深耕打开第二增长曲线；两者共用一套产品与数据底座。",
            Source = "注：自助增长含官网直销与内容投放，企业深耕含企业服务；生态合作 27.0% 为共同渠道。示例数据",
            Footer = ReportFooter,
            ShowPageNumber = true,
            Items =
            [
                new PptItem
                {
                    Title = "自助增长", Value = "51.8%", Tag = "营收占比", Trend = "up",
                    Text = "基本盘｜官网直销 2,360 万元\n内容投放 1,180 万元\n标准化体验覆盖中小团队",
                },
                new PptItem
                {
                    Title = "企业深耕", Value = "21.2%", Tag = "营收占比", Trend = "up",
                    Text = "第二曲线｜企业服务 1,450 万元\n同比增速 52.6%\n行业方案复制放量",
                },
            ],
        },
        new PptPageModel
        {
            Layout = "closing",
            Kicker = "NEXT STEPS · 2027",
            Title = "把 AI 办公交付，做成第二增长曲线",
            Subtitle = "让每一份文档，都成为企业知识的入口与协作的起点。",
            Footer = ReportFooter,
            ShowPageNumber = true,
            Items =
            [
                new PptItem { Tag = "Q1–Q2", Title = "筑牢产品底座", Text = "Q1 深化文档模板引擎，Q2 打通企业知识库与权限。" },
                new PptItem { Tag = "Q3", Title = "上线团队协作空间", Text = "打通多人共创、审阅与交付，让协作发生在文档里。" },
                new PptItem { Tag = "Q4", Title = "规模化行业方案", Text = "复制可复用的行业交付包，推动企业服务持续放量。" },
            ],
        },
    ];
}
