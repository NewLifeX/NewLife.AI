namespace NewLife.AI.Models;

/// <summary>内联思考标签拆分段。True 表示思考内容，False 表示正文内容</summary>
public readonly struct ThinkSegment
{
    /// <summary>实例化拆分段</summary>
    /// <param name="thinking">是否思考内容</param>
    /// <param name="text">文本</param>
    public ThinkSegment(Boolean thinking, String text)
    {
        Thinking = thinking;
        Text = text;
    }

    /// <summary>是否思考内容。true=思考，false=正文</summary>
    public Boolean Thinking { get; }

    /// <summary>文本</summary>
    public String Text { get; }
}

/// <summary>内联思考标签拆分器。部分模型（本地 Ollama 的 Qwen/Llama 思考模型等）不走 reasoning_content 字段，
/// 而是把思考过程以 &lt;think&gt;…&lt;/think&gt; 标签直接拼在正文流里。本类按状态机逐增量拆分正文与思考，
/// 并缓存跨增量的半截标签（如 "&lt;thi"），避免标签残片泄露到正文。</summary>
/// <remarks>
/// <para>状态只有两个：正文（Content）与思考（Thinking）。正文态识别 &lt;think&gt;/&lt;thinking&gt; 进入思考态，
/// 思考态识别 &lt;/think&gt;/&lt;/thinking&gt; 回到正文态；标签大小写不敏感，允许 "&gt;" 前有空白。</para>
/// <para>正文态遇到孤立结束标签（无对应开始标签）直接丢弃，避免历史残片再次露出。</para>
/// <para>流结束时必须调用 <see cref="Flush"/>，把因半截标签而暂存的字符归还对应通道。</para>
/// </remarks>
public class ThinkTagSplitter
{
    #region 属性
    private enum ParseState
    {
        Content,
        Thinking,
    }

    /// <summary>合法标签的最大长度。超长仍无 "&gt;" 即判定非标签，避免异常输入导致无限暂存</summary>
    private const Int32 MaxTagLength = 16;

    private ParseState _state = ParseState.Content;

    /// <summary>跨增量的半截标签缓存（最多 MaxTagLength 字符）</summary>
    private String _hold = String.Empty;
    #endregion

    #region 方法
    /// <summary>处理一个正文增量，按状态机拆分后追加到输出列表（保持原始顺序）</summary>
    /// <param name="text">模型返回的 content 增量</param>
    /// <param name="output">输出列表，由调用方复用并自行清空</param>
    public void Push(String text, List<ThinkSegment> output)
    {
        if (output == null) throw new ArgumentNullException(nameof(output));
        if (text.IsNullOrEmpty()) return;

        var buffer = _hold.Length > 0 ? _hold + text : text;
        _hold = String.Empty;

        Process(buffer, output);
    }

   /// <summary>流结束时释放暂存字符。未闭合的思考块内残片归还思考通道</summary>
    /// <param name="output">输出列表，由调用方复用并自行清空</param>
    public void Flush(List<ThinkSegment> output)
    {
        if (output == null) throw new ArgumentNullException(nameof(output));
        if (_hold.Length == 0) return;

        Add(output, _state == ParseState.Thinking, _hold);
        _hold = String.Empty;
    }

    /// <summary>重置状态机。用于工具轮次边界：上一轮未闭合的内联思考块到此结束，避免把下一轮正文吞进思考</summary>
    public void Reset()
    {
        _state = ParseState.Content;
        _hold = String.Empty;
    }
    #endregion

    #region 解析
    private void Process(String buffer, List<ThinkSegment> output)
    {
        var pos = 0;
        while (pos < buffer.Length)
        {
            // 从当前位置找下一个 '<'，之前的部分直接归属当前通道
            var lt = buffer.IndexOf('<', pos);
            if (lt < 0)
            {
                Add(output, _state == ParseState.Thinking, buffer.Substring(pos));
                return;
            }
            if (lt > pos) Add(output, _state == ParseState.Thinking, buffer.Substring(pos, lt - pos));

            if (_state == ParseState.Content)
            {
                var scan = ScanTag(buffer, lt, closing: false);
                if (scan < 0) { _hold = buffer.Substring(lt); return; }
                if (scan == 0)
                {
                    // 孤立结束标签：丢弃标签本身，不把标记泄露到正文
                    var close = ScanTag(buffer, lt, closing: true);
                    if (close < 0) { _hold = buffer.Substring(lt); return; }
                    if (close > 0) { pos = lt + close; continue; }

                    // 普通 '<'，原样输出
                    Add(output, false, "<");
                    pos = lt + 1;
                    continue;
                }

                _state = ParseState.Thinking;
                pos = lt + scan;
            }
            else
            {
                var scan = ScanTag(buffer, lt, closing: true);
                if (scan < 0) { _hold = buffer.Substring(lt); return; }
                if (scan == 0)
                {
                    // 思考内容里的普通 '<'，原样归入思考
                    Add(output, true, "<");
                    pos = lt + 1;
                    continue;
                }

                _state = ParseState.Content;
                pos = lt + scan;
            }
        }
    }

    private static void Add(List<ThinkSegment> output, Boolean thinking, String text)
    {
        if (text.Length > 0) output.Add(new ThinkSegment(thinking, text));
    }

    /// <summary>扫描标签。返回 &gt;0 完整标签长度，0 不是标签，-1 可能是标签前缀（需等待后续增量补齐）</summary>
    private static Int32 ScanTag(String buffer, Int32 start, Boolean closing)
    {
        var end = start + MaxTagLength;
        var i = start;

        if (i >= buffer.Length) return -1;
        if (buffer[i] != '<') return 0;
        i++;

        if (closing)
        {
            if (i >= buffer.Length) return -1;
            if (i >= end) return 0;
            if (buffer[i] != '/') return 0;
            i++;
        }

        // think
        const String Word = "think";
        for (var k = 0; k < Word.Length; k++)
        {
            if (i >= buffer.Length) return -1;
            if (i >= end) return 0;
            if (Char.ToLowerInvariant(buffer[i]) != Word[k]) return 0;
            i++;
        }

        // 可选 ing（thinking）
        const String Suffix = "ing";
        var matched = 0;
        while (matched < Suffix.Length && i + matched < buffer.Length && Char.ToLowerInvariant(buffer[i + matched]) == Suffix[matched])
            matched++;
        if (matched == Suffix.Length)
            i += Suffix.Length;
        else if (i + matched >= buffer.Length)
            return -1;

        // 可选空白 + '>'
        while (i < buffer.Length && Char.IsWhiteSpace(buffer[i])) i++;
        if (i >= buffer.Length) return -1;
        if (i >= end) return 0;
        if (buffer[i] != '>') return 0;

        return i - start + 1;
    }
    #endregion
}
