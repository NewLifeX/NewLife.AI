using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using NewLife.ChatAI;
using NewLife.ChatAI.Tools;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>包装型工具提供者的服务端别名解析测试。</summary>
[DisplayName("工具别名解析测试")]
public class ToolAliasResolverTests
{
    private sealed class WrappingProvider(ToolRegistry registry) : IToolProvider, IToolNameResolver
    {
        public IReadOnlyDictionary<String, String> Aliases => registry.Aliases;
        public String ResolveName(String name) => registry.ResolveName(name);
        public IList<ChatTool> GetTools(ISet<String>? filterNames = null) => ((IToolProvider)registry).GetTools(filterNames);
        public Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
            => ((IToolProvider)registry).CallToolAsync(toolName, arguments, context, cancellationToken);
    }

    [Fact]
    [DisplayName("DbToolProvider 包装后仍可解析别名并保留别名表")]
    public void DbToolProvider_ResolvesAliasesFromWrappedRegistry()
    {
        var registry = new ToolRegistry();
        registry.AddTool("query_sql", (_, _, _) => Task.FromResult("ok"));
        registry.AddToolAlias("sql_query", "query_sql");
        var provider = new DbToolProvider(registry, new ChatSetting { EnableFunctionCalling = true });

        Assert.Equal("query_sql", provider.ResolveName("sql_query"));
        Assert.Contains("sql_query", provider.Aliases.Keys);
        Assert.Equal("query_sql", ToolNameHelper.Resolve("sql_query", [provider]));
    }

    [Fact]
    [DisplayName("包装提供者的别名可进入路由表并执行真实目标")]
    public async Task WrappedProvider_Alias_RoutesToTargetAndExecutes()
    {
        var registry = new ToolRegistry();
        registry.AddTool("query_sql", (_, _, _) => Task.FromResult("query ok"));
        registry.AddToolAlias("sql_query", "query_sql");
        var provider = new WrappingProvider(registry);
        var composer = new ToolRequestComposer([provider], () => null, () => null, (_, _) => { });

        var plan = composer.CreatePlan(new ChatRequest
        {
            Model = "test",
            Messages = [new AiChatMessage { Role = "user", Content = "hi" }],
        });

        Assert.Contains("sql_query", plan.ProviderToolNames);
        Assert.True(plan.ToolMap.TryGetValue("query_sql", out var routed));
        Assert.Same(provider, routed);
        Assert.Equal("query_sql", ToolNameHelper.Resolve("sql_query", [provider]));
        var result = await routed!.CallToolAsync("query_sql", "{}");
        Assert.Equal("query ok", result.Contents[0].Data);
    }
}
