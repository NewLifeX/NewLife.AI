using System.Text;
using NewLife;
using NewLife.Serialization;

namespace NewLife.ChatAI.Tools;

/// <summary>自定义工具结果格式化。模型与前端只认一种输出形态，管理员不写模板</summary>
public static class ToolResultFormatter
{
    /// <summary>返回文本的默认字符上限</summary>
    public const Int32 DefaultMaxChars = 8000;

    /// <summary>把查询结果格式化为 Markdown 表格，附带总行数与截断标记</summary>
    /// <param name="table">查询结果</param>
    /// <param name="maxRows">最大返回行数</param>
    /// <param name="maxChars">最大字符数</param>
    /// <returns>表格文本</returns>
    public static String ToMarkdownTable(NewLife.Data.DbTable? table, Int32 maxRows, Int32 maxChars = DefaultMaxChars)
    {
        if (maxRows <= 0) maxRows = 200;
        if (maxChars <= 0) maxChars = DefaultMaxChars;

        var columns = table?.Columns ?? [];
        if (columns.Length == 0) return "共 0 行（无结果集）";

        var sb = new StringBuilder();
        var total = table!.Rows?.Count ?? 0;

        var display = Math.Min(total, maxRows);
        var truncatedByRows = total > display;

        sb.Append("| ").Append(String.Join(" | ", columns.Select(e => Escape(e)))).AppendLine(" |");
        sb.Append('|').Append(String.Join('|', columns.Select(_ => "---"))).AppendLine("|");

        var chars = 0;
        var written = 0;
        for (var i = 0; i < display; i++)
        {
            var row = table.Rows![i];
            var line = new StringBuilder();
            line.Append("| ");
            for (var j = 0; j < columns.Length; j++)
            {
                var value = row[j];
                if (j > 0) line.Append(" | ");
                line.Append(Escape(value == null || value == DBNull.Value ? "" : value.ToString()));
            }
            line.AppendLine(" |");

            var text = line.ToString();
            if (chars + text.Length > maxChars) break;

            sb.Append(text);
            chars += text.Length;
            written++;
        }

        var truncatedByChars = written < display;

        var header = $"共 {total} 行";
        if (truncatedByRows || truncatedByChars)
            header += $"，返回前 {written} 行（已截断）";
        else
            header += $"，返回 {written} 行";

        return header + Environment.NewLine + sb.ToString().TrimEnd() +
               (truncatedByChars ? Environment.NewLine + "（已达字符上限，请缩小查询范围）" : "");
    }

    /// <summary>把JSON结果按路径提取后格式化为文本</summary>
    /// <param name="json">原始JSON文本</param>
    /// <param name="resultPath">点号分隔的路径，如 data.items；为空返回整段</param>
    /// <param name="maxChars">最大字符数</param>
    /// <returns>格式化文本</returns>
    public static String FromJson(String? json, String? resultPath, Int32 maxChars = DefaultMaxChars)
    {
        if (maxChars <= 0) maxChars = DefaultMaxChars;
        if (json.IsNullOrWhiteSpace()) return "共 0 行（无响应内容）";

        Object? value = null;
        try
        {
            value = new JsonParser(json).Decode();
        }
        catch
        {
            // 非JSON响应按纯文本处理
        }

        if (value != null && !resultPath.IsNullOrEmpty())
        {
            foreach (var seg in resultPath.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                value = value switch
                {
                    IDictionary<String, Object?> dic when dic.TryGetValue(seg, out var v) => v,
                    IList<Object?> list when seg.ToInt() is var idx && idx >= 0 && idx < list.Count => list[idx],
                    _ => null,
                };
                if (value == null) break;
            }
        }

        var text = value switch
        {
            null => json,
            String s => s,
            _ => value.ToJson(),
        };

        if (text.IsNullOrEmpty()) return "共 0 行（无响应内容）";

        var trimmed = text.Trim();
        var truncated = trimmed.Length > maxChars;
        if (truncated) trimmed = trimmed[..maxChars];

        return truncated ? trimmed + Environment.NewLine + "（已达字符上限，请缩小请求范围）" : trimmed;
    }

    /// <summary>判断结果是否为0行</summary>
    /// <param name="text">格式化后的文本</param>
    /// <returns>空结果返回true</returns>
    public static Boolean IsEmpty(String? text) => text.IsNullOrWhiteSpace() || text.StartsWith("共 0 行");

    private static String Escape(String? value)
    {
        if (value.IsNullOrEmpty()) return "";

        return value.Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ");
    }
}
