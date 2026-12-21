using System.ComponentModel;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>步骤工具结果构造策略单元测试</summary>
[DisplayName("步骤工具结果构造策略测试")]
public class StepToolResultFactoryTests
{
    private readonly StepToolResultFactory _factory = new();

    [Fact]
    [DisplayName("去重占位结果带标记且保留工具名与说明")]
    public void BuildDedupResult_MarksPlaceholder()
    {
        var result = _factory.BuildDedupResult("build_excel", "same round duplicate");
        var llm = ToolResultProjection.ProjectLlm(result, "build_excel");

        Assert.True(result["DedupPlaceholder"] is true);
        Assert.Contains("build_excel", llm);
        Assert.Contains("same round duplicate", llm);
    }

    [Fact]
    [DisplayName("复用结果对用户保留首次完整内容，对模型只给简短说明")]
    public void BuildReuseResult_UserFullLlmShort()
    {
        var cached = ToolResult.ForAudiences("完整用户结果", "首次 LLM 结果");
        var result = _factory.BuildReuseResult("show_chart", cached);
        var llm = ToolResultProjection.ProjectLlm(result, "show_chart");

        Assert.Equal("完整用户结果", ToolResultProjection.ProjectUser(result));
        Assert.Contains("show_chart", llm);
        Assert.DoesNotContain("首次 LLM 结果", llm);
        Assert.NotSame(cached, result);
    }

    [Fact]
    [DisplayName("重复失败结果带错误标记并包含工具名与失败原因")]
    public void BuildRepeatFailureResult_CarriesReason()
    {
        var result = _factory.BuildRepeatFailureResult("build_excel", "previous error");
        var llm = ToolResultProjection.ProjectLlm(result, "build_excel");

        Assert.True(result.IsError);
        Assert.Contains("build_excel", llm);
        Assert.Contains("previous error", llm);
    }
}
