using System;
using System.ComponentModel;
using System.Threading.Tasks;
using NewLife.AI.Tools;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>ToolRegistry 参数后备解析测试：整段参数 JSON 存在语法错误时，仍应正确解码已提取出的字符串、数值和布尔字段</summary>
[DisplayName("ToolRegistry 参数后备解析测试")]
public class ToolRegistryArgumentFallbackTests
{
    private sealed class ProbeToolService
    {
        public String? Title { get; private set; }
        public String? Html { get; private set; }
        public String? Mode { get; private set; }
        public Int32? Count { get; private set; }
        public Boolean? Enabled { get; private set; }

        [ToolDescription("param_fallback_probe")]
        public String Probe(String title, String html, String? mode = null, Int32? count = null, Boolean? enabled = null)
        {
            Title = title;
            Html = html;
            Mode = mode;
            Count = count;
            Enabled = enabled;
            return "ok";
        }
    }

    private static async Task<ProbeToolService> InvokeAsync(String arguments)
    {
        var service = new ProbeToolService();
        var registry = new ToolRegistry();
        registry.AddTools(service);

        await registry.InvokeAsync("param_fallback_probe", arguments);
        return service;
    }

    [Fact]
    [DisplayName("合法参数—完整解析且正确还原转义")]
    public async Task ValidArguments_AllFieldsDecoded()
    {
        var arguments = """{"title":"成都转运中心班组长绩效分析（2026年11月）","mode":"slides","html":"<!doctype html><html lang=\"zh-CN\"><body>正文</body></html>"}""";

        var result = await InvokeAsync(arguments);

        Assert.Equal("成都转运中心班组长绩效分析（2026年11月）", result.Title);
        Assert.Equal("slides", result.Mode);
        Assert.Equal("""<!doctype html><html lang="zh-CN"><body>正文</body></html>""", result.Html);
    }

    [Fact]
    [DisplayName("后备解析—HTML 内含未转义引号时 title 与 mode 仍正确解码")]
    public async Task MalformedArguments_StringFieldsStillDecoded()
    {
        // 模拟模型把 HTML 属性里的双引号直接写进 JSON 字符串（未转义），整段 JSON 不再合法
        var arguments = """{"title":"成都转运中心班组长绩效分析（2026年11月）","mode":"slides","html":"<!doctype html><html lang="zh-CN"><body>正文</body></html>"}""";

        var result = await InvokeAsync(arguments);

        Assert.Equal("成都转运中心班组长绩效分析（2026年11月）", result.Title);
        Assert.Equal("slides", result.Mode);
        // HTML 只能提取到第一处未转义引号之前，后续由工具校验给出准确的 HTML 错误
        Assert.Equal("""<!doctype html><html lang=""", result.Html);
    }

    [Fact]
    [DisplayName("后备解析—字符串字段按 JSON 规则还原引号、换行和 Unicode 转义")]
    public async Task MalformedArguments_StringEscapesDecoded()
    {
        var arguments = """{"title":"成都\"中心\"\n绩效\u4e2d","mode":"slides","html":"<html lang="zh-CN"><body></body></html>"}""";

        var result = await InvokeAsync(arguments);

        Assert.Equal("成都\"中心\"\n绩效中", result.Title);
        Assert.Equal("slides", result.Mode);
    }

    [Fact]
    [DisplayName("后备解析—数值与布尔字段仍按目标类型解码")]
    public async Task MalformedArguments_NumberAndBooleanFieldsDecoded()
    {
        var arguments = """{"title":"标题","html":"<html lang="zh-CN">","count":12,"enabled":true}""";

        var result = await InvokeAsync(arguments);

        Assert.Equal("标题", result.Title);
        Assert.Equal(12, result.Count);
        Assert.True(result.Enabled);
    }
}
