#nullable enable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using NewLife.AI.Agents;
using NewLife.AI.Clients;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>工具循环核心回归：请求参数、轮次终止、流式累积、别名、直接调用治理与观察者快照。</summary>
[DisplayName("工具循环核心回归测试")]
public class ToolLoopRegressionTests
{
    private sealed class ScriptedClient : IChatClient
    {
        private readonly Queue<IChatResponse> _responses = new();
        private readonly Queue<IChatResponse[]> _streams = new();

        public List<List<ChatMessage>> MessageSnapshots { get; } = [];

        public List<List<ChatTool>?> ToolSnapshots { get; } = [];

        public void Enqueue(IChatResponse response) => _responses.Enqueue(response);

        public void EnqueueStream(params IChatResponse[] chunks) => _streams.Enqueue(chunks);

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            Capture(request);
            return Task.FromResult(_responses.Dequeue());
        }

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            Capture(request);
            foreach (var chunk in _streams.Dequeue())
                yield return chunk;
            await Task.CompletedTask;
        }

        public void Dispose() { }

        private void Capture(IChatRequest request)
        {
            MessageSnapshots.Add(request.Messages.ToList());
            ToolSnapshots.Add(request.Tools?.ToList());
        }
    }

    private sealed class EchoProvider : IToolProvider
    {
        public Int32 Calls { get; private set; }

        public String? LastName { get; private set; }

        public String? LastArguments { get; private set; }

        public Boolean Fail { get; set; }

        public IList<ChatTool> GetTools(ISet<String>? filterNames = null)
            =>
            [
                new ChatTool
                {
                    Function = new FunctionDefinition { Name = "test_tool", Description = "测试工具" },
                },
            ];

        public Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
        {
            Calls++;
            LastName = toolName;
            LastArguments = arguments;
            return Task.FromResult<IToolResult>(Fail
                ? new ToolResult("failed") { IsError = true }
                : new ToolResult("ok"));
        }
    }

    private sealed class TargetProvider : IToolProvider
    {
        public Int32 CrashCalls { get; private set; }
        public Int32 OkCalls { get; private set; }
        public Int32 InvalidOutputCalls { get; private set; }
        public Int32 StructuredErrorCalls { get; private set; }

        public IList<ChatTool> GetTools(ISet<String>? filterNames = null)
            =>
            [
                Tool("crashing"),
                Tool("ok"),
                Tool("invalid_output"),
                Tool("throwing"),
            ];

        public Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
        {
            switch (toolName)
            {
                case "crashing":
                    CrashCalls++;
                    throw new InvalidOperationException("target exploded");
                case "invalid_output":
                    InvalidOutputCalls++;
                    return Task.FromResult<IToolResult>(new ToolResult("ui-only")
                    {
                        Output = new ToolOutput("{\"bad\":true}", "{\"type\":\"object\",\"required\":[\"ok\"]}"),
                    });
                case "throwing":
                    StructuredErrorCalls++;
                    throw new ToolException("友好失败", "技术恢复建议");
                default:
                    OkCalls++;
                    return Task.FromResult<IToolResult>(new ToolResult("ok"));
            }
        }

        private static ChatTool Tool(String name) => new()
        {
            Function = new FunctionDefinition { Name = name, Description = name },
        };
    }

    private sealed class DenyWritePolicy : IStepToolApprovalPolicy
    {
        public List<String> TierQueries { get; } = [];

        public ToolApprovalTier GetToolTier(String toolName)
        {
            TierQueries.Add(toolName);
            return toolName == "write_file" ? ToolApprovalTier.Deny : ToolApprovalTier.Allow;
        }

        public Task<ToolApprovalResult> RequestApprovalAsync(String toolName, String? argumentsJson, CancellationToken cancellationToken = default)
            => Task.FromResult(ToolApprovalResult.Allow);

        public Task<ToolApprovalRequest?> CreateDeferredApprovalAsync(String toolName, String? argumentsJson, CancellationToken cancellationToken = default)
            => Task.FromResult<ToolApprovalRequest?>(null);
    }

    private sealed class RecordingObserver : IToolLoopObserver
    {
        public List<ToolLoopState> States { get; } = [];

        public ValueTask OnToolStartingAsync(NewLife.AI.Handlers.IChatContext? chatContext, String toolName, String? arguments, ToolCallContext context, CancellationToken cancellationToken = default)
            => ValueTask.CompletedTask;

        public ValueTask OnToolCompletedAsync(NewLife.AI.Handlers.IChatContext? chatContext, String toolName, String? arguments, IToolResult result, CancellationToken cancellationToken = default)
            => ValueTask.CompletedTask;

        public ValueTask OnLoopIterationAsync(NewLife.AI.Handlers.IChatContext? chatContext, ToolLoopState state, CancellationToken cancellationToken = default)
        {
            States.Add(state);
            return ValueTask.CompletedTask;
        }

        public ValueTask OnApprovalRequiredAsync(NewLife.AI.Handlers.IChatContext? chatContext, ToolRunResult run, CancellationToken cancellationToken = default)
            => ValueTask.CompletedTask;
    }

    private static ChatResponse ToolRound(String? content, params (String Id, String Name, String Arguments)[] calls)
    {
        var response = new ChatResponse { Object = "chat.completion" };
        var choice = response.Add(null, null, FinishReason.ToolCalls);
        choice.Message = new ChatMessage
        {
            Role = "assistant",
            Content = content,
            ToolCalls = calls.Select(c => new ToolCall
            {
                Id = c.Id,
                Type = "function",
                Function = new FunctionCall { Name = c.Name, Arguments = c.Arguments },
            }).ToList(),
        };
        return response;
    }

    private static ChatResponse Final(String text)
    {
        var response = new ChatResponse { Object = "chat.completion" };
        response.Add(text, null, FinishReason.Stop);
        return response;
    }

    private static ChatResponse StreamToolDelta(String? id, Int32? index, String? name, String arguments, FinishReason? finishReason = null)
    {
        var response = new ChatResponse { Object = "chat.completion.chunk" };
        var choice = response.AddDelta(null, null, finishReason);
        choice.Delta = new ChatMessage
        {
            Role = "assistant",
            ToolCalls =
            [
                new ToolCall
                {
                    Id = id ?? "",
                    Index = index,
                    Type = "function",
                    Function = new FunctionCall { Name = name ?? "", Arguments = arguments },
                },
            ],
        };
        return response;
    }

    private static ChatResponse StreamFinal(String text)
    {
        var response = new ChatResponse { Object = "chat.completion.chunk" };
        response.AddDelta(text, null, FinishReason.Stop);
        return response;
    }

    private static ChatRequest NewRequest() => new()
    {
        Model = "test",
        Messages = [new ChatMessage { Role = "user", Content = "测试" }],
    };

    private static async Task<List<IChatResponse>> DrainAsync(IChatClient client, IChatRequest request)
    {
        var chunks = new List<IChatResponse>();
        await foreach (var chunk in client.GetStreamingResponseAsync(request))
            chunks.Add(chunk);
        return chunks;
    }

    [Fact]
    [DisplayName("非流式 MaxIterations：最后一轮带旧正文时仍移除工具并强制综合回答")]
    public async Task NonStream_MaxIterationsWithNarration_ForcesToolFreeFinalCall()
    {
        var inner = new ScriptedClient();
        inner.Enqueue(ToolRound("我先查一下", ("c1", "test_tool", "{}")));
        inner.Enqueue(Final("最终回答"));
        var provider = new EchoProvider();
        using var client = new ToolChatClient(inner, provider)
        {
            ToolSetting = new ToolSetting { ToolMaxIterations = 1 },
        };

        var response = await client.GetResponseAsync(NewRequest());
        var run = Assert.IsType<ChatResponse>(response).ToolRun!;

        Assert.Equal("最终回答", response.Text);
        Assert.Equal(ToolLoopStopReason.MaxIterations, run.StopReason);
        Assert.Equal(1, provider.Calls);
        Assert.Equal(2, inner.MessageSnapshots.Count);
        Assert.True(inner.ToolSnapshots[1] == null || inner.ToolSnapshots[1]!.Count == 0);
        Assert.Contains(inner.MessageSnapshots[1], m => m.Role == "tool" && (m.Content as String) == "ok");
        Assert.Equal(2, run.ModelCalls);
    }

    [Fact]
    [DisplayName("流式累积：每个参数分片都重复完整工具名时只执行一次且名称不拼接")]
    public async Task Stream_RepeatedFullToolNameInEachDelta_DoesNotDuplicateName()
    {
        var inner = new ScriptedClient();
        inner.EnqueueStream(
            StreamToolDelta("call_1", 0, "test_tool", "{\"v\":"),
            StreamToolDelta("call_1", 0, "test_tool", "1}", FinishReason.ToolCalls));
        inner.EnqueueStream(StreamFinal("done"));
        var provider = new EchoProvider();
        using var client = new ToolChatClient(inner, provider) { ToolSetting = new ToolSetting { ToolMaxIterations = 3 } };

        var chunks = await DrainAsync(client, NewRequest());
        var last = Assert.IsType<ChatResponse>(chunks[^1]);

        Assert.Equal(1, provider.Calls);
        Assert.Equal("test_tool", provider.LastName);
        Assert.Equal("{\"v\":1}", provider.LastArguments);
        Assert.Equal(ToolLoopStopReason.Completed, last.ToolRun!.StopReason);
    }

    [Fact]
    [DisplayName("流式累积：无 Id 工具调用生成稳定编号，下一轮请求不再被配对修复删丢")]
    public async Task Stream_MissingToolCallId_GeneratesStablePairing()
    {
        var inner = new ScriptedClient();
        inner.EnqueueStream(StreamToolDelta(null, 0, "test_tool", "{\"v\":1}", FinishReason.ToolCalls));
        inner.EnqueueStream(StreamFinal("done"));
        var provider = new EchoProvider();
        using var client = new ToolChatClient(inner, provider) { ToolSetting = new ToolSetting { ToolMaxIterations = 3 } };

        _ = await DrainAsync(client, NewRequest());

        Assert.Equal(1, provider.Calls);
        Assert.Equal(2, inner.MessageSnapshots.Count);
        var second = inner.MessageSnapshots[1];
        var assistant = Assert.Single(second, m => m.Role == "assistant" && m.ToolCalls is { Count: > 0 });
        var callId = assistant.ToolCalls![0].Id;
        Assert.False(String.IsNullOrEmpty(callId));
        var tool = Assert.Single(second, m => m.Role == "tool");
        Assert.Equal(callId, tool.ToolCallId);
        Assert.Equal("ok", tool.Content as String);
    }

    [Fact]
    [DisplayName("流式累积：首块无 Id、后续补 Id 且重复名称时合并为同一个调用")]
    public async Task Stream_LateToolCallId_MergesPlaceholderAndKeepsName()
    {
        var inner = new ScriptedClient();
        inner.EnqueueStream(
            StreamToolDelta(null, 0, "test_tool", "{\"v\":"),
            StreamToolDelta("call_late", 0, "test_tool", "1}", FinishReason.ToolCalls));
        inner.EnqueueStream(StreamFinal("done"));
        var provider = new EchoProvider();
        using var client = new ToolChatClient(inner, provider) { ToolSetting = new ToolSetting { ToolMaxIterations = 3 } };

        _ = await DrainAsync(client, NewRequest());

        Assert.Equal(1, provider.Calls);
        Assert.Equal("test_tool", provider.LastName);
        Assert.Equal("{\"v\":1}", provider.LastArguments);
        var assistant = Assert.Single(inner.MessageSnapshots[1], m => m.Role == "assistant" && m.ToolCalls is { Count: > 0 });
        Assert.Equal("call_late", Assert.Single(assistant.ToolCalls!).Id);
    }

    [Fact]
    [DisplayName("别名直接调用：按真实工具执行，不误判为客户端工具整轮透传")]
    public async Task DirectAliasCall_IsExecutedInsteadOfPassthrough()
    {
        var inner = new ScriptedClient();
        inner.Enqueue(ToolRound(null, ("c1", "old_echo", "{}")));
        inner.Enqueue(Final("done"));
        var calls = 0;
        var registry = new ToolRegistry();
        registry.AddTool("echo", (_, _, _) =>
        {
            calls++;
            return Task.FromResult("echo ok");
        }, "回显");
        registry.AddToolAlias("old_echo", "echo");
        using var client = new ToolChatClient(inner, registry);

        var response = await client.GetResponseAsync(NewRequest());

        Assert.Equal("done", response.Text);
        Assert.Equal(1, calls);
        Assert.Equal(ToolLoopStopReason.Completed, Assert.IsType<ChatResponse>(response).ToolRun!.StopReason);
        Assert.Equal(2, inner.MessageSnapshots.Count);
    }

    [Fact]
    [DisplayName("直调别名审批：自定义策略按正式名称 Deny 时不得执行")]
    public async Task DirectAlias_UsesCanonicalTargetForApprovalTier()
    {
        var inner = new ScriptedClient();
        inner.Enqueue(ToolRound(null, ("c1", "wf_alias", "{}")));
        inner.Enqueue(Final("done"));
        var writes = 0;
        var registry = new ToolRegistry();
        registry.AddTool("write_file", (_, _, _) =>
        {
            writes++;
            return Task.FromResult("written");
        }, "写入");
        registry.AddToolAlias("wf_alias", "write_file");
        var policy = new DenyWritePolicy();
        using var client = new ToolChatClient(inner, registry)
        {
            ApprovalPolicy = policy,
            SelectedTools = new HashSet<String>(StringComparer.OrdinalIgnoreCase) { "write_file" },
        };

        var response = await client.GetResponseAsync(NewRequest());

        Assert.Equal("done", response.Text);
        Assert.Equal(0, writes);
        Assert.Contains("write_file", policy.TierQueries);
        Assert.DoesNotContain("wf_alias", policy.TierQueries);
        Assert.Contains(inner.MessageSnapshots[1], m => m.Role == "tool" && (m.Content as String)?.Contains("PERMISSION_DENIED") == true);
    }

    [Fact]
    [DisplayName("直调目标：Output schema 校验与 ToolException 多受众仍生效")]
    public async Task DirectTarget_PreservesValidationAndAudiences()
    {
        var provider = new TargetProvider();
        var executor = new ToolExecutor();

        var invalidContext = new ToolCallContext();
        var invalidResult = await executor.ExecuteAsync(new ToolExecutionRequest
        {
            ToolName = "invalid_output",
            ArgumentsJson = "{}",
            Context = invalidContext,
            ToolMap = new Dictionary<String, IToolProvider>(StringComparer.OrdinalIgnoreCase) { ["invalid_output"] = provider },
            Providers = [provider],
        });
        Assert.True(invalidResult.IsError);
        Assert.Contains("INVALID_TOOL_OUTPUT", ToolResultProjection.ProjectLlm(invalidResult, "invalid_output"));
        Assert.Equal(1, provider.InvalidOutputCalls);

        var errorContext = new ToolCallContext();
        var errorResult = await executor.ExecuteAsync(new ToolExecutionRequest
        {
            ToolName = "throwing",
            ArgumentsJson = "{}",
            Context = errorContext,
            ToolMap = new Dictionary<String, IToolProvider>(StringComparer.OrdinalIgnoreCase) { ["throwing"] = provider },
            Providers = [provider],
        });
        Assert.True(errorResult.IsError);
        Assert.Equal("友好失败", ToolResultProjection.ProjectUser(errorResult));
        Assert.DoesNotContain("技术恢复建议", ToolResultProjection.ProjectUser(errorResult)!);
        Assert.Contains("技术恢复建议", ToolResultProjection.ProjectLlm(errorResult, "throwing"));
        Assert.Equal(1, provider.StructuredErrorCalls);
    }

    [Fact]
    [DisplayName("直调熔断：工具异常按目标计次，达阈值后只阻断该工具，其他工具仍可调用")]
    public async Task DirectTargetFailure_TripsOnlyTargetCircuitBreaker()
    {
        var inner = new ScriptedClient();
        inner.Enqueue(ToolRound(null, ("c1", "crashing", "{}")));
        // 第二次参数不同，避免被“同参失败跨轮拦截”挡在前面，真正读到目标熔断器状态。
        inner.Enqueue(ToolRound(null, ("c2", "crashing", "{\"attempt\":2}")));
        inner.Enqueue(ToolRound(null, ("c3", "ok", "{}")));
        inner.Enqueue(Final("done"));
        var provider = new TargetProvider();
        using var client = new ToolChatClient(inner, provider)
        {
            FailureThreshold = 1,
            CooldownSeconds = 60,
            SelectedTools = new HashSet<String>(StringComparer.OrdinalIgnoreCase) { "crashing", "ok" },
        };

        var response = await client.GetResponseAsync(NewRequest());

        Assert.Equal("done", response.Text);
        Assert.Equal(1, provider.CrashCalls);
        Assert.Equal(1, provider.OkCalls);
        Assert.Contains(inner.MessageSnapshots[2], m => m.Role == "tool" && (m.Content as String)?.Contains("CIRCUIT_OPEN") == true);
    }

    [Fact]
    [DisplayName("观察者快照：累计全部工具历史，连续失败轮在升级轮仍报告阈值")]
    public async Task Observer_GetsCumulativeHistoryAndActualFailureRounds()
    {
        var inner = new ScriptedClient();
        inner.Enqueue(ToolRound(null, ("c1", "test_tool", "{\"v\":1}")));
        inner.Enqueue(ToolRound(null, ("c2", "test_tool", "{\"v\":2}")));
        inner.Enqueue(Final("done"));
        var observer = new RecordingObserver();
        using var client = new ToolChatClient(inner, new EchoProvider { Fail = true })
        {
            EscalationThreshold = 2,
        };
        client.ToolObservers.Add(observer);

        await client.GetResponseAsync(NewRequest());

        Assert.Equal(2, observer.States.Count);
        Assert.Single(observer.States[0].ToolCallHistory);
        Assert.Equal(1, observer.States[0].ConsecutiveFailureRounds);
        Assert.Equal(2, observer.States[1].ToolCallHistory.Count);
        Assert.Equal(2, observer.States[1].ConsecutiveFailureRounds);
    }
}
