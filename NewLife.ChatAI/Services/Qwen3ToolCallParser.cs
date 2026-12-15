using System.Text;

namespace NewLife.ChatAI.Services;

/// <summary>Qwen3-Coder 文本工具调用解析器。识别正文中的 &lt;tool_call&gt; 文本块，转换为函数名与 JSON 参数</summary>
/// <remarks>
/// 部分 OpenAI 兼容上游（如华为 MindIE 上的 qwen3-coder）不支持原生 tool_calls，
/// 模型把工具调用写成正文文本：
/// <code>
/// &lt;tool_call&gt;
/// &lt;function=Bash&gt;
/// &lt;parameter=command&gt;
/// ls
/// &lt;/parameter&gt;
/// &lt;/function&gt;
/// &lt;/tool_call&gt;
/// </code>
/// 本解析器支持流式增量输入（标记可能跨 chunk 拆分），并把解析出的文本块从可见正文中剔除。
/// 同时丢弃 &lt;tool_response&gt; 回显块：入站历史把工具结果改写为该文本，模型可能原样复述，
/// 直接回显给用户会泄露原始工具 JSON。
/// </remarks>
internal sealed class Qwen3ToolCallParser
{
    #region 常量
    /// <summary>工具调用开始标记</summary>
    public const String StartTag = "<tool_call>";

    /// <summary>工具调用结束标记</summary>
    public const String EndTag = "</tool_call>";

    /// <summary>工具结果回显开始标记</summary>
    public const String ResponseStartTag = "<tool_response>";

    /// <summary>工具结果回显结束标记</summary>
    public const String ResponseEndTag = "</tool_response>";

    private const String FunctionPrefix = "<function=";
    private const String ParameterPrefix = "<parameter=";
    private const String ParameterEndTag = "</parameter>";
    #endregion

    #region 属性
    private readonly StringBuilder _buffer = new();
    private Boolean _inBlock;
    private Boolean _inResponse;

    /// <summary>已解析完成的工具调用</summary>
    public IList<ParsedToolCall> Calls { get; } = new List<ParsedToolCall>();

    /// <summary>是否解析到至少一个工具调用</summary>
    public Boolean HasCalls => Calls.Count > 0;
    #endregion

    #region 流式解析
    /// <summary>追加流式增量文本。返回可直接下发的可见正文，解析完成的工具调用追加到 <paramref name="done"/></summary>
    /// <param name="text">本次增量文本</param>
    /// <param name="done">本次增量中新完成的工具调用</param>
    /// <returns>剔除工具调用块与工具结果回显块后的可见正文，可能为空字符串</returns>
    public String Feed(String? text, IList<ParsedToolCall> done)
    {
        if (!text.IsNullOrEmpty()) _buffer.Append(text);

        var visible = new StringBuilder();
        while (true)
        {
            if (!_inBlock && !_inResponse)
            {
                var str = _buffer.ToString();
                var callIdx = str.IndexOf(StartTag, StringComparison.Ordinal);
                var respIdx = str.IndexOf(ResponseStartTag, StringComparison.Ordinal);
                var idx = callIdx < 0 ? respIdx : respIdx < 0 ? callIdx : Math.Min(callIdx, respIdx);
                if (idx < 0)
                {
                    // 末尾可能是任一标记前缀（如 "<tool"），保留待下个增量拼接
                    var keep = Math.Max(PartialSuffix(_buffer, StartTag), PartialSuffix(_buffer, ResponseStartTag));
                    var emit = _buffer.Length - keep;
                    if (emit > 0)
                    {
                        visible.Append(_buffer.ToString(0, emit));
                        _buffer.Remove(0, emit);
                    }
                    break;
                }

                if (idx > 0) visible.Append(_buffer.ToString(0, idx));
                if (idx == callIdx)
                {
                    _buffer.Remove(0, idx + StartTag.Length);
                    _inBlock = true;
                }
                else
                {
                    _buffer.Remove(0, idx + ResponseStartTag.Length);
                    _inResponse = true;
                }
            }
            else if (_inResponse)
            {
                var idx = _buffer.ToString().IndexOf(ResponseEndTag, StringComparison.Ordinal);
                if (idx < 0) break;

                // 回显块整体丢弃，仅剔除块外正文
                _buffer.Remove(0, idx + ResponseEndTag.Length);
                _inResponse = false;
                TrimLeadingNewLine();
            }
            else
            {
                var idx = _buffer.ToString().IndexOf(EndTag, StringComparison.Ordinal);
                if (idx < 0) break;

                var block = _buffer.ToString(0, idx);
                _buffer.Remove(0, idx + EndTag.Length);
                _inBlock = false;
                TrimLeadingNewLine();
                if (TryParseBlock(block, out var call))
                {
                    Calls.Add(call);
                    done.Add(call);
                }
            }
        }

        return visible.ToString();
    }

    /// <summary>流结束时冲回残留。未闭合的工具块或标记前缀原样作为正文下发，避免内容丢失</summary>
    /// <returns>残留文本</returns>
    public String Flush()
    {
        if (_buffer.Length == 0)
        {
            _inBlock = false;
            _inResponse = false;
            return String.Empty;
        }

        var text = _buffer.ToString();
        _buffer.Clear();
        // 未闭合的回显块整段丢弃：内容来自入站改写的历史工具结果，属于协议噪声
        if (_inResponse)
        {
            _inResponse = false;
            return String.Empty;
        }
        if (_inBlock)
        {
            _inBlock = false;
            return StartTag + text;
        }

        return text;
    }
    #endregion

    #region 非流式解析
    /// <summary>从完整文本中提取全部工具调用，返回剔除文本块后的可见正文</summary>
    /// <param name="text">完整回复文本</param>
    /// <param name="visible">剔除工具调用块后的可见正文</param>
    /// <returns>工具调用列表，未解析到时为空列表</returns>
    public static IList<ParsedToolCall> Extract(String text, out String visible)
    {
        var parser = new Qwen3ToolCallParser();
        var done = new List<ParsedToolCall>();
        var output = new StringBuilder();
        output.Append(parser.Feed(text, done));
        output.Append(parser.Flush());
        visible = output.ToString();
        return parser.Calls;
    }
    #endregion

    #region 辅助
    /// <summary>解析单个工具调用块（不含外层标记）</summary>
    internal static Boolean TryParseBlock(String block, out ParsedToolCall call)
    {
        call = null!;

        var name = ExtractTagValue(block, FunctionPrefix);
        if (name.IsNullOrEmpty()) return false;

        var args = new Dictionary<String, String>();
        var idx = 0;
        while (true)
        {
            var p = block.IndexOf(ParameterPrefix, idx, StringComparison.Ordinal);
            if (p < 0) break;

            var keyStart = p + ParameterPrefix.Length;
            var gt = block.IndexOf('>', keyStart);
            if (gt < 0) break;

            var key = block[keyStart..gt].Trim();
            var valueStart = gt + 1;
            var close = block.IndexOf(ParameterEndTag, valueStart, StringComparison.Ordinal);
            if (close < 0) break;

            var value = block[valueStart..close];
            // 模板惯例：参数值前后各一个换行属于格式而非内容
            if (value.StartsWith("\r\n")) value = value[2..];
            else if (value.StartsWith("\n")) value = value[1..];
            if (value.EndsWith("\r\n")) value = value[..^2];
            else if (value.EndsWith("\n")) value = value[..^1];

            if (!key.IsNullOrEmpty()) args[key] = value;
            idx = close + ParameterEndTag.Length;
        }

        call = new ParsedToolCall
        {
            Name = name.Trim(),
            Arguments = args.Count > 0 ? System.Text.Json.JsonSerializer.Serialize(args) : "{}",
        };
        return true;
    }

    /// <summary>取前缀标记后、'>' 之前的文本</summary>
    private static String? ExtractTagValue(String text, String prefix)
    {
        var p = text.IndexOf(prefix, StringComparison.Ordinal);
        if (p < 0) return null;

        var start = p + prefix.Length;
        var end = text.IndexOf('>', start);
        return end < 0 ? null : text[start..end];
    }

    /// <summary>剔除块结束标记后的换行。模板惯例，属于块格式而非正文</summary>
    private void TrimLeadingNewLine()
    {
        if (_buffer.Length >= 2 && _buffer[0] == '\r' && _buffer[1] == '\n') _buffer.Remove(0, 2);
        else if (_buffer.Length >= 1 && _buffer[0] == '\n') _buffer.Remove(0, 1);
    }

    /// <summary>计算缓冲区末尾是 <paramref name="tag"/> 前缀的最长长度（不含完整标记），用于跨增量保持标记</summary>
    private static Int32 PartialSuffix(StringBuilder sb, String tag)
    {
        var max = Math.Min(tag.Length - 1, sb.Length);
        for (var i = max; i > 0; i--)
        {
            var match = true;
            for (var j = 0; j < i; j++)
            {
                if (sb[sb.Length - i + j] != tag[j])
                {
                    match = false;
                    break;
                }
            }
            if (match) return i;
        }

        return 0;
    }
    #endregion
}

/// <summary>文本协议解析出的工具调用</summary>
internal sealed class ParsedToolCall
{
    /// <summary>函数名称</summary>
    public String Name { get; set; } = "";

    /// <summary>JSON 参数串</summary>
    public String Arguments { get; set; } = "{}";
}
