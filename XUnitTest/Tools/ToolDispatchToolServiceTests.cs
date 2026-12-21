using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using Xunit;

namespace XUnitTest.Tools;

[DisplayName("工具调度器测试")]
public class ToolDispatchToolServiceTests
{
    [Fact]
    [DisplayName("CallTool—按名称转发到目标工具并包装结果")]
    public async Task CallTool_ForwardsToTarget()
    {
        var registry = new ToolRegistry();
        registry.AddTool("echo", static (args, _, _) => Task.FromResult("ok:" + args), "回显");
        using var provider = new ServiceCollection().AddSingleton(registry).BuildServiceProvider();
        var svc = new ToolDispatchToolService(provider);

        var result = await svc.CallTool("echo", "{\"text\":\"hi\"}");

        Assert.Contains("\"tool\":\"echo\"", result);
        Assert.Contains("ok:", result);
        Assert.Contains("hi", result);
    }

    [Fact]
    [DisplayName("CallTool—支持服务端别名")]
    public async Task CallTool_ResolvesAlias()
    {
        var registry = new ToolRegistry();
        registry.AddTool("echo", static (_, _, _) => Task.FromResult("ok"), "回显");
        registry.AddToolAlias("old_echo", "echo");
        using var provider = new ServiceCollection().AddSingleton(registry).BuildServiceProvider();
        var svc = new ToolDispatchToolService(provider);

        var result = await svc.CallTool("old_echo", "{}");

        Assert.Contains("\"tool\":\"echo\"", result);
        Assert.Contains("ok", result);
    }

    [Fact]
    [DisplayName("CallTool—未注册工具返回 error 而不抛异常")]
    public async Task CallTool_UnknownTool_ReturnsError()
    {
        var registry = new ToolRegistry();
        using var provider = new ServiceCollection().AddSingleton(registry).BuildServiceProvider();
        var svc = new ToolDispatchToolService(provider);

        var result = await svc.CallTool("missing", "{}");

        Assert.Contains("not registered", result);
    }

    [Fact]
    [DisplayName("CallTool—禁止调用自身，避免递归")]
    public async Task CallTool_Self_ReturnsError()
    {
        var registry = new ToolRegistry();
        using var provider = new ServiceCollection().AddSingleton(registry).BuildServiceProvider();
        var svc = new ToolDispatchToolService(provider);

        var result = await svc.CallTool("call_tool", "{}");

        Assert.Contains("cannot call itself", result);
    }

    [Fact]
    [DisplayName("CallTool—仅允许调用提供者当前暴露的工具")]
    public async Task CallTool_ToolNotExposedByProvider_ReturnsError()
    {
        var registry = new ToolRegistry();
        registry.AddTool("hidden", static (_, _, _) => Task.FromResult("secret"), "隐藏工具");
        var provider = new FixedToolProvider([new ChatTool { Type = "function", Function = new FunctionDefinition { Name = "visible" } }]);

        using var providerServices = new ServiceCollection()
            .AddSingleton(registry)
            .AddSingleton<IToolProvider>(provider)
            .BuildServiceProvider();
        var svc = new ToolDispatchToolService(providerServices);

        var denied = await svc.CallTool("hidden", "{}");
        Assert.Contains("unavailable", denied);

        var allowed = await svc.CallTool("visible", "{}");
        Assert.Contains("ok:visible", allowed);
    }

    [Fact]
    [DisplayName("CallTool—目标工具已直接暴露时拒绝转发并提示直接调用")]
    public async Task CallTool_DirectlyExposedTool_ReturnsCorrectiveError()
    {
        var executed = false;
        var registry = new ToolRegistry();
        registry.AddTool("echo", (_, _, _) =>
        {
            executed = true;
            return Task.FromResult("ok");
        }, "回显");
        using var provider = new ServiceCollection().AddSingleton(registry).BuildServiceProvider();
        var svc = new ToolDispatchToolService(provider);
        var ctx = new ToolCallContext { DirectToolNames = new HashSet<String>(StringComparer.OrdinalIgnoreCase) { "echo" } };

        var result = await svc.CallTool("echo", "{}", ctx);

        Assert.Contains("directly available", result);
        Assert.Contains("call it directly", result);
        Assert.DoesNotContain("\"result\"", result);
        Assert.False(executed);
    }

    [Fact]
    [DisplayName("CallTool—别名解析后命中直接工具同样拒绝转发")]
    public async Task CallTool_AliasToDirectTool_ReturnsCorrectiveError()
    {
        var registry = new ToolRegistry();
        registry.AddTool("echo", static (_, _, _) => Task.FromResult("ok"), "回显");
        registry.AddToolAlias("old_echo", "echo");
        using var provider = new ServiceCollection().AddSingleton(registry).BuildServiceProvider();
        var svc = new ToolDispatchToolService(provider);
        var ctx = new ToolCallContext { DirectToolNames = new HashSet<String>(StringComparer.OrdinalIgnoreCase) { "echo" } };

        var result = await svc.CallTool("old_echo", "{}", ctx);

        Assert.Contains("tool 'echo' is directly available", result);
    }

    [Fact]
    [DisplayName("CallTool—目标不在直接工具列表时正常转发")]
    public async Task CallTool_NotInDirectList_Forwards()
    {
        var registry = new ToolRegistry();
        registry.AddTool("echo", static (_, _, _) => Task.FromResult("ok"), "回显");
        using var provider = new ServiceCollection().AddSingleton(registry).BuildServiceProvider();
        var svc = new ToolDispatchToolService(provider);
        var ctx = new ToolCallContext { DirectToolNames = new HashSet<String>(StringComparer.OrdinalIgnoreCase) { "other" } };

        var result = await svc.CallTool("echo", "{}", ctx);

        Assert.Contains("ok", result);
        Assert.DoesNotContain("directly available", result);
    }

    [Fact]
    [DisplayName("CallTool—仅用户受众内容不泄漏给模型")]
    public async Task CallTool_UserOnlyContent_DoesNotLeakToLlm()
    {
        var registry = new ToolRegistry();
        registry.AddTool("visible", static (_, _, _) => Task.FromResult("registry"), "可见工具");
        var provider = new FixedToolProvider(
            [new ChatTool { Type = "function", Function = new FunctionDefinition { Name = "visible" } }],
            _ => new ToolResult(ToolContent.ForUser("<svg>secret</svg>")));
        using var services = new ServiceCollection()
            .AddSingleton(registry)
            .AddSingleton<IToolProvider>(provider)
            .BuildServiceProvider();
        var svc = new ToolDispatchToolService(services);

        var result = await svc.CallTool("visible", "{}");

        Assert.DoesNotContain("secret", result);
        Assert.Contains("visible", result);
    }

    [Fact]
    [DisplayName("CallTool—结构化输出优先于内容块")]
    public async Task CallTool_StructuredOutput_UsedForLlm()
    {
        var registry = new ToolRegistry();
        registry.AddTool("visible", static (_, _, _) => Task.FromResult("registry"), "可见工具");
        var provider = new FixedToolProvider(
            [new ChatTool { Type = "function", Function = new FunctionDefinition { Name = "visible" } }],
            _ => new ToolResult(ToolContent.ForUser("ui-only"))
            {
                Output = new ToolOutput("{\"structured\":true}", "{}"),
            });
        using var services = new ServiceCollection()
            .AddSingleton(registry)
            .AddSingleton<IToolProvider>(provider)
            .BuildServiceProvider();
        var svc = new ToolDispatchToolService(services);

        var result = await svc.CallTool("visible", "{}");

        Assert.Contains("structured", result);
        Assert.DoesNotContain("ui-only", result);
    }

    [Fact]
    [DisplayName("CallTool—目标工具错误标记透传到外层结果")]
    public async Task CallTool_TargetError_PropagatesIsError()
    {
        var registry = new ToolRegistry();
        registry.AddTool("visible", static (_, _, _) => Task.FromResult("registry"), "可见工具");
        var provider = new FixedToolProvider(
            [new ChatTool { Type = "function", Function = new FunctionDefinition { Name = "visible" } }],
            _ => new ToolResult("target failed") { IsError = true });
        using var services = new ServiceCollection()
            .AddSingleton(registry)
            .AddSingleton<IToolProvider>(provider)
            .BuildServiceProvider();
        registry.AddTools(new ToolDispatchToolService(services));

        var result = await ((IToolProvider)registry).CallToolAsync(
            "call_tool", "{\"name\":\"visible\",\"arguments\":{}}", new ToolCallContext());

        Assert.True(result.IsError);
        Assert.Contains("target failed", ToolResultProjection.ProjectLlm(result, "call_tool"));
    }

    [Fact]
    [DisplayName("ToolSchemaBuilder—call_tool 是系统工具且参数稳定")]
    public void Schema_CallTool_IsStableSystemTool()
    {
        var method = typeof(ToolDispatchToolService).GetMethod(nameof(ToolDispatchToolService.CallTool))!;
        var tool = ToolSchemaBuilder.BuildFromMethod(method);
        var attr = method.GetCustomAttribute<ToolDescriptionAttribute>()!;

        Assert.Equal("call_tool", tool.Function?.Name);
        Assert.True(attr.IsSystem);
        Assert.NotNull(tool.Function?.Parameters);
    }

    private sealed class FixedToolProvider(IList<ChatTool> tools, Func<String, IToolResult>? factory = null) : IToolProvider
    {
        public IList<ChatTool> GetTools(ISet<String>? filterNames = null) => tools;

        public Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
            => Task.FromResult<IToolResult>(factory?.Invoke(toolName) ?? new ToolResult("ok:" + toolName));
    }
}
