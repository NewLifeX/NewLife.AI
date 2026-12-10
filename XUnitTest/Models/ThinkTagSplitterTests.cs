using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using NewLife.AI.Models;
using Xunit;

namespace XUnitTest.Models;

/// <summary>内联思考标签拆分器 <see cref="ThinkTagSplitter"/> 单元测试</summary>
[DisplayName("内联思考标签拆分器测试")]
public class ThinkTagSplitterTests
{
    /// <summary>按增量序列喂入并收集拆分结果（含 Flush）</summary>
    private static List<ThinkSegment> Run(params String[] chunks)
    {
        var splitter = new ThinkTagSplitter();
        var output = new List<ThinkSegment>();
        foreach (var chunk in chunks)
        {
            splitter.Push(chunk, output);
        }
        splitter.Flush(output);
        return output;
    }

    private static String Join(List<ThinkSegment> segments, Boolean thinking) =>
        String.Concat(segments.Where(e => e.Thinking == thinking).Select(e => e.Text));

    [Fact]
    [DisplayName("无标签_全部归入正文")]
    public void NoTag_AllContent()
    {
        var segments = Run("你好，", "世界");

        Assert.Equal("你好，世界", Join(segments, false));
        Assert.Equal("", Join(segments, true));
    }

    [Fact]
    [DisplayName("完整思考块_拆分正文与思考")]
    public void CompleteThinkBlock_Split()
    {
        var segments = Run("先想一下<think>推理过程</think>最终答案");

        Assert.Equal("先想一下最终答案", Join(segments, false));
        Assert.Equal("推理过程", Join(segments, true));
    }

    [Fact]
    [DisplayName("开始标签跨增量_半截标签不泄露到正文")]
    public void OpenTagAcrossChunks_NoLeak()
    {
        var segments = Run("答案A<thi", "nk>推理", "思想</thi", "nk>答案B");

        Assert.Equal("答案A答案B", Join(segments, false));
        Assert.Equal("推理思想", Join(segments, true));
    }

    [Fact]
    [DisplayName("标签在单个字符间逐字到达_仍正确拆分")]
    public void TagByteByByte_Split()
    {
        var raw = "<think>abc</think>xyz";
        var segments = Run(raw.Select(c => c.ToString()).ToArray());

        Assert.Equal("xyz", Join(segments, false));
        Assert.Equal("abc", Join(segments, true));
    }

    [Fact]
    [DisplayName("未闭合思考块_残片全部归入思考")]
    public void UnclosedThink_AllThinking()
    {
        var segments = Run("开头<think>思考未完");

        Assert.Equal("开头", Join(segments, false));
        Assert.Equal("思考未完", Join(segments, true));
    }

    [Fact]
    [DisplayName("孤立结束标签_从正文丢弃")]
    public void OrphanCloseTag_Dropped()
    {
        var segments = Run("正文</think>继续");

        Assert.Equal("正文继续", Join(segments, false));
        Assert.Equal("", Join(segments, true));
    }

    [Fact]
    [DisplayName("大小写与空白标签_仍识别")]
    public void CaseInsensitiveWithWhitespace_Recognized()
    {
        var segments = Run("<THINKING >思考</Thinking>正文");

        Assert.Equal("正文", Join(segments, false));
        Assert.Equal("思考", Join(segments, true));
    }

    [Fact]
    [DisplayName("普通小于号_原样保留正文")]
    public void PlainLessThan_Kept()
    {
        var segments = Run("若 a < b 且 c <= d");

        Assert.Equal("若 a < b 且 c <= d", Join(segments, false));
    }

    [Fact]
    [DisplayName("流结束仍有半截标签_Flush归还正文")]
    public void Flush_PartialTagReturned()
    {
        var segments = Run("正文<thi");

        Assert.Equal("正文<thi", Join(segments, false));
        Assert.Equal("", Join(segments, true));
    }

    [Fact]
    [DisplayName("多个思考块_逐块拆分")]
    public void MultipleThinkBlocks_Split()
    {
        var segments = Run("A<think>一</think>B<think>二</think>C");

        Assert.Equal("ABC", Join(segments, false));
        Assert.Equal("一二", Join(segments, true));
    }

    [Fact]
    [DisplayName("轮次边界重置_未闭合思考不吞下一轮正文")]
    public void Reset_EndsUnclosedThink()
    {
        var splitter = new ThinkTagSplitter();
        var output = new List<ThinkSegment>();
        splitter.Push("A<think>未闭合", output);
        splitter.Reset();
        splitter.Push("下一轮正文", output);
        splitter.Flush(output);

        Assert.Equal("A下一轮正文", Join(output, false));
        Assert.Equal("未闭合", Join(output, true));
    }
}
