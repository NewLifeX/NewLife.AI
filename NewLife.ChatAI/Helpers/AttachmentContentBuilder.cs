using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using NewLife.AI.Tools;
using NewLife.Imaging;
using NewLife.Imaging.Codecs;
using NewLife.Log;
using NewLife.Office;
using NewLife.Office.Excel;
using NewLife.Serialization;
using Attachment = NewLife.Cube.Entity.Attachment;

namespace NewLife.ChatAI.Helpers;

/// <summary>附件内容构建器。将附件 ID 列表与文本内容组合为多模态 <see cref="AiChatMessage"/>。
/// 从 MessageService 提取为独立静态工具类，供 BuildHistoryMessage 覆盖点共用</summary>
/// <remarks>
/// <para>文档解析按内容而非扩展名识别：ERP 导出常把 HTML/CSV 存成 .xls，Office 生成器的文档属性写法也各不相同，
/// 因此先内容嗅探再解析，失败时退回纯文本通道。</para>
/// <para>任何附件读取失败都会注入显式提示交给模型转述，不再静默丢弃——否则表现为"文件上传成功但 AI 看不到内容"。</para>
/// </remarks>
public static class AttachmentContentBuilder
{
    #region 常量与字段
    /// <summary>单个附件注入上下文的最大字符数。超大表格只保留前段，避免挤占模型上下文窗口</summary>
    public const Int32 MaxDocumentChars = 200_000;

    /// <summary>直接注入上下文的字符上限。超过该长度只注入开头，并把完整文本留给 read_file 分页读取</summary>
    public const Int32 MaxInlineDocumentChars = 8_000;

    /// <summary>超过该大小的 Office 文件不再整本转 Markdown，改用有界预览，避免 100MB 文件在首轮对话时占满内存</summary>
    public const Int64 MaxFullOfficeExtractBytes = 10L * 1024 * 1024;

    /// <summary>Excel 有界预览的最大行数</summary>
    public const Int32 MaxExcelPreviewRows = 50;

    /// <summary>大 CSV/TSV 文本预览的最大字节数。完整数据应通过 query_table 流式查询</summary>
    public const Int32 MaxSpreadsheetTextPreviewBytes = 256 * 1024;

    /// <summary>按纯文本处理的格式。<see cref="OfficeFactory.Detect(Stream)"/> 对文本类内容统一返回 md</summary>
    private static readonly String[] _textFormats = ["md", "txt", "csv", "tsv", "json", "xml", "html", "htm", "log", "yml", "yaml"];

    private static readonly String[] _imageKeywords = ["图片", "照片"];
    private static readonly Regex _urlRegex = new(@"https?://[^\s<>""]+", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex _htmlScriptRegex = new(@"<(script|style)\b[^>]*>.*?</\1>", RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);
    private static readonly Regex _htmlCellRegex = new(@"</t[dh]\s*>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex _htmlBlockRegex = new(@"<\s*(br|/p|/div|/tr|/li|/h[1-6])\b[^>]*>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex _htmlTagRegex = new(@"<[^>]+>", RegexOptions.Compiled);
    private static readonly Regex _blankLineRegex = new(@"[ \t]+\r?\n", RegexOptions.Compiled);
    /// <summary>附件文本缓存目录（系统临时目录下，按天清理）。缓存可随时重建，丢失不影响功能</summary>
    private static readonly String _cacheDir = Path.Combine(Path.GetTempPath(), "StarChat", "AttachmentCache");

    /// <summary>缓存保留天数。超过该天数未更新的缓存文件在每日例行清理时删除</summary>
    public const Int32 CacheRetentionDays = 7;

    /// <summary>缓存总容量上限。超过后按最近写入时间从旧到新删除，避免临时目录无限增长</summary>
    public const Int64 CacheMaxBytes = 512L * 1024 * 1024;

    /// <summary>最近一次缓存清理日期（每进程每天最多清理一次）</summary>
    private static DateTime _lastCleanup;
    private static readonly Object _cleanupLock = new();

    private static readonly HttpClient _httpClient = ToolHelper.CreateDefaultHttpClient();

    static AttachmentContentBuilder() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    #endregion

    /// <summary>将附件 JSON 与文本内容构建为多模态用户消息</summary>
    /// <remarks>
    /// <list type="bullet">
    ///   <item>图片附件 → <see cref="ImageContent"/>（base64 内嵌）</item>
    ///   <item>文档附件 → <see cref="NewLife.Office"/> 提取 Markdown，前置注入文本</item>
    ///   <item>无法读取的附件 → 注入"该附件未能读取"提示，由模型如实告知用户</item>
    ///   <item>无图片时退化为纯文本 <see cref="AiChatMessage"/></item>
    /// </list>
    /// </remarks>
    /// <param name="attachmentsJson">附件 ID 列表 JSON（Int64 或字符串数组）</param>
    /// <param name="textContent">用户文本内容</param>
    /// <param name="inlineImages">内联图片列表（可选），用于直接传入图片内容而非附件 ID</param>
    /// <param name="attachmentPathPrefix">附件虚拟路径前缀（可选）。宿主把附件暴露为只读文件时传入，
    /// 超长文档将引导模型改用 read_file/grep_search；为空时按传统方式截断注入</param>
    /// <returns>多模态或纯文本 AiChatMessage</returns>
    public static AiChatMessage Build(String attachmentsJson, String? textContent, IList<ImageContent>? inlineImages = null, String? attachmentPathPrefix = null)
    {
        var contents = new List<AIContent>();
        var docParts = new List<String>();

        var ids = ParseAttachmentIds(attachmentsJson);
        if (ids != null)
        {
            foreach (var id in ids)
            {
                String? name = null;
                try
                {
                    var att = Attachment.FindById(id);
                    if (att == null)
                    {
                        XTrace.WriteLine("[AttachmentContentBuilder] attachment not found: Id={0}", id);
                        docParts.Add(BuildUnreadableNote($"#{id}", "附件不存在或已被删除"));
                        continue;
                    }
                    if (!att.Enable)
                    {
                        XTrace.WriteLine("[AttachmentContentBuilder] attachment disabled: Id={0} FileName={1}", att.Id, att.FileName);
                        docParts.Add(BuildUnreadableNote(att.FileName ?? $"#{id}", "附件已停用"));
                        continue;
                    }

                    name = att.FileName;
                    // 浏览器的 ContentType 只用来决定是否进入图片入口，最终格式与 MIME 以 Imaging 对字节的识别为准。
                    if ((!att.ContentType.IsNullOrEmpty() && att.ContentType.StartsWithIgnoreCase("image/")) || Path.GetExtension(att.FileName)?.EqualIgnoreCase(".svg") == true)
                    {
                        var data = ReadAttachmentBytes(att);
                        if (data == null || data.Length == 0)
                        {
                            XTrace.WriteLine("[AttachmentContentBuilder] attachment read failed: Id={0} FileName={1} Storage={2}", att.Id, att.FileName, att.Storage);
                            docParts.Add(BuildUnreadableNote(name, "文件缺失或存储不可访问"));
                            continue;
                        }

                        var image = BuildVisionImage(data);
                        if (image != null)
                            contents.Add(image);
                        else
                            docParts.Add(BuildUnreadableNote(name, "该附件是图像或矢量文件，当前视觉模型只能读取 JPG、PNG、WebP 或 BMP；请转换为 PNG 后重新上传。"));
                    }
                    else
                    {
                        // 非图片文件：提取文本作为上下文注入消息。扩展名可能与真实内容不一致（ERP 导出常把 HTML/CSV 存成 .xls），按内容识别
                        var docText = GetDocumentText(att);
                        if (!docText.IsNullOrEmpty())
                            docParts.Add(BuildDocumentPart(name, docText, attachmentPathPrefix));
                        else
                        {
                            XTrace.WriteLine("[AttachmentContentBuilder] attachment parse failed: Id={0} FileName={1} ContentType={2}", att.Id, name, att.ContentType);
                            docParts.Add(BuildUnreadableNote(name, "文件缺失或格式无法解析"));
                        }
                    }
                }
                catch (Exception ex)
                {
                    XTrace.WriteException(ex);
                    docParts.Add(BuildUnreadableNote(name ?? $"#{id}", ex.Message));
                }
            }
        }

        // 文本中提取的内联图片（HTTP 下载后保存为附件）
        if (inlineImages != null)
        {
            foreach (var img in inlineImages)
                contents.Add(img);
        }

        // 将文档内容前置注入到用户文本
        if (docParts.Count > 0)
        {
            var docContext = String.Join("\n\n---\n\n", docParts);
            textContent = docContext + (textContent.IsNullOrEmpty() ? String.Empty : $"\n\n---\n\n{textContent}");
        }

        if (!textContent.IsNullOrEmpty())
            contents.Add(new TextContent(textContent));

        // 无图片附件时退化为纯文本
        if (contents.Count == 0 || (contents.Count == 1 && contents[0] is TextContent))
            return new AiChatMessage { Role = "user", Content = textContent };

        return new AiChatMessage { Role = "user", Contents = contents };
    }

    /// <summary>按实际字节识别视觉模型支持的图片格式，返回可发送的图片内容；需要时把单帧 GIF 转为 PNG</summary>
    /// <param name="data">附件原始字节</param>
    /// <returns>可发送给视觉模型的图片内容；SVG、损坏图片或动画 GIF 等不兼容输入返回 null</returns>
    /// <remarks>
    /// Imaging 负责识别实际格式并校验文件头；ChatAI 只保留视觉模型白名单、MIME 映射和 GIF 转码。
    /// </remarks>
    internal static ImageContent? BuildVisionImage(Byte[]? data)
    {
        if (data == null || data.Length == 0) return null;

        try
        {
            var format = ImageCodecs.DetectFormat(data);

            // 识别只看文件头特征，不保证文件结构完整；再让 Imaging 解析文件头，拒绝空壳或损坏的图片。
            if (!ImageCodecs.TryReadInfo(data, out _)) return null;

            // 这四个 MIME 是视觉模型的接收白名单；格式名来自 Imaging，这里只做白名单和 MIME 映射。
            var mediaType = format switch
            {
                "PNG" => "image/png",
                "JPEG" => "image/jpeg",
                "WEBP" => "image/webp",
                "BMP" => "image/bmp",
                "GIF" => "image/gif",
                _ => null,
            };
            if (mediaType == null) return null;
            if (format != "GIF") return new ImageContent { Data = data, MediaType = mediaType };

            // 动图只发第一帧会误导用户；帧数取 Imaging 的 GIF 元数据，单帧 GIF 转为 PNG 后发送。
            if (ImageCodecs.TryReadMetadata(data, out var metadata) && metadata.FrameCount > 1) return null;

            var frame = ImageCodecs.Decode(data, PixelFormat.Rgba32);
            var png = new PngCodec().Encode(frame, 0);
            return png.Length > 0 ? new ImageContent { Data = png, MediaType = "image/png" } : null;
        }
        catch (Exception ex)
        {
            XTrace.WriteException(ex);
            return null;
        }
    }

    /// <summary>解析附件 ID 列表 JSON。兼容字符串数组和整数数组两种格式</summary>
    /// <param name="json">附件 ID 列表 JSON（如 <c>[123,456]</c> 或 <c>["123","456"]</c>）</param>
    /// <returns>ID 列表；解析失败或为空时返回 null</returns>
    public static IList<Int64>? ParseAttachmentIds(String json)
    {
        if (json.IsNullOrWhiteSpace()) return null;

        // 优先尝试 Int64 数组。混合字符串数组会被宽松转换（"abc"→0），需过滤非正数
        try
        {
            var ids = json.ToJsonEntity<List<Int64>>();
            if (ids != null && ids.Count > 0)
            {
                var list = ids.Where(v => v > 0).ToList();
                if (list.Count > 0) return list;
            }
        }
        catch
        {
            // 非法 JSON 交给下一分支，最终返回 null
        }

        // 前端 attachmentIds.map(String) 产生字符串数组 ["123","456"]
        try
        {
            var strIds = json.ToJsonEntity<List<String>>();
            if (strIds != null && strIds.Count > 0)
                return strIds.Select(s => s.ToLong()).Where(v => v > 0).ToList();
        }
        catch
        {
            // 非法 JSON 视为无附件
        }

        return null;
    }

    /// <summary>将文档文件提取为 Markdown 文本。支持 docx/doc/xlsx/xls/xlsm/pptx/ppt/pdf/ods/rtf 等 Office 格式与纯文本、CSV。
    /// 扩展名与实际内容不一致时按内容识别（ERP 导出常把 HTML/CSV 存成 .xls）</summary>
    /// <param name="filePath">文件在磁盘上的完整路径</param>
    /// <param name="fileName">原始文件名（用于错误提示）</param>
    /// <returns>提取的 Markdown 文本；文件缺失或无法识别时返回 null</returns>
    public static String? ExtractDocumentAsMarkdown(String filePath, String? fileName)
    {
        if (filePath.IsNullOrEmpty() || !File.Exists(filePath)) return null;

        var name = fileName.IsNullOrEmpty() ? Path.GetFileName(filePath) : fileName;
        return ExtractMarkdown(() => File.OpenRead(filePath), name);
    }

    /// <summary>将内存中的文档内容提取为 Markdown 文本。用于云存储附件（本地没有文件路径）</summary>
    /// <param name="data">文件字节内容</param>
    /// <param name="fileName">原始文件名（用于错误提示）</param>
    /// <returns>提取的 Markdown 文本；无法识别时返回 null</returns>
    public static String? ExtractDocumentAsMarkdown(Byte[] data, String? fileName)
    {
        if (data == null || data.Length == 0) return null;

        return ExtractMarkdown(() => new MemoryStream(data, false), fileName);
    }

    /// <summary>按文件大小选择提取策略：大 Office 文件只做有界预览，避免整本转换占满内存</summary>
    private static String? ExtractDocumentText(String filePath, String? fileName, Int64 size)
    {
        if (filePath.IsNullOrEmpty() || !File.Exists(filePath)) return null;

        if (ShouldUsePreview(fileName, size))
        {
            var ext = Path.GetExtension(fileName)?.ToLowerInvariant();
            if (ext is ".xlsx" or ".xlsm" or ".xls")
            {
                // .xls 也常被 ERP 导出成 HTML/CSV 文本；只有真实 OLE2 二进制才走 Excel 预览，文本继续走通用提取
                if (ext != ".xls" || LooksLikeOle2(filePath)) return BuildExcelPreview(filePath, fileName);
                return size > MaxFullOfficeExtractBytes
                    ? BuildSpreadsheetTextPreview(filePath, fileName, size)
                    : ExtractDocumentAsMarkdown(filePath, fileName);
            }
            if (IsSpreadsheetTextExtension(ext)) return BuildSpreadsheetTextPreview(filePath, fileName, size);
            return BuildLargeFileNote(fileName, size);
        }

        return ExtractDocumentAsMarkdown(filePath, fileName);
    }

    /// <summary>按文件大小选择提取策略：大 Office 文件只做有界预览，避免整本转换占满内存</summary>
    private static String? ExtractDocumentText(Byte[] data, String? fileName, Int64 size)
    {
        if (data == null || data.Length == 0) return null;
        using var stream = new MemoryStream(data, false);
        return ExtractDocumentText(stream, fileName, size > 0 ? size : data.Length);
    }

    /// <summary>从可定位的流选择提取策略；供云存储临时文件流复用有界预览与流式解析</summary>
    private static String? ExtractDocumentText(Stream stream, String? fileName, Int64 size)
    {
        if (!stream.CanSeek || stream.Length == 0) return null;
        stream.Position = 0;
        if (size <= 0) size = stream.Length;

        if (ShouldUsePreview(fileName, size))
        {
            var ext = Path.GetExtension(fileName)?.ToLowerInvariant();
            if (ext is ".xlsx" or ".xlsm" or ".xls")
            {
                if (ext != ".xls" || LooksLikeOle2(stream)) return BuildExcelPreview(stream, fileName, MaxExcelPreviewRows);
                if (size > MaxFullOfficeExtractBytes) return BuildSpreadsheetTextPreview(stream, fileName, size);
                return ExtractDocumentAsMarkdown(ReadAllBytes(stream), fileName);
            }
            if (IsSpreadsheetTextExtension(ext)) return BuildSpreadsheetTextPreview(stream, fileName, size);
            return BuildLargeFileNote(fileName, size);
        }

        return ExtractDocumentAsMarkdown(ReadAllBytes(stream), fileName);
    }

    private static Byte[] ReadAllBytes(Stream stream)
    {
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    /// <summary>是否启用有界预览。Excel 无论大小都按行预览，避免压缩包解压后的海量行占满内存；其他 Office 与 CSV/TSV 仅大文件启用</summary>
    /// <param name="fileName">文件名</param>
    /// <param name="size">文件大小</param>
    /// <returns>大文件返回 true</returns>
    private static Boolean ShouldUsePreview(String? fileName, Int64 size)
    {
        var ext = Path.GetExtension(fileName)?.ToLowerInvariant();
        if (ext is ".xlsx" or ".xlsm" or ".xls") return true;
        if (size <= MaxFullOfficeExtractBytes) return false;

        return IsOfficeExtension(fileName) || IsSpreadsheetTextExtension(ext);
    }

    private static Boolean LooksLikeOle2(String filePath)
    {
        try
        {
            using var stream = File.OpenRead(filePath);
            var header = new Byte[8];
            var count = stream.Read(header, 0, header.Length);
            return LooksLikeOle2(header.AsSpan(0, count));
        }
        catch
        {
            return false;
        }
    }

    private static Boolean LooksLikeOle2(Byte[] data) => LooksLikeOle2(data.AsSpan());

    private static Boolean LooksLikeOle2(Stream stream)
    {
        if (!stream.CanSeek) return false;
        var position = stream.Position;
        var header = new Byte[8];
        var count = stream.Read(header, 0, header.Length);
        stream.Position = position;
        return LooksLikeOle2(header.AsSpan(0, count));
    }

    private static Boolean LooksLikeOle2(ReadOnlySpan<Byte> data)
        => data.Length >= 8 && data[0] == 0xD0 && data[1] == 0xCF && data[2] == 0x11 && data[3] == 0xE0
            && data[4] == 0xA1 && data[5] == 0xB1 && data[6] == 0x1A && data[7] == 0xE1;

    private static Boolean IsOfficeExtension(String? fileName)
    {
        var ext = Path.GetExtension(fileName)?.ToLowerInvariant();
        return ext is ".xlsx" or ".xlsm" or ".xls" or ".docx" or ".doc" or ".pptx" or ".ppt" or ".pdf" or ".rtf" or ".ods";
    }

    private static Boolean IsSpreadsheetTextExtension(String? ext) => ext is ".csv" or ".tsv";

    private static String BuildSpreadsheetTextPreview(String filePath, String? fileName, Int64 size)
    {
        using var stream = File.OpenRead(filePath);
        return BuildSpreadsheetTextPreview(stream, fileName, size);
    }

    private static String BuildSpreadsheetTextPreview(Stream stream, String? fileName, Int64 size)
    {
        if (stream.CanSeek) stream.Position = 0;
        var buffer = new Byte[(Int32)Math.Min(stream.Length, MaxSpreadsheetTextPreviewBytes)];
        var offset = 0;
        while (offset < buffer.Length)
        {
            var count = stream.Read(buffer, offset, buffer.Length - offset);
            if (count <= 0) break;
            offset += count;
        }

        return BuildSpreadsheetTextPreview(buffer.AsSpan(0, offset).ToArray(), fileName, size);
    }

    private static String BuildSpreadsheetTextPreview(Byte[] data, String? fileName, Int64 size)
    {
        var count = Math.Min(data.Length, MaxSpreadsheetTextPreviewBytes);
        var text = DecodePreviewText(data.AsSpan(0, count));
        if (IsHtml(text)) text = HtmlToText(text);
        if (text.Length > MaxInlineDocumentChars) text = text[..MaxInlineDocumentChars];

        var mb = size > 0 ? size / 1024d / 1024d : 0;
        return $"【附件：{fileName}】\n（文件较大（{mb:F1}MB），仅预览前 {MaxSpreadsheetTextPreviewBytes / 1024}KB、{MaxInlineDocumentChars:N0} 字符。完整表格数据请用 query_table 流式查询。）\n{text}";
    }

    private static String BuildLargeFileNote(String? fileName, Int64 size)
    {
        var mb = size > 0 ? size / 1024d / 1024d : 0;
        return $"【附件：{fileName}】\n（文件较大（{mb:F1}MB），已跳过整本文本转换，避免占用过多内存。请用 office_inspect 查看结构；xlsx/xlsm/xls/csv/tsv 表格数据用 query_table 查询，复杂分析用 run_script mode=analyze；其他格式请说明要查看的工作表、页码或章节。）";
    }

    /// <summary>生成 Excel 的有界预览。只读取每个工作表前若干行，避免整本加载</summary>
    /// <param name="filePath">文件路径</param>
    /// <param name="fileName">原始文件名</param>
    /// <param name="maxRows">每个工作表的最大预览行数</param>
    /// <returns>Markdown 预览；文件缺失或无法读取时返回 null</returns>
    internal static String? BuildExcelPreview(String filePath, String? fileName, Int32 maxRows = MaxExcelPreviewRows)
    {
        if (filePath.IsNullOrEmpty() || !File.Exists(filePath)) return null;

        using var stream = File.OpenRead(filePath);
        return BuildExcelPreview(stream, fileName, maxRows);
    }

    /// <summary>生成 Excel 的有界预览。只读取每个工作表前若干行，避免整本加载</summary>
    /// <param name="data">文件字节内容</param>
    /// <param name="fileName">原始文件名</param>
    /// <param name="maxRows">每个工作表的最大预览行数</param>
    /// <returns>Markdown 预览；内容为空或无法读取时返回 null</returns>
    internal static String? BuildExcelPreview(Byte[] data, String? fileName, Int32 maxRows = MaxExcelPreviewRows)
    {
        if (data == null || data.Length == 0) return null;

        using var stream = new MemoryStream(data, false);
        return BuildExcelPreview(stream, fileName, maxRows);
    }

    private static String? BuildExcelPreview(Stream stream, String? fileName, Int32 maxRows)
    {
        if (maxRows < 1) maxRows = 1;
        if (maxRows > 200) maxRows = 200;

        var size = stream.CanSeek ? stream.Length : 0;
        try
        {
            var ext = Path.GetExtension(fileName)?.ToLowerInvariant();
            if (ext == ".xls")
            {
                using var reader = new BiffReader(stream);
                return BuildWorkbookPreview(reader.SheetNames, sheet => ReadBiffPreviewRows(reader, sheet), fileName, maxRows);
            }

            using (var reader = new ExcelReader(stream, Encoding.UTF8))
            {
                var sheets = reader.Sheets?.ToList() ?? [];
                return BuildWorkbookPreview(sheets, sheet => reader.ReadRows(sheet), fileName, maxRows);
            }
        }
        catch (Exception ex)
        {
            XTrace.WriteLine("[AttachmentContentBuilder] Excel preview failed: {0} {1}", fileName, ex.Message);
            return BuildLargeFileNote(fileName, size);
        }
    }

    private static String? BuildWorkbookPreview(IEnumerable<String> sheetNames, Func<String, IEnumerable<Object?[]>> openRows, String? fileName, Int32 maxRows)
    {
        var sheets = sheetNames.ToList();
        if (sheets.Count == 0) return null;

        var sb = new StringBuilder();
        sb.AppendLine($"【附件：{fileName}】");
        sb.AppendLine($"（为控制上下文与内存，以下最多显示每个工作表前 {maxRows} 行（含表头）。完整数据请用 query_table 查询，结构请用 office_inspect；复杂分析可用 run_script mode=analyze。）");

        var previewSheets = sheets.Take(3).ToList();
        foreach (var sheet in previewSheets)
        {
            sb.AppendLine();
            sb.AppendLine($"## {sheet}");

            var rows = openRows(sheet).Take(maxRows).ToList();
            if (rows.Count == 0)
            {
                sb.AppendLine("（空表）");
                continue;
            }

            var maxCols = rows.Max(e => e.Length);
            while (maxCols > 0 && rows.All(e => e.Length <= maxCols - 1 || IsEmptyCell(e[maxCols - 1])))
                maxCols--;

            if (maxCols == 0)
            {
                sb.AppendLine("（空表）");
                continue;
            }

            for (var r = 0; r < rows.Count; r++)
            {
                sb.Append('|');
                for (var c = 0; c < maxCols; c++)
                {
                    var value = c < rows[r].Length ? Convert.ToString(rows[r][c], CultureInfo.InvariantCulture) : null;
                    sb.Append(' ').Append(EscapeMarkdownCell(value)).Append(" |");
                }
                sb.AppendLine();

                if (r == 0)
                {
                    sb.Append('|');
                    for (var c = 0; c < maxCols; c++) sb.Append(" --- |");
                    sb.AppendLine();
                }
            }
        }

        if (sheets.Count > previewSheets.Count)
            sb.AppendLine($"\n… 还有 {sheets.Count - previewSheets.Count} 个工作表未预览，请用 office_inspect 查看完整列表。");

        return TruncateDocument(sb.ToString());
    }

    private static IEnumerable<Object?[]> ReadBiffPreviewRows(BiffReader reader, String sheetName)
    {
        var formats = new Dictionary<(Int32, Int32), CellFormat>();
        try
        {
            formats = reader.ReadCellFormats(sheetName);
        }
        catch
        {
            // 读取预览时格式缺失不阻塞，日期可能以序列数呈现
        }

        var rowIndex = 0;
        foreach (var row in reader.ReadSheet(sheetName))
        {
            var values = new Object?[row.Length];
            for (var column = 0; column < row.Length; column++)
            {
                var value = row[column];
                if (value is Double serial && formats.TryGetValue((rowIndex, column), out var format)
                    && IsDateFormat(format.NumberFormat) && serial >= -657435d && serial < 2958466d)
                    value = DateTime.FromOADate(serial);
                values[column] = value;
            }
            rowIndex++;
            yield return values;
        }
    }

    private static Boolean IsDateFormat(String? format)
    {
        if (format.IsNullOrWhiteSpace()) return false;

        var sb = new StringBuilder();
        var inQuote = false;
        for (var i = 0; i < format!.Length; i++)
        {
            var ch = format[i];
            if (ch == '"')
            {
                inQuote = !inQuote;
                continue;
            }
            if (inQuote) continue;
            if (ch is '\\' or '_' or '*')
            {
                i++;
                continue;
            }
            if (ch == '[')
            {
                while (i < format.Length && format[i] != ']') i++;
                continue;
            }
            sb.Append(ch);
        }

        var core = sb.ToString().ToLowerInvariant();
        return core.Contains('y') || core.Contains('d') || core.Contains('h') || core.Contains('s') || core.Contains('m');
    }

    private static Boolean IsEmptyCell(Object? value)
        => value == null || value is DBNull || String.IsNullOrWhiteSpace(Convert.ToString(value, CultureInfo.InvariantCulture));

    private static String EscapeMarkdownCell(String? value)
        => (value ?? String.Empty).Replace("\r", " ").Replace("\n", " ").Replace("|", "\\|").Trim();

    /// <summary>文档提取主流程：内容嗅探 → Office 解析 → 纯文本兜底</summary>
    /// <param name="open">打开内容流的委托，可重复调用</param>
    /// <param name="fileName">原始文件名，仅用于日志</param>
    /// <returns>Markdown 文本；全部通道失败时返回 null</returns>
    private static String? ExtractMarkdown(Func<Stream> open, String? fileName)
    {
        String? format = null;
        try
        {
            using var stream = open();
            format = OfficeFactory.Detect(stream);
        }
        catch (Exception ex)
        {
            XTrace.WriteLine("[AttachmentContentBuilder] attachment content sniffing failed: {0} {1}", fileName, ex.Message);
        }

        Exception? lastError = null;

        // 内容嗅探失败时退回扩展名，避免因嗅探异常直接判定附件不可用
        if (format.IsNullOrEmpty() && !fileName.IsNullOrEmpty())
        {
            var ext = Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant();
            if (ext.Length > 0) format = ext;
        }

        // 文本类内容（含 HTML/CSV 伪装的表格文件）走文本通道，可处理 BOM/GBK 编码与 HTML 标签
        var isText = format.IsNullOrEmpty() || _textFormats.Contains(format!, StringComparer.OrdinalIgnoreCase);
        if (!isText)
        {
            try
            {
                using var stream = open();
                var text = OfficeFactory.ReadMarkdown(stream, $".{format}");
                if (!text.IsNullOrEmpty()) return TruncateDocument(text);
            }
            catch (Exception ex) { lastError = ex; }
        }

        var plain = TryReadAsText(open);
        if (!plain.IsNullOrEmpty()) return TruncateDocument(plain);

        if (lastError != null)
            XTrace.WriteLine("[AttachmentContentBuilder] attachment parse failed: {0} {1}", fileName, lastError.Message);

        return null;
    }

    /// <summary>按文本读取内容。支持 BOM/UTF-8/GB18030 编码识别，HTML 表格转纯文本；二进制内容返回 null</summary>
    /// <param name="open">打开内容流的委托</param>
    /// <returns>文本内容；二进制或读取失败时返回 null</returns>
    private static String? TryReadAsText(Func<Stream> open)
    {
        try
        {
            using var stream = open();
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            var data = ms.ToArray();
            if (data.Length == 0) return null;

            // 含 0 字节视为二进制，避免把 Office/PDF 的乱码注入上下文
            var probe = Math.Min(data.Length, 512);
            for (var i = 0; i < probe; i++)
                if (data[i] == 0) return null;

            var text = DecodeText(data);
            if (text.IsNullOrEmpty()) return null;

            return IsHtml(text) ? HtmlToText(text) : text;
        }
        catch (Exception ex)
        {
            XTrace.WriteException(ex);
            return null;
        }
    }

    /// <summary>按 BOM、UTF-8 严格校验、GB18030 的顺序解码文本。中文系统导出的 CSV 多为 GBK</summary>
    /// <param name="data">文件字节内容</param>
    /// <returns>解码后的文本</returns>
    private static String DecodeText(Byte[] data)
    {
        if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF)
            return Encoding.UTF8.GetString(data, 3, data.Length - 3);
        if (data.Length >= 2 && data[0] == 0xFF && data[1] == 0xFE)
            return Encoding.Unicode.GetString(data, 2, data.Length - 2);
        if (data.Length >= 2 && data[0] == 0xFE && data[1] == 0xFF)
            return Encoding.BigEndianUnicode.GetString(data, 2, data.Length - 2);

        try
        {
            return new UTF8Encoding(false, true).GetString(data);
        }
        catch (DecoderFallbackException) { }

        try { return Encoding.GetEncoding("GB18030").GetString(data); }
        catch { return Encoding.UTF8.GetString(data); }
    }

    /// <summary>解码字节预览。若截断点落在 UTF-8 多字节字符中间，最多回退 3 个字节后再严格校验，避免误判成 GB18030 乱码</summary>
    private static String DecodePreviewText(ReadOnlySpan<Byte> data)
    {
        if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF) return DecodeText(data.ToArray());
        if (data.Length >= 2 && (data[0] == 0xFF && data[1] == 0xFE || data[0] == 0xFE && data[1] == 0xFF)) return DecodeText(data.ToArray());

        var maxTrim = Math.Min(3, data.Length);
        for (var trim = 0; trim <= maxTrim; trim++)
        {
            try
            {
                return new UTF8Encoding(false, true).GetString(data[..(data.Length - trim)]);
            }
            catch (DecoderFallbackException) { }
        }
        return DecodeText(data.ToArray());
    }

    /// <summary>判断文本是否为 HTML 文档或 HTML 表格片段</summary>
    /// <param name="text">待判断文本</param>
    /// <returns>是 HTML 时返回 true</returns>
    private static Boolean IsHtml(String text)
    {
        var head = text.Length > 2048 ? text[..2048] : text;
        return head.IndexOf("<html", StringComparison.OrdinalIgnoreCase) >= 0
            || head.IndexOf("<table", StringComparison.OrdinalIgnoreCase) >= 0
            || head.IndexOf("<!doctype html", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>HTML 转纯文本。表格单元格以 " | " 分隔，行以换行分隔，去掉脚本样式与标签</summary>
    /// <param name="html">HTML 文本</param>
    /// <returns>纯文本</returns>
    private static String HtmlToText(String html)
    {
        var text = _htmlScriptRegex.Replace(html, String.Empty);
        text = _htmlCellRegex.Replace(text, " | ");
        text = _htmlBlockRegex.Replace(text, "\n");
        text = _htmlTagRegex.Replace(text, String.Empty);
        text = WebUtility.HtmlDecode(text);
        text = _blankLineRegex.Replace(text, "\n");

        while (text.Contains("\n\n\n"))
            text = text.Replace("\n\n\n", "\n\n");

        return text.Trim();
    }

    /// <summary>截断超长文档，保留前 <see cref="MaxDocumentChars"/> 个字符并注明已截断</summary>
    /// <param name="text">提取出的全文</param>
    /// <returns>截断后的文本</returns>
    private static String TruncateDocument(String text) => text.Length <= MaxDocumentChars
        ? text
        : text[..MaxDocumentChars] + $"\n\n（内容过长，已截断，仅保留前 {MaxDocumentChars} 个字符）";

    /// <summary>构建附件无法读取的上下文提示。显式告知模型附件存在但不可用，避免模型凭空编造内容</summary>
    /// <param name="fileName">附件文件名</param>
    /// <param name="reason">失败原因</param>
    /// <returns>注入消息的提示文本</returns>
    private static String BuildUnreadableNote(String? fileName, String reason)
        => $"【附件：{fileName}】\n（该附件未能读取：{reason}。请如实告知用户附件无法识别，并建议重新上传或改用其它格式。）";

    /// <summary>构建附件文本注入片段。短文档全量注入；超长文档只注入开头，并给出虚拟路径引导
    /// 模型改用 read_file 分页读取或 grep_search 定位，避免把几万行表格硬塞进上下文</summary>
    /// <param name="fileName">附件文件名</param>
    /// <param name="text">提取出的全文</param>
    /// <param name="pathPrefix">附件虚拟路径前缀；为空表示宿主不提供文件访问</param>
    /// <returns>注入消息的文本片段</returns>
    private static String BuildDocumentPart(String? fileName, String text, String? pathPrefix)
    {
        if (text.Length <= MaxInlineDocumentChars || pathPrefix.IsNullOrEmpty())
            return $"【附件：{fileName}】\n{text}";

        var path = pathPrefix + fileName;
        var sb = new StringBuilder();
        sb.AppendLine($"【附件：{fileName}】");
        sb.AppendLine($"（该文档共 {text.Length:N0} 字符，此处只给出开头 {MaxInlineDocumentChars:N0} 字符。虚拟路径：{path}）");
        sb.AppendLine($"（需要其它内容时：用 read_file 读取 {path} 并指定 startLine/endLine 分页获取，或用 grep_search 搜索关键词定位行号。）");
        sb.AppendLine();
        sb.Append(text[..MaxInlineDocumentChars]);

        return sb.ToString();
    }

    /// <summary>读取附件的文本内容（Markdown/纯文本）。首次解析后缓存到临时目录，后续读取直接命中；
    /// 缓存按天清理（保留 <see cref="CacheRetentionDays"/> 天），丢失可随时重建</summary>
    /// <param name="att">附件实体</param>
    /// <returns>文本内容；文件缺失或无法解析时返回 null</returns>
    public static String? GetDocumentText(Attachment att)
    {
        if (att == null) return null;

        var usePreview = ShouldUsePreview(att.FileName, att.Size);
        var cacheFile = usePreview ? GetPreviewCachePath(att) : GetCachePath(att);
        try
        {
            if (File.Exists(cacheFile)) return File.ReadAllText(cacheFile, Encoding.UTF8);
        }
        catch (Exception ex) { XTrace.WriteException(ex); }

        String? text;
        if (att.IsLocalStorage())
        {
            text = ExtractDocumentText(att.GetFilePath()!, att.FileName, att.Size);
        }
        else
        {
            using var stream = OpenAttachment(att);
            text = stream == null ? null : ExtractDocumentText(stream, att.FileName, att.Size);
        }

        // 云存储附件下载失败时不写缓存，避免把空内容固化下来
        if (!text.IsNullOrEmpty() && cacheFile != null)
        {
            try
            {
                Directory.CreateDirectory(_cacheDir);
                File.WriteAllText(cacheFile, text, new UTF8Encoding(false));
                EnsureCacheCleanup();
            }
            catch (Exception ex) { XTrace.WriteException(ex); }
        }

        return text;
    }

    /// <summary>获取附件文本缓存文件路径</summary>
    /// <param name="att">附件实体</param>
    /// <returns>缓存文件完整路径（按附件编号+大小隔离）</returns>
    public static String GetCachePath(Attachment att) => Path.Combine(_cacheDir, $"{att.Id}.{att.Size}.md");

    /// <summary>获取大文件有界预览的缓存文件路径。与完整文本缓存分开，避免旧的整本缓存绕过预览策略</summary>
    /// <param name="att">附件实体</param>
    /// <returns>缓存文件完整路径（按附件编号+大小隔离）</returns>
    public static String GetPreviewCachePath(Attachment att) => Path.Combine(_cacheDir, $"{att.Id}.{att.Size}.preview.md");

    /// <summary>每日例行清理：删除过期缓存，并在总量超限时按写入时间从旧到新淘汰。
    /// 仅在成功写入缓存后触发，进程内每天最多一次</summary>
    private static void EnsureCacheCleanup()
    {
        var today = DateTime.Today;
        if (_lastCleanup >= today) return;

        lock (_cleanupLock)
        {
            if (_lastCleanup >= today) return;
            _lastCleanup = today;

            try
            {
                if (!Directory.Exists(_cacheDir)) return;

                var expired = DateTime.Now.AddDays(-CacheRetentionDays);
                var count = 0;
                foreach (var file in Directory.GetFiles(_cacheDir, "*.md"))
                {
                    try
                    {
                        if (File.GetLastWriteTime(file) >= expired) continue;

                        File.Delete(file);
                        count++;
                    }
                    catch { }
                }

                // 容量上限：仍超限时淘汰最久未写入的缓存
                var files = Directory.GetFiles(_cacheDir, "*.md")
                    .Select(e => new FileInfo(e))
                    .OrderBy(e => e.LastWriteTime)
                    .ToList();
                var total = files.Sum(e => e.Length);
                foreach (var file in files)
                {
                    if (total <= CacheMaxBytes) break;

                    try
                    {
                        total -= file.Length;
                        file.Delete();
                        count++;
                    }
                    catch { }
                }

                if (count > 0) XTrace.WriteLine("[AttachmentContentBuilder] cleared {0} attachment text cache entries", count);
            }
            catch (Exception ex) { XTrace.WriteException(ex); }
        }
    }

    /// <summary>打开附件内容流。本地存储直接读磁盘，云存储流式下载到临时文件并返回可定位的只读流；调用方负责释放</summary>
    /// <param name="att">附件实体</param>
    /// <returns>内容流；文件缺失或存储不可访问时返回 null</returns>
    public static Stream? OpenAttachment(Attachment att)
    {
        if (att == null) return null;

        String? tempPath = null;
        try
        {
            if (att.IsLocalStorage())
            {
                var filePath = att.GetFilePath();
                return filePath.IsNullOrEmpty() || !File.Exists(filePath) ? null : File.OpenRead(filePath!);
            }

            var url = att.GetUrl();
            if (url.IsNullOrEmpty()) return null;

            var dir = Path.Combine(Path.GetTempPath(), "StarChat", "AttachmentStreams");
            Directory.CreateDirectory(dir);
            tempPath = Path.Combine(dir, Guid.NewGuid().ToString("N") + (Path.GetExtension(att.FileName) ?? ".bin"));
            using (var request = new HttpRequestMessage(HttpMethod.Get, url))
            using (var response = _httpClient.Send(request, HttpCompletionOption.ResponseHeadersRead))
            {
                if (!response.IsSuccessStatusCode) return null;
                using var source = response.Content.ReadAsStream();
                using var target = File.Create(tempPath);
                source.CopyTo(target);
            }

            var stream = new FileStream(tempPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 81920, FileOptions.DeleteOnClose);
            tempPath = null;
            return stream;
        }
        catch (Exception ex)
        {
            XTrace.WriteException(ex);
            return null;
        }
        finally
        {
            if (tempPath != null)
            {
                try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
            }
        }
    }

    /// <summary>读取附件文件字节。本地存储直接读磁盘，云存储（OSS/COS/七牛/EasyIO）按 <see cref="Attachment.GetUrl"/> 下载</summary>
    /// <param name="att">附件实体</param>
    /// <returns>文件字节；文件缺失或存储不可访问时返回 null</returns>
    public static Byte[]? ReadAttachmentBytes(Attachment att)
    {
        if (att == null) return null;

        try
        {
            if (att.IsLocalStorage())
            {
                var filePath = att.GetFilePath();
                return filePath.IsNullOrEmpty() || !File.Exists(filePath) ? null : File.ReadAllBytes(filePath!);
            }

            var url = att.GetUrl();
            if (url.IsNullOrEmpty()) return null;

            using var response = _httpClient.Send(new HttpRequestMessage(HttpMethod.Get, url), HttpCompletionOption.ResponseHeadersRead);
            if (!response.IsSuccessStatusCode) return null;

            using var stream = response.Content.ReadAsStream();
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            return ms.ToArray();
        }
        catch (Exception ex)
        {
            XTrace.WriteException(ex);
            return null;
        }
    }

    /// <summary>读取附件文件字节的异步版本，供异步链路（媒体生成等）使用</summary>
    /// <param name="att">附件实体</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>文件字节；文件缺失或存储不可访问时返回 null</returns>
    public static async Task<Byte[]?> ReadAttachmentBytesAsync(Attachment att, CancellationToken cancellationToken = default)
    {
        if (att == null) return null;

        try
        {
            if (att.IsLocalStorage())
            {
                var filePath = att.GetFilePath();
                return filePath.IsNullOrEmpty() || !File.Exists(filePath) ? null : await File.ReadAllBytesAsync(filePath!, cancellationToken).ConfigureAwait(false);
            }

            var url = att.GetUrl();
            if (url.IsNullOrEmpty()) return null;

            using var response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;

            return await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            XTrace.WriteException(ex);
            return null;
        }
    }

    /// <summary>从文本中提取内联图片 URL，下载后保存为附件。同时满足含关键词、URL 可匹配、能下载、ContentType 为 image/* 四个条件才生效</summary>
    /// <param name="text">用户消息文本</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成功下载并保存的 ImageContent 列表；条件不满足时返回 null</returns>
    public static async Task<List<ImageContent>?> ExtractAndSaveInlineImagesAsync(String? text, CancellationToken cancellationToken)
    {
        if (text.IsNullOrEmpty()) return null;

        // 检查是否含图片关键词
        var hasKeyword = false;
        foreach (var kw in _imageKeywords)
        {
            if (text.Contains(kw))
            {
                hasKeyword = true;
                break;
            }
        }
        if (!hasKeyword) return null;

        var matches = _urlRegex.Matches(text);
        if (matches.Count == 0) return null;

        List<ImageContent>? result = null;
        foreach (Match match in matches)
        {
            var url = match.Value.TrimEnd('.', ',', '!', '?', ')', ']', ';');
            Uri uri;
            try { uri = new Uri(url); }
            catch { continue; }

            // SSRF 防护：阻止访问内网 / 回环地址
            if (ToolHelper.IsSsrfRisk(uri.Host)) continue;

            Byte[]? bytes = null;
            String? mediaType = null;
            try
            {
                using var response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                if (!response.IsSuccessStatusCode) continue;

                mediaType = response.Content.Headers.ContentType?.MediaType;
                if (mediaType.IsNullOrEmpty() || !mediaType.StartsWithIgnoreCase("image/")) continue;

                bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            }
            catch (Exception ex) { XTrace.WriteException(ex); continue; }

            if (bytes == null || bytes.Length == 0) continue;

            // 从 URL 路径取文件名；无扩展时根据内容类型推断
            var fileName = Path.GetFileName(uri.LocalPath);
            if (fileName.IsNullOrEmpty() || !Path.HasExtension(fileName))
            {
                var ext = mediaType switch
                {
                    "image/jpeg" => ".jpg",
                    "image/png" => ".png",
                    "image/gif" => ".gif",
                    "image/webp" => ".webp",
                    _ => ".bin",
                };
                fileName = $"inline_{DateTime.Now:yyyyMMddHHmmssfff}{ext}";
            }

            // 保存为附件记录，同用户上传
            try
            {
                var att = new Attachment
                {
                    Category = "ChatAI",
                    ContentType = mediaType,
                    Size = bytes.Length,
                    Enable = true,
                    UploadTime = DateTime.Now,
                };
                using var ms = new MemoryStream(bytes);
                var saved = await att.SaveFile(ms, null, fileName);
                if (!saved) continue;
            }
            catch (Exception ex) { XTrace.WriteException(ex); continue; }

            result ??= [];
            result.Add(new ImageContent { Data = bytes, MediaType = mediaType });
        }

        return result;
    }
}
