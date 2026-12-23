#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Handlers;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using NewLife.AI.Turns;
using NewLife.ChatAI.Entity;
using NewLife.ChatAI.Services;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>入口隐藏工具白名单测试：隐藏集合同时约束注入、按需装载、路由执行，客户端同名工具仍可透传</summary>
[DisplayName("工具白名单：HiddenToolNames 统一边界")]
public class ToolRequestComposerHiddenTests
{
    [Fact]
    [DisplayName("CreatePlan：隐藏的普通工具与系统工具都不注入，ProviderToolNames 只剩允许工具")]
    public void CreatePlan_HiddenTools_ExcludedFromInjectionAndProviderNames()
    {
        var provider = new DbLikeToolProvider();
        var hidden = Hidden("search_resources", "schedule_task", "read_file");
        var selected = new HashSet<String>(StringComparer.OrdinalIgnoreCase) { "show_chart" };
        var composer = new ToolRequestComposer([provider], () => selected, () => null, (_, _) => { });
        var request = new ChatRequest { Model = "test", Messages = [new AiChatMessage { Role = "user", Content = "hi" }] };
        request[ChatContextKeys.HiddenToolNames] = hidden;

        var plan = composer.CreatePlan(request);

        Assert.Equal(["show_chart"], plan.MergedTools.Select(t => t.Function?.Name).ToArray());
        Assert.Equal(["show_chart"], plan.ProviderToolNames.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray());
        Assert.Equal(["show_chart"], plan.ToolMap.Keys.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray());
        Assert.DoesNotContain("search_resources", plan.ProviderToolNames);
        Assert.DoesNotContain("schedule_task", plan.ProviderToolNames);
        Assert.DoesNotContain("read_file", plan.ProviderToolNames);
        Assert.False(plan.ToolMap.ContainsKey("schedule_task"));
    }

    [Fact]
    [DisplayName("CreatePlan：隐藏工具不能进入 ToolDefinitionRequests 的可装载集合")]
    public void CreatePlan_HiddenTool_CannotBeLoadedByDefinitionRequests()
    {
        var provider = new DbLikeToolProvider();
        var selected = new HashSet<String>(StringComparer.OrdinalIgnoreCase) { "show_chart" };
        var composer = new ToolRequestComposer([provider], () => selected, () => null, (_, _) => { });
        var request = new ChatRequest { Model = "test", Messages = [new AiChatMessage { Role = "user", Content = "hi" }] };
        request[ChatContextKeys.HiddenToolNames] = Hidden("search_resources", "schedule_task", "read_file");
        var plan = composer.CreatePlan(request);

        var requests = new ToolDefinitionRequests(selected, name => name);
        requests.Update(plan.ProviderToolNames, plan.HiddenToolNames);
        var context = new ToolCallContext { DefinitionRequests = requests };

        Assert.False(requests.IsAvailable("schedule_task"));
        Assert.False(requests.IsAvailable("search_resources"));
        Assert.False(context.RequestToolDefinition("schedule_task"));
        Assert.False(context.RequestToolDefinition("search_resources"));
        Assert.True(requests.IsAvailable("show_chart"));
        // show_chart 已直接可见，无需装载；RequestToolDefinition 只接受尚未暴露的工具。
        Assert.False(context.RequestToolDefinition("show_chart"));
    }

    [Fact]
    [DisplayName("CreatePlan：客户端显式声明同名工具按客户端工具透传，不路由到已隐藏的服务端提供者")]
    public void CreatePlan_ClientToolWithSameNameAsHiddenProviderTool_PassesThroughToClient()
    {
        var provider = new DbLikeToolProvider();
        var selected = new HashSet<String>(StringComparer.OrdinalIgnoreCase) { "show_chart" };
        var composer = new ToolRequestComposer([provider], () => selected, () => null, (_, _) => { });
        var request = new ChatRequest
        {
            Model = "test",
            Messages = [new AiChatMessage { Role = "user", Content = "hi" }],
            Tools =
            [
                new ChatTool
                {
                    Type = "function",
                    Function = new FunctionDefinition { Name = "schedule_task", Description = "客户端同名工具" },
                },
            ],
        };
        // 网关贡献者会把所有白名单外候选（含系统工具）写入 hidden；客户端在 options.Tools 显式声明的同名工具仍归客户端。
        request[ChatContextKeys.HiddenToolNames] = Hidden("search_resources", "schedule_task", "read_file");
        var plan = composer.CreatePlan(request);

        Assert.Contains("schedule_task", plan.ClientToolNames);
        Assert.DoesNotContain("schedule_task", plan.HiddenToolNames);
        Assert.DoesNotContain("schedule_task", plan.ProviderToolNames);
        Assert.False(plan.ToolMap.ContainsKey("schedule_task"));
        Assert.Contains(plan.MergedTools, t => t.Function?.Name == "schedule_task" && t.Function?.Description == "客户端同名工具");
        Assert.DoesNotContain(plan.MergedTools, t => t.Function?.Name == "search_resources");
        Assert.True(plan.HasClientToolCalls([new ToolCall { Id = "c1", Function = new FunctionCall { Name = "schedule_task", Arguments = "{}" } }]));
    }

    [Fact]
    [DisplayName("执行层：模型调用隐藏系统工具时不会落到提供者，工具循环继续得到最终答案")]
    public async Task ServerToolLoop_HiddenSystemTool_IsNotExecuted()
    {
        var provider = new DbLikeToolProvider();
        var client = new ScriptedStreamClient(
            [ToolCallChunk("call_hidden", "schedule_task", "{}", FinishReason.ToolCalls)],
            [TextChunk("最终答复", FinishReason.Stop)]);
        var core = new ChatFlowCore(
            client,
            tools: [provider],
            toolSetting: new StubToolSetting(),
            contributors: [new SelectToolsContributor("show_chart")]);
        var request = new ChatFlowRequest
        {
            Source = ChatFlowSource.Gateway,
            Model = new ModelConfig { Code = "gateway-test" },
            Messages = [new AiChatMessage { Role = "user", Content = "调用隐藏工具" }],
            EnableTools = true,
            EnableUsageByte = false,
        };
        request.Items[ChatContextKeys.HiddenToolNames] = Hidden("search_resources", "schedule_task", "read_file");

        var events = new List<ChatStreamEvent>();
        await foreach (var ev in core.StreamAsync(request))
            events.Add(ev);

        Assert.Equal(0, provider.CallCount("schedule_task"));
        Assert.Equal(0, provider.CallCount("show_chart"));
        Assert.Equal(0, provider.CallCount("search_resources"));
        Assert.Equal("最终答复", String.Concat(events.Where(e => e.Type == "content_delta").Select(e => e.Content)));
        var toolError = Assert.Single(events, e => e.Type == "tool_call_error" && e.ToolCallId == "call_hidden");
        Assert.Contains("tool_not_available", toolError.Error!.ToLowerInvariant());
    }

    #region 辅助
    private static HashSet<String> Hidden(params String[] names) => new(names, StringComparer.OrdinalIgnoreCase);

    private static ChatResponse ToolCallChunk(String id, String name, String arguments, FinishReason? finishReason = null)
    {
        var response = new ChatResponse { Object = "chat.completion.chunk" };
        response.AddToolCallDelta(id, name, arguments, finishReason, 0);
        return response;
    }

    private static ChatResponse TextChunk(String text, FinishReason? finishReason = null)
    {
        var response = new ChatResponse { Object = "chat.completion.chunk" };
        response.AddDelta(text, finishReason: finishReason);
        return response;
    }

    /// <summary>模拟 DbToolProvider 的过滤语义：null=全量；非 null=系统工具恒携带 + 指定工具</summary>
    private sealed class DbLikeToolProvider : IToolProvider
    {
        private readonly (String Name, Boolean IsSystem)[] _tools =
        [
            ("search_resources", true),
            ("schedule_task", true),
            ("show_chart", false),
            ("read_file", false),
        ];
        private readonly Dictionary<String, Int32> _calls = new(StringComparer.OrdinalIgnoreCase);

        public Int32 CallCount(String name) => _calls.TryGetValue(name, out var count) ? count : 0;

        public IList<ChatTool> GetTools(ISet<String>? filterNames = null)
        {
            var list = new List<ChatTool>();
            foreach (var (name, isSystem) in _tools)
            {
                if (filterNames != null && !isSystem && !filterNames.Contains(name)) continue;
                list.Add(new ChatTool { Type = "function", Function = new FunctionDefinition { Name = name, Description = name } });
            }
            return list;
        }

        public Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
        {
            _calls[toolName] = CallCount(toolName) + 1;
            return Task.FromResult<IToolResult>(new ToolResult("ok"));
        }
    }

    private sealed class ScriptedStreamClient(IReadOnlyList<IChatResponse> first, IReadOnlyList<IChatResponse> second) : IChatClient
    {
        private Int32 _round;

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var chunks = _round++ == 0 ? first : second;
            foreach (var chunk in chunks)
                yield return chunk;
            await Task.CompletedTask;
        }

        public void Dispose() { }
    }

    private sealed class StubToolSetting : IToolSetting
    {
        public Int32 ToolMaxIterations => 10;
        public Int32 ToolResultMaxChars => 0;
    }

    private sealed class SelectToolsContributor(params String[] names) : ITurnContributor
    {
        public ValueTask ContributeAsync(TurnDraft draft, CancellationToken cancellationToken = default)
        {
            foreach (var name in names)
                draft.SelectedTools.Add(name);
            return ValueTask.CompletedTask;
        }
    }
    #endregion
}
