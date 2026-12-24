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
using NewLife.AI.Tools;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>延迟审批恢复回归：恢复时重新执行当前策略与普通调用治理，不能成为绕过旁路。</summary>
[DisplayName("延迟审批恢复治理回归测试")]
public class ToolApprovalResumeRegressionTests
{
    private sealed class ScriptedClient : IChatClient
    {
        private readonly Queue<IChatResponse> _responses = new();

        public void Enqueue(IChatResponse response) => _responses.Enqueue(response);

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(_responses.Dequeue());

        public IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public void Dispose() { }
    }

    private sealed class CountingTools
    {
        public Int32 ReadCalls;
        public Int32 WriteCalls;
        public List<String?> WriteArguments { get; } = [];

        public ToolRegistry CreateRegistry()
        {
            var registry = new ToolRegistry();
            registry.AddTool("read_file", (_, _, _) =>
            {
                ReadCalls++;
                return Task.FromResult("read ok");
            }, "读取文件");
            registry.AddTool("write_file", (arguments, _, _) =>
            {
                WriteCalls++;
                WriteArguments.Add(arguments);
                return Task.FromResult("write ok");
            }, "写入文件");
            return registry;
        }
    }

    private sealed class ToggleDeferredApprovalProvider : IToolApprovalProvider, IToolTierProvider, IDeferredToolApprovalProvider
    {
        private Int32 _requestCount;

        public Func<String, ToolApprovalTier> Tier { get; set; } = _ => ToolApprovalTier.Ask;

        public ToolApprovalTier GetToolTier(String toolName) => Tier(toolName);

        public Task<ToolApprovalResult> RequestApprovalAsync(String toolName, String? argumentsJson, CancellationToken cancellationToken = default)
            => Task.FromResult(ToolApprovalResult.Deny);

        public Task<ToolApprovalRequest?> CreateApprovalRequestAsync(String toolName, String? argumentsJson, CancellationToken cancellationToken = default)
        {
            _requestCount++;
            return Task.FromResult<ToolApprovalRequest?>(new ToolApprovalRequest
            {
                Id = $"approval-{_requestCount}",
                ToolName = toolName,
                Arguments = argumentsJson,
            });
        }
    }

    private sealed class TighteningApprovalProvider : IToolApprovalProvider, IToolTierProvider
    {
        public Func<String, ToolApprovalTier> Tier { get; set; } = _ => ToolApprovalTier.Ask;

        public ToolApprovalTier GetToolTier(String toolName) => Tier(toolName);

        public Task<ToolApprovalResult> RequestApprovalAsync(String toolName, String? argumentsJson, CancellationToken cancellationToken = default)
        {
            // 用户在等待期间批准，但管理员已把该工具收紧为 Deny；批准不能越过当前硬阻断。
            Tier = _ => ToolApprovalTier.Deny;
            return Task.FromResult(ToolApprovalResult.Allow);
        }
    }

    private static ChatResponse ToolRound(params (String Id, String Name, String Arguments)[] calls)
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

    private static ChatResponse Final(String text)
    {
        var response = new ChatResponse { Object = "chat.completion" };
        response.Add(text, null, FinishReason.Stop);
        return response;
    }

    private static ChatRequest NewRequest() => new()
    {
        Model = "test",
        Messages = [new ChatMessage { Role = "user", Content = "测试" }],
    };

    [Fact]
    [DisplayName("恢复时策略收紧为 Deny：已批准的写工具也不得执行")]
    public async Task Resume_CurrentDeny_BlocksPreviouslyApprovedTool()
    {
        var inner = new ScriptedClient();
        inner.Enqueue(ToolRound(("w1", "write_file", "{\"path\":\"a.txt\"}")));
        inner.Enqueue(Final("done"));
        var tools = new CountingTools();
        var registry = tools.CreateRegistry();
        var approval = new ToggleDeferredApprovalProvider
        {
            Tier = name => name == "write_file" ? ToolApprovalTier.Ask : ToolApprovalTier.Allow,
        };

        using var first = new ToolChatClient(inner, registry) { ApprovalProvider = approval, DeferApprovals = true };
        var firstRun = Assert.IsType<ChatResponse>(await first.GetResponseAsync(NewRequest())).ToolRun!;
        var pending = Assert.Single(firstRun.PendingApprovals);
        Assert.Equal(0, tools.WriteCalls);

        approval.Tier = name => name == "write_file" ? ToolApprovalTier.Deny : ToolApprovalTier.Allow;
        using var second = new ToolChatClient(inner, registry)
        {
            ApprovalProvider = approval,
            DeferApprovals = true,
            PendingApprovals = firstRun.PendingApprovals,
            ApprovalResponses = [new ToolApprovalResponse { RequestId = pending.Id, Approved = true }],
        };
        var response = await second.GetResponseAsync(new ChatRequest { Model = "test", Messages = firstRun.Messages });
        var secondRun = Assert.IsType<ChatResponse>(response).ToolRun!;

        Assert.Equal(0, tools.WriteCalls);
        Assert.Equal(ToolLoopStopReason.Completed, secondRun.StopReason);
        Assert.Equal("done", response.Text);
        Assert.Contains(secondRun.Messages, m => m.Role == "tool" && (m.Content as String)?.Contains("PERMISSION_DENIED") == true);
    }

    [Fact]
    [DisplayName("恢复同轮重复调用：只执行第一个，第二个按去重治理跳过")]
    public async Task Resume_SameRoundDuplicates_AreSkipped()
    {
        var inner = new ScriptedClient();
        inner.Enqueue(ToolRound(
            ("r1", "read_file", "{\"path\":\"a.txt\"}"),
            ("r2", "read_file", "{\"path\":\"a.txt\"}"),
            ("w1", "write_file", "{\"path\":\"b.txt\"}")));
        inner.Enqueue(Final("done"));
        var tools = new CountingTools();
        var registry = tools.CreateRegistry();
        var approval = new ToggleDeferredApprovalProvider
        {
            Tier = name => name == "write_file" ? ToolApprovalTier.Ask : ToolApprovalTier.Allow,
        };

        using var first = new ToolChatClient(inner, registry) { ApprovalProvider = approval, DeferApprovals = true };
        var firstRun = Assert.IsType<ChatResponse>(await first.GetResponseAsync(NewRequest())).ToolRun!;
        var pending = Assert.Single(firstRun.PendingApprovals);
        Assert.Equal(0, tools.ReadCalls);
        Assert.Equal(0, tools.WriteCalls);

        using var second = new ToolChatClient(inner, registry)
        {
            ApprovalProvider = approval,
            DeferApprovals = true,
            PendingApprovals = firstRun.PendingApprovals,
            ApprovalResponses = [new ToolApprovalResponse { RequestId = pending.Id, Approved = true }],
        };
        var response = await second.GetResponseAsync(new ChatRequest { Model = "test", Messages = firstRun.Messages });
        var secondRun = Assert.IsType<ChatResponse>(response).ToolRun!;

        Assert.Equal("done", response.Text);
        Assert.Equal(ToolLoopStopReason.Completed, secondRun.StopReason);
        Assert.Equal(1, tools.ReadCalls);
        Assert.Equal(1, tools.WriteCalls);
    }

    [Fact]
    [DisplayName("恢复轮首个同名调用计入 MaxRepeatedCalls，下一轮重复调用被拒绝")]
    public async Task Resume_CountsTowardsMaxRepeatedCalls()
    {
        var inner = new ScriptedClient();
        inner.Enqueue(ToolRound(
            ("r1", "read_file", "{\"path\":\"a.txt\"}"),
            ("w1", "write_file", "{\"path\":\"b.txt\"}")));
        inner.Enqueue(ToolRound(("r2", "read_file", "{\"path\":\"a.txt\"}")));
        inner.Enqueue(Final("done"));
        var tools = new CountingTools();
        var registry = tools.CreateRegistry();
        var approval = new ToggleDeferredApprovalProvider
        {
            Tier = name => name == "write_file" ? ToolApprovalTier.Ask : ToolApprovalTier.Allow,
        };

        using var first = new ToolChatClient(inner, registry) { ApprovalProvider = approval, DeferApprovals = true };
        var firstRun = Assert.IsType<ChatResponse>(await first.GetResponseAsync(NewRequest())).ToolRun!;
        var pending = Assert.Single(firstRun.PendingApprovals);

        using var second = new ToolChatClient(inner, registry)
        {
            ApprovalProvider = approval,
            DeferApprovals = true,
            Budget = new RunBudget { MaxRepeatedCalls = 1 },
            PendingApprovals = firstRun.PendingApprovals,
            ApprovalResponses = [new ToolApprovalResponse { RequestId = pending.Id, Approved = true }],
        };
        var response = await second.GetResponseAsync(new ChatRequest { Model = "test", Messages = firstRun.Messages });
        var secondRun = Assert.IsType<ChatResponse>(response).ToolRun!;

        Assert.Equal("done", response.Text);
        Assert.Equal(1, tools.ReadCalls);
        Assert.Equal(1, tools.WriteCalls);
        Assert.Equal(1, secondRun.RejectedCalls);
        Assert.Contains(secondRun.Steps, s => s.ToolName == "read_file" && s.IsError);
    }

    [Fact]
    [DisplayName("旧检查点审批单缺少 ToolCallId：可按目标唯一匹配并正常恢复")]
    public async Task Resume_LegacyPendingWithoutToolCallId_StillMatchesTarget()
    {
        var inner = new ScriptedClient();
        inner.Enqueue(ToolRound(("w1", "write_file", "{\"path\":\"a.txt\"}")));
        inner.Enqueue(Final("done"));
        var tools = new CountingTools();
        var registry = tools.CreateRegistry();
        var approval = new ToggleDeferredApprovalProvider
        {
            Tier = name => name == "write_file" ? ToolApprovalTier.Ask : ToolApprovalTier.Allow,
        };

        using var first = new ToolChatClient(inner, registry) { ApprovalProvider = approval, DeferApprovals = true };
        var firstRun = Assert.IsType<ChatResponse>(await first.GetResponseAsync(NewRequest())).ToolRun!;
        var pending = Assert.Single(firstRun.PendingApprovals);

        using var second = new ToolChatClient(inner, registry)
        {
            ApprovalProvider = approval,
            DeferApprovals = true,
            PendingApprovals =
            [
                new ToolApprovalRequest
                {
                    Id = pending.Id,
                    ToolName = pending.ToolName,
                    ToolCallId = null,
                    Arguments = pending.Arguments,
                },
            ],
            ApprovalResponses = [new ToolApprovalResponse { RequestId = pending.Id, Approved = true }],
        };
        var response = await second.GetResponseAsync(new ChatRequest { Model = "test", Messages = firstRun.Messages });
        var secondRun = Assert.IsType<ChatResponse>(response).ToolRun!;

        Assert.Equal("done", response.Text);
        Assert.Equal(1, tools.WriteCalls);
        Assert.Empty(secondRun.PendingApprovals);
    }

    [Fact]
    [DisplayName("审批响应只按审批单编号匹配：工具调用编号碰撞另一审批单 Id 时不能借用其批准")]
    public async Task Resume_ResponseIdCollidingWithOtherToolCallId_UsesOwnResponse()
    {
        var inner = new ScriptedClient();
        // 第二个工具调用编号恰为第一个审批请求的编号 approval-1；两者本身不重复。
        inner.Enqueue(ToolRound(
            ("w1", "write_file", "{\"path\":\"a.txt\"}"),
            ("approval-1", "write_file", "{\"path\":\"b.txt\"}")));
        inner.Enqueue(Final("done"));
        var tools = new CountingTools();
        var registry = tools.CreateRegistry();
        var approval = new ToggleDeferredApprovalProvider
        {
            Tier = name => name == "write_file" ? ToolApprovalTier.Ask : ToolApprovalTier.Allow,
        };

        using var first = new ToolChatClient(inner, registry) { ApprovalProvider = approval, DeferApprovals = true };
        var firstRun = Assert.IsType<ChatResponse>(await first.GetResponseAsync(NewRequest())).ToolRun!;
        Assert.Equal(2, firstRun.PendingApprovals.Count);
        var firstApproval = firstRun.PendingApprovals.Single(p => p.ToolCallId == "w1");
        var secondApproval = firstRun.PendingApprovals.Single(p => p.ToolCallId == "approval-1");
        Assert.Equal("approval-1", firstApproval.Id);
        Assert.Equal("approval-2", secondApproval.Id);

        using var second = new ToolChatClient(inner, registry)
        {
            ApprovalProvider = approval,
            DeferApprovals = true,
            PendingApprovals = firstRun.PendingApprovals,
            ApprovalResponses =
            [
                new ToolApprovalResponse { RequestId = firstApproval.Id, Approved = true },
                new ToolApprovalResponse { RequestId = secondApproval.Id, Approved = false, Reason = "reject b" },
            ],
        };
        var response = await second.GetResponseAsync(new ChatRequest { Model = "test", Messages = firstRun.Messages });

        Assert.Equal("done", response.Text);
        Assert.Equal(1, tools.WriteCalls);
        var executedArgs = Assert.Single(tools.WriteArguments);
        Assert.Contains("a.txt", executedArgs);
        var run = Assert.IsType<ChatResponse>(response).ToolRun!;
        Assert.Contains(run.Messages, m => m.Role == "tool" && (m.Content as String)?.Contains("USER_DENIED") == true);
    }

    [Fact]
    [DisplayName("当场审批等待期间策略收紧为 Deny：批准后也不执行写工具")]
    public async Task ImmediateApproval_TightenedToDeny_DoesNotExecuteTool()
    {
        var inner = new ScriptedClient();
        inner.Enqueue(ToolRound(("w1", "write_file", "{\"path\":\"a.txt\"}")));
        inner.Enqueue(Final("done"));
        var tools = new CountingTools();
        var registry = tools.CreateRegistry();
        var approval = new TighteningApprovalProvider
        {
            Tier = name => name == "write_file" ? ToolApprovalTier.Ask : ToolApprovalTier.Allow,
        };
        using var client = new ToolChatClient(inner, registry)
        {
            ApprovalProvider = approval,
            DeferApprovals = false,
        };

        var response = await client.GetResponseAsync(NewRequest());
        var run = Assert.IsType<ChatResponse>(response).ToolRun!;

        Assert.Equal(0, tools.WriteCalls);
        Assert.Contains(run.Messages, m => m.Role == "tool" && (m.Content as String)?.Contains("PERMISSION_DENIED") == true);
    }
}
