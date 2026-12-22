using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Coding;
using NewLife.AI.Coding.Models;
using NewLife.AI.Models;
using Xunit;

namespace XUnitTest.Coding;

/// <summary>编程智能体（CodingAgent）单元测试。用假客户端驱动规划与管道流程，验证 JSON 解析与异常降级</summary>
[DisplayName("CodingAgent 单元测试")]
public class CodingAgentTests : IDisposable
{
    private readonly String _tempDir;

    public CodingAgentTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "coding_agent_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true); }
        catch { }
    }

    // 假客户端：按调用顺序出队预设响应，用尽后返回空文本
    private sealed class ScriptedChatClient : IChatClient
    {
        private readonly Queue<String> _responses;
        private Int32 _calls;

        public ScriptedChatClient(params String[] responses) => _responses = new Queue<String>(responses);

        public Int32 Calls => _calls;

        public List<String?> UserMarks { get; } = [];

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _calls++;
            UserMarks.Add(request.Messages?.LastOrDefault(m => String.Equals(m.Role, "user", StringComparison.OrdinalIgnoreCase))?.Content?.ToString());
            var text = _responses.Count > 0 ? _responses.Dequeue() : "";
            var resp = new ChatResponse();
            resp.Add(text);
            return Task.FromResult<IChatResponse>(resp);
        }

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(
            IChatRequest request,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _calls++;
            UserMarks.Add(request.Messages?.LastOrDefault(m => String.Equals(m.Role, "user", StringComparison.OrdinalIgnoreCase))?.Content?.ToString());
            var text = _responses.Count > 0 ? _responses.Dequeue() : "";
            await Task.Yield();
            var resp = new ChatResponse();
            resp.AddDelta(text, finishReason: FinishReason.Stop);
            yield return resp;
        }

        public void Dispose() { }
    }

    private CodingAgent CreateAgent(IChatClient client) => new(client, new CodingTools(_tempDir), _tempDir);

    [Fact]
    [DisplayName("PlanAsync—解析假客户端返回的 JSON 规划")]
    public async Task PlanAsync_ParsesPlan()
    {
        var json = """{"summary":"登录功能","tasks":[{"id":"F001","description":"实现登录接口","dependencies":[],"acceptanceCriteria":["可调用"],"estimatedComplexity":"Medium"}]}""";
        var agent = CreateAgent(new ScriptedChatClient(json));

        var plan = await agent.PlanAsync("实现登录");

        Assert.Single(plan.Tasks);
        Assert.Equal("F001", plan.Tasks[0].Id);
        Assert.Equal("实现登录接口", plan.Tasks[0].Description);
        Assert.Equal("Medium", plan.Tasks[0].EstimatedComplexity);
    }

    [Fact]
    [DisplayName("PlanAsync—响应含 ```json 代码块时提取并解析")]
    public async Task PlanAsync_JsonBlock_Parses()
    {
        var json = """
```json
{"tasks":[{"id":"T001","description":"分析需求","taskType":"Analysis"}]}
```
""";
        var agent = CreateAgent(new ScriptedChatClient(json));

        var plan = await agent.PlanAsync("分析需求");

        Assert.Single(plan.Tasks);
        Assert.Equal("T001", plan.Tasks[0].Id);
        Assert.Equal(CodingTaskType.Analysis, plan.Tasks[0].TaskType);
    }

    [Fact]
    [DisplayName("PlanAsync—响应非法文本时不抛异常返回空规划")]
    public async Task PlanAsync_InvalidResponse_NoThrow()
    {
        var agent = CreateAgent(new ScriptedChatClient("这不是 JSON"));

        var plan = await agent.PlanAsync("实现登录");

        Assert.NotNull(plan);
    }

    [Fact]
    [DisplayName("RunAsync—规划为空时管道提前终止无错误")]
    public async Task RunAsync_EmptyPlan_TerminatesEarly()
    {
        var agent = CreateAgent(new ScriptedChatClient(""));
        var report = await agent.RunAsync("实现登录");

        Assert.NotNull(report);
        Assert.Null(report.Error);
        Assert.Empty(report.TaskResults);
        Assert.False(report.AllPassed);
    }

    [Fact]
    [DisplayName("RunAsync—需求为空抛 ArgumentNullException")]
    public async Task RunAsync_EmptyRequirement_Throws()
    {
        var agent = CreateAgent(new ScriptedChatClient());
        await Assert.ThrowsAsync<ArgumentNullException>(() => agent.RunAsync("  "));
    }

    [Fact]
    [DisplayName("RunAsync—规划异常时优雅降级，报告无致命错误")]
    public async Task RunAsync_PlanThrows_GracefulDegradation()
    {
        // 抛出异常的假客户端：驱动 PlanAsync 异常→降级路径（返回空任务规划）
        var throwing = new ThrowingChatClient();
        var agent = CreateAgent(throwing);

        var report = await agent.RunAsync("实现登录");

        Assert.NotNull(report);
        Assert.Null(report.Error);
        Assert.NotNull(report.Plan);
        Assert.Contains("降级规划也失败", report.Plan!.Summary ?? "");
    }

    [Fact]
    [DisplayName("ImplementAsync—编译失败带着错误反馈重试，第二次通过")]
    public async Task ImplementAsync_CompileFailure_RetriesWithFeedback()
    {
        var client = new ScriptedChatClient("第一版实现", "第二版实现");
        var agent = CreateAgent(client);
        agent.MaxFixRetries = 1;
        var compileCalls = 0;
        agent.CompileVerifier = _ => Task.FromResult(++compileCalls == 1
            ? "编译失败 (exit code: 1)\nProgram.cs(1,1): error CS1002: ; expected"
            : "编译成功，无错误");

        var output = await agent.ImplementAsync(NewModificationTask(), CancellationToken.None);

        Assert.Contains("第二版实现", output);
        Assert.Equal(2, compileCalls);
        Assert.Equal(2, client.Calls);
        Assert.Equal(2, client.UserMarks.Count);
        Assert.Contains("编译失败", client.UserMarks[1] ?? "");
    }

    [Fact]
    [DisplayName("RunAsync—编译仍失败时任务标 Failed，不进入审查也不标记完成")]
    public async Task RunAsync_CompileFailure_FailsTaskWithoutReview()
    {
        var plan = """{"summary":"登录功能","tasks":[{"id":"F001","description":"实现登录接口","dependencies":[],"acceptanceCriteria":["可编译"]}]}""";
        var client = new ScriptedChatClient(plan, "写入了无法编译的代码");
        var agent = CreateAgent(client);
        agent.MaxFixRetries = 0;
        agent.CompileVerifier = _ => Task.FromResult("编译失败 (exit code: 1)\nProgram.cs(1,1): error CS1002: ; expected");

        var report = await agent.RunAsync("实现登录");

        var result = Assert.Single(report.TaskResults);
        Assert.Equal(CodingTaskStatus.Failed, result.Task.Status);
        Assert.False(result.Passed);
        Assert.Null(result.Review);
        Assert.Contains("编译", result.Error ?? "");
        Assert.Equal(2, client.Calls);
        Assert.False(report.AllPassed);
    }

    [Fact]
    [DisplayName("ReviewAsync—审查输出无法解析为 JSON 时默认不通过，并给出修复问题")]
    public async Task ReviewAsync_InvalidJson_FailsClosed()
    {
        var agent = CreateAgent(new ScriptedChatClient("这不是 JSON"));

        var review = await agent.ReviewAsync("修改后的代码", NewModificationTask());

        Assert.False(review.Passed);
        Assert.NotEmpty(review.Issues);
        Assert.Contains("无法解析", review.Summary ?? "");
    }

    [Fact]
    [DisplayName("PlanAsync—取消令牌触发时向上传播")]
    public async Task PlanAsync_Canceled_Propagates()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var client = new ScriptedChatClient("计划");
        var agent = CreateAgent(client);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => agent.PlanAsync("实现登录", cts.Token));
        Assert.Equal(0, client.Calls);
    }

    [Fact]
    [DisplayName("RunAsync—取消令牌触发时向上传播，不吞成报告")]
    public async Task RunAsync_Canceled_Propagates()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var agent = CreateAgent(new ScriptedChatClient("计划"));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => agent.RunAsync("实现登录", cts.Token));
    }

    [Fact]
    [DisplayName("ImplementAsync—取消令牌触发时向上传播，不进入降级或重试")]
    public async Task ImplementAsync_Canceled_Propagates()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var client = new ScriptedChatClient("实现");
        var agent = CreateAgent(client);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => agent.ImplementAsync(NewModificationTask(), cts.Token));
        Assert.Equal(0, client.Calls);
    }

    [Fact]
    [DisplayName("ReviewAsync—取消令牌触发时向上传播")]
    public async Task ReviewAsync_Canceled_Propagates()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var agent = CreateAgent(new ScriptedChatClient("审查"));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => agent.ReviewAsync("代码", NewModificationTask(), cts.Token));
    }

    [Fact]
    [DisplayName("FixAsync—取消令牌触发时向上传播")]
    public async Task FixAsync_Canceled_Propagates()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var agent = CreateAgent(new ScriptedChatClient("修复"));
        IList<ReviewIssue> issues = [new ReviewIssue { Severity = "error", Description = "修复测试" }];

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => agent.FixAsync("代码", issues, NewModificationTask(), cts.Token));
    }

    private static CodingTask NewModificationTask() => new()
    {
        Id = "F001",
        Description = "修复代码",
        TaskType = CodingTaskType.Modification,
        AcceptanceCriteria = ["可编译"],
    };

    private sealed class ThrowingChatClient : IChatClient
    {
        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("模拟调用失败");

        public IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public void Dispose() { }
    }
}
