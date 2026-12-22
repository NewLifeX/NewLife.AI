#nullable enable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Agents;
using NewLife.AI.Clients;
using NewLife.AI.Models;
using NewLife.AI.Services;
using NewLife.AI.Tools;
using NewLife.Serialization;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>call_tool 目标级审批测试：按真实目标工具定档、请求审批与延迟审批。</summary>
[DisplayName("call_tool 目标级审批")]
public class CallToolApprovalTests
{
    private const String DispatchArgs = "{\"name\":\"write_file\",\"arguments\":{\"path\":\"a.txt\"}}";

    [Fact]
    [DisplayName("解析目标：普通工具保持原名与原参数")]
    public void Resolve_NormalTool_Unchanged()
    {
        var (name, args) = ToolApprovalTargetResolver.Resolve("read_file", "{\"path\":\"a.txt\"}");

        Assert.Equal("read_file", name);
        Assert.Equal("{\"path\":\"a.txt\"}", args);
    }

    [Fact]
    [DisplayName("解析目标：call_tool 对象参数取出目标工具与目标参数")]
    public void Resolve_CallTool_ObjectArguments()
    {
        var (name, args) = ToolApprovalTargetResolver.Resolve("call_tool", DispatchArgs);

        Assert.Equal("write_file", name);
        var parsed = JsonParser.Decode(args!);
        Assert.NotNull(parsed);
        Assert.Equal("a.txt", parsed!["path"]?.ToString());
    }

    [Fact]
    [DisplayName("解析目标：call_tool 字符串参数按原 JSON 取出")]
    public void Resolve_CallTool_StringArguments()
    {
        var (name, args) = ToolApprovalTargetResolver.Resolve("call_tool", "{\"name\":\"write_file\",\"arguments\":\"{\\\"path\\\":\\\"a.txt\\\"}\"}");

        Assert.Equal("write_file", name);
        Assert.Equal("{\"path\":\"a.txt\"}", args);
    }

    [Fact]
    [DisplayName("解析目标：参数键名忽略大小写，arguments 缺省为空对象")]
    public void Resolve_CallTool_CaseInsensitiveKeys_AndDefaultArguments()
    {
        var (name, args) = ToolApprovalTargetResolver.Resolve("CALL_TOOL", "{\"Name\":\" write_file \",\"Arguments\":{\"path\":\"a.txt\"}}");
        Assert.Equal("write_file", name);
        Assert.Equal("a.txt", JsonParser.Decode(args!)!["path"]?.ToString());

        var (name2, args2) = ToolApprovalTargetResolver.Resolve("call_tool", "{\"name\":\"write_file\"}");
        Assert.Equal("write_file", name2);
        Assert.Equal("{}", args2);
    }

    [Theory]
    [DisplayName("解析目标：缺名、自调用或非法 JSON 时保守回退调度器本身")]
    [InlineData("{\"arguments\":{}}")]
    [InlineData("{\"name\":\"call_tool\",\"arguments\":{}}")]
    [InlineData("not json")]
    [InlineData("")]
    public void Resolve_CallTool_Unresolvable_FallsBack(String arguments)
    {
        var (name, args) = ToolApprovalTargetResolver.Resolve("call_tool", arguments);

        Assert.Equal("call_tool", name);
        Assert.Equal(arguments, args);
    }

    [Fact]
    [DisplayName("执行器：call_tool 按目标工具的档位与参数请求审批")]
    public async Task Executor_CallTool_ApprovesByTarget()
    {
        var provider = new RecordingProvider();
        var policy = new RecordingApprovalPolicy(name => name == "write_file" ? ToolApprovalTier.Ask : ToolApprovalTier.Allow);
        var executor = new ToolExecutor();

        var result = await executor.ExecuteAsync(new ToolExecutionRequest
        {
            ToolName = "call_tool",
            ArgumentsJson = DispatchArgs,
            ToolMap = new Dictionary<String, IToolProvider>(StringComparer.OrdinalIgnoreCase) { ["call_tool"] = provider },
            Providers = [provider],
            ApprovalPolicy = policy,
        });

        Assert.False(result.IsError);
        Assert.Equal(["write_file"], policy.TierQueries);
        var request = Assert.Single(policy.ApprovalRequests);
        Assert.Equal("write_file", request.ToolName);
        Assert.Equal("a.txt", JsonParser.Decode(request.ArgumentsJson!)!["path"]?.ToString());
        var call = Assert.Single(provider.Calls);
        Assert.Equal("call_tool", call.ToolName);
        Assert.Equal(DispatchArgs, call.Arguments);
    }

    [Fact]
    [DisplayName("执行器：call_tool 目标工具被拒绝时不调用提供者并报告目标名")]
    public async Task Executor_CallTool_DenyTarget_SkipsProvider()
    {
        var provider = new RecordingProvider();
        var policy = new RecordingApprovalPolicy(name => name == "write_file" ? ToolApprovalTier.Deny : ToolApprovalTier.Allow);
        var executor = new ToolExecutor();

        var result = await executor.ExecuteAsync(new ToolExecutionRequest
        {
            ToolName = "call_tool",
            ArgumentsJson = DispatchArgs,
            ToolMap = new Dictionary<String, IToolProvider>(StringComparer.OrdinalIgnoreCase) { ["call_tool"] = provider },
            Providers = [provider],
            ApprovalPolicy = policy,
        });

        Assert.True(result.IsError);
        Assert.Equal(["write_file"], policy.TierQueries);
        Assert.Empty(policy.ApprovalRequests);
        Assert.Empty(provider.Calls);
        var text = ToolResultProjection.ProjectLlm(result, "call_tool");
        Assert.Contains("PERMISSION_DENIED", text);
        Assert.Contains("write_file", text);
    }

    [Fact]
    [DisplayName("执行器：call_tool 目标是只读工具时按目标放行、不再弹审批")]
    public async Task Executor_CallTool_ReadOnlyTarget_AllowsWithoutApproval()
    {
        var provider = new RecordingProvider();
        var policy = new RecordingApprovalPolicy(name => name is "read_file" or "call_tool" ? ToolApprovalTier.Allow : ToolApprovalTier.Ask);
        var executor = new ToolExecutor();

        var result = await executor.ExecuteAsync(new ToolExecutionRequest
        {
            ToolName = "call_tool",
            ArgumentsJson = "{\"name\":\"read_file\",\"arguments\":{\"path\":\"a.txt\"}}",
            ToolMap = new Dictionary<String, IToolProvider>(StringComparer.OrdinalIgnoreCase) { ["call_tool"] = provider },
            Providers = [provider],
            ApprovalPolicy = policy,
        });

        Assert.False(result.IsError);
        Assert.Equal(["read_file"], policy.TierQueries);
        Assert.Empty(policy.ApprovalRequests);
        Assert.Single(provider.Calls);
    }

    [Fact]
    [DisplayName("延迟审批：call_tool 按目标工具生成审批单，批准后从消息恢复执行")]
    public async Task DeferredApproval_CallTool_RecordsTargetAndResumes()
    {
        var inner = new ScriptedClient();
        inner.Enqueue(ToolRound("c1", "call_tool", DispatchArgs));
        inner.Enqueue(Final("done"));
        var provider = new RecordingProvider();
        // 外层调度器不单独定档：如果仍按入口名查询会直接 Deny，从而暴露未按目标审批
        var approval = new RecordingDeferredApprovalProvider(name => name == "call_tool" ? ToolApprovalTier.Deny : name == "write_file" ? ToolApprovalTier.Ask : ToolApprovalTier.Allow);

        using var first = new ToolChatClient(inner, provider)
        {
            ApprovalProvider = approval,
            DeferApprovals = true,
        };
        var firstResponse = await first.GetResponseAsync(NewRequest());
        var firstRun = Assert.IsType<ChatResponse>(firstResponse).ToolRun!;

        Assert.Equal(ToolLoopStopReason.WaitingForApproval, firstRun.StopReason);
        var pending = Assert.Single(firstRun.PendingApprovals);
        Assert.Equal("write_file", pending.ToolName);
        Assert.Equal(ToolCallId, pending.ToolCallId);
        Assert.Equal("a.txt", JsonParser.Decode(pending.Arguments!)!["path"]?.ToString());
        Assert.Empty(provider.Calls);
        Assert.Equal(["write_file"], approval.TierQueries);
        var deferred = Assert.Single(approval.DeferredRequests);
        Assert.Equal("write_file", deferred.ToolName);
        Assert.Equal("a.txt", JsonParser.Decode(deferred.ArgumentsJson!)!["path"]?.ToString());

        using var second = new ToolChatClient(inner, provider)
        {
            ApprovalProvider = approval,
            DeferApprovals = true,
            PendingApprovals = firstRun.PendingApprovals,
            ApprovalResponses = [new ToolApprovalResponse { RequestId = pending.Id, Approved = true }],
        };
        var secondResponse = await second.GetResponseAsync(new ChatRequest { Model = "test", Messages = firstRun.Messages });
        var secondRun = Assert.IsType<ChatResponse>(secondResponse).ToolRun!;

        Assert.Equal("done", secondResponse.Text);
        Assert.Equal(ToolLoopStopReason.Completed, secondRun.StopReason);
        Assert.Empty(secondRun.PendingApprovals);
        var call = Assert.Single(provider.Calls);
        Assert.Equal("call_tool", call.ToolName);
        Assert.Equal(DispatchArgs, call.Arguments);
    }

    [Fact]
    [DisplayName("延迟审批：同轮只读调用与待审批调用一起恢复，响应未齐时整轮不执行")]
    public async Task DeferredApproval_MixedCalls_WaitsThenExecutesWholeRound()
    {
        var inner = new ScriptedClient();
        inner.Enqueue(MultiToolRound(
            ("r1", "read_file", "{\"path\":\"a.txt\"}"),
            ("w1", "call_tool", DispatchArgs)));
        inner.Enqueue(Final("done"));
        var provider = new RecordingProvider();
        var approval = new RecordingDeferredApprovalProvider(name => name switch
        {
            "read_file" => ToolApprovalTier.Allow,
            "write_file" => ToolApprovalTier.Ask,
            "call_tool" => ToolApprovalTier.Deny,
            _ => ToolApprovalTier.Allow,
        });

        using var first = new ToolChatClient(inner, provider)
        {
            ApprovalProvider = approval,
            DeferApprovals = true,
        };
        var firstRun = Assert.IsType<ChatResponse>(await first.GetResponseAsync(NewRequest())).ToolRun!;
        var pending = Assert.Single(firstRun.PendingApprovals);
        Assert.Equal("write_file", pending.ToolName);
        Assert.Equal("w1", pending.ToolCallId);
        Assert.Empty(provider.Calls);

        // 尚未收到批复时再次恢复：仍整轮等待，只读调用也不能先执行
        using var waiting = new ToolChatClient(inner, provider)
        {
            ApprovalProvider = approval,
            DeferApprovals = true,
            PendingApprovals = firstRun.PendingApprovals,
        };
        var waitingRun = Assert.IsType<ChatResponse>(await waiting.GetResponseAsync(new ChatRequest { Model = "test", Messages = firstRun.Messages })).ToolRun!;
        Assert.Equal(ToolLoopStopReason.WaitingForApproval, waitingRun.StopReason);
        Assert.Single(waitingRun.PendingApprovals);
        Assert.Empty(provider.Calls);

        // 批复到达后：按原调用顺序执行只读调用与被批准的写工具，并补齐整轮工具结果
        using var resumed = new ToolChatClient(inner, provider)
        {
            ApprovalProvider = approval,
            DeferApprovals = true,
            PendingApprovals = waitingRun.PendingApprovals,
            ApprovalResponses = [new ToolApprovalResponse { RequestId = pending.Id, Approved = true }],
        };
        var response = await resumed.GetResponseAsync(new ChatRequest { Model = "test", Messages = firstRun.Messages });
        var run = Assert.IsType<ChatResponse>(response).ToolRun!;

        Assert.Equal("done", response.Text);
        Assert.Equal(ToolLoopStopReason.Completed, run.StopReason);
        Assert.Empty(run.PendingApprovals);
        Assert.Equal(["read_file", "call_tool"], provider.Calls.Select(c => c.ToolName).ToArray());
        Assert.Contains(run.Messages, m => m.Role == "tool" && m.ToolCallId == "r1");
        Assert.Contains(run.Messages, m => m.Role == "tool" && m.ToolCallId == "w1");
    }

    [Fact]
    [DisplayName("恢复校验：审批单记录的目标与实际调用不一致时不执行")]
    public async Task DeferredApproval_TargetMismatch_DoesNotExecute()
    {
        var inner = new ScriptedClient();
        inner.Enqueue(ToolRound("c1", "call_tool", DispatchArgs));
        inner.Enqueue(Final("done"));
        var provider = new RecordingProvider();
        var approval = new RecordingDeferredApprovalProvider(name => name == "write_file" ? ToolApprovalTier.Ask : ToolApprovalTier.Deny);

        using var first = new ToolChatClient(inner, provider)
        {
            ApprovalProvider = approval,
            DeferApprovals = true,
        };
        var firstRun = Assert.IsType<ChatResponse>(await first.GetResponseAsync(NewRequest())).ToolRun!;
        var pending = Assert.Single(firstRun.PendingApprovals);
        var tampered = new ToolApprovalRequest
        {
            Id = pending.Id,
            ToolCallId = pending.ToolCallId,
            ToolName = "read_file",
            Arguments = "{}",
        };

        using var resumed = new ToolChatClient(inner, provider)
        {
            ApprovalProvider = approval,
            DeferApprovals = true,
            PendingApprovals = [tampered],
            ApprovalResponses = [new ToolApprovalResponse { RequestId = pending.Id, Approved = true }],
        };
        var response = await resumed.GetResponseAsync(new ChatRequest { Model = "test", Messages = firstRun.Messages });
        var run = Assert.IsType<ChatResponse>(response).ToolRun!;

        Assert.Equal("done", response.Text);
        Assert.Equal(ToolLoopStopReason.Completed, run.StopReason);
        Assert.Empty(provider.Calls);
    }

    private const String ToolCallId = "c1";

    private static ChatRequest NewRequest() => new()
    {
        Model = "test",
        Messages = [new ChatMessage { Role = "user", Content = "测试" }],
    };

    private static ChatResponse ToolRound(String id, String toolName, String arguments)
    {
        var response = new ChatResponse { Object = "chat.completion" };
        var choice = response.Add(null, null, FinishReason.ToolCalls);
        choice.Message = new ChatMessage
        {
            Role = "assistant",
            ToolCalls =
            [
                new ToolCall
                {
                    Id = id,
                    Type = "function",
                    Function = new FunctionCall { Name = toolName, Arguments = arguments },
                }
            ],
        };
        return response;
    }

    private static ChatResponse Final(String text)
    {
        var response = new ChatResponse { Object = "chat.completion" };
        response.Add(text, null, FinishReason.Stop);
        return response;
    }

    private static ChatResponse MultiToolRound(params (String Id, String Name, String Arguments)[] calls)
    {
        var response = new ChatResponse { Object = "chat.completion" };
        var choice = response.Add(null, null, FinishReason.ToolCalls);
        choice.Message = new ChatMessage
        {
            Role = "assistant",
            ToolCalls = calls.Select(c => new ToolCall
            {
                Id = c.Id,
                Type = "function",
                Function = new FunctionCall { Name = c.Name, Arguments = c.Arguments },
            }).ToList(),
        };
        return response;
    }

    private sealed class ScriptedClient : IChatClient
    {
        private readonly Queue<IChatResponse> _responses = new();

        public void Enqueue(IChatResponse response) => _responses.Enqueue(response);

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(_responses.Dequeue());

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            yield return _responses.Dequeue();
            await Task.CompletedTask;
        }

        public void Dispose() { }
    }

    private sealed class RecordingProvider : IToolProvider
    {
        public List<(String ToolName, String? Arguments)> Calls { get; } = [];

        public IList<ChatTool> GetTools(ISet<String>? filterNames = null)
            => new[] { "call_tool", "write_file", "read_file" }.Select(n => new ChatTool
            {
                Type = "function",
                Function = new FunctionDefinition { Name = n, Description = n },
            }).ToList();

        public Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
        {
            Calls.Add((toolName, arguments));
            return Task.FromResult<IToolResult>(new ToolResult("ok"));
        }
    }

    private sealed class RecordingApprovalPolicy(Func<String, ToolApprovalTier> getTier) : IStepToolApprovalPolicy
    {
        public List<String> TierQueries { get; } = [];
        public List<(String ToolName, String? ArgumentsJson)> ApprovalRequests { get; } = [];

        public ToolApprovalTier GetToolTier(String toolName)
        {
            TierQueries.Add(toolName);
            return getTier(toolName);
        }

        public Task<ToolApprovalResult> RequestApprovalAsync(String toolName, String? argumentsJson, CancellationToken cancellationToken = default)
        {
            ApprovalRequests.Add((toolName, argumentsJson));
            return Task.FromResult(ToolApprovalResult.Allow);
        }

        public Task<ToolApprovalRequest?> CreateDeferredApprovalAsync(String toolName, String? argumentsJson, CancellationToken cancellationToken = default)
            => Task.FromResult<ToolApprovalRequest?>(new ToolApprovalRequest { Id = "approval-1", ToolName = toolName, Arguments = argumentsJson });
    }

    private sealed class RecordingDeferredApprovalProvider(Func<String, ToolApprovalTier> getTier) : IToolApprovalProvider, IToolTierProvider, IDeferredToolApprovalProvider
    {
        public List<String> TierQueries { get; } = [];
        public List<(String ToolName, String? ArgumentsJson)> DeferredRequests { get; } = [];

        public ToolApprovalTier GetToolTier(String toolName)
        {
            TierQueries.Add(toolName);
            return getTier(toolName);
        }

        public Task<ToolApprovalResult> RequestApprovalAsync(String toolName, String? argumentsJson, CancellationToken cancellationToken = default)
            => Task.FromResult(ToolApprovalResult.Deny);

        public Task<ToolApprovalRequest?> CreateApprovalRequestAsync(String toolName, String? argumentsJson, CancellationToken cancellationToken = default)
        {
            DeferredRequests.Add((toolName, argumentsJson));
            return Task.FromResult<ToolApprovalRequest?>(new ToolApprovalRequest
            {
                Id = "approval-1",
                ToolName = toolName,
                Arguments = argumentsJson,
            });
        }
    }
}
