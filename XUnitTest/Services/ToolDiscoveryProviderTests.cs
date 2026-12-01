using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using NewLife.ChatAI.Services;
using Xunit;

namespace XUnitTest.Services;

[DisplayName("工具目录构建测试")]
public class ToolDiscoveryProviderTests
{
    [Fact]
    [DisplayName("BuildToolCatalog—输出参数名与必填标记，不输出完整 Schema")]
    public void BuildToolCatalog_IncludesParameterNames()
    {
        var tool = new ChatTool
        {
            Function = new FunctionDefinition
            {
                Name = "show_chart",
                Description = "展示图表",
                Parameters = new
                {
                    type = "object",
                    properties = new
                    {
                        chartType = new { type = "string" },
                        data = new { type = "array" },
                    },
                    required = new[] { "data" },
                },
            },
        };
        var catalog = ToolDiscoveryProvider.BuildToolCatalog([new StubToolProvider(tool)]);

        Assert.Contains("show_chart", catalog);
        Assert.Contains("参数：", catalog);
        Assert.Contains("chartType?", catalog);
        Assert.Contains("data", catalog);
        Assert.DoesNotContain("data*", catalog);
        Assert.DoesNotContain("\"type\":\"object\"", catalog);
    }

    private sealed class StubToolProvider(params ChatTool[] tools) : IToolProvider
    {
        public IList<ChatTool> GetTools(ISet<String>? filterNames = null) => tools;

        public Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }
}
