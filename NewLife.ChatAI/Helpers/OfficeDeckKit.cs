using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using NewLife.ChatAI.Models;
using NewLife.Office.Ppt;
using OfficeChartSeries = NewLife.Office.Ppt.ChartSeries;

namespace NewLife.ChatAI.Helpers;

/// <summary>星语 · 纸感卡片 PPT 版式编排器</summary>
/// <remarks>
/// 在 33.867 × 19.05 cm 的 16:9 画布上绝对定位：内容页使用 Canvas 浅纸底、墨色标题和白色圆角卡片；
/// 封面与收尾页使用 Ink 深墨底。新语义布局只消费语义字段，不读取坐标；旧布局仍兼容 Elements 中的
/// text/table/chart/image/shape，并按同一套纸面视觉重新排版。
/// </remarks>
public static class OfficeDeckKit
{
    #region 常量
    /// <summary>画布宽度（厘米）</summary>
    public const Double SlideWidth = 33.867;

    /// <summary>画布高度（厘米）</summary>
    public const Double SlideHeight = 19.05;

    private const Double MarginX = 2.1;
    private const Double ContentWidth = 29.667;
    private const Double TopMargin = 1.35;
    private const Double FooterRuleY = 17.82;
    private const Double FooterTextY = 17.95;
    private const Double FootnoteY = 17.15;
    private const Double EmuPerCm = 360000;
    private static readonly String[] _inkLayouts = ["cover", "closing", "title_only"];
    private static readonly Regex _slideEntryRegex = new(@"^ppt/slides/slide\d+\.xml$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex _chartEntryRegex = new(@"^ppt/charts/chart\d+\.xml$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex _numberCellRegex = new(@"^[+\-−▲▼↑↓]?[¥￥$]?[\d,]+(\.\d+)?\s*(%|％|万元|亿元|元|万|亿|pt|pct|个百分点|百分点)?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    #endregion

    #region 公共
    /// <summary>判断布局名是否为九种新语义布局之一</summary>
    /// <param name="layout">布局名（忽略大小写与首尾空白）</param>
    /// <returns>是否为 cover/summary/metrics/chart/table/cards/timeline/comparison/closing</returns>
    public static Boolean IsSemanticLayout(String? layout) => layout?.Trim().ToLowerInvariant() is
        "cover" or "summary" or "metrics" or "chart" or "table" or "cards" or "timeline" or "comparison" or "closing";

    /// <summary>构建完整的 PPTX 字节流</summary>
    /// <param name="slides">幻灯片模型数组</param>
    /// <param name="palette">由主题解析得到的调色板</param>
    /// <param name="deckTitle">演示文稿标题，用于默认页脚和 Kicker 兜底</param>
    /// <param name="imageResolver">旧布局图片元素的加载回调，返回字节与扩展名；不可用时可空</param>
    /// <returns>生成的 .pptx 字节流</returns>
    public static Byte[] BuildPptx(PptPageModel[] slides, OfficePalette palette, String? deckTitle = null, Func<String, ImageAsset?>? imageResolver = null)
    {
        if (slides == null) throw new ArgumentNullException(nameof(slides));
        if (palette == null) throw new ArgumentNullException(nameof(palette));

        using var writer = new PptxWriter();
        writer.SetSlideSize(SlideWidth, SlideHeight);
        writer.SetAccentColors(palette.SeriesColors);
        writer.SetThemeFonts(palette.LatinFont, palette.ChineseFont);

        for (var i = 0; i < slides.Length; i++)
        {
            var page = slides[i] ?? new PptPageModel();
            var layout = NormalizeLayout(page.Layout);
            var semantic = IsSemanticLayout(layout);
            var ink = IsInkLayout(layout);
            var background = ResolveBackground(page, layout, palette);
            writer.SetBackground(i, background);

            var ctx = new DeckContext
            {
                Writer = writer,
                Index = i,
                Total = slides.Length,
                Page = page,
                Palette = palette,
                DeckTitle = deckTitle,
                Layout = layout,
                IsSemantic = semantic,
                IsDark = OfficeStyleKit.IsDarkColor(background),
                Background = background,
                ImageResolver = imageResolver,
            };
            ctx.Footnote = CollectFootnote(page, layout);

            switch (layout)
            {
                case "cover":
                case "title_only":
                    PaintCover(ctx);
                    break;
                case "closing":
                    PaintClosing(ctx);
                    break;
                case "summary":
                    PaintSummary(ctx);
                    break;
                case "metrics":
                    PaintMetrics(ctx);
                    break;
                case "chart":
                    PaintChart(ctx);
                    break;
                case "table":
                    PaintTable(ctx);
                    break;
                case "cards":
                    PaintCards(ctx);
                    break;
                case "timeline":
                    PaintTimeline(ctx);
                    break;
                case "comparison":
                    PaintComparison(ctx);
                    break;
                default:
                    PaintLegacy(ctx);
                    break;
            }

            if (!page.Notes.IsNullOrEmpty())
                writer.SetNotes(i, page.Notes!);
            if (!page.Transition.IsNullOrEmpty())
                writer.SetTransition(i, page.Transition!, 500);

            if (!ctx.Footnote.IsNullOrEmpty())
                DrawFootnote(ctx);
            DrawFooter(ctx);
        }

        using var ms = new MemoryStream();
        writer.Save(ms);
        return ReorderDecorativeShapes(ms.ToArray(), palette);
    }
    #endregion

    #region 页面编排：封面与收尾
    private static void PaintCover(DeckContext ctx)
    {
        var page = ctx.Page;
        var pal = ctx.Palette;
        var dark = ctx.IsDark;

        String? title;
        String? subtitle;
        String? kicker;
        if (ctx.Layout == "title_only")
        {
            var elements = page.Elements ?? [];
            var titleElems = TextByRole(elements, "title");
            var subtitleElems = TextByRole(elements, "subtitle");
            var others = elements.Where(e => (e.Type ?? "text").EqualIgnoreCase("text")
                && !(e.Role ?? String.Empty).EqualIgnoreCase("title")
                && !(e.Role ?? String.Empty).EqualIgnoreCase("subtitle")
                && !(e.Role ?? String.Empty).EqualIgnoreCase("caption")).ToList();

            title = !page.Title.IsNullOrEmpty() ? page.Title : FirstText(titleElems);
            subtitle = !page.Subtitle.IsNullOrEmpty() ? page.Subtitle : JoinText(subtitleElems, "\n");
            if (subtitle.IsNullOrEmpty() && others.Count > 0)
                subtitle = JoinText(others, "\n");
            kicker = page.Kicker;
        }
        else
        {
            title = page.Title;
            subtitle = !page.Subtitle.IsNullOrEmpty() ? page.Subtitle : page.Takeaway;
            kicker = page.Kicker;
        }

        if (title.IsNullOrEmpty()) title = !ctx.DeckTitle.IsNullOrEmpty() ? ctx.DeckTitle : "未命名演示";

        var onText = dark ? pal.OnInk : pal.Ink;
        var onMuted = dark ? pal.OnInkMuted : pal.PaperMutedForeground;
        var accent = dark ? pal.Accent : pal.Primary;

        // 低对比大几何色块：由当前底色与品牌主色混合而来，避免写死色值
        var geoA = dark ? OfficeStyleKit.BlendColor(ctx.Background, pal.Primary, 0.86) : pal.SurfaceTint;
        var geoB = dark ? OfficeStyleKit.BlendColor(ctx.Background, pal.Primary, 0.74) : OfficeStyleKit.Tint(pal.Primary, 0.12);
        AddEllipse(ctx, 23.5, 1.6, 13.0, 13.0, geoA);
        AddEllipse(ctx, 27.15, 7.0, 8.2, 8.2, geoB);
        AddRect(ctx, 22.35, 14.35, 1.35, 1.35, geoB, null, 0.22);

        var kickerText = kicker;
        if (kickerText.IsNullOrEmpty()){
            kickerText = "STARCHAT · PAPER DECK";
        }
        AddText(ctx, MarginX, 3.45, 22.0, 0.5, kickerText, 11, accent, true);

        AddRect(ctx, MarginX, 4.48, 1.45, 0.14, accent, null, 0.07);

        var titleSize = FitFontSize(title, 23.4, 40, 28);
        var titleHeight = Math.Min(3.6, EstimateTextHeight(title!, titleSize, 23.4, 1.16, 2) + 0.18);
        AddText(ctx, MarginX, 4.86, 23.4, Math.Max(1.7, titleHeight), title, titleSize, onText, true, "l", "t", 1.12, 2);

        if (!subtitle.IsNullOrWhiteSpace())
        {
            var subtitleTop = 4.9 + Math.Max(1.75, titleHeight) + 0.62;
            var subSize = FitFontSize(subtitle, 22.4, 17, 12);
            AddText(ctx, MarginX, subtitleTop, 22.4, 2.0, subtitle, subSize, onMuted, false, "l", "t", 1.35, 5);
        }
    }

    private static void PaintClosing(DeckContext ctx)
    {
        var page = ctx.Page;
        var pal = ctx.Palette;

        var geoA = OfficeStyleKit.BlendColor(ctx.Background, pal.Primary, 0.86);
        var geoB = OfficeStyleKit.BlendColor(ctx.Background, pal.Primary, 0.75);
        AddEllipse(ctx, 24.0, 9.2, 14.0, 14.0, geoA);
        AddEllipse(ctx, 29.1, 0.9, 6.2, 6.2, geoB);

        var kicker = page.Kicker;
        if (kicker.IsNullOrEmpty()) kicker = "NEXT STEPS";
        AddText(ctx, MarginX, 2.0, 24.0, 0.48, kicker, 11, pal.Accent, true);
        AddRect(ctx, MarginX, 2.66, 1.25, 0.12, pal.Accent, null, 0.06);

        var title = !page.Title.IsNullOrEmpty() ? page.Title : "下一步行动";
        var titleSize = FitFontSize(title, 28.0, 36, 28);
        AddText(ctx, MarginX, 2.98, 28.0, 1.9, title, titleSize, pal.OnInk, true, "l", "t", 1.15, 2);

        if (!page.Subtitle.IsNullOrWhiteSpace())
            AddText(ctx, MarginX, 5.35, 27.6, 1.1, page.Subtitle, 17, pal.OnInkMuted, false, "l", "t", 1.35, 5);

        var items = NormalizeItems(page.Items);
        if (items.Count == 0) return;
        var count = Math.Min(items.Count, 3);
        const Double gap = 0.55;
        var cardW = (ContentWidth - gap * (count - 1)) / count;
        const Double cardTop = 7.85;
        const Double cardH = 7.15;

        for (var i = 0; i < count; i++)
        {
            var item = items[i];
            var x = MarginX + i * (cardW + gap);
            var y = cardTop;
            AddRect(ctx, x, y, cardW, cardH, pal.InkSoft, null, 0.34);

            var tag = !item.Tag.IsNullOrEmpty() ? item.Tag! : $"{i + 1:00}";
            var titleText = !item.Title.IsNullOrEmpty() ? item.Title! : item.Value ?? String.Empty;
            var textH = item.Text.IsNullOrWhiteSpace() ? 0 : EstimateTextHeight(item.Text!, 15, cardW - 1.36, 1.4, 5) + 0.3;
            var contentH = 0.12 + 0.22 + 0.45 + 0.12 + 0.95 + 0.27 + textH;
            var cursor = y + Math.Max(0.7, (cardH - contentH) / 2);

            AddRect(ctx, x + 0.68, cursor, 0.8, 0.12, pal.Accent, null, 0.06);
            cursor += 0.12 + 0.22;
            AddText(ctx, x + 0.68, cursor, cardW - 1.36, 0.45, tag, 11, pal.Accent, true);
            cursor += 0.45 + 0.12;
            AddText(ctx, x + 0.68, cursor, cardW - 1.36, 0.95, titleText, 19, pal.OnInk, true, "l", "t", 1.2, 3);
            cursor += 0.95 + 0.27;
            if (!item.Text.IsNullOrWhiteSpace())
                AddText(ctx, x + 0.68, cursor, cardW - 1.36, Math.Min(3.85, Math.Max(1.4, textH)), item.Text, 15, pal.OnInkMuted, false, "l", "t", 1.4, 5);
        }
    }
    #endregion

    #region 页面编排：内容页
    private static void PaintSummary(DeckContext ctx)
    {
        var page = ctx.Page;
        var pal = ctx.Palette;
        var top = DrawHeader(ctx, "OVERVIEW");
        var items = NormalizeItems(page.Items);
        var hasBand = !page.Takeaway.IsNullOrWhiteSpace();
        var bodyBottom = ctx.BodyBottom;
        var maxBottom = hasBand ? bodyBottom - 1.55 - 0.5 : bodyBottom;

        if (items.Count == 0)
        {
            DrawEmptyState(ctx, MarginX, top + 0.4, ContentWidth, Math.Min(4.2, maxBottom - top - 0.4), "暂无要点数据");
            if (hasBand) DrawTakeaway(ctx, Math.Min(bodyBottom - 1.55, top + 4.8));
            return;
        }

        var count = Math.Min(items.Count, 4);
        const Double gap = 0.55;
        var cardW = (ContentWidth - gap * (count - 1)) / count;
        var cardTop = top + 0.36;
        var cardH = Math.Min(10.1, Math.Max(5.2, maxBottom - cardTop));
        var indexSize = count >= 4 ? 34 : 44;
        var titleSize = count >= 4 ? 20 : 22;
        var textSize = count >= 4 ? 14 : 16;

        for (var i = 0; i < count; i++)
        {
            var item = items[i];
            var x = MarginX + i * (cardW + gap);
            DrawCard(ctx, x, cardTop, cardW, cardH, pal.Surface, pal.Hairline, 0.32);

            var innerW = cardW - 1.44;
            var text = item.Text ?? String.Empty;
            var textH = text.IsNullOrWhiteSpace() ? 0 : EstimateTextHeight(text, textSize, innerW, 1.36, 5) + 0.18;
            var indexText = !item.Value.IsNullOrEmpty() ? item.Value! : $"{i + 1:00}";
            var indexH = indexSize * 0.03528 * 1.2;
            var titleH = titleSize * 0.03528 * 1.24;
            var contentH = indexH + 0.42 + titleH + 0.36 + 0.075 + 0.38 + textH;
            var cursor = cardTop + Math.Max(0.82, (cardH - contentH) / 2);

            AddText(ctx, x + 0.72, cursor, innerW, indexH + 0.12, indexText, indexSize, pal.Primary, true, "l", "t", 1.1, 2);
            cursor += indexH + 0.42;
            AddText(ctx, x + 0.72, cursor, innerW, titleH + 0.12, item.Title, titleSize, pal.Ink, true, "l", "t", 1.15, 3);
            cursor += titleH + 0.36;
            AddRect(ctx, x + 0.72, cursor, 0.86, 0.075, pal.Primary, null, 0.035);
            cursor += 0.075 + 0.38;
            if (!text.IsNullOrWhiteSpace())
                AddText(ctx, x + 0.72, cursor, innerW, textH, text, textSize, pal.PaperForeground, false, "l", "t", 1.36, 5);
        }

        if (hasBand)
            DrawTakeaway(ctx, Math.Min(bodyBottom - 1.55, cardTop + cardH + 0.55));
    }

    private static void PaintMetrics(DeckContext ctx)
    {
        var page = ctx.Page;
        var pal = ctx.Palette;
        var top = DrawHeader(ctx, "KEY METRICS");
        var items = NormalizeItems(page.Items);
        var hasBand = !page.Takeaway.IsNullOrWhiteSpace();
        var bodyBottom = ctx.BodyBottom;

        if (items.Count == 0)
        {
            DrawEmptyState(ctx, MarginX, top + 0.4, ContentWidth, 4.2, "暂无指标数据");
            if (hasBand) DrawTakeaway(ctx, Math.Min(bodyBottom - 1.55, top + 5.2));
            return;
        }

        var count = Math.Min(items.Count, 4);
        const Double gap = 0.5;
        var cardW = (ContentWidth - gap * (count - 1)) / count;
        var cardTop = top + 0.38;
        var cardH = Math.Min(9.3, Math.Max(5.4, (hasBand ? bodyBottom - 1.55 - 0.55 : bodyBottom) - cardTop));
        var innerW = cardW - 1.24;

        var valueSize = 36;
        foreach (var item in items.Take(count))
        {
            if (!item.Value.IsNullOrWhiteSpace())
                valueSize = Math.Min(valueSize, FitFontSize(item.Value, innerW, 36, 21));
        }

        for (var i = 0; i < count; i++)
        {
            var item = items[i];
            var x = MarginX + i * (cardW + gap);
            DrawCard(ctx, x, cardTop, cardW, cardH, pal.Surface, pal.Hairline, 0.3);

            var valueText = item.Value ?? String.Empty;
            var valueBoxH = valueSize * 0.03528 * 1.24;
            var tagText = BuildTrendTag(item.Tag, item.Trend);
            var tagH = tagText.IsNullOrEmpty() ? 0 : 0.66;
            var tickH = 0.11;
            var headH = tickH + 0.3 + 0.58 + 0.11;
            var contentH = headH + valueBoxH + (tagH > 0 ? 0.42 + tagH : 0);
            var cursor = cardTop + Math.Max(0.75, (cardH - contentH) / 2);

            AddRect(ctx, x + 0.62, cursor, 0.7, tickH, pal.Primary, null, 0.05);
            cursor += tickH + 0.3;
            AddText(ctx, x + 0.62, cursor, innerW, 0.58, item.Title, 15, pal.PaperMutedForeground, false, "l", "t", 1.15, 2);
            cursor += 0.58 + 0.11;
            AddText(ctx, x + 0.62, cursor, innerW, valueBoxH + 0.16, valueText, valueSize, pal.Ink, true, "l", "t", 1.12, 2);
            cursor += valueBoxH + 0.42;

            if (!tagText.IsNullOrEmpty())
            {
                var trend = NormalizeTrend(item.Trend);
                var pillW = Math.Min(innerW, OfficeStyleKit.DisplayWidth(tagText) * 0.5 * (12 * 0.03528) + 0.52);
                var pillBg = trend switch
                {
                    "up" => pal.PositiveSoft,
                    "down" => pal.NegativeSoft,
                    _ => pal.SurfaceTint,
                };
                var pillFg = trend switch
                {
                    "up" => pal.Positive,
                    "down" => pal.Negative,
                    _ => pal.PaperMutedForeground,
                };
                AddRect(ctx, x + 0.62, cursor, Math.Max(1.05, pillW), tagH, pillBg, null, tagH / 2);
                AddText(ctx, x + 0.62, cursor, Math.Max(1.05, pillW), tagH, tagText, 12, pillFg, true, "ctr", "ctr", 1.1, 2);
            }
        }

        if (hasBand)
            DrawTakeaway(ctx, Math.Min(bodyBottom - 1.55, cardTop + cardH + 0.55));
    }

    private static void PaintChart(DeckContext ctx)
    {
        var page = ctx.Page;
        var pal = ctx.Palette;
        var top = DrawHeader(ctx, "PERFORMANCE");
        var items = NormalizeItems(page.Items);
        var insights = items.Take(3).ToList();
        var hasBand = !page.Takeaway.IsNullOrWhiteSpace();
        var bodyBottom = ctx.BodyBottom;
        var bandY = hasBand ? bodyBottom - 1.55 : 0;
        var cardTop = top + 0.15;
        var cardBottom = hasBand ? bandY - 0.5 : bodyBottom;
        var cardH = Math.Max(3.2, cardBottom - cardTop);

        var insightW = 9.61;
        var chartW = insights.Count > 0 ? ContentWidth - insightW - 0.45 : ContentWidth;
        var chart = FindElement(page, "chart");
        var hasData = chart != null && HasChartData(chart);

        DrawCard(ctx, MarginX, cardTop, chartW, cardH, pal.Surface, pal.Hairline, 0.32);
        if (hasData)
            DrawChartElement(ctx, chart!, MarginX + 0.35, cardTop + 0.3, chartW - 0.7, cardH - 0.6);
        else
            AddText(ctx, MarginX + 0.8, cardTop + 0.6, chartW - 1.6, cardH - 1.2, "暂无图表数据", 15, pal.PaperMutedForeground, false, "ctr", "ctr");

        if (insights.Count > 0)
        {
            var x = MarginX + chartW + 0.45;
            DrawCard(ctx, x, cardTop, insightW, cardH, pal.Surface, pal.Hairline, 0.32);
            DrawInsights(ctx, x, cardTop, insightW, cardH, insights);
        }

        if (hasBand)
            DrawTakeaway(ctx, bandY);
    }

    private static void PaintTable(DeckContext ctx)
    {
        var page = ctx.Page;
        var pal = ctx.Palette;
        var top = DrawHeader(ctx, "BREAKDOWN");
        var hasBand = !page.Takeaway.IsNullOrWhiteSpace();
        var bodyBottom = ctx.BodyBottom;
        var bandY = hasBand ? bodyBottom - 1.55 : 0;
        var cardTop = top + 0.15;
        var maxBottom = hasBand ? bandY - 0.48 : bodyBottom;
        var maxH = Math.Max(2.2, maxBottom - cardTop);

        var table = FindElement(page, "table");
        var (headers, rows) = NormalizeTable(table);
        if (headers.Length == 0)
        {
            DrawEmptyState(ctx, MarginX, cardTop, ContentWidth, Math.Min(4.2, maxH), "暂无表格数据");
            if (hasBand) DrawTakeaway(ctx, bandY);
            return;
        }

        const Double padTop = 0.42;
        const Double headerH = 1.04;
        const Double gap = 0.06;
        const Double padBottom = 0.34;
        var rowAvail = maxH - padTop - headerH - gap - padBottom;
        var rowH = rows.Length == 0 ? 0 : Math.Min(1.9, Math.Max(0.6, rowAvail / rows.Length));
        var cardH = padTop + headerH + gap + rows.Length * rowH + padBottom;
        if (cardH > maxH) cardH = maxH;

        DrawTableIntoRect(ctx, MarginX, cardTop, ContentWidth, cardH, headers, rows, table?.TableStyle);
        if (hasBand)
            DrawTakeaway(ctx, Math.Min(bandY, cardTop + cardH + 0.5));
    }

    private static void PaintCards(DeckContext ctx)
    {
        var page = ctx.Page;
        var pal = ctx.Palette;
        var top = DrawHeader(ctx, "CAPABILITIES");
        var items = NormalizeItems(page.Items);
        var hasBand = !page.Takeaway.IsNullOrWhiteSpace();
        var bodyBottom = ctx.BodyBottom;

        if (items.Count == 0)
        {
            DrawEmptyState(ctx, MarginX, top + 0.38, ContentWidth, 4.2, "暂无卡片内容");
            if (hasBand) DrawTakeaway(ctx, Math.Min(bodyBottom - 1.55, top + 5.2));
            return;
        }

        var count = Math.Min(items.Count, 6);
        var cols = count <= 4 ? count : 3;
        var rowCount = (count + cols - 1) / cols;
        const Double gapX = 0.5;
        const Double gapY = 0.38;
        var cardW = (ContentWidth - gapX * (cols - 1)) / cols;
        var cardH = rowCount == 1 ? 9.0 : 4.9;
        var cardTop = top + 0.36;

        for (var i = 0; i < count; i++)
        {
            var item = items[i];
            var col = i % cols;
            var row = i / cols;
            var x = MarginX + col * (cardW + gapX);
            var y = cardTop + row * (cardH + gapY);
            DrawCard(ctx, x, y, cardW, cardH, pal.Surface, pal.Hairline, 0.32);

            var innerW = cardW - 1.36;
            var indexText = !item.Value.IsNullOrEmpty() ? item.Value! : $"{i + 1:00}";
            var indexSize = cols >= 4 ? 28 : 32;
            var titleSize = cols >= 4 ? 19 : 21;
            var textSize = cols >= 4 ? 14 : 15;
            var text = item.Text ?? String.Empty;
            var textH = text.IsNullOrWhiteSpace() ? 0 : EstimateTextHeight(text, textSize, innerW, 1.38, 5) + 0.18;
            var indexH = indexSize * 0.03528 * 1.2;
            var titleH = titleSize * 0.03528 * 1.24;
            var contentH = indexH + 0.38 + titleH + 0.34 + 0.09 + 0.36 + textH;
            var cursor = y + Math.Max(0.82, (cardH - contentH) / 2);

            AddText(ctx, x + 0.68, cursor, innerW, indexH + 0.1, indexText, indexSize, pal.Primary, true, "l", "t", 1.1, 2);
            cursor += indexH + 0.38;
            AddText(ctx, x + 0.68, cursor, innerW, titleH + 0.1, item.Title, titleSize, pal.Ink, true, "l", "t", 1.16, 3);
            cursor += titleH + 0.34;
            AddRect(ctx, x + 0.68, cursor, 0.72, 0.09, pal.Primary, null, 0.045);
            cursor += 0.09 + 0.36;
            if (!text.IsNullOrWhiteSpace())
                AddText(ctx, x + 0.68, cursor, innerW, textH, text, textSize, pal.PaperForeground, false, "l", "t", 1.38, 5);

            if (!item.Tag.IsNullOrWhiteSpace())
            {
                var tagW = Math.Min(innerW, OfficeStyleKit.DisplayWidth(item.Tag) * 0.5 * (10 * 0.03528) + 0.46);
                AddRect(ctx, x + cardW - 0.68 - tagW, y + 0.72, tagW, 0.5, pal.SurfaceTint, null, 0.25);
                AddText(ctx, x + cardW - 0.68 - tagW, y + 0.72, tagW, 0.5, item.Tag, 10, pal.Primary, true, "ctr", "ctr", 1.1, 2);
            }
        }

        if (hasBand)
            DrawTakeaway(ctx, Math.Min(bodyBottom - 1.55, cardTop + rowCount * cardH + (rowCount - 1) * gapY + 0.55));
    }

    private static void PaintTimeline(DeckContext ctx)
    {
        var page = ctx.Page;
        var pal = ctx.Palette;
        var top = DrawHeader(ctx, "ROADMAP");
        var items = NormalizeItems(page.Items);
        var hasBand = !page.Takeaway.IsNullOrWhiteSpace();
        var bodyBottom = ctx.BodyBottom;

        if (items.Count == 0)
        {
            DrawEmptyState(ctx, MarginX, top + 0.38, ContentWidth, 4.2, "暂无阶段数据");
            if (hasBand) DrawTakeaway(ctx, Math.Min(bodyBottom - 1.55, top + 5.2));
            return;
        }

        var count = Math.Min(items.Count, 5);
        const Double gap = 0.55;
        var colW = (ContentWidth - gap * (count - 1)) / count;
        var stageTop = top + 0.56;
        var stageH = 0.8;
        var nodeY = stageTop + stageH + 0.36;

        var stageSize = 24;
        foreach (var item in items.Take(count))
            stageSize = Math.Min(stageSize, FitFontSize(!item.Value.IsNullOrEmpty() ? item.Value : item.Tag, colW - 0.4, 24, 14));

        var firstCenter = MarginX + colW / 2;
        var lastCenter = MarginX + (count - 1) * (colW + gap) + colW / 2;
        AddRect(ctx, firstCenter, nodeY - 0.027, Math.Max(0.1, lastCenter - firstCenter), 0.054, pal.Hairline, null, 0);

        var cardTop = nodeY + 0.5;
        var cardH = 6.85;

        for (var i = 0; i < count; i++)
        {
            var item = items[i];
            var x = MarginX + i * (colW + gap);
            var center = x + colW / 2;
            var stage = !item.Value.IsNullOrEmpty() ? item.Value! : (!item.Tag.IsNullOrEmpty() ? item.Tag! : $"0{i + 1}");

            AddText(ctx, x, stageTop, colW, stageH, stage, stageSize, pal.Primary, true, "ctr", "ctr", 1.12, 2);
            AddEllipse(ctx, center - 0.25, nodeY - 0.25, 0.5, 0.5, pal.Primary);
            AddEllipse(ctx, center - 0.12, nodeY - 0.12, 0.24, 0.24, pal.Surface);

            DrawCard(ctx, x, cardTop, colW, cardH, pal.Surface, pal.Hairline, 0.3);
            var textH = item.Text.IsNullOrWhiteSpace() ? 0 : EstimateTextHeight(item.Text!, 15, colW - 1.24, 1.38, 5) + 0.2;
            var contentH = 0.82 + 0.42 + 0.09 + 0.36 + textH;
            var cursor = cardTop + Math.Max(0.78, (cardH - contentH) / 2);
            AddText(ctx, x + 0.62, cursor, colW - 1.24, 1.1, item.Title, 19, pal.Ink, true, "l", "t", 1.2, 3);
            cursor += 0.82 + 0.42;
            AddRect(ctx, x + 0.62, cursor, 0.7, 0.09, pal.Primary, null, 0.045);
            cursor += 0.09 + 0.36;
            if (!item.Text.IsNullOrWhiteSpace())
                AddText(ctx, x + 0.62, cursor, colW - 1.24, Math.Min(cardTop + cardH - 0.4 - cursor, Math.Max(1.2, textH)), item.Text, 15, pal.PaperForeground, false, "l", "t", 1.38, 5);
        }

        if (hasBand)
            DrawTakeaway(ctx, Math.Min(bodyBottom - 1.55, cardTop + cardH + 0.55));
    }

    private static void PaintComparison(DeckContext ctx)
    {
        var page = ctx.Page;
        var pal = ctx.Palette;
        var top = DrawHeader(ctx, "STRATEGY");
        var items = NormalizeItems(page.Items);
        var hasBand = !page.Takeaway.IsNullOrWhiteSpace();
        var bodyBottom = ctx.BodyBottom;

        if (items.Count == 0)
        {
            DrawEmptyState(ctx, MarginX, top + 0.38, ContentWidth, 4.2, "暂无对比内容");
            if (hasBand) DrawTakeaway(ctx, Math.Min(bodyBottom - 1.55, top + 5.2));
            return;
        }

        var count = Math.Min(items.Count, 2);
        const Double gap = 0.65;
        var cardW = count == 1 ? ContentWidth : (ContentWidth - gap) / 2;
        var cardTop = top + 0.36;
        const Double cardH = 8.95;

        for (var i = 0; i < count; i++)
        {
            var item = items[i];
            var x = i == 0 ? MarginX : MarginX + cardW + gap;
            var y = cardTop;
            DrawCard(ctx, x, y, cardW, cardH, pal.Surface, pal.Hairline, 0.36);

            var innerX = x + 0.85;
            var innerW = cardW - 1.7;
            AddText(ctx, innerX, y + 0.78, innerW - 2.2, 1.0, item.Title, 23, pal.Ink, true, "l", "t", 1.18, 3);

            if (!item.Tag.IsNullOrWhiteSpace())
            {
                var tagW = Math.Min(2.5, OfficeStyleKit.DisplayWidth(item.Tag) * 0.5 * (10 * 0.03528) + 0.44);
                AddRect(ctx, x + cardW - 0.85 - tagW, y + 0.92, tagW, 0.5, pal.SurfaceTint, null, 0.25);
                AddText(ctx, x + cardW - 0.85 - tagW, y + 0.92, tagW, 0.5, item.Tag, 10, pal.Primary, true, "ctr", "ctr", 1.1, 2);
            }

            var cursor = y + 1.95;
            if (!item.Value.IsNullOrWhiteSpace())
            {
                var valueSize = FitFontSize(item.Value, innerW, 36, 22);
                AddText(ctx, innerX, cursor, innerW, valueSize * 0.03528 * 1.28, item.Value, valueSize, pal.Primary, true, "l", "t", 1.12, 2);
                cursor += valueSize * 0.03528 * 1.28 + 0.38;
            }

            AddRect(ctx, innerX, cursor, innerW, 0.025, pal.Hairline, null, 0);
            cursor += 0.36;

            if (!item.Text.IsNullOrWhiteSpace())
            {
                var bulletText = ToBulletText(item.Text!);
                var textH = EstimateTextHeight(bulletText, 15, innerW, 1.42, 6) + 0.25;
                AddText(ctx, innerX, cursor, innerW, Math.Min(y + cardH - 0.6 - cursor, Math.Max(1.4, textH)), bulletText, 15, pal.PaperForeground, false, "l", "t", 1.42, 6);
            }
        }

        if (count == 2)
        {
            var cx = SlideWidth / 2;
            var cy = cardTop + 2.12;
            AddEllipse(ctx, cx - 0.52, cy - 0.52, 1.04, 1.04, pal.Primary);
            AddText(ctx, cx - 0.52, cy - 0.52, 1.04, 1.04, "VS", 10, pal.OnPrimary, true, "ctr", "ctr", 1.05, 1);
        }

        if (hasBand)
            DrawTakeaway(ctx, Math.Min(bodyBottom - 1.55, cardTop + cardH + 0.52));
    }
    #endregion

    #region 页面编排：旧布局兼容
    private static void PaintLegacy(DeckContext ctx)
    {
        var page = ctx.Page;
        var pal = ctx.Palette;
        var elements = page.Elements ?? [];
        var titleElems = TextByRole(elements, "title");
        var subtitleElems = TextByRole(elements, "subtitle");
        var kpiElems = TextByRole(elements, "kpi");

        var title = !page.Title.IsNullOrEmpty() ? page.Title : FirstText(titleElems);
        var subtitle = !page.Subtitle.IsNullOrEmpty() ? page.Subtitle : JoinText(subtitleElems, "\n");
        var kicker = page.Kicker;
        if (kicker.IsNullOrEmpty()) kicker = ctx.DeckTitle;

        Double top;
        if (!title.IsNullOrEmpty())
            top = DrawContentHeader(ctx, title, subtitle, kicker);
        else
            top = TopMargin + 0.3;

        if (kpiElems.Count > 0)
            top = DrawLegacyKpiRow(ctx, kpiElems, top + 0.15);

        var blocks = CollectLegacyBlocks(elements);
        if (blocks.Count == 0) return;

        var flowTop = top + 0.18;
        var flowBottom = ctx.BodyBottom - 0.08;

        if (blocks.Count == 1 && blocks[0].Kind == "text" && kpiElems.Count == 0)
        {
            DrawLegacyStatement(ctx, blocks[0], top);
            return;
        }

        if (ctx.Layout == "two_column" && blocks.Count > 1)
        {
            var half = (blocks.Count + 1) / 2;
            const Double colGap = 0.8;
            var colW = (ContentWidth - colGap) / 2;
            FlowLegacyBlocks(ctx, blocks.GetRange(0, half), MarginX, flowTop, colW, flowBottom);
            FlowLegacyBlocks(ctx, blocks.GetRange(half, blocks.Count - half), MarginX + colW + colGap, flowTop, colW, flowBottom);
        }
        else
        {
            FlowLegacyBlocks(ctx, blocks, MarginX, flowTop, ContentWidth, flowBottom);
        }
    }

    private static List<LegacyBlock> CollectLegacyBlocks(PptElement[] elements)
    {
        var list = new List<LegacyBlock>();
        foreach (var elem in elements)
        {
            if (elem == null) continue;
            var type = (elem.Type ?? "text").Trim().ToLowerInvariant();
            switch (type)
            {
                case "text":
                    if ((elem.Role ?? String.Empty).Trim().ToLowerInvariant() is "title" or "subtitle" or "kpi" or "caption") continue;
                    var text = GetElementText(elem);
                    if (text.IsNullOrWhiteSpace()) continue;
                    list.Add(new LegacyBlock
                    {
                        Kind = "text",
                        Element = elem,
                        Text = text!,
                        FontSize = elem.FontSize is > 0 ? elem.FontSize.Value : 16,
                        ExplicitSize = elem.FontSize is > 0,
                    });
                    break;
                case "chart":
                    list.Add(new LegacyBlock { Kind = "chart", Element = elem });
                    break;
                case "table":
                    var (headers, rows) = NormalizeTable(elem);
                    if (headers.Length > 0 || rows.Length > 0)
                        list.Add(new LegacyBlock { Kind = "table", Element = elem });
                    break;
                case "image":
                    if (!elem.Src.IsNullOrWhiteSpace())
                        list.Add(new LegacyBlock { Kind = "image", Element = elem });
                    break;
                case "shape":
                    if (elem.Shape != null)
                        list.Add(new LegacyBlock { Kind = "shape", Element = elem });
                    break;
            }
        }
        return list;
    }

    private static Double DrawLegacyKpiRow(DeckContext ctx, List<PptElement> kpis, Double top)
    {
        var pal = ctx.Palette;
        var count = Math.Min(kpis.Count, 8);
        var cols = Math.Min(count, 4);
        var rowCount = (count + cols - 1) / cols;
        const Double gapX = 0.45;
        const Double gapY = 0.32;
        const Double cardH = 2.95;
        var cardW = (ContentWidth - gapX * (cols - 1)) / cols;

        for (var i = 0; i < count; i++)
        {
            var elem = kpis[i];
            var text = GetElementText(elem) ?? String.Empty;
            if (text.IsNullOrWhiteSpace()) continue;
            var x = MarginX + (i % cols) * (cardW + gapX);
            var y = top + (i / cols) * (cardH + gapY);
            DrawCard(ctx, x, y, cardW, cardH, pal.Surface, pal.Hairline, 0.26);
            AddRect(ctx, x + 0.5, y + 0.42, 0.56, 0.09, pal.Primary, null, 0.045);
            var size = FitFontSize(text, cardW - 1.0, Math.Min(elem.FontSize is > 0 ? elem.FontSize.Value : 34, 34), 14);
            var color = OfficeStyleKit.TryNormalizeColor(elem.Color) ?? pal.Primary;
            AddText(ctx, x + 0.48, y + 0.66, cardW - 0.96, cardH - 0.86, text, size, color, true, "l", "ctr", 1.12, 2);
        }
        return top + rowCount * (cardH + gapY);
    }

    private static void DrawLegacyStatement(DeckContext ctx, LegacyBlock block, Double top)
    {
        var pal = ctx.Palette;
        var elem = block.Element!;
        var size = block.ExplicitSize ? block.FontSize : 18;
        var flowTop = top + 0.2;
        var avail = Math.Max(2.0, ctx.BodyBottom - 0.2 - flowTop);
        const Double pad = 0.95;
        var textW = ContentWidth - pad * 2;
        var textH = EstimateTextHeight(block.Text, size, textW, 1.45, 6) + 0.2;
        var cardH = Math.Min(avail, Math.Max(5.6, textH + 2.2));
        var y = flowTop + Math.Max(0, (avail - cardH) / 2);
        var bg = OfficeStyleKit.TryNormalizeColor(elem.BackgroundColor) ?? pal.Surface;
        if (bg.EqualIgnoreCase(pal.Surface))
            DrawCard(ctx, MarginX, y, ContentWidth, cardH, pal.Surface, pal.Hairline, 0.36);
        else
            AddRect(ctx, MarginX, y, ContentWidth, cardH, bg, null, 0.36);

        AddRect(ctx, MarginX + 0.55, y + 0.72, 0.09, Math.Max(0.4, cardH - 1.44), pal.Primary, null, 0.045);
        var defaultColor = OfficeStyleKit.IsDarkColor(bg) ? pal.OnInk : pal.PaperForeground;
        DrawLegacyTextContent(ctx, elem, block.Text, size, MarginX + pad, y + 0.5, textW, cardH - 1.0,
            String.IsNullOrEmpty(elem.Alignment) ? "l" : elem.Alignment!, "ctr", 1.45, 6, defaultColor);
    }

    private static void FlowLegacyBlocks(DeckContext ctx, List<LegacyBlock> blocks, Double x, Double y, Double w, Double bottom)
    {
        if (blocks.Count == 0) return;
        var n = blocks.Count;
        var gap = 0.38;
        var avail = Math.Max(2.2, bottom - y);

        Double Total(Double scale)
        {
            var sum = 0.0;
            foreach (var b in blocks)
                sum += MeasureLegacyBlock(b, w, scale);
            return sum + gap * (n - 1);
        }

        var scale = 1.0;
        if (Total(1.0) > avail)
        {
            var total = Total(1.0);
            scale = Math.Clamp((avail - gap * (n - 1)) / Math.Max(0.1, total - gap * (n - 1)), 0.5, 1.0);
            if (Total(scale) > avail)
            {
                gap = 0.22;
                var t = Total(scale);
                scale = Math.Max(0.35, scale * (avail - gap * (n - 1)) / Math.Max(0.1, t - gap * (n - 1)));
            }
        }

        var heights = new Double[n];
        for (var i = 0; i < n; i++)
            heights[i] = MeasureLegacyBlock(blocks[i], w, scale);

        var totalH = heights.Sum() + gap * (n - 1);
        var extra = avail - totalH;
        if (extra > 0.04)
        {
            var flex = new List<Int32>();
            for (var i = 0; i < n; i++)
                if (blocks[i].Kind is "chart" or "table" or "image")
                    flex.Add(i);
            if (flex.Count > 0)
            {
                for (var i = 0; i < n; i++)
                    if (flex.Contains(i)) heights[i] += extra / flex.Count;
            }
            else
            {
                for (var i = 0; i < n; i++)
                    heights[i] += extra / n;
            }
        }
        else if (extra < -0.04)
        {
            var sum = heights.Sum();
            var factor = Math.Max(0.45, (avail - gap * (n - 1)) / Math.Max(0.1, sum));
            for (var i = 0; i < n; i++)
                heights[i] = Math.Max(0.9, heights[i] * factor);
        }

        var cursor = y;
        for (var i = 0; i < n; i++)
        {
            DrawLegacyBlock(ctx, blocks[i], x, cursor, w, heights[i], scale);
            cursor += heights[i] + gap;
        }
    }

    private static Double MeasureLegacyBlock(LegacyBlock block, Double width, Double scale)
    {
        switch (block.Kind)
        {
            case "text":
                var fontSize = Math.Max(11, (Int32)Math.Round(block.FontSize * scale));
                return Math.Max(1.25, EstimateTextHeight(block.Text, fontSize, width - 0.95, 1.3, 5) + 0.72);
            case "chart":
                return 7.3 * Math.Max(0.55, scale);
            case "table":
                var (_, rows) = NormalizeTable(block.Element);
                return Math.Min(9.2, 1.65 + rows.Length * 0.92) * Math.Max(0.55, scale);
            case "image":
                return 6.5 * Math.Max(0.55, scale);
            case "shape":
                return 1.6;
            default:
                return 1.5;
        }
    }

    private static void DrawLegacyBlock(DeckContext ctx, LegacyBlock block, Double x, Double y, Double w, Double h, Double scale)
    {
        var pal = ctx.Palette;
        var elem = block.Element!;
        switch (block.Kind)
        {
            case "text":
            {
                var fontSize = Math.Max(11, (Int32)Math.Round(block.FontSize * scale));
                var bg = OfficeStyleKit.TryNormalizeColor(elem.BackgroundColor) ?? pal.Surface;
                if (bg.EqualIgnoreCase(pal.Surface))
                    DrawCard(ctx, x, y, w, h, pal.Surface, pal.Hairline, 0.24);
                else
                    AddRect(ctx, x, y, w, h, bg, null, 0.24);
                if (bg.EqualIgnoreCase(pal.Surface) && h > 1.0)
                    AddRect(ctx, x + 0.24, y + 0.3, 0.065, Math.Max(0.35, Math.Min(0.85, h - 0.6)), pal.Primary, null, 0.03);
                var defaultColor = OfficeStyleKit.IsDarkColor(bg) ? pal.OnInk : pal.PaperForeground;
                var align = String.IsNullOrEmpty(elem.Alignment) ? "l" : elem.Alignment!;
                DrawLegacyTextContent(ctx, elem, block.Text, fontSize, x + 0.55, y + 0.24, w - 0.92, h - 0.48, align, "ctr", 1.3, 5, defaultColor);
                break;
            }
            case "chart":
                DrawCard(ctx, x, y, w, h, pal.Surface, pal.Hairline, 0.3);
                if (HasChartData(elem))
                    DrawChartElement(ctx, elem, x + 0.35, y + 0.28, w - 0.7, h - 0.56);
                else
                    AddText(ctx, x + 0.7, y + 0.4, w - 1.4, h - 0.8, "暂无图表数据", 15, pal.PaperMutedForeground, false, "ctr", "ctr");
                break;
            case "table":
            {
                var (headers, rows) = NormalizeTable(elem);
                if (headers.Length == 0)
                    DrawEmptyState(ctx, x, y, w, h, "暂无表格数据");
                else
                    DrawTableIntoRect(ctx, x, y, w, h, headers, rows, elem.TableStyle);
                break;
            }
            case "image":
            {
                var asset = !elem.Src.IsNullOrEmpty() ? ctx.ImageResolver?.Invoke(elem.Src!) : null;
                if (asset?.Bytes is { Length: > 0 })
                    ctx.Writer.AddImage(ctx.Index, asset.Bytes, asset.Extension.IsNullOrEmpty() ? "png" : asset.Extension, x, y, w, h);
                else
                    DrawEmptyState(ctx, x, y, w, h, "图片未加载");
                break;
            }
            case "shape":
            {
                var shapeInfo = elem.Shape!;
                var type = NormalizeShapeType(shapeInfo.ShapeType);
                var fill = OfficeStyleKit.TryNormalizeColor(shapeInfo.FillColor);
                var line = OfficeStyleKit.TryNormalizeColor(shapeInfo.LineColor);
                var sw = Math.Min(w, 8.0);
                var sh = Math.Min(h, 1.55);
                var sp = ctx.Writer.AddShape(ctx.Index, type, x, y, sw, sh, fill);
                if (sp != null)
                {
                    sp.LineColor = line;
                    if (line != null) sp.LineWidth = 12700;
                    if (!shapeInfo.Text.IsNullOrEmpty())
                    {
                        sp.Text = shapeInfo.Text;
                        sp.FontSize = shapeInfo.FontSize > 0 ? shapeInfo.FontSize : 14;
                        sp.FontColor = OfficeStyleKit.TryNormalizeColor(shapeInfo.FontColor) ?? (fill != null && OfficeStyleKit.IsDarkColor(fill) ? pal.OnInk : pal.PaperForeground);
                        sp.Anchor = "ctr";
                    }
                }
                break;
            }
        }
    }
    #endregion

    #region 页眉页脚与通用元素
    private static String NormalizeLayout(String? layout)
    {
        var value = (layout ?? String.Empty).Trim().ToLowerInvariant();
        if (value.IsNullOrEmpty()) return "title_content";
        return value switch
        {
            "cover" or "summary" or "metrics" or "chart" or "table" or "cards" or "timeline" or "comparison" or "closing" => value,
            "title_only" or "title_content" or "two_column" or "chart_only" or "blank" => value,
            _ => "title_content",
        };
    }

    private static Boolean IsInkLayout(String? layout) => layout != null && _inkLayouts.Contains(layout);

    private static String ResolveBackground(PptPageModel page, String layout, OfficePalette palette)
    {
        // 新语义布局固定纸感配色；旧布局保留显式 Background 的兼容行为
        if (!IsSemanticLayout(layout) && layout != "title_only" && !page.Background.IsNullOrWhiteSpace())
            return OfficeStyleKit.NormalizeColor(page.Background, palette.Canvas);
        if (layout == "title_only" && !page.Background.IsNullOrWhiteSpace())
        {
            // 旧版封面可以保留显式底色，但纯黑一律改回主题 Ink，保持「深墨而非纯黑」的纸感语言
            var bg = OfficeStyleKit.NormalizeColor(page.Background, palette.Ink);
            return bg.EqualIgnoreCase("000000") ? palette.Ink : bg;
        }
        return IsInkLayout(layout) ? palette.Ink : palette.Canvas;
    }

    private static Double DrawHeader(DeckContext ctx, String? defaultKicker)
    {
        var page = ctx.Page;
        var kicker = page.Kicker;
        if (kicker.IsNullOrEmpty()) kicker = defaultKicker;
        if (kicker.IsNullOrEmpty()) kicker = ctx.DeckTitle;
        var title = !page.Title.IsNullOrEmpty() ? page.Title : "未命名页面";
        return DrawContentHeader(ctx, title, page.Subtitle, kicker);
    }

    private static Double DrawContentHeader(DeckContext ctx, String title, String? subtitle, String? kicker)
    {
        var pal = ctx.Palette;
        if (!kicker.IsNullOrWhiteSpace())
            AddText(ctx, MarginX + 0.35, 1.35, 26.0, 0.4, kicker, 10, pal.Primary, true, "l", "t", 1.1, 2);

        AddRect(ctx, MarginX, 1.42, 0.11, 1.28, pal.Primary, null, 0.055);

        var titleSize = FitFontSize(title, ContentWidth - 0.3, 27, 22);
        AddText(ctx, MarginX + 0.35, 1.72, ContentWidth - 0.3, 1.18, title, titleSize, pal.Ink, true, "l", "ctr", 1.12, 2);

        if (subtitle.IsNullOrWhiteSpace()) return 3.48;

        const Double bandY = 3.06;
        const Double bandH = 0.98;
        AddRect(ctx, MarginX, bandY, ContentWidth, bandH, pal.SurfaceTint, null, 0.16);
        AddRect(ctx, MarginX + 0.3, bandY + 0.22, 0.075, bandH - 0.44, pal.Primary, null, 0.035);
        var subSize = FitFontSize(subtitle, ContentWidth - 1.0, 16, 12);
        AddText(ctx, MarginX + 0.58, bandY + 0.06, ContentWidth - 0.9, bandH - 0.12, subtitle, subSize, pal.Ink, false, "l", "ctr", 1.2, 3);
        return bandY + bandH + 0.25;
    }

    private static void DrawFootnote(DeckContext ctx)
    {
        var color = ctx.IsDark ? ctx.Palette.OnInkMuted : ctx.Palette.PaperMutedForeground;
        AddText(ctx, MarginX, FootnoteY, ContentWidth, 0.42, ctx.Footnote, 9, color, false, "l", "t", 1.1, 2);
    }

    private static void DrawFooter(DeckContext ctx)
    {
        var page = ctx.Page;
        var pal = ctx.Palette;
        var always = ctx.IsSemantic || ctx.Layout == "title_only";
        var showNumber = always || page.ShowPageNumber;
        String? footer;
        if (always)
            footer = page.Footer ?? ctx.DeckTitle;
        else
            footer = page.Footer;

        if (footer.IsNullOrEmpty() && !showNumber) return;

        var dark = ctx.IsDark;
        var rule = dark ? OfficeStyleKit.BlendColor(ctx.Background, pal.OnInk, 0.82) : pal.Hairline;
        var textColor = dark ? pal.OnInkMuted : pal.PaperMutedForeground;
        AddRect(ctx, MarginX, FooterRuleY, ContentWidth, 0.026, rule, null, 0);
        if (!footer.IsNullOrWhiteSpace())
            AddText(ctx, MarginX, FooterTextY, ContentWidth - 4.0, 0.5, footer, 9, textColor, false, "l", "ctr", 1.1, 2);
        if (showNumber)
            AddText(ctx, SlideWidth - MarginX - 3.0, FooterTextY, 3.0, 0.5, $"{ctx.Index + 1:00} / {ctx.Total:00}", 9, textColor, false, "r", "ctr", 1.1, 2);
    }

    private static void DrawTakeaway(DeckContext ctx, Double y)
    {
        var pal = ctx.Palette;
        const Double height = 1.55;
        AddRect(ctx, MarginX, y, ContentWidth, height, pal.SurfaceTint, null, 0.16);
        AddRect(ctx, MarginX + 0.28, y + 0.28, 0.075, height - 0.56, pal.Primary, null, 0.035);
        AddText(ctx, MarginX + 0.62, y + 0.12, 1.7, height - 0.24, "关键结论", 10, pal.Primary, true, "l", "ctr", 1.1, 2);
        AddText(ctx, MarginX + 2.42, y + 0.09, ContentWidth - 2.85, height - 0.18, ctx.Page.Takeaway, 15, pal.Ink, false, "l", "ctr", 1.22, 3);
    }

    private static void DrawInsights(DeckContext ctx, Double x, Double y, Double w, Double h, List<PptItem> items)
    {
        var pal = ctx.Palette;
        AddText(ctx, x + 0.65, y + 0.52, w - 1.3, 0.42, "关键洞察", 10, pal.Primary, true, "l", "t", 1.1, 2);
        var innerX = x + 0.65;
        var innerW = w - 1.3;
        var cursor = y + 1.2;

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (i > 0)
            {
                cursor += 0.18;
                AddRect(ctx, innerX, cursor, innerW, 0.02, pal.Hairline, null, 0);
                cursor += 0.2;
            }

            var hasTitle = !item.Title.IsNullOrWhiteSpace();
            var hasText = !item.Text.IsNullOrWhiteSpace();
            var titleH = hasTitle ? 16 * 0.03528 * 1.24 : 0;
            var textH = hasText ? EstimateTextHeight(item.Text!, 15, innerW, 1.32, 4) + 0.22 : 0;
            if (cursor + titleH + 0.1 + textH > y + h - 0.35) break;

            AddText(ctx, innerX, cursor - 0.02, 0.48, 0.42, $"{i + 1:00}", 10, pal.Primary, true, "l", "t", 1.1, 2);
            if (hasTitle)
            {
                AddText(ctx, innerX + 0.46, cursor, innerW - 0.46, titleH + 0.08, item.Title, 16, pal.Ink, true, "l", "t", 1.18, 3);
                cursor += titleH + 0.1;
            }
            if (hasText)
            {
                AddText(ctx, innerX, cursor, innerW, textH, item.Text, 15, pal.PaperForeground, false, "l", "t", 1.32, 4);
                cursor += textH;
            }
            if (!hasTitle && !hasText) cursor += 0.35;
        }
    }

    private static void DrawEmptyState(DeckContext ctx, Double x, Double y, Double w, Double h, String message)
    {
        h = Math.Max(1.4, h);
        DrawCard(ctx, x, y, w, h, ctx.Palette.Surface, ctx.Palette.Hairline, 0.3);
        AddText(ctx, x + 0.7, y + 0.3, w - 1.4, h - 0.6, message, 15, ctx.Palette.PaperMutedForeground, false, "ctr", "ctr");
    }

    private static void DrawCard(DeckContext ctx, Double x, Double y, Double w, Double h, String fill, String? border, Double radius)
        => AddRect(ctx, x, y, w, h, fill, border, radius);

    private static Shape AddRect(DeckContext ctx, Double x, Double y, Double w, Double h, String? fill, String? border = null, Double radius = 0, Double lineWidthPt = 0.75)
    {
        var type = radius > 0.01 && Math.Min(w, h) > 0.12 ? "roundRect" : "rect";
        var sp = ctx.Writer.AddShape(ctx.Index, type, x, y, w, h, fill);
        if (sp != null)
        {
            if (type == "roundRect")
            {
                var r = Math.Min(radius, Math.Min(w, h) / 2.0);
                sp.CornerRadius = (Int64)Math.Round(r * EmuPerCm);
            }
            sp.LineColor = border;
            if (!border.IsNullOrWhiteSpace())
                sp.LineWidth = (Int32)Math.Round(lineWidthPt * 12700);
        }
        return sp!;
    }

    private static Shape AddEllipse(DeckContext ctx, Double x, Double y, Double w, Double h, String? fill, String? border = null, Double lineWidthPt = 0.75)
    {
        var sp = ctx.Writer.AddShape(ctx.Index, "ellipse", x, y, w, h, fill);
        if (sp != null)
        {
            sp.LineColor = border;
            if (!border.IsNullOrWhiteSpace())
                sp.LineWidth = (Int32)Math.Round(lineWidthPt * 12700);
        }
        return sp!;
    }

    private static TextBox AddText(DeckContext ctx, Double x, Double y, Double w, Double h, String? text, Int32 fontSize, String color,
        Boolean bold = false, String align = "l", String anchor = "t", Double lineSpacing = 1.3, Double spaceBeforePt = 5)
    {
        if (h <= 0.05) h = 0.3;
        var tb = ctx.Writer.AddTextBox(ctx.Index, text ?? String.Empty, x, y, w, h, fontSize, bold);
        if (tb == null) return null!;
        tb.FontColor = color;
        tb.Alignment = align;
        tb.Anchor = anchor;
        tb.LeftInset = 40;
        tb.RightInset = 40;
        tb.TopInset = 20;
        tb.BottomInset = 20;
        if (!text.IsNullOrWhiteSpace())
            FillParagraphs(tb, text!, fontSize, bold, color, align, lineSpacing, spaceBeforePt);
        return tb;
    }

    private static void FillParagraphs(TextBox tb, String text, Int32 fontSize, Boolean bold, String color, String align, Double lineSpacing, Double spaceBeforePt)
    {
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        tb.Text = String.Empty;
        tb.Paragraphs.Clear();
        var first = true;
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            var p = new Paragraph
            {
                Alignment = align,
                LineSpacingPct = (Int32)Math.Round(lineSpacing * 100000),
                SpaceBeforePt = first ? 0 : (Int32)Math.Round(spaceBeforePt),
            };
            p.Runs.Add(new Run { Text = line, FontSize = fontSize, Bold = bold, FontColor = color });
            tb.Paragraphs.Add(p);
            first = false;
        }
    }

    private static void DrawLegacyTextContent(DeckContext ctx, PptElement elem, String text, Int32 fontSize, Double x, Double y, Double w, Double h,
        String align, String anchor, Double lineSpacing, Double spaceBeforePt, String defaultColor)
    {
        var color = OfficeStyleKit.TryNormalizeColor(elem.Color) ?? defaultColor;
        var bold = elem.Bold ?? false;
        var italic = elem.Italic == true;
        var underline = elem.Underline == true;

        var tb = ctx.Writer.AddTextBox(ctx.Index, text, x, y, w, h, fontSize, bold);
        if (tb == null) return;
        tb.FontColor = color;
        tb.Alignment = align;
        tb.Anchor = anchor;
        tb.LeftInset = 40;
        tb.RightInset = 40;
        tb.TopInset = 20;
        tb.BottomInset = 20;

        if (elem.Runs is { Length: > 0 })
        {
            tb.Text = String.Empty;
            tb.Paragraphs.Clear();
            var p = new Paragraph
            {
                Alignment = align,
                LineSpacingPct = (Int32)Math.Round(lineSpacing * 100000),
                SpaceBeforePt = 0,
            };
            foreach (var run in elem.Runs)
            {
                if (run == null || run.Text.IsNullOrEmpty()) continue;
                p.Runs.Add(new Run
                {
                    Text = run.Text,
                    FontSize = run.FontSize > 0 ? run.FontSize : fontSize,
                    Bold = run.Bold,
                    Italic = run.Italic,
                    Underline = run.Underline,
                    FontColor = OfficeStyleKit.TryNormalizeColor(run.Color) ?? color,
                    HyperlinkUrl = run.HyperlinkUrl,
                });
            }
            if (p.Runs.Count > 0)
                tb.Paragraphs.Add(p);
            else
                tb.Text = text;
        }
        else
        {
            FillParagraphs(tb, text, fontSize, bold, color, align, lineSpacing, spaceBeforePt);
            if (italic || underline)
            {
                foreach (var p in tb.Paragraphs)
                    foreach (var run in p.Runs)
                    {
                        run.Italic = italic;
                        run.Underline = underline;
                    }
            }
        }
    }
    #endregion

    #region 表格与图表
    private static void DrawTableIntoRect(DeckContext ctx, Double x, Double y, Double w, Double h, String[] headers, String[][] rows, TableStyle? style)
    {
        var pal = ctx.Palette;
        DrawCard(ctx, x, y, w, h, pal.Surface, pal.Hairline, 0.32);

        const Double padX = 0.72;
        const Double padTop = 0.42;
        const Double padBottom = 0.34;
        var innerW = w - padX * 2;
        var headerH = Math.Min(1.04, Math.Max(0.64, h * 0.2));
        var rowsTop = y + padTop + headerH + 0.06;
        var rowsH = y + h - padBottom - rowsTop;
        var rowH = rows.Length > 0 ? rowsH / rows.Length : 0;
        var dataSize = rowH >= 1.15 ? 15 : rowH >= 0.95 ? 14 : rowH >= 0.82 ? 13 : 12;
        if (rows.Length == 0) dataSize = 14;
        var headerSize = Math.Max(11, Math.Min(14, dataSize));

        DrawTableGrid(ctx, headers, rows, x + padX, y + padTop, innerW, headerH, rowH, style, headerSize, dataSize);
    }

    private static void DrawTableGrid(DeckContext ctx, String[] headers, String[][] rows, Double x, Double y, Double w, Double headerH, Double rowH,
        TableStyle? style, Int32 headerSize, Int32 dataSize)
    {
        var pal = ctx.Palette;
        var colCount = Math.Max(headers.Length, rows.Length == 0 ? 0 : rows.Max(r => r.Length));
        if (colCount == 0) return;

        var weights = new Double[colCount];
        for (var c = 0; c < colCount; c++)
        {
            var maxWidth = OfficeStyleKit.DisplayWidth(headers[c]);
            foreach (var row in rows)
                if (c < row.Length) maxWidth = Math.Max(maxWidth, OfficeStyleKit.DisplayWidth(row[c]));
            weights[c] = Math.Max(8, maxWidth + 2);
            if (c == 0) weights[c] += 2;
        }
        var weightSum = weights.Sum();
        var widths = new Double[colCount];
        for (var c = 0; c < colCount; c++)
            widths[c] = w * weights[c] / weightSum;

        var numeric = new Boolean[colCount];
        for (var c = 1; c < colCount; c++)
        {
            var total = 0;
            var numericCount = 0;
            foreach (var row in rows)
            {
                if (c >= row.Length || row[c].IsNullOrWhiteSpace()) continue;
                total++;
                if (_numberCellRegex.IsMatch(row[c].Trim())) numericCount++;
            }
            numeric[c] = total > 0 && numericCount * 2 >= total;
        }

        var headerBg = OfficeStyleKit.TryNormalizeColor(style?.HeaderBgColor) ?? pal.SurfaceTint;
        var headerFg = OfficeStyleKit.TryNormalizeColor(style?.HeaderFontColor) ?? (OfficeStyleKit.IsDarkColor(headerBg) ? pal.OnInk : pal.Ink);
        AddRect(ctx, x, y, w, headerH, headerBg, null, Math.Min(0.18, headerH / 2));

        var gridX = x + 0.2;
        var gridW = w - 0.4;
        var factor = w > 0 ? gridW / w : 1;
        var colX = new Double[colCount];
        var cx = gridX;
        for (var c = 0; c < colCount; c++)
        {
            colX[c] = cx;
            widths[c] *= factor;
            cx += widths[c];
        }

        for (var c = 0; c < colCount; c++)
        {
            var text = c < headers.Length ? headers[c] : String.Empty;
            if (text.IsNullOrWhiteSpace()) continue;
            var align = numeric[c] ? "r" : "l";
            AddText(ctx, colX[c], y + 0.02, Math.Max(0.3, widths[c] - 0.16), headerH - 0.04, text, headerSize, headerFg, true, align, "ctr", 1.15, 3);
        }

        if (rows.Length == 0 || rowH <= 0.05) return;

        var stripe = OfficeStyleKit.TryNormalizeColor(style?.StripeColor) ?? pal.RowStripe;
        var rowsTop = y + headerH + 0.06;

        for (var r = 0; r < rows.Length; r++)
        {
            var row = rows[r];
            var rowTop = rowsTop + r * rowH;
            var isTotal = r == rows.Length - 1 && IsTotalRow(row);
            var bandBg = isTotal ? pal.SurfaceTint : (r % 2 == 1 ? stripe : null);
            if (!bandBg.IsNullOrEmpty())
                AddRect(ctx, x, rowTop + 0.015, w, Math.Max(0.1, rowH - 0.03), bandBg, null, Math.Min(0.14, rowH / 3));

            if (isTotal)
                AddRect(ctx, x + 0.2, rowTop, w - 0.4, 0.03, pal.Primary, null, 0);
            else if (r < rows.Length - 1)
                AddRect(ctx, x + 0.2, rowTop + rowH - 0.014, w - 0.4, 0.02, pal.Hairline, null, 0);

            for (var c = 0; c < colCount; c++)
            {
                var cell = c < row.Length ? row[c] : String.Empty;
                if (cell.IsNullOrWhiteSpace()) continue;
                var align = numeric[c] ? "r" : "l";
                var color = isTotal ? pal.Ink : pal.PaperForeground;
                AddText(ctx, colX[c], rowTop + 0.02, Math.Max(0.3, widths[c] - 0.16), Math.Max(0.3, rowH - 0.04), cell, dataSize, color, isTotal, align, "ctr", 1.16, 3);
            }
        }
    }

    private static Boolean IsTotalRow(String[] row)
    {
        if (row == null || row.Length == 0) return false;
        var key = (row[0] ?? String.Empty).Trim();
        return key.EqualIgnoreCase("合计") || key.EqualIgnoreCase("总计") || key.EqualIgnoreCase("小计")
            || key.EqualIgnoreCase("汇总") || key.EqualIgnoreCase("total") || key.EqualIgnoreCase("subtotal");
    }

    private static (String[] Headers, String[][] Rows) NormalizeTable(PptElement? elem)
    {
        if (elem == null) return ([], []);
        var headers = elem.Headers ?? [];
        var sourceRows = elem.Rows ?? [];
        String[][] rows;
        if (headers.Length == 0 && sourceRows.Length > 0)
        {
            headers = sourceRows[0] ?? [];
            rows = sourceRows.Skip(1).ToArray();
        }
        else
        {
            rows = sourceRows;
        }

        var colCount = headers.Length;
        foreach (var row in rows)
            colCount = Math.Max(colCount, row?.Length ?? 0);
        if (colCount == 0) return ([], []);

        var header = new String[colCount];
        for (var c = 0; c < colCount; c++)
            header[c] = c < headers.Length ? headers[c] ?? String.Empty : String.Empty;

        var normalized = new List<String[]>();
        foreach (var row in rows)
        {
            if (row == null) continue;
            var cells = new String[colCount];
            for (var c = 0; c < colCount; c++)
                cells[c] = c < row.Length ? row[c] ?? String.Empty : String.Empty;
            normalized.Add(cells);
        }
        return (header, normalized.ToArray());
    }

    private static void DrawChartElement(DeckContext ctx, PptElement elem, Double x, Double y, Double w, Double h)
    {
        if (w <= 0.5 || h <= 0.5) return;
        var pal = ctx.Palette;
        var type = (elem.ChartType ?? "bar").Trim().ToLowerInvariant();
        var categories = elem.Categories ?? [];
        var sourceSeries = elem.Series ?? [];

        var maxLen = categories.Length;
        foreach (var s in sourceSeries)
            if (s?.Data != null) maxLen = Math.Max(maxLen, s.Data.Length);
        if (categories.Length == 0 && maxLen > 0)
        {
            categories = new String[maxLen];
            for (var i = 0; i < maxLen; i++) categories[i] = (i + 1).ToString();
        }

        Chart chart = type switch
        {
            "line" => ctx.Writer.AddLineChart(ctx.Index, categories, x, y, w, h),
            "area" => ctx.Writer.AddAreaChart(ctx.Index, categories, x, y, w, h),
            "pie" => ctx.Writer.AddPieChart(ctx.Index, categories, x, y, w, h),
            "scatter" => ctx.Writer.AddScatterChart(ctx.Index, categories, x, y, w, h),
            _ => ctx.Writer.AddBarChart(ctx.Index, categories, x, y, w, h),
        };
        chart.Title = null;
        chart.LegendPosition = "b";

        var colors = pal.SeriesColors is { Length: > 0 } ? pal.SeriesColors : [pal.Primary, pal.Accent, pal.Neutral];
        var index = 0;
        foreach (var s in sourceSeries)
        {
            if (s?.Data == null) continue;
            chart.Series.Add(new OfficeChartSeries
            {
                Name = s.Name.IsNullOrWhiteSpace() ? $"系列 {index + 1}" : s.Name,
                Values = s.Data,
                Color = colors[index % colors.Length],
            });
            index++;
        }
    }

    private static Boolean HasChartData(PptElement? elem)
    {
        if (elem?.Series == null || elem.Series.Length == 0) return false;
        foreach (var s in elem.Series)
            if (s?.Data is { Length: > 0 }) return true;
        return false;
    }
    #endregion

    #region 模型辅助
    private static String? GetElementText(PptElement elem)
    {
        if (!elem.Content.IsNullOrEmpty()) return elem.Content;
        if (elem.Runs is { Length: > 0 })
        {
            var runs = elem.Runs.Where(r => r != null && !r.Text.IsNullOrEmpty()).ToArray();
            if (runs.Length > 0) return String.Concat(runs.Select(r => r.Text));
        }
        return null;
    }

    private static List<PptElement> TextByRole(PptElement[] elements, String role)
    {
        var list = new List<PptElement>();
        foreach (var elem in elements)
        {
            if (elem == null) continue;
            if (!(elem.Type ?? "text").EqualIgnoreCase("text")) continue;
            if ((elem.Role ?? String.Empty).EqualIgnoreCase(role)) list.Add(elem);
        }
        return list;
    }

    private static String? FirstText(List<PptElement> elements)
    {
        foreach (var elem in elements)
        {
            var text = GetElementText(elem);
            if (!text.IsNullOrWhiteSpace()) return text;
        }
        return null;
    }

    private static String? JoinText(List<PptElement> elements, String separator)
    {
        var parts = new List<String>();
        foreach (var elem in elements)
        {
            var text = GetElementText(elem);
            if (!text.IsNullOrWhiteSpace()) parts.Add(text!.Trim());
        }
        return parts.Count == 0 ? null : String.Join(separator, parts);
    }

    private static String? CollectFootnote(PptPageModel page, String layout)
    {
        var parts = new List<String>();
        if (!page.Source.IsNullOrWhiteSpace()) parts.Add(page.Source!.Trim());
        if (layout is "title_content" or "two_column" or "chart_only" or "blank")
        {
            foreach (var elem in page.Elements ?? [])
            {
                if (elem == null || !(elem.Type ?? "text").EqualIgnoreCase("text") || !(elem.Role ?? String.Empty).EqualIgnoreCase("caption")) continue;
                var text = GetElementText(elem);
                if (!text.IsNullOrWhiteSpace()) parts.Add(text!.Trim());
            }
        }
        if (parts.Count == 0) return null;
        return String.Join("  ·  ", parts.Select(p => p.Replace("\r", " ").Replace("\n", " ").Trim()));
    }

    private static List<PptItem> NormalizeItems(PptItem[]? items)
    {
        var list = new List<PptItem>();
        if (items == null) return list;
        foreach (var item in items)
        {
            if (item == null) continue;
            list.Add(item);
        }
        return list;
    }

    private static String NormalizeTrend(String? trend) => (trend ?? String.Empty).Trim().ToLowerInvariant() switch
    {
        "up" or "positive" or "increase" or "▲" or "↑" or "+" => "up",
        "down" or "negative" or "decrease" or "▼" or "↓" or "-" => "down",
        "flat" or "neutral" or "=" => "flat",
        _ => String.Empty,
    };

    private static String BuildTrendTag(String? tag, String? trend)
    {
        var text = (tag ?? String.Empty).Trim();
        var key = NormalizeTrend(trend);
        if (text.IsNullOrEmpty() && key.IsNullOrEmpty()) return String.Empty;
        if (text.IsNullOrEmpty())
            return key switch { "up" => "▲", "down" => "▼", _ => "—" };
        if (key.IsNullOrEmpty()) return text;
        if (text.StartsWith("▲") || text.StartsWith("▼") || text.StartsWith("↑") || text.StartsWith("↓") || text.StartsWith("—") || text.StartsWith("+") || text.StartsWith("-"))
            return text;
        return key switch { "up" => "▲ ", "down" => "▼ ", _ => "— " } + text;
    }

    private static String ToBulletText(String text)
    {
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var list = new List<String>();
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith("•") || line.StartsWith("-") || line.StartsWith("·")) list.Add(line);
            else list.Add("•  " + line);
        }
        return String.Join("\n", list);
    }

    private static String NormalizeShapeType(String? type) => (type ?? "rect").Trim().ToLowerInvariant() switch
    {
        "rect" or "roundrect" or "ellipse" or "triangle" or "diamond" or "arrow" => (type ?? "rect").Trim().ToLowerInvariant() == "roundrect" ? "roundRect" : (type ?? "rect").Trim().ToLowerInvariant(),
        _ => "rect",
    };

    private static Double EstimateTextHeight(String text, Int32 fontSize, Double widthCm, Double lineSpacing = 1.3, Double spaceBeforePt = 5)
    {
        if (text.IsNullOrEmpty()) return 0;
        var em = fontSize * 0.03528;
        var unitsPerLine = Math.Max(2.0, widthCm / em * 2.0 * 0.95);
        var lines = 0;
        var paragraphs = 0;
        foreach (var raw in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            paragraphs++;
            var units = Math.Max(1.0, OfficeStyleKit.DisplayWidth(line));
            lines += (Int32)Math.Ceiling(units / unitsPerLine);
        }
        if (lines == 0) return 0;
        return lines * em * lineSpacing + Math.Max(0, paragraphs - 1) * spaceBeforePt * 0.03528;
    }

    private static Int32 FitFontSize(String? text, Double widthCm, Int32 preferred, Int32 minimum = 12)
    {
        var units = OfficeStyleKit.DisplayWidth(text);
        if (units <= 0.5 || widthCm <= 0.5) return preferred;
        var max = (Int32)Math.Floor(widthCm / (units / 2.0 * 0.03528) * 0.95);
        if (max < minimum) return minimum;
        return Math.Min(preferred, max);
    }

    private static PptElement? FindElement(PptPageModel page, String type)
    {
        foreach (var elem in page.Elements ?? [])
        {
            if (elem != null && (elem.Type ?? String.Empty).EqualIgnoreCase(type)) return elem;
        }
        return null;
    }
    #endregion

    #region 后处理：把装饰形状压到文字下层
    /// <summary>PptxWriter 先写文本框再写形状，这里把纯装饰形状移到文本框之前，保证圆角卡片不会遮住文字。</summary>
    private static Byte[] ReorderDecorativeShapes(Byte[] pptx, OfficePalette palette)
    {
        if (pptx == null || pptx.Length == 0) return pptx ?? [];

        using var ms = new MemoryStream();
        ms.Write(pptx, 0, pptx.Length);
        ms.Position = 0;
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Update, leaveOpen: true))
        {
            var targets = new List<(String Name, XDocument Doc)>();
            var chartTargets = new List<(String Name, String Xml)>();
            foreach (var entry in zip.Entries.ToArray())
            {
                if (_slideEntryRegex.IsMatch(entry.FullName))
                {
                    using var stream = entry.Open();
                    targets.Add((entry.FullName, XDocument.Load(stream, LoadOptions.PreserveWhitespace)));
                }
                else if (_chartEntryRegex.IsMatch(entry.FullName))
                {
                    using var reader = new StreamReader(entry.Open());
                    chartTargets.Add((entry.FullName, reader.ReadToEnd()));
                }
            }

            XNamespace p = "http://schemas.openxmlformats.org/presentationml/2006/main";
            foreach (var (name, doc) in targets)
            {
                var spTree = doc.Root?.Element(p + "cSld")?.Element(p + "spTree");
                if (spTree == null) continue;

                var children = spTree.Elements().ToList();
                var prefix = new List<XElement>();
                var shapes = new List<XElement>();
                var textBoxes = new List<XElement>();
                var rest = new List<XElement>();

                foreach (var elem in children)
                {
                    if (elem.Name == p + "nvGrpSpPr" || elem.Name == p + "grpSpPr")
                    {
                        prefix.Add(elem);
                    }
                    else if (elem.Name == p + "sp")
                    {
                        var isTextBox = elem.Element(p + "nvSpPr")?.Element(p + "cNvSpPr")?.Attribute("txBox")?.Value == "1";
                        if (isTextBox) textBoxes.Add(elem);
                        else shapes.Add(elem);
                    }
                    else
                    {
                        rest.Add(elem);
                    }
                }

                spTree.RemoveNodes();
                foreach (var e in prefix) spTree.Add(e);
                foreach (var e in shapes) spTree.Add(e);
                foreach (var e in textBoxes) spTree.Add(e);
                foreach (var e in rest) spTree.Add(e);

                zip.GetEntry(name)?.Delete();
                var created = zip.CreateEntry(name, CompressionLevel.Optimal);
                using var writeStream = created.Open();
                doc.Save(writeStream, SaveOptions.DisableFormatting);
            }

            foreach (var (name, xml) in chartTargets)
            {
                var updated = BeautifyChartXml(xml, palette);
                if (updated == xml) continue;
                zip.GetEntry(name)?.Delete();
                var created = zip.CreateEntry(name, CompressionLevel.Optimal);
                using var writer = new StreamWriter(created.Open(), new UTF8Encoding(false));
                writer.Write(updated);
            }
        }
        return ms.ToArray();
    }

    /// <summary>给 Writer 生成的极简图表 XML 补上统一字体、浅色横向网格和方角图表区。</summary>
    private static String BeautifyChartXml(String xml, OfficePalette palette)
    {
        if (xml.IsNullOrEmpty() || xml.Contains("<c:txPr>")) return xml;
        var latin = EscapeXmlAttr(palette.LatinFont);
        var chinese = EscapeXmlAttr(palette.ChineseFont);
        var txPr = "<c:txPr><a:bodyPr/><a:lstStyle/><a:p><a:pPr><a:defRPr sz=\"1050\"><a:solidFill><a:srgbClr val=\"" + palette.PaperForeground +
            "\"/></a:solidFill><a:latin typeface=\"" + latin + "\"/><a:ea typeface=\"" + chinese + "\"/></a:defRPr></a:pPr><a:endParaRPr lang=\"zh-CN\"/></a:p></c:txPr>";
        var grid = "<c:majorGridlines><c:spPr><a:ln w=\"9525\"><a:solidFill><a:srgbClr val=\"" + palette.Hairline +
            "\"/></a:solidFill></a:ln></c:spPr></c:majorGridlines>";
        xml = xml.Replace("</c:chart></c:chartSpace>", "</c:chart>" + txPr + "</c:chartSpace>");
        xml = Regex.Replace(xml, @"(<c:valAx\b[^>]*>.*?<c:axPos val=""[^""]+""\s*/>)(.*?</c:valAx>)",
            m => m.Groups[1].Value + grid + m.Groups[2].Value, RegexOptions.Singleline);
        return xml.Replace("<c:date1904 val=\"0\"/>", "<c:date1904 val=\"0\"/><c:roundedCorners val=\"0\"/>");
    }

    private static String EscapeXmlAttr(String? value) => (value ?? String.Empty)
        .Replace("&", "&amp;").Replace("\"", "&quot;").Replace("<", "&lt;").Replace(">", "&gt;");
    #endregion

    #region 内部类型
    /// <summary>旧布局图片元素加载结果</summary>
    /// <param name="Bytes">图片字节</param>
    /// <param name="Extension">图片扩展名（不含点），如 png/jpg</param>
    public sealed record ImageAsset(Byte[] Bytes, String Extension);

    private sealed class DeckContext
    {
        public PptxWriter Writer { get; set; } = null!;
        public Int32 Index { get; set; }
        public Int32 Total { get; set; }
        public PptPageModel Page { get; set; } = null!;
        public OfficePalette Palette { get; set; } = null!;
        public String? DeckTitle { get; set; }
        public String Layout { get; set; } = "title_content";
        public Boolean IsSemantic { get; set; }
        public Boolean IsDark { get; set; }
        public String Background { get; set; } = "FFFFFF";
        public String? Footnote { get; set; }
        public Func<String, ImageAsset?>? ImageResolver { get; set; }
        public Double BodyBottom => Footnote.IsNullOrEmpty() ? 17.45 : 16.95;
    }

    private sealed class LegacyBlock
    {
        public String Kind { get; set; } = "text";
        public PptElement? Element { get; set; }
        public String Text { get; set; } = String.Empty;
        public Int32 FontSize { get; set; } = 16;
        public Boolean ExplicitSize { get; set; }
    }
    #endregion
}
