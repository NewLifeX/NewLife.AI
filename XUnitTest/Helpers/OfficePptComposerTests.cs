using System;
using System.Collections.Generic;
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

/// <summary>PPT 纸感卡片编排器单元测试。覆盖九种语义布局、旧布局兼容、空 Items 降级与主题色传递</summary>
[DisplayName("PPT 纸感卡片编排器")]
public class OfficePptComposerTests
{
    private static readonly OfficePalette _palette = OfficePalette.Resolve("blue");

    private static Byte[] Build(String? theme, params PptPageModel[] pages)
        => OfficeDeckKit.BuildPptx(pages, OfficePalette.Resolve(theme), "测试演示");

    private static Int32 CountSlides(Byte[] bytes)
    {
        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        return zip.Entries.Count(e => Regex.IsMatch(e.FullName, @"^ppt/slides/slide\d+\.xml$", RegexOptions.IgnoreCase));
    }

    private static String ReadEntry(Byte[] bytes, String name)
    {
        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        var entry = zip.GetEntry(name);
        Assert.NotNull(entry);
        using var reader = new StreamReader(entry!.Open());
        return reader.ReadToEnd();
    }

    private static String SlideXml(Byte[] bytes, Int32 index) => ReadEntry(bytes, $"ppt/slides/slide{index + 1}.xml");

    private static String AllText(String xml)
    {
        var doc = XDocument.Parse(xml);
        return String.Join("\n", doc.Descendants().Where(e => e.Name.LocalName == "t").Select(e => e.Value));
    }

    private static String ChartXml(Byte[] bytes)
    {
        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        var entry = zip.Entries.FirstOrDefault(e => Regex.IsMatch(e.FullName, @"^ppt/charts/chart\d+\.xml$", RegexOptions.IgnoreCase));
        Assert.NotNull(entry);
        using var reader = new StreamReader(entry!.Open());
        return reader.ReadToEnd();
    }

    private static PptElement TextElement(String content, String? role = null) => new()
    {
        Type = "text",
        Role = role,
        Content = content,
    };

    private static PptElement TableElement() => new()
    {
        Type = "table",
        Headers = ["渠道", "营收（万元）", "占比"],
        Rows =
        [
            ["官网直销", "2,360", "34.5%"],
            ["生态合作", "1,850", "27.0%"],
            ["合计", "4,210", "61.5%"],
        ],
    };

    private static PptElement ChartElement() => new()
    {
        Type = "chart",
        ChartType = "bar",
        Categories = ["Q1", "Q2", "Q3", "Q4"],
        Series =
        [
            new ChartSeries { Name = "营收", Data = [1200, 1480, 1890, 2270] },
            new ChartSeries { Name = "利润", Data = [250, 340, 450, 600] },
        ],
    };

    private static PptPageModel[] CreateSemanticPages() =>
    [
        new PptPageModel { Layout = "cover", Title = "星语 · 2026 年度经营汇报", Kicker = "STARCHAT", Subtitle = "从可用走向好用", Footer = "示例数据" },
        new PptPageModel
        {
            Layout = "summary", Title = "年度判断", Kicker = "01 · 年度判断", Subtitle = "AI 办公交付成为第二增长曲线",
            Items =
            [
                new PptItem { Title = "规模跃升", Text = "营收 6,840 万元，同比增长 32.4%。" },
                new PptItem { Title = "质量改善", Text = "付费转化率 12.8%，同比提升 2.4 个百分点。" },
                new PptItem { Title = "第二曲线", Text = "AI 办公交付走向规模化。" },
            ],
        },
        new PptPageModel
        {
            Layout = "metrics", Title = "四项核心指标", Kicker = "02 · 核心指标", Takeaway = "规模与质量同步改善。",
            Items =
            [
                new PptItem { Value = "6,840 万元", Title = "年度营收", Tag = "同比 +32.4%", Trend = "up" },
                new PptItem { Value = "128,400 人", Title = "月活跃用户", Tag = "同比 +18.6%", Trend = "up" },
                new PptItem { Value = "12.8%", Title = "付费转化率", Tag = "同比 +2.4 个百分点", Trend = "up" },
            ],
        },
        new PptPageModel
        {
            Layout = "chart", Title = "营收逐季走高", Kicker = "03 · 增长曲线", Takeaway = "全年营收 6,840 万元。",
            Elements = [ChartElement()],
            Items =
            [
                new PptItem { Title = "Q4 单季新高", Text = "营收 2,270 万元，占全年 33.2%。" },
                new PptItem { Title = "盈利同步改善", Text = "利润 1,640 万元，利润率 24.0%。" },
            ],
        },
        new PptPageModel { Layout = "table", Title = "渠道结构", Kicker = "04 · 渠道结构", Takeaway = "企业服务增速领先。", Elements = [TableElement()] },
        new PptPageModel
        {
            Layout = "cards", Title = "四大产品能力", Kicker = "05 · 产品能力",
            Items =
            [
                new PptItem { Value = "01", Tag = "内容生产", Title = "智能写作", Text = "模板化生成周报、方案与复盘。" },
                new PptItem { Value = "02", Tag = "知识理解", Title = "文档解析", Text = "秒级提炼合同与长文档。" },
                new PptItem { Value = "03", Tag = "表达交付", Title = "演示生成", Text = "一键生成统一品牌的演示文稿。" },
                new PptItem { Value = "04", Tag = "决策支持", Title = "数据洞察", Text = "自然语言查询经营数据。" },
            ],
        },
        new PptPageModel
        {
            Layout = "timeline", Title = "2027 路线图", Kicker = "06 · 2027 路线图", Takeaway = "四步走向规模化。",
            Items =
            [
                new PptItem { Value = "Q1", Title = "模板引擎深化", Text = "提升复杂版式还原度。" },
                new PptItem { Value = "Q2", Title = "知识库与权限", Text = "打通企业知识库与权限体系。" },
                new PptItem { Value = "Q3", Title = "团队协作空间", Text = "上线多人共创与审阅。" },
                new PptItem { Value = "Q4", Title = "行业方案规模化", Text = "复制行业解决方案。" },
            ],
        },
        new PptPageModel
        {
            Layout = "comparison", Title = "自助增长 vs 企业深耕", Kicker = "07 · 增长路径", Takeaway = "两条曲线并进。",
            Items =
            [
                new PptItem { Title = "自助增长", Value = "51.8%", Tag = "营收占比", Text = "官网直销 2,360 万元\n内容投放 1,180 万元" },
                new PptItem { Title = "企业深耕", Value = "21.2%", Tag = "营收占比", Text = "企业服务 1,450 万元\n同比增速 52.6%" },
            ],
        },
        new PptPageModel
        {
            Layout = "closing", Title = "把 AI 办公交付做成第二增长曲线", Kicker = "NEXT STEPS", Subtitle = "让文档成为企业知识的入口。", Footer = "示例数据",
            Items =
            [
                new PptItem { Tag = "Q1–Q2", Title = "筑牢产品底座", Text = "深化模板引擎，打通知识库与权限。" },
                new PptItem { Tag = "Q3", Title = "上线团队协作空间", Text = "让协作发生在文档里。" },
                new PptItem { Tag = "Q4", Title = "规模化行业方案", Text = "复制可复用的行业交付包。" },
            ],
        },
    ];

    [Fact]
    [DisplayName("九种语义布局—各生成一页且不抛异常")]
    public void Compose_NineSemanticLayouts()
    {
        var pages = CreateSemanticPages();
        var bytes = Build("blue", pages);

        Assert.Equal(9, CountSlides(bytes));
        Assert.True(bytes.Length > 3000);
        for (var i = 0; i < pages.Length; i++)
        {
            var xml = SlideXml(bytes, i);
            Assert.Contains(pages[i].Title!, AllText(xml));
        }
    }

    [Fact]
    [DisplayName("旧布局—title_only/title_content/two_column/chart_only/blank 仍可生成")]
    public void Compose_LegacyLayouts()
    {
        var pages = new[]
        {
            new PptPageModel
            {
                Layout = "title_only", Title = "旧版封面", Footer = "旧版页脚", ShowPageNumber = true,
                Elements = [TextElement("旧版副标题", "subtitle")],
            },
            new PptPageModel
            {
                Layout = "title_content", Title = "旧版内容页",
                Elements = [TextElement("旧版正文第一行。\n旧版正文第二行。", "body")],
            },
            new PptPageModel
            {
                Layout = "two_column", Title = "旧版双栏",
                Elements = [TextElement("左栏正文", "body"), TextElement("右栏正文", "body")],
            },
            new PptPageModel { Layout = "chart_only", Title = "旧版全幅图表", Elements = [ChartElement()] },
            new PptPageModel { Layout = "blank", Title = "旧版空白", Elements = [TextElement("旧版说明", "caption")] },
        };

        var bytes = Build("blue", pages);
        Assert.Equal(5, CountSlides(bytes));

        var cover = SlideXml(bytes, 0);
        Assert.Contains(_palette.Ink, cover);
        Assert.Contains("旧版副标题", AllText(cover));

        for (var i = 1; i < pages.Length; i++)
            Assert.Contains(_palette.Canvas, SlideXml(bytes, i));

        Assert.Contains("旧版正文第一行", AllText(SlideXml(bytes, 1)));
        Assert.Contains("左栏正文", AllText(SlideXml(bytes, 2)));
        Assert.Contains("右栏正文", AllText(SlideXml(bytes, 2)));
        Assert.Contains("旧版全幅图表", AllText(SlideXml(bytes, 3)));
        Assert.Contains("旧版说明", AllText(SlideXml(bytes, 4)));
    }

    [Fact]
    [DisplayName("图表类型—bar/line/pie/area 四种图表均可生成")]
    public void Compose_ChartVariants()
    {
        var types = new[] { "bar", "line", "pie", "area" };
        var pages = types.Select(type => new PptPageModel
        {
            Layout = "chart",
            Title = $"图表-{type}",
            Elements =
            [
                new PptElement
                {
                    Type = "chart",
                    ChartType = type,
                    Categories = ["Q1", "Q2", "Q3", "Q4"],
                    Series = [new ChartSeries { Name = "营收", Data = [1200, 1480, 1890, 2270] }],
                },
            ],
        }).ToArray();

        var bytes = Build("blue", pages);
        Assert.Equal(4, CountSlides(bytes));
        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        Assert.Equal(4, zip.Entries.Count(e => Regex.IsMatch(e.FullName, @"^ppt/charts/chart\d+\.xml$", RegexOptions.IgnoreCase)));
    }

    [Fact]
    [DisplayName("旧布局—显式 background 仍生效，新语义布局保持纸感底色")]
    public void Compose_LegacyBackgroundIsHonored()
    {
        var pages = new[]
        {
            new PptPageModel { Layout = "title_content", Title = "自定义旧背景", Background = "EFF6FF", Elements = [TextElement("正文", "body")] },
            new PptPageModel { Layout = "metrics", Title = "新指标页", Background = "000000", Items = [new PptItem { Title = "营收", Value = "6,840 万元" }] },
        };
        var bytes = Build("blue", pages);

        Assert.Contains("EFF6FF", SlideXml(bytes, 0));
        var metrics = SlideXml(bytes, 1);
        Assert.Contains(_palette.Canvas, metrics);
        Assert.DoesNotContain("<a:srgbClr val=\"000000\"/>", metrics);
    }

    [Fact]
    [DisplayName("空 Items / 空 Elements—九种语义布局降级不崩")]
    public void Compose_EmptyItems_DoesNotThrow()
    {
        var layouts = new[] { "cover", "summary", "metrics", "chart", "table", "cards", "timeline", "comparison", "closing" };
        var pages = layouts.Select(layout => new PptPageModel { Layout = layout, Title = $"空内容-{layout}", Items = [], Elements = [] }).ToArray();

        var bytes = Build("blue", pages);

        Assert.Equal(9, CountSlides(bytes));
        for (var i = 0; i < layouts.Length; i++)
            Assert.Contains($"空内容-{layouts[i]}", AllText(SlideXml(bytes, i)));
    }

    [Fact]
    [DisplayName("主题色与内容—Ink 封面、Canvas 内容页、SeriesColors 图表、字段透传")]
    public void Compose_ThemeAndContentPassThrough()
    {
        var warm = OfficePalette.Resolve("warm");
        var pages = new[]
        {
            new PptPageModel { Layout = "cover", Title = "暖色封面标题", Kicker = "WARM DECK", Subtitle = "暖色副标题" },
            new PptPageModel
            {
                Layout = "metrics", Title = "核心指标", Kicker = "02 · 指标", Subtitle = "一句核心结论", Takeaway = "结论落到底部。",
                Items =
                [
                    new PptItem { Value = "6,840 万元", Title = "年度营收", Tag = "同比 +32.4%", Trend = "up" },
                    new PptItem { Value = "98.6%", Title = "客户留存率", Tag = "同比 -1.2 个百分点", Trend = "down" },
                    new PptItem { Value = "12.8%", Title = "付费转化率", Tag = "同比 +2.4 个百分点", Trend = "up" },
                ],
            },
            new PptPageModel { Layout = "chart", Title = "季度趋势", Takeaway = "逐季增长。", Elements = [ChartElement()] },
        };

        var bytes = OfficeDeckKit.BuildPptx(pages, warm, "暖色演示");
        Assert.Equal(3, CountSlides(bytes));

        var cover = SlideXml(bytes, 0);
        Assert.Contains(warm.Ink, cover);
        Assert.DoesNotContain("<a:srgbClr val=\"000000\"/>", cover);
        var coverText = AllText(cover);
        Assert.Contains("暖色封面标题", coverText);
        Assert.Contains("WARM DECK", coverText);
        Assert.Contains("暖色副标题", coverText);
        Assert.Contains("01 / 03", coverText);

        var metrics = SlideXml(bytes, 1);
        Assert.Contains(warm.Canvas, metrics);
        Assert.Contains(warm.Ink, metrics);
        Assert.Contains(warm.Primary, metrics);
        var metricsText = AllText(metrics);
        Assert.Contains("核心指标", metricsText);
        Assert.Contains("一句核心结论", metricsText);
        Assert.Contains("6,840 万元", metricsText);
        Assert.Contains("同比 +32.4%", metricsText);
        Assert.Contains("结论落到底部。", metricsText);
        Assert.Contains("02 / 03", metricsText);
        Assert.Contains("WARM DECK", SlideXml(bytes, 0));
        Assert.Contains("▲ 同比 +32.4%", metricsText);

        var chart = ChartXml(bytes);
        Assert.Contains(warm.SeriesColors[0], chart);
        Assert.Contains(warm.SeriesColors[1], chart);
        Assert.Contains("营收", chart);
        Assert.Contains("利润", chart);
    }

    [Fact]
    [DisplayName("样式—标题与内容字数过多时仍生成有效文档")]
    public void Compose_LongText_StillProducesValidDeck()
    {
        var longText = new String('长', 90);
        var bytes = Build("blue",
            new PptPageModel { Layout = "summary", Title = "很长的标题" + new String('甲', 20), Subtitle = new String('乙', 60), Items = [new PptItem { Title = "要点", Text = longText }, new PptItem { Title = "要点二", Text = longText }] },
            new PptPageModel { Layout = "title_content", Title = "旧内容", Elements = [TextElement("正文", "body")] });

        Assert.Equal(2, CountSlides(bytes));
        Assert.Contains("很长的标题", AllText(SlideXml(bytes, 0)));
    }
}
