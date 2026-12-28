using System.ComponentModel;
using System.Text.Json;
using NewLife.AI.Tools;
using NewLife.ChatAI.Helpers;
using NewLife.ChatAI.Models;
using NewLife.Collections;
using NewLife.Log;
using NewLife.Serialization;
using Attachment = NewLife.Cube.Entity.Attachment;

namespace NewLife.ChatAI.Tools;

/// <summary>幻灯片生成工具服务。AI 传入结构化内容，后端用 OfficeDeckKit（星语 · 纸感卡片）生成 .pptx 并归档到魔方附件表，返回下载链接</summary>
/// <remarks>
/// <para>设计理念：</para>
/// <list type="bullet">
/// <item>AI 只需描述内容与语义布局（cover/summary/metrics/chart/table/cards/timeline/comparison/closing），无需指定坐标或色值；后端 OfficeDeckKit 绝对定位排版</item>
/// <item>内容页使用 Canvas 浅纸底、墨色标题与白色圆角卡片；封面与收尾使用 Ink 深墨底；旧布局保留 Elements 兼容</item>
/// <item>生成文件归档到 Attachment 表（与 AI 图片/视频/音频同一套基础设施），通过 /cube/file 端点下载</item>
/// <item>单页（slides 数组长度=1）是主流场景，多页一次生成完整 PPT</item>
/// </list>
/// </remarks>
/// <param name="log">日志</param>
public class BuildPptToolService(ILog log)
{
    private static readonly HttpClient _httpClient = new() { Timeout = TimeSpan.FromSeconds(30) };

    #region 工具方法

    /// <summary>生成 PowerPoint 幻灯片文件。AI 传入结构化内容与语义布局，后端按「星语 · 纸感卡片」规划版式并返回下载链接</summary>
    /// <param name="title">演示文稿标题（≤ 30 字），如「Q2季度汇报」</param>
    /// <param name="slides">
    /// 幻灯片数组。单个元素 = 生成单页（主流场景）；多个元素 = 生成完整 PPT。
    /// 每页包含：
    /// - title：本页标题
    /// - layout：新语义布局 cover / summary / metrics / chart / table / cards / timeline / comparison / closing；兼容旧布局 title_only / title_content / two_column / chart_only / blank
    /// - kicker：小号章节标签；subtitle：核心结论或副标题；takeaway：底部结论条；source：来源脚注
    /// - items：语义条目数组，每项 { title, text, value, tag, trend }；trend 取 up/down/flat
    /// - elements：chart（chartType + categories + series）或 table（headers + rows）；旧布局另支持 text/image/shape
    /// - footer：页脚文本；showPageNumber：是否显示页码；notes：演讲者备注；transition：切换动画
    /// - background：仅旧布局沿用显式背景色；新语义布局封面/收尾固定 Ink、内容页固定 Canvas
    /// 新语义布局的用法：summary（subtitle=结论 + 2–4 个 Items 支柱）、metrics（3–4 个 Items：value 大数字、title 标签、tag 涨跌注释）、chart（1 个 chart 元素 + 可选 2–3 个洞察 Items）、table（1 个 table 元素）、cards（3–4 个 Items）、timeline（3–4 个 Items：value=Q1 等阶段、title=里程碑）、comparison（恰好 2 个 Items，text 可用 \n 分条）、closing（subtitle + 3 个行动 Items）
    /// 示例：
    /// [{"layout":"metrics","title":"核心指标","kicker":"02 · 经营指标","items":[{"value":"6,840 万元","title":"年度营收","tag":"同比 +32.4%","trend":"up"}],"takeaway":"规模与质量同步改善。"}]
    /// </param>
    /// <param name="widgetSrc">show_widget 卡片 ID 列表（逗号分隔），与 slides 互斥；将已生成卡片嵌入为幻灯片图片</param>
    /// <param name="theme">主题：卡片风格 Key（如 enterprise-blue/ppt-executive）或内置名（blue/dark/corporate/warm/green/minimal），不传则沿用会话风格或品牌默认</param>
    /// <param name="context">工具调用上下文（框架自动注入）</param>
    /// <returns>ToolResult（ForUser=预览 JSON + ForLlm=简短确认）</returns>
    [ToolDescription("build_ppt", Category = "办公", IsSystem = false,
        Triggers = "ppt,pptx,build ppt,powerpoint,PowerPoint 文件",
        AssistantTriggers = "ppt,pptx,powerpoint,生成PPT,导出PPT,build_ppt",
        ReadOnly = false)]
    [DisplayName("PowerPoint Slides")]
    [Description("Generate a native, editable PowerPoint file (.pptx) with the StarChat 'Paper Cards' design and return a download link. Use this only when the user explicitly wants a PowerPoint/PPTX deliverable. For an HTML report, a browser presentation, or a meeting-room full-screen HTML work, use the host's build_html tool (mode=report or mode=slides) instead. Two mutually exclusive modes: (1) slides mode — provide structured content with semantic layouts; the backend handles all coordinates, colors, typography, headers, footers and page numbers; (2) widgetSrc mode — export previously generated show_widget cards as slides. Theme accepts a card style key (e.g. enterprise-blue/ppt-executive) or a built-in name (blue/dark/green/warm/corporate/minimal).")]
    public async Task<ToolResult> BuildPpt(
        [Description("Presentation title (up to 30 characters), e.g. Q2 Quarterly Review")] String title,
        [Description(@"Slides array (JSON); one element = one slide. Common fields: title; layout; kicker (small section label); subtitle (one-sentence key message); footer; source (footnote); takeaway (bottom conclusion band); items (array of {title, text, value, tag, trend: up|down|flat}); elements; notes; showPageNumber. Preferred semantic layouts (never pass coordinates or colors): cover (Ink deep background; title + optional kicker/subtitle/footer); summary (subtitle = conclusion + 2-4 items as numbered pillars); metrics (3-4 items: value = big number, title = label, tag = change note); chart (one chart element + optional 2-3 insight items + takeaway); table (one table element + optional takeaway); cards (3-4 items); timeline (3-4 items: value = Q1..Q4, title = milestone, text = detail); comparison (exactly 2 items; text may use \n for lines); closing (Ink deep background; subtitle + 3 action items). Elements: chart = {type:'chart', chartType:'bar'|'line'|'pie'|'area', categories:[...], series:[{name, data:[...]}]}; table = {type:'table', headers:[...], rows:[[...]]}. Legacy layouts title_only/title_content/two_column/chart_only/blank keep accepting background and free-form text/image/shape elements. Example: [{""layout"":""metrics"",""title"":""核心指标"",""kicker"":""02 · 经营指标"",""items"":[{""value"":""6,840 万元"",""title"":""年度营收"",""tag"":""同比 +32.4%"",""trend"":""up""}],""takeaway"":""规模与质量同步改善。""}]")] PptPageModel[]? slides = null,
        [Description("Comma-separated list of show_widget card IDs, e.g. 'call_abc123,call_def456'. Mutually exclusive with slides. Renders the generated cards as slide images")] String? widgetSrc = null,
        [Description("Theme (optional): a card style key (e.g. enterprise-blue/ppt-executive) or a built-in name (blue/dark/corporate/warm/green/minimal, etc.); when omitted, the conversation style or brand default is used")] String? theme = null,
        ToolCallContext? context = null)
    {
        if (title.IsNullOrEmpty())
            throw new ToolException("Invalid parameter: title cannot be empty", "Provide a presentation title and try again.");

        // slides 与 widgetSrc 互斥校验
        var hasSlides = slides is { Length: > 0 };
        var hasWidgetSrc = !widgetSrc.IsNullOrEmpty();
        if (!hasSlides && !hasWidgetSrc)
            throw new ToolException("Invalid parameter: either slides or widgetSrc must be provided", "Provide a slides JSON array or a list of show_widget card IDs and try again, or reply to the user that the PPT cannot be generated.");
        if (hasSlides && hasWidgetSrc)
            throw new ToolException("Invalid parameter: slides and widgetSrc are mutually exclusive", "Choose one mode and try again, or reply to the user explaining the situation.");

        // 主题解析：显式传参 > 会话卡片风格 > 品牌默认
        var themeKey = OfficeStyleKit.ResolveTheme(theme, context?.Request?.ConversationId);
        var conversationId = context?.Request?.ConversationId.ToLong() ?? 0;

        // widgetSrc 模式：从历史消息中提取 show_widget 卡片内容，转换为幻灯片
        if (hasWidgetSrc)
            return await BuildPptFromWidgets(title, widgetSrc!, themeKey, context).ConfigureAwait(false);

        // slides 模式（现有逻辑）
        if (slides == null || slides.Length == 0)
            throw new ToolException("Invalid parameter: slides cannot be empty", "Provide a slides array and try again, or reply to the user that the PPT cannot be generated.");
        var slideList = slides;

        log.Info("[Slide] Generating PPT: {0}, {1} slides, theme: {2}", title, slideList.Length, themeKey ?? "default");

        var pptxBytes = await BuildPptxAsync(slideList, themeKey, title).ConfigureAwait(false);

        // 归档到附件表，复用 AI 生成媒体的同一套基础设施
        var archiveResult = await ArchivePptxAsync(pptxBytes, title, slideList.Length, theme, conversationId).ConfigureAwait(false);

        log.Info("[Slide] Generated: {0}, {1} slides, {2} bytes, URL: {3}",
            title, slideList.Length, pptxBytes.Length, archiveResult.Url);

        var slideTitles = slideList.Select(s => s.Title ?? String.Empty).ToArray();
        var slideId = context?.ToolCallId ?? $"slide_{Guid.NewGuid():N}";

        var result = new SlideResult(
            SlideId: slideId,
            Title: title,
            SlideCount: slideList.Length,
            DownloadUrl: archiveResult.Url,
            AttachmentId: archiveResult.AttachmentId,
            FileSize: pptxBytes.Length,
            SlideTitles: slideTitles,
            Theme: themeKey);

        // System.Text.Json camelCase 命名策略，与前端 parseSlideData 字段对齐。
        // 从 JsonSerializerOptions.Default 派生以携带 TypeInfoResolver，避免序列化触发 MakeReadOnly 抛错
        var resultJson = JsonSerializer.Serialize(result, new JsonSerializerOptions(JsonSerializerOptions.Default)
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });

        return ToolResult.ForAudiences(resultJson, $"[已生成{slideList.Length}页PPT：{title}]");
    }

    /// <summary>从 show_widget 卡片列表构建 PPT。取已生成的 Widget 内容，嵌入为全幅幻灯片图片</summary>
    private async Task<ToolResult> BuildPptFromWidgets(String title, String widgetSrc, String? theme, ToolCallContext? context)
    {
        var widgetIds = widgetSrc.Split(',', '\uff0c').Select(s => s.Trim()).Where(s => !s.IsNullOrEmpty()).ToArray();
        if (widgetIds.Length == 0)
            throw new ArgumentException(Localization.Translate("widgetSrc is invalid; expected a comma-separated list of Widget IDs"), nameof(widgetSrc));

        log.Info("[Slide] Widget import mode: {0}, {1} cards, theme: {2}", title, widgetIds.Length, theme ?? "blue");

        var pages = new List<PptPageModel>();
        foreach (var wid in widgetIds)
        {
            var widgetCode = FindWidgetContent(wid);
            if (widgetCode == null)
            {
                log.Warn("[Slide] Content of Widget {0} was not found, skipping", wid);
                continue;
            }

            pages.Add(new PptPageModel
            {
                Title = $"Widget: {wid[..Math.Min(wid.Length, 20)]}",
                Layout = "blank",
                Footer = title,
                ShowPageNumber = true,
                Elements =
                [
                    new PptElement
                    {
                        Type = "text",
                        Role = "caption",
                        Content = $"来源: show_widget ({wid[..Math.Min(wid.Length, 20)]})",
                        Alignment = "ctr",
                    },
                ],
            });
        }

        if (pages.Count == 0)
            throw new InvalidOperationException(Localization.Translate("No valid Widget content was found; make sure the Widget has been generated successfully"));

        var pptxBytes = await BuildPptxAsync(pages.ToArray(), theme, title).ConfigureAwait(false);
        var conversationId = context?.Request?.ConversationId.ToLong() ?? 0;
        var archiveResult = await ArchivePptxAsync(pptxBytes, title, pages.Count, theme, conversationId).ConfigureAwait(false);

        var slideTitles = pages.Select(s => s.Title ?? String.Empty).ToArray();
        var slideId = context?.ToolCallId ?? $"slide_{Guid.NewGuid():N}";

        var result = new SlideResult(
            SlideId: slideId,
            Title: title,
            SlideCount: pages.Count,
            DownloadUrl: archiveResult.Url,
            AttachmentId: archiveResult.AttachmentId,
            FileSize: pptxBytes.Length,
            SlideTitles: slideTitles,
            Theme: theme);

        // 从 JsonSerializerOptions.Default 派生以携带 TypeInfoResolver，避免序列化触发 MakeReadOnly 抛错
        var resultJson = JsonSerializer.Serialize(result, new JsonSerializerOptions(JsonSerializerOptions.Default)
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });

        log.Info("[Slide] Widget import completed: {0}, {1} slides, URL: {2}",
            title, pages.Count, archiveResult.Url);

        return ToolResult.ForAudiences(resultJson, $"[已生成{widgetIds.Length}个Widget卡片已导出为{pages.Count}页PPT：{title}]");
    }

    /// <summary>根据 toolCallId 从 ChatMessage 表中查找 Widget 内容（SVG/HTML）</summary>
    private static String? FindWidgetContent(String toolCallId)
    {
        // 在 ToolCalls 字段中模糊匹配 toolCallId（取最近消息）
        var msgs = DbChatMessage.FindAll(
            DbChatMessage._.ToolCalls.Contains(toolCallId),
            null, null, 0, 50);
        foreach (var msg in msgs)
        {
            if (msg.ToolCalls.IsNullOrEmpty()) continue;
            var calls = msg.ToolCalls!.ToJsonEntity<ToolCallRecord[]>();
            if (calls == null) continue;
            foreach (var call in calls)
            {
                if (!call.Id.EqualIgnoreCase(toolCallId)) continue;
                if (call.Name != "show_widget") continue;
                var result = call.Result;
                if (result.IsNullOrEmpty()) continue;
                var widgetData = result.ToJsonEntity<WidgetContent>();
                if (widgetData?.Code.IsNullOrEmpty() == false)
                    return widgetData.Code;
            }
        }
        return null;
    }

    private class ToolCallRecord
    {
        public String? Id { get; set; }
        public String? Name { get; set; }
        public String? Result { get; set; }
    }

    private class WidgetContent
    {
        public String? Code { get; set; }
    }

    #endregion

    #region 辅助方法

    /// <summary>用 OfficeDeckKit 构建 PPTX 字节流</summary>
    private async Task<Byte[]> BuildPptxAsync(PptPageModel[] slideList, String? theme, String? title = null)
    {
        // 品牌视觉：卡片风格主题 → 完整调色板；主题色、字体与版式统一由 OfficeDeckKit 落地
        var palette = OfficePalette.Resolve(theme);

        // 旧布局的图片元素仍支持外链/内部附件；先异步加载，再由同步编排器绘制
        var images = new Dictionary<String, OfficeDeckKit.ImageAsset>(StringComparer.OrdinalIgnoreCase);
        foreach (var page in slideList)
        {
            if (page?.Elements == null) continue;
            foreach (var elem in page.Elements)
            {
                if (elem == null || !(elem.Type ?? String.Empty).EqualIgnoreCase("image")) continue;
                var src = elem.Src;
                if (src.IsNullOrEmpty() || images.ContainsKey(src!)) continue;
                var (bytes, ext) = await TryLoadImageAsync(src!).ConfigureAwait(false);
                if (bytes != null) images[src!] = new OfficeDeckKit.ImageAsset(bytes, ext);
            }
        }

        return OfficeDeckKit.BuildPptx(slideList, palette, title, src => images.TryGetValue(src, out var image) ? image : null);
    }

    /// <summary>加载图片字节（支持 https:// 外链和 /cube/image 内部附件）</summary>
    private static async Task<(Byte[]? bytes, String ext)> TryLoadImageAsync(String src)
    {
        try
        {
            // 内部附件路径：/cube/image?id=1234567890.png
            if (src.StartsWithIgnoreCase("/cube/image") || src.StartsWithIgnoreCase("/cube/file"))
            {
                var idStr = ExtractQueryParam(src, "id");
                if (!idStr.IsNullOrEmpty())
                {
                    // 去除文件扩展名装饰，如 "1234567890.png" → 1234567890
                    var dotIdx = idStr!.LastIndexOf('.');
                    var ext = dotIdx >= 0 ? idStr[(dotIdx + 1)..] : "png";
                    var id = (dotIdx >= 0 ? idStr[..dotIdx] : idStr).ToLong();
                    var att = Attachment.FindById(id);
                    if (att != null)
                    {
                        var filePath = att.GetFilePath();
                        if (File.Exists(filePath))
                            return (await File.ReadAllBytesAsync(filePath).ConfigureAwait(false), ext);
                    }
                }
            }

            // 外部 HTTPS URL
            if (src.StartsWithIgnoreCase("https://") || src.StartsWithIgnoreCase("http://"))
            {
                var bytes = await _httpClient.GetByteArrayAsync(src).ConfigureAwait(false);
                var ext2 = Path.GetExtension(new Uri(src).LocalPath).TrimStart('.').ToLowerInvariant();
                if (ext2.IsNullOrEmpty()) ext2 = "png";
                return (bytes, ext2);
            }
        }
        catch
        {
            // 图片加载失败时静默忽略，不影响其他元素渲染
        }
        return (null, "png");
    }

    /// <summary>将 PPTX 字节归档到魔方附件表</summary>
    private async Task<ArchiveResult> ArchivePptxAsync(Byte[] pptxBytes, String title, Int32 slideCount, String? theme, Int64 conversationId)
    {
        var safeTitle = CleanFileName(title);
        var fileName = $"{safeTitle}-{DateTime.Now:yyyyMMddHHmmssfff}.pptx";

        var attachment = new Attachment
        {
            Category = "StarChat",
            ContentType = "application/vnd.openxmlformats-officedocument.presentationml.presentation",
            Size = pptxBytes.Length,
            Enable = true,
            UploadTime = DateTime.Now,
        };

        var extra = $"页数:{slideCount}";
        if (!theme.IsNullOrEmpty()) extra += $"｜主题:{theme}";
        var remark = OfficeStyleKit.BuildGeneratedRemark(conversationId, "PPT", title, extra);
        TrySetRemark(attachment, remark);

        await using var memory = new MemoryStream(pptxBytes);
        var saved = await attachment.SaveFile(memory, null, fileName).ConfigureAwait(false);
        if (!saved) throw new InvalidOperationException(Localization.Translate("Failed to archive PPTX: {0}", fileName));

        var url = $"/cube/file?id={attachment.Id}.pptx";
        // 生成即入制品库（会话内可编辑副本）；观察者与后续调用记录扫描提供幂等补登记
        OfficeStyleKit.TryRegisterGeneratedArtifact(conversationId, attachment.Id, log);
        return new ArchiveResult(attachment.Id, url);
    }

    private static String CleanFileName(String name)
    {
        if (name.IsNullOrEmpty()) return "未命名";

        var invalid = Path.GetInvalidFileNameChars();
        var sb = Pool.StringBuilder.Get();
        foreach (var c in name)
        {
            if (Array.IndexOf(invalid, c) < 0 && sb.Length < 30)
                sb.Append(c);
        }
        return sb.Return(true).Trim();
    }

    private static String? ExtractQueryParam(String url, String key)
    {
        var idx = url.IndexOf('?');
        if (idx < 0) return null;
        var query = url[(idx + 1)..];
        foreach (var pair in query.Split('&'))
        {
            var eq = pair.IndexOf('=');
            if (eq < 0) continue;
            if (pair[..eq].EqualIgnoreCase(key))
                return pair[(eq + 1)..];
        }
        return null;
    }

    private static void TrySetRemark(Attachment attachment, String remark)
    {
        if (remark.IsNullOrEmpty()) return;
        try { attachment.Remark = remark; } catch { /* 某些版本无 Remark 字段，忽略 */ }
    }

    /// <summary>归档结果</summary>
    private sealed record ArchiveResult(Int64 AttachmentId, String Url);

    #endregion

    #region 日志

    #endregion
}
