#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Agents;
using NewLife.AI.Clients;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>工具执行边界测试。验证可注入的 IToolExecutor 与默认执行器的路由、权限和结果回填。</summary>
[DisplayName("工具执行边界测试")]
public class ToolExecutorTests
{
    private sealed class FakeProvider : IToolProvider
    {
        public Int32 Calls { get; private set; }

        public IList<ChatTool> GetTools(ISet<String>? filterNames = null)
            => [new ChatTool { Function = new FunctionDefinition { Name = "test_tool", Description = "测试工具" } }];

        public Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult<IToolResult>(new ToolResult("默认执行结果"));
        }
    }

    private sealed class FailingProvider : IToolProvider
    {
        public IList<ChatTool> GetTools(ISet<String>? filterNames = null)
            => [new ChatTool { Function = new FunctionDefinition { Name = "failing_tool", Description = "执行失败的工具" } }];

        public Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("数据库连接失败: host=db01");
    }

    /// <summary>前一轮返回工具调用、后一轮返回最终回答的脚本客户端，覆盖流式与非流式入口</summary>
    private sealed class ToolThenFinalClient(Boolean stream) : IChatClient
    {
        public Int32 Calls { get; private set; }
        public List<IChatRequest> Requests { get; } = [];

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            Calls++;
            Requests.Add(request);
            return Task.FromResult<IChatResponse>(Calls == 1 ? ToolRound() : Final());
        }

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            Calls++;
            Requests.Add(request);
            if (stream)
            {
                if (Calls == 1)
                {
                    var response = new ChatResponse { Object = "chat.completion.chunk" };
                    response.AddToolCallDelta("c1", "test_tool", "{\"x\":1}", FinishReason.ToolCalls);
                    yield return response;
                }
                else
                {
                    var response = new ChatResponse { Object = "chat.completion.chunk" };
                    response.AddDelta("完成", null, FinishReason.Stop);
                    yield return response;
                }
            }
            await Task.CompletedTask;
        }

        public void Dispose() { }

        private static ChatResponse ToolRound()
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
                        Id = "c1",
                        Type = "function",
                        Function = new FunctionCall { Name = "test_tool", Arguments = "{\"x\":1}" },
                    }
                ],
            };
            return response;
        }

        private static ChatResponse Final()
        {
            var response = new ChatResponse { Object = "chat.completion" };
            response.Add("完成", null, FinishReason.Stop);
            return response;
        }
    }

    private sealed class RecordingExecutor : IToolExecutor
    {
        public List<ToolExecutionRequest> Requests { get; } = [];

        public Task<IToolResult> ExecuteAsync(ToolExecutionRequest request, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            return Task.FromResult<IToolResult>(new ToolResult("外部执行结果"));
        }
    }

    private sealed class DenyApprovalPolicy : IStepToolApprovalPolicy
    {
        public Int32 Calls { get; private set; }

        public ToolApprovalTier GetToolTier(String toolName)
        {
            Calls++;
            return ToolApprovalTier.Deny;
        }

        public Task<ToolApprovalResult> RequestApprovalAsync(String toolName, String? argumentsJson, CancellationToken cancellationToken = default)
            => Task.FromResult(ToolApprovalResult.Deny);

        public Task<ToolApprovalRequest?> CreateDeferredApprovalAsync(String toolName, String? argumentsJson, CancellationToken cancellationToken = default)
            => Task.FromResult<ToolApprovalRequest?>(null);
    }

    private static ChatRequest CreateRequest() => new()
    {
        Model = "test-model",
        Messages = [new ChatMessage { Role = "user", Content = "请执行工具" }],
    };

    [Fact]
    [DisplayName("非流式循环_自定义工具执行器替代内置执行并回填结果")]
    public async Task NonStream_UsesInjectedExecutor()
    {
        var inner = new ToolThenFinalClient(false);
        var provider = new FakeProvider();
        var executor = new RecordingExecutor();
        using var client = new ToolChatClient(inner, provider) { ToolExecutor = executor };

        var response = await client.GetResponseAsync(CreateRequest());

        Assert.Equal("完成", response.Text);
        Assert.Equal(0, provider.Calls);
        var request = Assert.Single(executor.Requests);
        Assert.Equal("test_tool", request.ToolName);
        Assert.Equal("{\"x\":1}", request.ArgumentsJson);
        Assert.Equal("c1", request.Context.ToolCallId);
        Assert.Same(provider, request.ToolMap["test_tool"]);
        Assert.Contains(provider, request.Providers);
        var toolMessage = inner.Requests[1].Messages.Last(m => m.Role == "tool");
        Assert.Equal("外部执行结果", toolMessage.Content as String);
    }

    [Fact]
    [DisplayName("流式循环_自定义工具执行器替代内置执行并回填结果")]
    public async Task Stream_UsesInjectedExecutor()
    {
        var inner = new ToolThenFinalClient(true);
        var provider = new FakeProvider();
        var executor = new RecordingExecutor();
        using var client = new ToolChatClient(inner, provider) { ToolExecutor = executor };

        var events = new List<IChatResponse>();
        await foreach (var chunk in client.GetStreamingResponseAsync(CreateRequest()))
            events.Add(chunk);

        Assert.Equal(0, provider.Calls);
        var request = Assert.Single(executor.Requests);
        Assert.Equal("test_tool", request.ToolName);
        Assert.Equal("c1", request.Context.ToolCallId);
        var done = Assert.Single(events.SelectMany(c => (c as ChatResponse)?.ToolCallEvents ?? []).Where(e => e.Type == "done"));
        Assert.Equal("外部执行结果", done.Value);
        var toolMessage = inner.Requests[1].Messages.Last(m => m.Role == "tool");
        Assert.Equal("外部执行结果", toolMessage.Content as String);
    }

    [Fact]
    [DisplayName("默认执行器_权限策略拒绝时不调用提供者")]
    public async Task DefaultExecutor_DeniedByPolicy_SkipsProvider()
    {
        var provider = new FakeProvider();
        var policy = new DenyApprovalPolicy();
        var executor = new ToolExecutor();

        var result = await executor.ExecuteAsync(new ToolExecutionRequest
        {
            ToolName = "test_tool",
            ArgumentsJson = "{}",
            ToolMap = new Dictionary<String, IToolProvider>(StringComparer.OrdinalIgnoreCase) { ["test_tool"] = provider },
            Providers = [provider],
            ApprovalPolicy = policy,
        });

        Assert.True(result.IsError);
        Assert.Equal(1, policy.Calls);
        Assert.Equal(0, provider.Calls);
        Assert.Contains("PERMISSION_DENIED", ToolResultProjection.ProjectLlm(result, "test_tool"));
    }

    [Fact]
    [DisplayName("默认执行器_直接调用返回工具结果并写入耗时")]
    public async Task DefaultExecutor_AllowsAndReturnsResult()
    {
        var provider = new FakeProvider();
        var executor = new ToolExecutor();

        var result = await executor.ExecuteAsync(new ToolExecutionRequest
        {
            ToolName = "test_tool",
            ArgumentsJson = "{}",
            ToolMap = new Dictionary<String, IToolProvider>(StringComparer.OrdinalIgnoreCase) { ["test_tool"] = provider },
            Providers = [provider],
        });

        Assert.False(result.IsError);
        Assert.Equal(1, provider.Calls);
        Assert.Equal("默认执行结果", ToolResultProjection.ProjectLlm(result, "test_tool"));
        Assert.NotNull(((ToolResult)result)["ElapsedMs"]);
    }

    [Fact]
    [DisplayName("默认执行器_意外异常：用户只收通用提示，模型收到异常类型与真实原因")]
    public async Task DefaultExecutor_ExecutionError_SplitsAudiences()
    {
        var provider = new FailingProvider();
        var executor = new ToolExecutor();

        var result = await executor.ExecuteAsync(new ToolExecutionRequest
        {
            ToolName = "failing_tool",
            ArgumentsJson = "{}",
            ToolMap = new Dictionary<String, IToolProvider>(StringComparer.OrdinalIgnoreCase) { ["failing_tool"] = provider },
            Providers = [provider],
        });

        Assert.True(result.IsError);
        var user = ToolResultProjection.ProjectUser(result);
        Assert.NotNull(user);
        Assert.Contains("EXECUTION_ERROR", user);
        Assert.DoesNotContain("数据库连接失败", user);
        var llm = ToolResultProjection.ProjectLlm(result, "failing_tool");
        Assert.Contains("EXECUTION_ERROR", llm);
        Assert.Contains("InvalidOperationException", llm);
        Assert.Contains("数据库连接失败", llm);
    }
}
