using System;
using System.IO;
using System.Threading.Tasks;
using NewLife.ChatAI.Models;
using NewLife.ChatAI.Tools;
using NewLife.Log;
using Xunit;

namespace XUnitTest.Helpers;

/// <summary>Word 年度报告样张导出。验证封面、章节样式、KPI 卡片、表格右对齐与提示框的真实输出</summary>
public class OfficeWordSampleExportTests
{
    private static readonly String _outDir = Path.Combine(AppContext.BaseDirectory, "办公文档样例");

    [Fact]
    public async Task Export_WordAnnualReportSample()
    {
        Directory.CreateDirectory(_outDir);
        var path = Path.Combine(_outDir, "星语·2026年度经营分析报告.docx");
        var service = new BuildDocToolService(XTrace.Log);
        var sections = new[]
        {
            new DocSectionModel
            {
                Heading = "01 年度摘要",
                HeadingLevel = 1,
                Content = "2026 年，星语 StarChat 完成从通用对话到办公交付的能力跃迁：文档、演示与数据表统一接入卡片设计系统，全年营收 6,840 万元，同比增长 32.4%。",
                Elements =
                [
                    new DocElement
                    {
                        Type = "metrics",
                        Metrics =
                        [
                            new DocMetric { Value = "6,840", Label = "年度营收（万元）", Delta = "同比 +32.4%", Trend = "up" },
                            new DocMetric { Value = "128,400", Label = "月活跃用户", Delta = "同比 +18.6%", Trend = "up" },
                            new DocMetric { Value = "12.8%", Label = "付费转化率", Delta = "同比 +2.4pt", Trend = "up" },
                            new DocMetric { Value = "98.6%", Label = "客户留存率", Delta = "同比 +1.2pt", Trend = "up" },
                        ],
                    },
                    new DocElement
                    {
                        Type = "callout",
                        Title = "核心判断",
                        Text = "增长的主要来源已从“更多对话”转为“更多交付”：办公三件套使用率提升至 46%，成为年度最活跃的高价值场景。",
                        Variant = "info",
                    },
                ],
            },
            new DocSectionModel
            {
                Heading = "02 增长结构：四条渠道协同",
                HeadingLevel = 1,
                Content = "官网直销与企业服务贡献主要增量，生态合作与内容投放承担规模化获客。高价值客户更看重可交付、可复用的文档成果。",
                Elements =
                [
                    new DocElement
                    {
                        Type = "table",
                        Headers = ["渠道", "新增用户", "付费用户", "转化率", "营收（万元）", "同比"],
                        Rows =
                        [
                            ["官网直销", "42,600", "5,860", "13.8%", "2,360", "+28.4%"],
                            ["生态合作", "36,900", "3,540", "9.6%", "1,850", "+41.2%"],
                            ["内容投放", "28,400", "2,130", "7.5%", "1,180", "+22.6%"],
                            ["企业服务", "20,500", "2,010", "9.8%", "1,450", "+35.8%"],
                            ["合计", "128,400", "13,540", "10.5%", "6,840", "+32.4%"],
                        ],
                        Caption = "表 1 · 渠道结构（示例数据）；转化率 = 付费用户 / 新增用户。",
                    },
                    new DocElement
                    {
                        Type = "callout",
                        Title = "增长洞察",
                        Text = "企业服务以 16% 的用户占比贡献了 21% 的营收，是 2027 年最值得加码的市场。",
                        Variant = "success",
                    },
                ],
            },
            new DocSectionModel
            {
                Heading = "03 产品与交付：把复杂工作变成清晰成果",
                HeadingLevel = 1,
                Content = "围绕“输入—理解—生成—交付”链路，办公文档生成器完成视觉系统升级：所有输出共享同一套卡片风格、主题色板和信息层级。",
                Elements =
                [
                    new DocElement
                    {
                        Type = "bullet_list",
                        Items =
                        [
                            "三件套统一采用浅纸底、墨色标题与克制品牌蓝，内容页不再铺大块深色或高饱和色。",
                            "PPT 支持封面、摘要、指标、图表、表格、卡片、时间线、对比与收尾 9 类语义布局。",
                            "Word 与 Excel 自动生成封面、表格、KPI 卡片与经营看板，版式细节由后端负责。",
                            "主题联动：从卡片风格读取 13 色槽、字体对与图表色，与 HTML 卡片保持同一视觉语言。",
                        ],
                    },
                    new DocElement
                    {
                        Type = "callout",
                        Title = "设计结论",
                        Text = "好文档不是“更多装饰”，而是“更清楚的结构 + 更克制的颜色 + 更稳定的规则”。",
                        Variant = "success",
                    },
                ],
            },
            new DocSectionModel
            {
                Heading = "04 2027 行动地图",
                HeadingLevel = 1,
                Content = "以“办公交付”为主线，按季度推进四项重点任务，持续提升从内容到成果的转化效率。",
                Elements =
                [
                    new DocElement
                    {
                        Type = "ordered_list",
                        Items =
                        [
                            "Q1 深化文档模板引擎：补齐行业模板、目录与图表模板，覆盖高频办公文档。",
                            "Q2 打通企业知识库与权限：让文档生成基于企业私域知识，同时保证权限边界与引用可追溯。",
                            "Q3 上线团队协作空间：支持多人共同编辑、版本对比与审批流，沉淀团队级文档资产。",
                            "Q4 规模化行业解决方案：面向制造、零售、专业服务发布场景包，目标企业服务收入占比提升至 30%。",
                        ],
                    },
                    new DocElement
                    {
                        Type = "callout",
                        Title = "风险提示",
                        Text = "需关注模板同质化与生成内容的可验证性：关键数据应保留来源标注，对外文档需经过人工复核。",
                        Variant = "warning",
                    },
                ],
            },
        };

        var bytes = await service.BuildDocxAsync(
            sections,
            "星语 StarChat · 2026 年度经营分析报告",
            "enterprise-blue",
            "从“可用”走向“好用”：AI 办公交付成为第二增长曲线",
            ["报告期间：2026 年度", "编制：星语产品与经营分析组", "数据说明：本样张为版式演示，数据为虚构示例"]);

        await File.WriteAllBytesAsync(path, bytes);
        Assert.True(File.Exists(path));
        Assert.True(new FileInfo(path).Length > 4_000);

        // 主题联动样张：同一内容、同一生成器，仅把卡片风格主题换成 warm（暖橙）
        var warmBytes = await service.BuildDocxAsync(
            sections,
            "星语 StarChat · 2026 年度经营分析报告",
            "warm",
            "从“可用”走向“好用”：AI 办公交付成为第二增长曲线",
            ["报告期间：2026 年度", "编制：星语产品与经营分析组", "主题示例：暖橙主题 · 数据为虚构示例"]);
        var warmPath = Path.Combine(_outDir, "星语·2026年度经营分析报告-暖橙主题.docx");
        await File.WriteAllBytesAsync(warmPath, warmBytes);
        Assert.True(File.Exists(warmPath));
    }
}
