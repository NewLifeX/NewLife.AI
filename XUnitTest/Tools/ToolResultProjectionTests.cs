using System.ComponentModel;
using NewLife.AI.Tools;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>工具结果投影测试：模型内容与前端内容分离，结构化输出优先</summary>
[DisplayName("工具结果投影测试")]
public class ToolResultProjectionTests
{
    [Fact]
    [DisplayName("投影_分别提取用户内容与模型内容")]
    public void Present_SeparatesUserAndLlmContent()
    {
        var result = ToolResult.ForAudiences("<card/>", "已生成卡片");

        var presentation = ToolResultProjection.Present(result, "show_card");

        Assert.Equal("<card/>", presentation.UserContent);
        Assert.Equal("已生成卡片", presentation.LlmContent);
    }

    [Fact]
    [DisplayName("投影_结构化输出优先给模型_前端仍取用户内容")]
    public void Present_StructuredOutputWinsForLlm()
    {
        var result = new ToolResult(ToolContent.ForUser("用户卡片"))
        {
            Output = new ToolOutput("""{"title":"季度报告","rows":12}""", """{"type":"object"}"""),
        };

        var presentation = ToolResultProjection.Present(result, "build_report");

        Assert.Equal("用户卡片", presentation.UserContent);
        Assert.Equal("""{"title":"季度报告","rows":12}""", presentation.LlmContent);
        Assert.True(result.Output!.IsJsonWellFormed());
    }

    [Fact]
    [DisplayName("投影_无模型内容时返回占位文本")]
    public void ProjectLlm_NoLlmContent_ReturnsPlaceholder()
    {
        var result = new ToolResult(ToolContent.ForUser("<svg/>"));

        var content = ToolResultProjection.ProjectLlm(result, "show_chart");

        Assert.Contains("show_chart", content);
        Assert.NotEmpty(content);
    }

    [Fact]
    [DisplayName("投影_无用户内容时返回空")]
    public void ProjectUser_NoUserContent_ReturnsNull()
    {
        var result = new ToolResult(ToolContent.ForLlm("模型摘要"));

        Assert.Null(ToolResultProjection.ProjectUser(result));
    }

    [Fact]
    [DisplayName("规范输出_JSON语法校验")]
    public void ToolOutput_ValidateJson()
    {
        var output = new ToolOutput("""{"ok":true,"count":2}""", """{"type":"object"}""");

        Assert.True(output.IsJsonWellFormed());
        Assert.Equal("""{"type":"object"}""", output.Schema);
        Assert.False(new ToolOutput("not-json").IsJsonWellFormed());
    }
}
