#nullable enable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NewLife;
using NewLife.AI.Agents;
using NewLife.AI.Clients;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>审批参数绑定回归：恢复时执行参数必须与用户审批时看到的参数结构化等价</summary>
[DisplayName("延迟审批参数绑定回归测试")]
public class ToolApprovalArgumentBindingTests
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
        public Int32 WriteCalls;

        public ToolRegistry CreateRegistry()
        {
            var registry = new ToolRegistry();
            registry.AddTool("write_file", (_, _, _) =>
            {
                WriteCalls++;
                return Task.FromResult("write ok");
            }, "写入文件");
            return registry;
        }
    }

    private sealed class DeferredApprovalProvider : IToolApprovalProvider, IToolTierProvider, IDeferredToolApprovalProvider
    {
        public ToolApprovalTier GetToolTier(String toolName) => ToolApprovalTier.Ask;

        public Task<ToolApprovalResult> RequestApprovalAsync(String toolName, String? argumentsJson, CancellationToken cancellationToken = default)
            => Task.FromResult(ToolApprovalResult.Deny);

        public Task<ToolApprovalRequest?> CreateApprovalRequestAsync(String toolName, String? argumentsJson, CancellationToken cancellationToken = default)
            => Task.FromResult<ToolApprovalRequest?>(new ToolApprovalRequest
            {
                Id = "approval-1",
                ToolName = toolName,
                Arguments = argumentsJson,
            });
    }

    private static ChatResponse ToolRound(String id, String name, String arguments)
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
                    Function = new FunctionCall { Name = name, Arguments = arguments },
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

    private static ChatRequest NewRequest() => new()
    {
        Model = "test",
        Messages = [new ChatMessage { Role = "user", Content = "写文件" }],
    };

    private static (ToolStepLoop First, ScriptedClient Inner, CountingTools Tools, DeferredApprovalProvider Approval, ToolRunResult FirstRun) DeferWriteFile(String arguments)
    {
        var inner = new ScriptedClient();
        inner.Enqueue(ToolRound("w1", "write_file", arguments));
        inner.Enqueue(Final("done"));
        var tools = new CountingTools();
        var approval = new DeferredApprovalProvider();
        var client = new ToolChatClient(inner, tools.CreateRegistry())
        {
            ApprovalProvider = approval,
            DeferApprovals = true,
        };
        var response = client.GetResponseAsync(NewRequest()).GetAwaiter().GetResult();
        var run = Assert.IsType<ChatResponse>(response).ToolRun!;
        return (client, inner, tools, approval, run);
    }

    private static async Task<(ToolStepLoop Client, ToolRunResult Run, ChatResponse Response)> ResumeAsync(
        ScriptedClient inner,
        CountingTools tools,
        DeferredApprovalProvider approval,
        ToolApprovalRequest pending,
        IList<ChatMessage> messages)
    {
        var client = new ToolChatClient(inner, tools.CreateRegistry())
        {
            ApprovalProvider = approval,
            DeferApprovals = true,
            PendingApprovals = [pending],
            ApprovalResponses = [new ToolApprovalResponse { RequestId = pending.Id, Approved = true }],
        };
        var response = Assert.IsType<ChatResponse>(await client.GetResponseAsync(new ChatRequest { Model = "test", Messages = messages }));
        return (client, response.ToolRun!, response);
    }

    [Fact]
    [DisplayName("批准 write_file(a) 后恢复参数改成 write_file(b)：不执行并明确拒绝")]
    public async Task Resume_ModifiedArguments_BlocksExecutionAndReportsMismatch()
    {
        var first = DeferWriteFile("{\"path\":\"a.txt\"}");
        var pending = Assert.Single(first.FirstRun.PendingApprovals);
        var messages = first.FirstRun.Messages.ToList();
        var assistant = messages.Last(m => m.Role.EqualIgnoreCase("assistant") && m.ToolCalls is { Count: > 0 });
        assistant.ToolCalls![0].Function!.Arguments = "{\"path\":\"b.txt\"}";

        var (_, run, response) = await ResumeAsync(first.Inner, first.Tools, first.Approval, pending, messages);

        Assert.Equal(0, first.Tools.WriteCalls);
        Assert.Equal(ToolLoopStopReason.Completed, run.StopReason);
        Assert.Equal(1, run.RejectedCalls);
        Assert.Equal("done", response.Text);
        Assert.Contains(run.Messages, m => m.Role == "tool" && (m.Content as String)?.Contains("APPROVAL_MISMATCH") == true);
        Assert.Contains(run.Messages, m => m.Role == "tool" && (m.Content as String)?.Contains("Request approval again", StringComparison.OrdinalIgnoreCase) == true);
    }

    [Fact]
    [DisplayName("恢复参数只改变 JSON 键序和空白：仍视为同一审批并执行一次")]
    public async Task Resume_EquivalentArguments_Executes()
    {
        var first = DeferWriteFile("{\"path\":\"a.txt\",\"mode\":\"append\"}");
        var pending = Assert.Single(first.FirstRun.PendingApprovals);
        var messages = first.FirstRun.Messages.ToList();
        var assistant = messages.Last(m => m.Role.EqualIgnoreCase("assistant") && m.ToolCalls is { Count: > 0 });
        assistant.ToolCalls![0].Function!.Arguments = "{ \"mode\" : \"append\",\n  \"path\" : \"a.txt\" }";

        var (_, run, response) = await ResumeAsync(first.Inner, first.Tools, first.Approval, pending, messages);

        Assert.Equal(1, first.Tools.WriteCalls);
        Assert.Equal(ToolLoopStopReason.Completed, run.StopReason);
        Assert.Equal("done", response.Text);
        Assert.Equal(0, run.RejectedCalls);
        Assert.DoesNotContain(run.Messages, m => m.Role == "tool" && (m.Content as String)?.Contains("APPROVAL_MISMATCH") == true);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{broken")]
    [DisplayName("旧检查点审批单缺少原参数或原参数无法解析：失败关闭，不执行")]
    public async Task Resume_MissingOrUnreadableApprovedArguments_FailsClosed(String? savedArguments)
    {
        var first = DeferWriteFile("{\"path\":\"a.txt\"}");
        var pending = Assert.Single(first.FirstRun.PendingApprovals);
        var legacy = new ToolApprovalRequest
        {
            Id = pending.Id,
            ToolName = pending.ToolName,
            ToolCallId = pending.ToolCallId,
            Arguments = savedArguments,
        };

        var (_, run, response) = await ResumeAsync(first.Inner, first.Tools, first.Approval, legacy, first.FirstRun.Messages);

        Assert.Equal(0, first.Tools.WriteCalls);
        Assert.Equal(ToolLoopStopReason.Completed, run.StopReason);
        Assert.Equal(1, run.RejectedCalls);
        Assert.Equal("done", response.Text);
        Assert.Contains(run.Messages, m => m.Role == "tool" && (m.Content as String)?.Contains("APPROVAL_MISMATCH") == true);
    }
}
