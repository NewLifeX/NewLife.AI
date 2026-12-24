using System.ComponentModel;
using System.Text.Json;
using NewLife.AI.Tools;
using NewLife.ChatAI.Helpers;
using NewLife.ChatAI.Models;
using NewLife.Collections;
using NewLife.Imaging;
using NewLife.Imaging.Codecs;
using NewLife.Log;
using NewLife.Office.Word;
using NewLife.Serialization;
using Attachment = NewLife.Cube.Entity.Attachment;

namespace NewLife.ChatAI.Tools;

/// <summary>Word 文档生成工具服务。接收结构化节 JSON，用 WordWriter 生成 .docx 并归档到附件表</summary>
/// <param name="log">日志</param>
public class BuildDocToolService(ILog log)
{
    private static readonly HttpClient _httpClient = new() { Timeout = TimeSpan.FromSeconds(30) };

    #region 工具方法

    /// <summary>生成 Word 文档（.docx）并归档到附件表，返回下载链接</summary>
    [ToolDescription("build_doc", Category = "办公", IsSystem = false,
        Triggers = "word,build word,word document,generate doc",
        AssistantTriggers = "word,docx,document,report,proposal,minutes,build_doc",
        ReadOnly = false)]
    [DisplayName("Word Document")]
    [Description("Generate a polished Word report (.docx) and return a download link. The backend owns the paper-card visual system: designed cover (title/subtitle/meta), numbered section headings, brand tables with right-aligned numbers, KPI cards, callouts, lists, images, quotes and code blocks. Prefer semantic elements (metrics, table with caption, callout with title) and let the theme control colors")]
    public async Task<ToolResult> BuildDoc(
        [Description("Document title (up to 30 characters), e.g. Q2 Quarterly Report")] String title,
        [Description(@"Section array (JSON). Each section: heading (e.g. ""01 年度摘要""), headingLevel (1-3, default 1), content (optional lead paragraph), elements (optional). Element types: paragraph ({type,text, optional bold/italic/underline/fontSize/color/alignment/backgroundColor}), bullet_list ({type,items}), ordered_list ({type,items}), metrics ({type:'metrics',metrics:[{value:'6,840 万元',label:'年度营收',delta:'同比 +32.4%',trend:'up'}]}) for 3-4 KPI cards, table ({type,headers,rows,caption?,tableStyle?}; rows is a 2-D array), image ({type,src,widthCm?,heightCm?}), callout ({type,title?,text,variant?=info/success/warning/danger}), kpi ({type,kpiValue,kpiLabel?,kpiTrend?}), quote ({type,text,quoteSource?}), code ({type,text,codeLanguage?}), page_break, divider. Keep one clear idea per section; tables should have <=6 columns and a caption/source when data is factual")] DocSectionModel[]? sections,
        [Description("Theme (optional): a card style key (e.g. enterprise-blue) or a built-in name (blue/dark/corporate/warm/green/minimal); when omitted, the conversation style or brand default is used")] String? theme = null,
        [Description("Optional cover subtitle, one sentence stating the report's focus or core conclusion")] String? subtitle = null,
        [Description(@"Optional cover meta lines, e.g. [""报告期间：2026 年度"",""编制：战略与经营分析组"",""数据说明：示例数据""]")] String[]? meta = null,
        ToolCallContext? context = null)
    {
        if (title.IsNullOrEmpty())
            throw new ToolException("Invalid parameter: title cannot be empty", "Provide a document title and try again.");

        if (sections == null || sections.Length == 0)
            throw new ToolException("Invalid parameter: sections cannot be empty", "Provide a section array and try again, or reply to the user that the document cannot be generated.");
        var sectionList = sections;
        var conversationId = context?.Request?.ConversationId.ToLong() ?? 0;

        // 主题解析：显式传参 > 会话卡片风格 > 品牌默认
        var themeKey = OfficeStyleKit.ResolveTheme(theme, context?.Request?.ConversationId);
        log.Info("[BuildDoc] Generating: {0}, {1} sections, theme: {2}", title, sectionList.Length, themeKey ?? "default");

        var docxBytes = await BuildDocxAsync(sectionList, title, themeKey, subtitle, meta);
        var archiveResult = await ArchiveFileAsync(docxBytes, title,
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document", ".docx", "Word", conversationId);
        // 生成即入制品库（会话内可编辑副本）；观察者与后续调用记录扫描提供幂等补登记
        OfficeStyleKit.TryRegisterGeneratedArtifact(conversationId, archiveResult.AttachmentId, log);

        log.Info("[BuildDoc] Generated: {0}, {1} bytes, URL: {2}", title, docxBytes.Length, archiveResult.Url);

        var buildId = context?.ToolCallId ?? $"docx_{Guid.NewGuid():N}";
        var result = new DocResult(buildId, title, sectionList.Length,
            archiveResult.Url, archiveResult.AttachmentId, docxBytes.Length, themeKey);

        // 从 JsonSerializerOptions.Default 派生以携带 TypeInfoResolver，避免序列化触发 MakeReadOnly 抛错
        var resultJson = JsonSerializer.Serialize(result, new JsonSerializerOptions(JsonSerializerOptions.Default) { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        return ToolResult.ForAudiences(resultJson, $"[已生成{sectionList.Length}节文档：{title}]");
    }

    #endregion

    #region Word 构建

    internal async Task<Byte[]> BuildDocxAsync(DocSectionModel[] sectionList, String title, String? theme, String? subtitle, String[]? meta)
    {
        using var ms = new MemoryStream();
        var writer = new WordWriter();
        writer.DocumentProperties = new DocumentProperties { Title = title, Author = "星语 StarChat" };

        // 品牌视觉：卡片风格主题 → 完整调色板 → 样式表注入（字体/行距/标题配色/表格边框）
        var palette = OfficePalette.Resolve(theme);
        writer.StylesXml = OfficeStyleKit.BuildWordStylesXml(palette);

        // 页面：四边 2.5cm，页脚显示标题与页码
        var page = writer.PageSettings;
        page.MarginTop = page.MarginBottom = 1417;
        page.MarginLeft = page.MarginRight = 1417;
        page.TitlePage = true;
        page.FooterText = title;

        // 设计封面：品牌标识 + 大标题 + 副标题 + 品牌细线 + 元信息；正文另起一页
        WriteCover(writer, title, subtitle, meta, palette);
        writer.AppendPageBreak();

        var tablePlans = new List<WordTablePlan>();
        var contentWidth = writer.PageSettings.PageWidth - writer.PageSettings.MarginLeft - writer.PageSettings.MarginRight;

        foreach (var section in sectionList)
        {
            // 节标题
            if (!section.Heading.IsNullOrEmpty())
            {
                var level = section.HeadingLevel is >= 1 and <= 6 ? section.HeadingLevel : 1;
                writer.AppendHeading(section.Heading!, level);
            }

            // 正文段落
            if (!section.Content.IsNullOrEmpty())
                writer.AppendParagraph(section.Content!, ParagraphStyle.Normal);

            // 结构化元素
            if (section.Elements == null) continue;
            foreach (var elem in section.Elements)
            {
                var runProps = BuildRunProperties(elem);
                switch (elem.Type?.ToLowerInvariant())
                {
                    case "paragraph":
                        if (!elem.Text.IsNullOrEmpty())
                            WriteParagraph(writer, elem, runProps);
                        break;
                    case "bullet_list":
                        if (elem.Items is { Length: > 0 })
                            writer.AppendBulletList(elem.Items);
                        break;
                    case "ordered_list":
                        if (elem.Items is { Length: > 0 })
                            writer.AppendOrderedList(elem.Items);
                        break;
                    case "table":
                        WriteTable(writer, elem, palette, contentWidth, tablePlans);
                        break;
                    case "metrics":
                        WriteMetrics(writer, elem.Metrics, palette, contentWidth, tablePlans);
                        break;
                    case "image":
                        if (!elem.Src.IsNullOrEmpty())
                        {
                            var imgBytes = await TryLoadImageAsync(elem.Src!);
                            if (imgBytes != null)
                            {
                                // 按图片原始比例适配：只给单边尺寸时按比例推算另一边，避免拉伸变形
                                var (fitW, fitH, imageExt) = FitImageSize(imgBytes);
                                Double w, h;
                                if (elem.WidthCm.HasValue && elem.HeightCm.HasValue) { w = elem.WidthCm.Value; h = elem.HeightCm.Value; }
                                else if (elem.WidthCm.HasValue) { w = elem.WidthCm.Value; h = Math.Round(w * fitH / fitW, 2); }
                                else if (elem.HeightCm.HasValue) { h = elem.HeightCm.Value; w = Math.Round(h * fitW / fitH, 2); }
                                else { w = fitW; h = fitH; }
                                writer.InsertImage(imgBytes, imageExt, w, h);
                            }
                        }
                        break;
                    case "page_break":
                        writer.AppendPageBreak();
                        break;
                    case "divider":
                        writer.AppendHorizontalRule(palette.PaperBorder);
                        break;
                    case "callout":
                        WriteCallout(writer, elem, runProps, palette, contentWidth, tablePlans);
                        break;
                    case "kpi":
                        WriteKpi(writer, elem, palette);
                        break;
                    case "quote":
                        WriteQuote(writer, elem, palette, contentWidth, tablePlans);
                        break;
                    case "code":
                        WriteCodeBlock(writer, elem, palette);
                        break;
                }
            }
        }

        writer.Save(ms);
        return OfficeWordKit.Polish(ms.ToArray(), tablePlans, palette);
    }

    /// <summary>从 DocElement 构建 RunProperties（文本格式）</summary>
    private static RunProperties? BuildRunProperties(DocElement elem)
    {
        if (elem.Bold == null && elem.Italic == null && elem.Underline == null
            && elem.FontSize == null && elem.Color.IsNullOrEmpty())
            return null;

        return new RunProperties
        {
            Bold = elem.Bold ?? false,
            Italic = elem.Italic ?? false,
            Underline = elem.Underline ?? false,
            FontSize = elem.FontSize,
            ForeColor = elem.Color,
        };
    }

    /// <summary>渲染段落（支持格式属性）</summary>
    private static void WriteParagraph(WordWriter writer, DocElement elem, RunProperties? runProps)
    {
        var para = writer.AppendParagraph(elem.Text!, ParagraphStyle.Normal, runProps ?? new RunProperties());
        if (!elem.Alignment.IsNullOrEmpty())
            para.Alignment = elem.Alignment;
        if (!elem.BackgroundColor.IsNullOrEmpty())
            para.BackgroundColor = elem.BackgroundColor;
    }

    /// <summary>渲染封面（品牌标识、大标题、副标题、品牌细线和元信息）</summary>
    private static void WriteCover(WordWriter writer, String title, String? subtitle, String[]? meta, OfficePalette palette)
    {
        var brand = new Paragraph { Alignment = "left", SpaceBefore = 0, SpaceAfter = 80 };
        brand.Runs.Add(new Run
        {
            Text = "星语 STARLIGHT",
            Properties = new RunProperties { Bold = true, FontSize = 9, ForeColor = palette.Primary, EastAsiaFontName = palette.ChineseFont, FontName = palette.LatinFont },
        });
        writer.AppendParagraph(brand);

        var kicker = new Paragraph { Alignment = "left", SpaceBefore = 3300, SpaceAfter = 140 };
        kicker.Runs.Add(new Run
        {
            Text = "STARLIGHT · 年度报告",
            Properties = new RunProperties { Bold = true, FontSize = 10, ForeColor = palette.Primary, EastAsiaFontName = palette.ChineseFont, FontName = palette.LatinFont },
        });
        writer.AppendParagraph(kicker);

        var titlePara = new Paragraph { Alignment = "left", SpaceBefore = 40, SpaceAfter = 220, LineSpacingPct = 112 };
        titlePara.Runs.Add(new Run
        {
            Text = title,
            Properties = new RunProperties { Bold = true, FontSize = 32, ForeColor = palette.Ink, EastAsiaFontName = palette.ChineseFont, FontName = palette.LatinFont },
        });
        writer.AppendParagraph(titlePara);

        if (!subtitle.IsNullOrEmpty())
        {
            var subPara = new Paragraph { Alignment = "left", SpaceBefore = 0, SpaceAfter = 260, LineSpacingPct = 140 };
            subPara.Runs.Add(new Run
            {
                Text = subtitle!,
                Properties = new RunProperties { FontSize = 14, ForeColor = palette.PaperMutedForeground, EastAsiaFontName = palette.ChineseFont, FontName = palette.LatinFont },
            });
            writer.AppendParagraph(subPara);
        }

        // 品牌细线：贯穿版心的短色带，作为封面与正文之间的视觉锚点
        writer.AppendHorizontalRule(palette.Primary, 12);

        var metaLines = meta is { Length: > 0 } ? meta : [$"生成时间：{DateTime.Now:yyyy年M月d日}"];
        for (var i = 0; i < metaLines.Length; i++)
        {
            if (metaLines[i].IsNullOrWhiteSpace()) continue;
            var metaPara = new Paragraph { Alignment = "left", SpaceBefore = i == 0 ? 3300 : 40, SpaceAfter = 40, LineSpacingPct = 140 };
            metaPara.Runs.Add(new Run
            {
                Text = metaLines[i],
                Properties = new RunProperties { FontSize = 9.5f, ForeColor = palette.PaperMutedForeground, EastAsiaFontName = palette.ChineseFont, FontName = palette.LatinFont },
            });
            writer.AppendParagraph(metaPara);
        }
    }

    /// <summary>渲染表格（AI 显式样式优先，缺项用品牌默认补齐；生成后处理计划）</summary>
    private static void WriteTable(WordWriter writer, DocElement elem, OfficePalette palette, Int32 contentWidth, List<WordTablePlan> plans)
    {
        if (elem.Headers is not { Length: > 0 } || elem.Rows is not { Length: > 0 }) return;

        var allRows = new List<IEnumerable<String>> { elem.Headers };
        allRows.AddRange(elem.Rows.Select(r => r.AsEnumerable()));

        var brand = OfficeStyleKit.CreateWordTableStyle(palette);
        if (elem.TableStyle != null)
        {
            // 显式样式优先：底色/字色可单独覆盖；只给底色时自动配对比字色
            if (!elem.TableStyle.HeaderBgColor.IsNullOrEmpty())
                brand.HeaderBgColor = elem.TableStyle.HeaderBgColor;
            if (!elem.TableStyle.HeaderFontColor.IsNullOrEmpty())
                brand.HeaderFontColor = elem.TableStyle.HeaderFontColor;
            else if (!elem.TableStyle.HeaderBgColor.IsNullOrEmpty())
                brand.HeaderFontColor = OfficeStyleKit.Luma(elem.TableStyle.HeaderBgColor) < 160 ? "FFFFFF" : "262626";
            if (!elem.TableStyle.StripeColor.IsNullOrEmpty())
                brand.StripeColor = elem.TableStyle.StripeColor;
        }

        // 列宽：按内容宽度比例分配页面可用宽度（替代均分，宽窄列更协调）
        var availW = contentWidth;
        var weights = OfficeStyleKit.EstimateColumnWidths(elem.Headers, elem.Rows);
        var total = weights.Sum();
        var colWidths = Array.Empty<Int32>();
        if (total > 0 && availW > 0)
        {
            var widths = new Int32[weights.Length];
            for (var i = 0; i < weights.Length; i++)
                widths[i] = availW * weights[i] / total;
            brand.ColumnWidths = widths;
            colWidths = widths;
        }

        writer.AppendTable(allRows, firstRowHeader: true, brand);
        plans.Add(new WordTablePlan
        {
            Kind = WordTableKind.Data,
            ColumnWidths = colWidths,
            NumericColumns = OfficeWordKit.InferNumericColumns(elem.Headers, elem.Rows),
            HeaderFill = elem.TableStyle?.HeaderBgColor,
            HeaderFontColor = elem.TableStyle?.HeaderFontColor,
            StripeFill = elem.TableStyle?.StripeColor,
        });

        if (!elem.Caption.IsNullOrEmpty())
        {
            var cap = new Paragraph { Alignment = "left", SpaceBefore = 70, SpaceAfter = 180, LineSpacingPct = 130 };
            cap.Runs.Add(new Run
            {
                Text = elem.Caption,
                Properties = new RunProperties { FontSize = 8.5f, ForeColor = palette.PaperMutedForeground, EastAsiaFontName = palette.ChineseFont, FontName = palette.LatinFont },
            });
            writer.AppendParagraph(cap);
        }
    }

    /// <summary>渲染一组指标卡（3~4 个一排的浅底卡片；超过 4 个自动分组）</summary>
    private static void WriteMetrics(WordWriter writer, DocMetric[]? metrics, OfficePalette palette, Int32 contentWidth, List<WordTablePlan> plans)
    {
        if (metrics == null || metrics.Length == 0) return;
        var brand = OfficeStyleKit.CreateWordTableStyle(palette);
        for (var start = 0; start < metrics.Length; start += 4)
        {
            var group = metrics.Skip(start).Take(4).ToArray();
            if (group.Length == 0) continue;
            var count = group.Length;
            var values = group.Select(m => m.Value ?? String.Empty).ToArray();
            var labels = group.Select(m => m.Label ?? String.Empty).ToArray();
            var deltas = group.Select(m => m.Delta ?? String.Empty).ToArray();
            var rows = new List<IEnumerable<String>>
            {
                values,
                labels,
                deltas,
            };
            var widths = new Int32[count];
            var each = contentWidth / count;
            for (var i = 0; i < count; i++) widths[i] = each;
            widths[^1] += contentWidth - each * count;
            brand.ColumnWidths = widths;
            writer.AppendTable(rows, firstRowHeader: false, brand);
            plans.Add(new WordTablePlan
            {
                Kind = WordTableKind.Metrics,
                ColumnWidths = widths,
                Trends = group.Select(m => m.Trend).ToArray(),
            });
        }
        // 卡片组后留一点呼吸空间
        var spacer = new Paragraph { SpaceBefore = 0, SpaceAfter = 80 };
        spacer.Runs.Add(new Run { Text = String.Empty, Properties = new RunProperties { FontSize = 2 } });
        writer.AppendParagraph(spacer);
    }

    /// <summary>渲染高亮提示框（单格表格：左侧色条 + 浅色底 + 上下对称内边距，不依赖段落底纹）</summary>
    private static void WriteCallout(WordWriter writer, DocElement elem, RunProperties? runProps, OfficePalette palette, Int32 contentWidth, List<WordTablePlan> plans)
    {
        if (elem.Text.IsNullOrEmpty()) return;
        var variant = elem.Variant?.Trim().ToLowerInvariant();
        var (bgColor, borderColor) = variant switch
        {
            "success" => (palette.PositiveSoft, palette.Positive),
            "warning" => (palette.WarningSoft, palette.Warning),
            "danger" => (palette.NegativeSoft, palette.Negative),
            _ => (palette.SurfaceTint, palette.Primary),
        };

        var brand = OfficeStyleKit.CreateWordTableStyle(palette);
        brand.ColumnWidths = [contentWidth];
        var rows = new List<IEnumerable<String>> { new[] { elem.Text! } };
        writer.AppendTable(rows, firstRowHeader: false, brand);
        plans.Add(new WordTablePlan
        {
            Kind = WordTableKind.Callout,
            ColumnWidths = [contentWidth],
            Title = elem.Title,
            Text = elem.Text,
            AccentColor = borderColor,
            FillColor = bgColor,
            TextColor = runProps?.ForeColor,
            Bold = runProps?.Bold ?? false,
            Italic = runProps?.Italic ?? false,
            Underline = runProps?.Underline ?? false,
            FontSize = runProps?.FontSize,
        });
    }

    /// <summary>渲染 KPI 大数字指标</summary>
    private static void WriteKpi(WordWriter writer, DocElement elem, OfficePalette palette)
    {
        if (elem.KpiValue.IsNullOrEmpty()) return;

        // 趋势箭头
        var prefix = elem.KpiTrend?.ToLowerInvariant() switch
        {
            "up" => "▲ ",
            "down" => "▼ ",
            _ => null,
        };
        var displayValue = prefix != null ? $"{prefix}{elem.KpiValue}" : elem.KpiValue;

        // 数值行（大字号加粗、墨色）
        writer.AppendParagraph(displayValue, ParagraphStyle.Normal,
            new RunProperties { Bold = true, FontSize = 26, ForeColor = palette.Ink });

        // 标签行（小字号次要色）
        if (!elem.KpiLabel.IsNullOrEmpty())
            writer.AppendParagraph(elem.KpiLabel, ParagraphStyle.Normal,
                new RunProperties { FontSize = 9.5f, ForeColor = palette.PaperMutedForeground });
    }

    /// <summary>渲染引用块（单格表格：左侧品牌线 + 柔底斜体 + 上下对称内边距）</summary>
    private static void WriteQuote(WordWriter writer, DocElement elem, OfficePalette palette, Int32 contentWidth, List<WordTablePlan> plans)
    {
        if (elem.Text.IsNullOrEmpty()) return;

        var brand = OfficeStyleKit.CreateWordTableStyle(palette);
        brand.ColumnWidths = [contentWidth];
        var rows = new List<IEnumerable<String>> { new[] { elem.Text! } };
        writer.AppendTable(rows, firstRowHeader: false, brand);
        plans.Add(new WordTablePlan
        {
            Kind = WordTableKind.Quote,
            ColumnWidths = [contentWidth],
            Text = elem.Text,
            Source = elem.QuoteSource,
            AccentColor = palette.Primary,
            FillColor = palette.RowStripe,
            TextColor = elem.Color ?? palette.PaperMutedForeground,
            Italic = true,
            FontSize = elem.FontSize.HasValue ? (Single)elem.FontSize.Value : null,
        });
    }

    /// <summary>渲染代码块（等宽字体 + 灰底）</summary>
    private static void WriteCodeBlock(WordWriter writer, DocElement elem, OfficePalette palette)
    {
        if (elem.Text.IsNullOrEmpty()) return;

        var para = new Paragraph { BackgroundColor = "F5F5F5" };
        para.Runs.Add(new Run
        {
            Text = elem.Text,
            Properties = new RunProperties
            {
                FontName = palette.MonoFont,
                EastAsiaFontName = palette.ChineseFont,
                FontSize = elem.FontSize ?? 9.5f,
                ForeColor = elem.Color ?? "333333",
            },
        });
        writer.AppendParagraph(para);
    }

    /// <summary>按图片原始宽高比计算排版尺寸。宽 14cm 基准、高不超 17cm，解析失败回退 14×10</summary>
    private static (Double WidthCm, Double HeightCm, String Extension) FitImageSize(Byte[] bytes)
    {
        const Double maxW = 14.0;
        const Double maxH = 17.0;

        // 只接受 WordWriter 能按实际格式写入的图片；其它格式沿用原回退尺寸
        if (!ImageCodecs.TryReadInfo(bytes, out var info) || info.Width <= 0 || info.Height <= 0)
            return (maxW, 10.0, "png");

        var extension = info.Format?.ToUpperInvariant() switch
        {
            "PNG" => "png",
            "JPEG" => "jpg",
            "GIF" => "gif",
            _ => null,
        };
        if (extension == null) return (maxW, 10.0, "png");

        var ratio = (Double)info.Height / info.Width;
        var w = maxW;
        var h = w * ratio;
        if (h > maxH)
        {
            h = maxH;
            w = h / ratio;
        }
        return (Math.Round(w, 2), Math.Round(h, 2), extension);
    }

    private async Task<Byte[]?> TryLoadImageAsync(String src)
    {
        try
        {
            if (src.StartsWithIgnoreCase("/cube/image") || src.StartsWithIgnoreCase("/cube/file"))
            {
                var idx = src.IndexOf('?');
                if (idx >= 0)
                {
                    var idPart = src[(idx + 1)..].Split('&').FirstOrDefault(p => p.StartsWith("id="))?[3..];
                    if (!idPart.IsNullOrEmpty())
                    {
                        var dot = idPart!.LastIndexOf('.');
                        var id = (dot >= 0 ? idPart[..dot] : idPart).ToLong();
                        var att = Attachment.FindById(id);
                        if (att != null) { var p = att.GetFilePath(); if (File.Exists(p)) return await File.ReadAllBytesAsync(p); }
                    }
                }
            }
            if (src.StartsWithIgnoreCase("https://") || src.StartsWithIgnoreCase("http://"))
                return await _httpClient.GetByteArrayAsync(src);
        }
        catch { }
        return null;
    }

    #endregion

    #region 归档

    private static async Task<ArchiveResult> ArchiveFileAsync(Byte[] fileBytes, String title,
        String contentType, String extension, String kind, Int64 conversationId)
    {
        var safeTitle = CleanFileName(title);
        var fileName = $"{safeTitle}-{DateTime.Now:yyyyMMddHHmmssfff}{extension}";
        var att = new Attachment { Category = "StarChat", ContentType = contentType, Size = fileBytes.Length, Enable = true, UploadTime = DateTime.Now };
        try { att.Remark = OfficeStyleKit.BuildGeneratedRemark(conversationId, kind, title); } catch { }
        await using var ms = new MemoryStream(fileBytes);
        if (!await att.SaveFile(ms, null, fileName)) throw new InvalidOperationException(Localization.Translate("{0} archiving failed", kind));
        return new ArchiveResult(att.Id, $"/cube/file?id={att.Id}{extension}");
    }

    private static String CleanFileName(String name)
    {
        if (name.IsNullOrEmpty()) return "未命名";

        var invalid = Path.GetInvalidFileNameChars();
        var sb = Pool.StringBuilder.Get();
        foreach (var c in name) { if (Array.IndexOf(invalid, c) < 0 && sb.Length < 30) sb.Append(c); }
        return sb.Return(true).Trim();
    }

    private sealed record ArchiveResult(Int64 AttachmentId, String Url);

    #endregion
}
