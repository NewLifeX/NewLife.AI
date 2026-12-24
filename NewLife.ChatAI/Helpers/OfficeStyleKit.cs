using NewLife.ChatAI.Models;
using NewLife.Collections;
using NewLife.Log;
using NewLife.Office.Excel;
using System.IO.Compression;
using System.Text.RegularExpressions;

namespace NewLife.ChatAI.Helpers;

/// <summary>办公文档样式工具。把 <see cref="OfficePalette"/> 转换为 Word 样式表 / Excel 单元格样式 / 颜色决策</summary>
/// <remarks>
/// 设计原则：Word/Excel 保持白纸底 + 品牌色点缀（打印友好），颜色统一走调色板的 Paper* 适配属性；
/// AI 显式传入的样式参数始终优先于本套默认样式，本套样式只负责兜底。
/// </remarks>
public static class OfficeStyleKit
{
    #region Word
    /// <summary>生成 Word 品牌样式表 XML（word/styles.xml）</summary>
    /// <param name="palette">办公文档调色板</param>
    /// <returns>完整 styles.xml 字符串，注入 WordWriter.StylesXml</returns>
    /// <remarks>
    /// 包含 docDefaults（字体/字号/行距/段后/正文色）、Normal、Heading1~6（品牌配色与间距阶梯）、
    /// TableGrid（纸面边框色）。必须自带全部被引用 styleId，否则段落样式引用会断裂。
    /// </remarks>
    public static String BuildWordStylesXml(OfficePalette palette)
    {
        if (palette == null) throw new ArgumentNullException(nameof(palette));

        const String W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        var sb = Pool.StringBuilder.Get();
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
        sb.Append($"<w:styles xmlns:w=\"{W}\">");
        // 默认排版：西文与中文字体分离，五号字（10.5pt），1.45 倍行距，段后 7pt，正文用纸面适配色
        sb.Append("<w:docDefaults><w:rPrDefault><w:rPr>");
        var latin = EscapeXml(palette.LatinFont);
        var chinese = EscapeXml(palette.ChineseFont);
        sb.Append($"<w:rFonts w:ascii=\"{latin}\" w:hAnsi=\"{latin}\" w:eastAsia=\"{chinese}\"/>");
        sb.Append("<w:sz w:val=\"21\"/>");
        sb.Append($"<w:color w:val=\"{palette.PaperForeground}\"/>");
        sb.Append("</w:rPr></w:rPrDefault><w:pPrDefault><w:pPr>");
        sb.Append("<w:spacing w:line=\"348\" w:lineRule=\"auto\" w:after=\"140\"/>");
        sb.Append("</w:pPr></w:pPrDefault></w:docDefaults>");
        sb.Append("<w:style w:type=\"paragraph\" w:default=\"1\" w:styleId=\"Normal\"><w:name w:val=\"Normal\"/><w:qFormat/></w:style>");
        // 标题阶梯：H1/H2 用墨色压住版面，H3 用品牌主色；H1 底部分隔线、H2 左侧品牌竖线，形成统一章节识别
        var colors = new[] { palette.Ink, palette.Ink, palette.Primary, palette.PaperForeground, palette.PaperForeground, palette.PaperMutedForeground };
        var sizes = new[] { 36, 28, 24, 22, 21, 21 };
        var befores = new[] { 360, 300, 260, 220, 180, 160 };
        var afters = new[] { 140, 100, 80, 60, 60, 60 };
        for (var i = 1; i <= 6; i++)
        {
            var border = i == 1
                ? $"<w:pBdr><w:bottom w:val=\"single\" w:sz=\"8\" w:space=\"6\" w:color=\"{palette.Primary}\"/></w:pBdr>"
                : i == 2
                    ? $"<w:pBdr><w:left w:val=\"single\" w:sz=\"20\" w:space=\"8\" w:color=\"{palette.Primary}\"/></w:pBdr>"
                    : String.Empty;
            sb.Append($"<w:style w:type=\"paragraph\" w:styleId=\"Heading{i}\"><w:name w:val=\"heading {i}\"/><w:basedOn w:val=\"Normal\"/><w:pPr><w:keepNext/>{border}<w:spacing w:before=\"{befores[i - 1]}\" w:after=\"{afters[i - 1]}\"/><w:outlineLvl w:val=\"{i - 1}\"/></w:pPr><w:rPr><w:rFonts w:ascii=\"{latin}\" w:hAnsi=\"{latin}\" w:eastAsia=\"{chinese}\"/><w:b/><w:color w:val=\"{colors[i - 1]}\"/><w:sz w:val=\"{sizes[i - 1]}\"/></w:rPr></w:style>");
        }
        sb.Append("<w:style w:type=\"table\" w:styleId=\"TableGrid\"><w:name w:val=\"Table Grid\"/>");
        sb.Append("<w:tblPr><w:tblBorders>");
        foreach (var edge in new[] { "top", "left", "bottom", "right", "insideH", "insideV" })
        {
            sb.Append($"<w:{edge} w:val=\"single\" w:sz=\"4\" w:space=\"0\" w:color=\"{palette.PaperBorder}\"/>");
        }
        sb.Append("</w:tblBorders></w:tblPr></w:style>");
        sb.Append("</w:styles>");
        return sb.Return(true);
    }

    /// <summary>创建 Word 表格品牌样式（表头品牌底色 + 反色文字 + 浅色边框 + 斑马纹）</summary>
    /// <param name="palette">办公文档调色板</param>
    /// <returns>Word 表格样式</returns>
    public static NewLife.Office.Word.TableStyle CreateWordTableStyle(OfficePalette palette) => new()
    {
        BorderColor = palette.Hairline,
        BorderSize = 4,
        HeaderBgColor = palette.Ink,
        HeaderFontColor = "FFFFFF",
        HeaderBold = true,
        StripeColor = palette.RowStripe,
    };
    #endregion

    #region Excel
    /// <summary>创建 Excel 表头单元格样式（品牌底 + 反色文字 + 居中）</summary>
    /// <param name="palette">办公文档调色板</param>
    /// <returns>表头单元格样式</returns>
    public static CellFormat CreateExcelHeaderFormat(OfficePalette palette) => new()
    {
        Bold = true,
        FontName = palette.ChineseFont,
        FontSize = 10.5,
        FontColor = palette.Ink,
        BackgroundColor = palette.SurfaceTint,
        HAlign = HorizontalAlignment.Center,
        VAlign = VerticalAlignment.Center,
        Border = BorderStyle.None,
        BorderColor = palette.PaperBorder,
        BottomBorder = BorderStyle.Medium,
        BottomBorderColor = palette.Primary,
    };

    /// <summary>创建 Excel 标题行样式（墨色底 + 白色大字左对齐，用于跨列合并的报表标题带）</summary>
    /// <param name="palette">办公文档调色板</param>
    /// <returns>标题行样式</returns>
    public static CellFormat CreateExcelTitleFormat(OfficePalette palette) => new()
    {
        Bold = true,
        FontName = palette.ChineseFont,
        FontSize = 16,
        FontColor = "FFFFFF",
        BackgroundColor = palette.Ink,
        HAlign = HorizontalAlignment.Left,
        VAlign = VerticalAlignment.Center,
        Indent = 1,
        Border = BorderStyle.None,
    };

    /// <summary>创建 Excel 数据单元格样式（垂直居中 + 仅底部发丝线；stripe=true 时叠加极淡品牌行纹）</summary>
    /// <param name="palette">办公文档调色板</param>
    /// <param name="stripe">是否斑马纹行</param>
    /// <param name="numberFormat">数字格式（可选）</param>
    /// <param name="wrap">是否自动换行（长文本行交给 Excel 自适应行高）</param>
    /// <param name="align">水平对齐（可选；空表示 General）</param>
    /// <returns>数据单元格样式</returns>
    public static CellFormat CreateExcelDataFormat(OfficePalette palette, Boolean stripe = false, String? numberFormat = null, Boolean wrap = false, HorizontalAlignment? align = null)
    {
        var fmt = new CellFormat
        {
            FontName = palette.ChineseFont,
            FontSize = 10.5,
            FontColor = palette.PaperForeground,
            VAlign = VerticalAlignment.Center,
            WrapText = wrap,
            Border = BorderStyle.None,
            BottomBorder = BorderStyle.Thin,
            BottomBorderColor = palette.Hairline,
            HAlign = align ?? HorizontalAlignment.General,
            NumberFormat = numberFormat,
        };
        if (stripe) fmt.BackgroundColor = palette.RowStripe;
        return fmt;
    }

    /// <summary>创建 Excel 汇总行样式（浅品牌底 + 墨色粗体 + 顶部品牌细线）</summary>
    /// <param name="palette">办公文档调色板</param>
    /// <returns>汇总行样式</returns>
    public static CellFormat CreateExcelSummaryFormat(OfficePalette palette) => new()
    {
        Bold = true,
        FontName = palette.ChineseFont,
        FontSize = 10.5,
        FontColor = palette.Ink,
        BackgroundColor = palette.SurfaceTint,
        VAlign = VerticalAlignment.Center,
        Border = BorderStyle.None,
        TopBorder = BorderStyle.Thin,
        TopBorderColor = palette.Primary,
        BottomBorder = BorderStyle.Thin,
        BottomBorderColor = palette.Hairline,
    };

    /// <summary>按涨跌语义返回文字颜色（up=正向、down=负向，其余次要文字色）</summary>
    /// <param name="palette">办公文档调色板</param>
    /// <param name="trend">趋势：up/down/flat 或 null</param>
    /// <returns>颜色值（无 # 前缀）</returns>
    public static String GetTrendColor(OfficePalette palette, String? trend) => trend?.Trim().ToLowerInvariant() switch
    {
        "up" or "positive" or "increase" or "▲" or "+" => palette.Positive,
        "down" or "negative" or "decrease" or "▼" or "-" => palette.Negative,
        _ => palette.PaperMutedForeground,
    };

    /// <summary>把 ExcelWriter 默认的 Office 图表旧色（4F81BD/C0504D/...）替换为主题系列色，返回新的 xlsx 字节</summary>
    /// <param name="xlsxBytes">ExcelWriter.Save 生成的 xlsx 字节</param>
    /// <param name="palette">办公文档调色板</param>
    /// <returns>图表颜色已品牌化的 xlsx 字节</returns>
    public static Byte[] RecolorExcelCharts(Byte[] xlsxBytes, OfficePalette palette)
    {
        if (xlsxBytes == null || xlsxBytes.Length == 0 || palette == null) return xlsxBytes ?? [];
        var oldColors = new[] { "4F81BD", "C0504D", "9BBB59", "8064A2", "4BACC6", "F79646" };
        var newColors = palette.SeriesColors;
        if (newColors == null || newColors.Length == 0) return xlsxBytes;
        var replacement = new Dictionary<String, String>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < oldColors.Length; i++)
            replacement[oldColors[i]] = NormalizeColor(newColors[i % newColors.Length], oldColors[i]);
        var pattern = String.Join("|", oldColors);

        using var source = new MemoryStream(xlsxBytes, writable: false);
        using var copy = new MemoryStream();
        source.CopyTo(copy);
        copy.Position = 0;
        using (var zip = new ZipArchive(copy, ZipArchiveMode.Update, leaveOpen: true))
        {
            foreach (var entry in zip.Entries.Where(e => e.FullName.StartsWith("xl/charts/chart", StringComparison.OrdinalIgnoreCase) && e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)).ToArray())
            {
                String xml;
                using (var reader = new StreamReader(entry.Open()))
                    xml = reader.ReadToEnd();
                var updated = Regex.Replace(xml, pattern, m => replacement.TryGetValue(m.Value, out var value) ? value : m.Value, RegexOptions.IgnoreCase);
                if (updated == xml) continue;
                using var target = entry.Open();
                target.SetLength(0);
                using var writer = new StreamWriter(target);
                writer.Write(updated);
            }
        }
        return copy.ToArray();
    }

    /// <summary>估算列宽（字符数）。综合表头与数据行的最大显示宽度，中文/全角按 2 字符计，限制在 8~60</summary>
    /// <param name="headers">表头数组</param>
    /// <param name="rows">数据行（可空）</param>
    /// <returns>与列数等长的列宽数组</returns>
    public static Int32[] EstimateColumnWidths(String[] headers, String[][]? rows)
    {
        var n = headers.Length;
        var widths = new Double[n];
        for (var i = 0; i < n; i++)
            widths[i] = DisplayWidth(headers[i]);
        if (rows != null)
        {
            foreach (var row in rows)
            {
                if (row == null) continue;
                for (var i = 0; i < n && i < row.Length; i++)
                {
                    var w = DisplayWidth(row[i]);
                    if (w > widths[i]) widths[i] = w;
                }
            }
        }
        var result = new Int32[n];
        for (var i = 0; i < n; i++)
        {
            var w = (Int32)(widths[i] + 3);   // 单元格内边距
            result[i] = w < 8 ? 8 : w > 60 ? 60 : w;
        }
        return result;
    }

    /// <summary>按字符宽度估算字符串显示宽度（中文/全角按 2 计）</summary>
    public static Double DisplayWidth(String? text)
    {
        if (text.IsNullOrEmpty()) return 0;
        var w = 0d;
        foreach (var ch in text!)
            w += ch > 0x7F ? 2 : 1;
        return w;
    }
    #endregion

    #region PPT
    /// <summary>把含换行的文本填充为多段落（DrawingML 不识别 \n，须拆为 &lt;a:p&gt;；统一 130% 行距与段前 6pt，可加项目符号）</summary>
    /// <param name="textBox">目标文本框（段落写入其 Paragraphs）</param>
    /// <param name="content">原始文本（以 \n 分行）</param>
    /// <param name="fontSize">字号（磅）</param>
    /// <param name="bold">是否加粗</param>
    /// <param name="fontColor">文字颜色（可空，空表示继承）</param>
    /// <param name="bulletChar">项目符号字符（可空表示不加符号）</param>
    public static void FillParagraphs(NewLife.Office.Ppt.TextBox textBox, String content, Int32 fontSize, Boolean bold, String? fontColor, String? bulletChar = null)
    {
        if (textBox == null || content.IsNullOrEmpty()) return;

        var lines = content.Split('\n')
            .Select(l => l.TrimEnd('\r').Trim())
            .Where(l => l.Length > 0)
            .ToArray();
        if (lines.Length == 0) return;

        textBox.Text = String.Empty;
        textBox.Paragraphs.Clear();
        for (var i = 0; i < lines.Length; i++)
        {
            var para = new NewLife.Office.Ppt.Paragraph
            {
                LineSpacingPct = 130000,
                SpaceBeforePt = i > 0 ? 6 : 0,
            };
            if (!bulletChar.IsNullOrEmpty()) para.BulletChar = bulletChar;
            para.Runs.Add(new NewLife.Office.Ppt.Run
            {
                Text = lines[i],
                FontSize = fontSize,
                Bold = bold,
                FontColor = fontColor,
            });
            textBox.Paragraphs.Add(para);
        }
    }
    #endregion

    #region 颜色工具
    /// <summary>标准化颜色值为 6 位大写十六进制（去掉 # 前缀）；无效时返回 fallback</summary>
    /// <param name="hex">颜色值（可带 # 前缀）</param>
    /// <param name="fallback">无效时的回退值</param>
    /// <returns>6 位大写十六进制颜色</returns>
    public static String NormalizeColor(String? hex, String fallback) => TryNormalizeColor(hex) ?? fallback;

    /// <summary>尝试标准化颜色值；无法识别时返回 null</summary>
    /// <param name="hex">颜色值（可带 # 前缀）</param>
    /// <returns>6 位大写十六进制颜色或 null</returns>
    public static String? TryNormalizeColor(String? hex)
    {
        if (hex.IsNullOrEmpty()) return null;
        var s = hex!.Trim().TrimStart('#').Trim();
        if (s.Length != 6) return null;
        foreach (var ch in s)
        {
            if (!Uri.IsHexDigit(ch)) return null;
        }
        return s.ToUpperInvariant();
    }

    /// <summary>计算颜色亮度（0~255，ITU-R BT.601 加权）；无效颜色返回中值 128</summary>
    /// <param name="hex">颜色值</param>
    /// <returns>亮度值</returns>
    public static Int32 Luma(String? hex)
    {
        var s = TryNormalizeColor(hex);
        if (s == null) return 128;
        var r = Convert.ToInt32(s[..2], 16);
        var g = Convert.ToInt32(s[2..4], 16);
        var b = Convert.ToInt32(s[4..6], 16);
        return (r * 299 + g * 587 + b * 114) / 1000;
    }

    /// <summary>判断颜色是否为深色（亮度低于阈值）</summary>
    /// <param name="hex">颜色值</param>
    /// <param name="threshold">亮度阈值（默认 128）</param>
    /// <returns>是否深色</returns>
    public static Boolean IsDarkColor(String? hex, Int32 threshold = 128) => Luma(hex) < threshold;

    /// <summary>颜色加深：保留 keep 比例的原色与黑色混合（keep=0.5 得到约半亮度的深色带）</summary>
    /// <param name="color">原色（可带 # 前缀）</param>
    /// <param name="keep">原色保留比例（0~1）</param>
    /// <returns>加深后的颜色</returns>
    public static String Shade(String color, Double keep) => BlendColor(color, "000000", keep);

    /// <summary>颜色变淡：保留 keep 比例的原色与白色混合（keep=0.08 得到接近纸面的淡染底）</summary>
    /// <param name="color">原色（可带 # 前缀）</param>
    /// <param name="keep">原色保留比例（0~1）</param>
    /// <returns>变淡后的颜色</returns>
    public static String Tint(String color, Double keep) => BlendColor(color, "FFFFFF", keep);

    /// <summary>颜色混合：结果 = 原色 × keep + 目标色 × (1 - keep)，逐通道四舍五入</summary>
    /// <param name="color">原色（可带 # 前缀）</param>
    /// <param name="other">目标色（可带 # 前缀）</param>
    /// <param name="keep">原色保留比例（0~1）</param>
    /// <returns>混合后的 6 位大写十六进制颜色</returns>
    public static String BlendColor(String color, String other, Double keep)
    {
        var c1 = TryNormalizeColor(color) ?? "000000";
        var c2 = TryNormalizeColor(other) ?? "FFFFFF";
        if (keep < 0) keep = 0;
        if (keep > 1) keep = 1;

        var r = (Int32)(Convert.ToInt32(c1[..2], 16) * keep + Convert.ToInt32(c2[..2], 16) * (1 - keep) + 0.5);
        var g = (Int32)(Convert.ToInt32(c1[2..4], 16) * keep + Convert.ToInt32(c2[2..4], 16) * (1 - keep) + 0.5);
        var b = (Int32)(Convert.ToInt32(c1[4..6], 16) * keep + Convert.ToInt32(c2[4..6], 16) * (1 - keep) + 0.5);
        return $"{r:X2}{g:X2}{b:X2}";
    }

    /// <summary>获取提示框（callout）的背景色与左边框色（语义柔和色板）</summary>
    /// <param name="variant">变体：info/success/warning/danger</param>
    /// <returns>（背景色, 边框色）</returns>
    public static (String Background, String Border) GetCalloutColors(String? variant) => (variant?.ToLowerInvariant()) switch
    {
        "success" => ("F0FDF4", "22C55E"),
        "warning" => ("FFFBEB", "F59E0B"),
        "danger" => ("FEF2F2", "EF4444"),
        _ => ("EFF6FF", "3B82F6"),
    };

    /// <summary>XML 属性与文本转义（字体名等可能来自管理端配置，防止破坏样式表结构）</summary>
    /// <param name="value">原始文本</param>
    /// <returns>转义后的文本</returns>
    private static String EscapeXml(String value) => value
        .Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
    #endregion

    #region 主题解析
    /// <summary>解析生效主题：显式传参优先，其次会话卡片风格（StarChat），最后返回 null 由调用方走品牌默认</summary>
    /// <param name="theme">AI 显式传入的主题 Key</param>
    /// <param name="conversationId">会话编号（字符串形式，可空）</param>
    /// <returns>生效主题 Key 或 null</returns>
    public static String? ResolveTheme(String? theme, String? conversationId)
    {
        if (!theme.IsNullOrEmpty()) return theme;

#if STARCHAT
        var convId = conversationId.ToLong();
        if (convId > 0)
        {
            var conversation = NewLife.StarChat.Entity.Conversation.FindById(convId);
            if (conversation?.CardStyle.IsNullOrEmpty() == false) return conversation.CardStyle;
        }
#endif
        return null;
    }
    #endregion

    #region 制品登记
    /// <summary>构造 AI 生成办公附件的备注。统一带上会话标记，供制品库校验归属并即时登记。</summary>
    /// <param name="conversationId">所属会话编号</param>
    /// <param name="kind">类型（Word/PPT/Excel）</param>
    /// <param name="title">标题</param>
    /// <param name="extra">附加说明（可选，如页数/主题）</param>
    /// <returns>附件备注</returns>
    public static String BuildGeneratedRemark(Int64 conversationId, String kind, String title, String? extra = null)
        => $"AI生成{kind}｜会话:{conversationId}｜标题:{title}" + (extra.IsNullOrEmpty() ? String.Empty : $"｜{extra}");

    /// <summary>构造从其它制品导出的 Office 附件备注（如 HTML 幻灯片导出 PPTX）。</summary>
    /// <param name="conversationId">所属会话编号</param>
    /// <param name="kind">类型（如 PPTX）</param>
    /// <param name="title">标题</param>
    /// <param name="extra">附加说明（可选）</param>
    /// <returns>附件备注</returns>
    public static String BuildExportedRemark(Int64 conversationId, String kind, String title, String? extra = null)
        => $"AI导出{kind}｜会话:{conversationId}｜标题:{title}" + (extra.IsNullOrEmpty() ? String.Empty : $"｜{extra}");

    /// <summary>把生成工具刚归档的附件即时登记到会话制品库；登记失败只记日志，由后续调用记录扫描补登记。</summary>
    /// <param name="conversationId">所属会话编号</param>
    /// <param name="attachmentId">附件编号</param>
    /// <param name="log">日志（可选）</param>
    /// <returns>是否已成功登记（重复登记或非 StarChat 宿主返回 false）</returns>
    public static Boolean TryRegisterGeneratedArtifact(Int64 conversationId, Int64 attachmentId, ILog? log = null)
    {
#if STARCHAT
        if (conversationId <= 0 || attachmentId <= 0) return false;
        try
        {
            return NewLife.StarChat.Services.ArtifactLibrary.RegisterGenerated(conversationId, attachmentId) != null;
        }
        catch (Exception ex)
        {
            log?.Warn("办公文档制品登记失败，稍后从调用记录补登记：{0}", ex.Message);
            return false;
        }
#else
        return false;
#endif
    }
    #endregion
}
