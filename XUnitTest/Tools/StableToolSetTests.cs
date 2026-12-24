using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>固定工具面：只保留入口允许的系统工具，不按问题、历史或排名改变。</summary>
[DisplayName("追加式会话的固定工具面")]
public class StableToolSetTests
{
    [Fact]
    [DisplayName("只选系统工具—非系统工具不进入固定工具面")]
    public void Build_SelectsOnlySystemTools()
    {
        var provider = new FakeProvider(["search_resources", "goal_get"], ["casual_tool"]);

        var tools = StableToolSet.Build([provider]);

        Assert.Equal(["search_resources", "goal_get"], tools.Select(e => e.Function!.Name).ToArray());
    }

    [Fact]
    [DisplayName("隐藏与去重—隐藏项不出现且同名工具只保留第一次")]
    public void Build_HidesAndDeduplicates()
    {
        var first = new FakeProvider(["search_resources", "goal_get"]);
        var second = new FakeProvider(["goal_get", "read_resource"]);

        var tools = StableToolSet.Build([first, second], new HashSet<String> { "goal_get" });

        Assert.Equal(["search_resources", "read_resource"], tools.Select(e => e.Function!.Name).ToArray());
    }

    private sealed class FakeProvider(String[] system, String[]? optional = null) : IToolProvider
    {
        public IList<ChatTool> GetTools(ISet<String>? filterNames = null)
            => system.Concat(optional ?? [])
                .Where(e => filterNames == null || system.Contains(e) || filterNames.Contains(e))
                .Select(e => new ChatTool { Function = new FunctionDefinition { Name = e } }).ToList();

        public Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }
}
