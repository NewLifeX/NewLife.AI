using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using NewLife.AI.Turns;
using Xunit;

namespace XUnitTest.Clients;

/// <summary>客户端管道工厂测试。验证步骤请求策略/观察者装配与每步执行、字节统计开关与零插件可用性。</summary>
[DisplayName("ChatClientPipeline 客户端管道装配测试")]
public class ChatClientPipelineTests
{
    [Fact]
    [DisplayName("装配步骤请求策略与观察者，策略先于观察者执行")]
    public async Task Create_AssemblesRequestPoliciesAndObservers()
    {
        var inner = new CapturingChatClient();
        var order = new List<String>();
        var policy = new RecordingPolicy("policy", order, context =>
        {
            context.Messages.Add(new AiChatMessage { Role = "user", Content = "POLICY" });
        });
        var observer = new RecordingObserver("observe", order, (request, items) =>
        {
            Assert.Contains(request.Messages, m => (m.Content as String) == "POLICY");
            items["observed"] = true;
        });

        using var client = ChatClientPipeline.Create(inner, new ChatClientPipelineOptions
        {
            RequestPolicies = [policy],
            RequestObservers = [observer],
            EnableTools = false,
            EnableUsageByte = false,
        });

        var response = (ChatResponse)await client.GetResponseAsync(CreateRequest());

        Assert.IsType<StepRequestChatClient>(client);
        Assert.Equal("ok", response.Text);
        Assert.Equal(["policy", "observe"], order);
        Assert.Equal(1, policy.Calls);
        Assert.Equal(1, observer.Calls);
        var sent = Assert.Single(inner.Requests);
        Assert.Contains(sent.Messages, m => (m.Content as String) == "POLICY");
        Assert.Equal(true, observer.LastItems!["observed"]);
    }

    [Fact]
    [DisplayName("未配置步骤请求策略与观察者时不额外包裹中间件")]
    public void Create_NoPoliciesOrObservers_DoesNotWrapStepRequestClient()
    {
        var inner = new CapturingChatClient();
        using var client = ChatClientPipeline.Create(inner, new ChatClientPipelineOptions
        {
            EnableTools = false,
            EnableUsageByte = false,
        });

        Assert.Same(inner, client);
    }

    [Fact]
    [DisplayName("工具循环多步—每步策略收到独立发送副本，观察者在策略后执行")]
    public async Task Create_AppliesRequestPoliciesToEveryToolRoundOnIsolatedCopies()
    {
        var inner = new ToolThenAnswerChatClient();
        var order = new List<String>();
        var steps = new List<Int32>();
        var original = new List<AiChatMessage> { new() { Role = "user", Content = "hello" } };
        var policy = new RecordingPolicy("policy", order, context =>
        {
            steps.Add(context.StepIndex);
            context.Messages.Add(new AiChatMessage { Role = "user", Content = "STEP_MARKER" });
        });
        var observer = new RecordingObserver("observe", order, (request, items) =>
        {
            // 观察者在策略之后执行，且每步只看到本步添加的一次标记，没有在共享工作历史中累积
            Assert.Equal(1, request.Messages.Count(m => (m.Content as String) == "STEP_MARKER"));
        });

        using var client = ChatClientPipeline.Create(inner, new ChatClientPipelineOptions
        {
            RequestPolicies = [policy],
            RequestObservers = [observer],
            ToolProviders = [new EchoToolProvider()],
            ToolSetting = new StubToolSetting(),
            EnableTools = true,
            EnableUsageByte = false,
        });

        var request = new ChatRequest { Model = "unit-test-model", Messages = original };
        var response = (ChatResponse)await client.GetResponseAsync(request);

        Assert.Equal("最终回答", response.Text);
        Assert.Equal(2, inner.Requests.Count);
        Assert.Equal(2, policy.Calls);
        Assert.Equal(2, observer.Calls);
        Assert.Equal(["policy", "observe", "policy", "observe"], order);
        Assert.Equal(new[] { 0, 1 }, steps);
        Assert.NotSame(inner.Requests[0], inner.Requests[1]);
        Assert.NotSame(inner.Requests[0].Messages, inner.Requests[1].Messages);
        Assert.All(inner.Requests, sent =>
        {
            Assert.NotSame(original, sent.Messages);
            Assert.Equal(1, sent.Messages.Count(m => (m.Content as String) == "STEP_MARKER"));
        });
        // 共享历史既没有策略新增的标记，也没有被每步请求替换或追加
        Assert.Single(original);
        Assert.Equal("hello", original[0].Content);
        Assert.DoesNotContain(original, m => (m.Content as String) == "STEP_MARKER");
    }

    [Fact]
    [DisplayName("默认装配字节统计，关闭后不再写入")]
    public async Task Create_ControlsUsageByte()
    {
        var raw = new FakeChatClient();
        var enabled = ChatClientPipeline.Create(raw, new ChatClientPipelineOptions { EnableTools = false });
        var enabledResponse = (ChatResponse)await enabled.GetResponseAsync(CreateRequest());

        Assert.True(enabledResponse.Usage!.InputBytes > 0);
        Assert.True(enabledResponse.Usage.OutputBytes > 0);

        var disabled = ChatClientPipeline.Create(raw, new ChatClientPipelineOptions { EnableTools = false, EnableUsageByte = false });
        var disabledResponse = (ChatResponse)await disabled.GetResponseAsync(CreateRequest());

        Assert.Equal(0, disabledResponse.Usage!.InputBytes);
        Assert.Equal(0, disabledResponse.Usage.OutputBytes);
    }

    [Fact]
    [DisplayName("零插件默认装配仍能完成一次对话")]
    public async Task Create_NoPlugins_StillWorks()
    {
        var client = ChatClientPipeline.Create(new FakeChatClient());

        var response = (ChatResponse)await client.GetResponseAsync(CreateRequest());

        Assert.Equal("ok", response.Text);
    }

    [Fact]
    [DisplayName("工具装配回调拿到实际 ToolChatClient 实例")]
    public void Create_ConfiguresToolClientBeforeUsageByte()
    {
        ToolChatClient? seen = null;
        var client = ChatClientPipeline.Create(new FakeChatClient(), new ChatClientPipelineOptions
        {
            ToolProviders = [new StubToolProvider()],
            ToolSetting = new StubToolSetting(),
            ConfigureToolClient = tcc => seen = tcc,
        });

        Assert.NotNull(seen);
        Assert.Same(seen, client);
    }

    #region 辅助

    private static ChatRequest CreateRequest() => new()
    {
        Messages = [new AiChatMessage { Role = "user", Content = "hello" }],
    };

    private sealed class FakeChatClient : IChatClient
    {
        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            var response = new ChatResponse { Usage = new UsageDetails { InputTokens = 1, OutputTokens = 1, TotalTokens = 2 } };
            response.Add("ok", finishReason: FinishReason.Stop);
            return Task.FromResult<IChatResponse>(response);
        }

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var response = new ChatResponse { Usage = new UsageDetails { TotalTokens = 2 } };
            response.AddDelta("ok", finishReason: FinishReason.Stop);
            yield return response;
            await Task.CompletedTask;
        }

        public void Dispose() { }
    }

    private sealed class CapturingChatClient : IChatClient
    {
        public List<IChatRequest> Requests { get; } = [];

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            var response = new ChatResponse { Model = request.Model };
            response.Add("ok", finishReason: FinishReason.Stop);
            return Task.FromResult<IChatResponse>(response);
        }

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            var response = new ChatResponse { Model = request.Model };
            response.AddDelta("ok", finishReason: FinishReason.Stop);
            yield return response;
            await Task.CompletedTask;
        }

        public void Dispose() { }
    }

    /// <summary>首轮返回工具调用，执行工具后的第二轮返回最终回答</summary>
    private sealed class ToolThenAnswerChatClient : IChatClient
    {
        public List<IChatRequest> Requests { get; } = [];

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            var response = new ChatResponse { Usage = new UsageDetails { TotalTokens = 1 } };
            if (Requests.Count == 1)
            {
                var choice = response.Add("先调用工具", finishReason: FinishReason.ToolCalls);
                choice.Message!.ToolCalls =
                [
                    new ToolCall
                    {
                        Id = "call_1",
                        Type = "function",
                        Function = new FunctionCall { Name = "echo", Arguments = "{}" },
                    },
                ];
            }
            else
            {
                response.Add("最终回答", finishReason: FinishReason.Stop);
            }
            return Task.FromResult<IChatResponse>(response);
        }

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;
            yield break;
        }

        public void Dispose() { }
    }

    private sealed class StubToolProvider : IToolProvider
    {
        public IList<ChatTool> GetTools(ISet<String>? filterNames = null) => [];

        public Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
            => throw new KeyNotFoundException(toolName);
    }

    private sealed class EchoToolProvider : IToolProvider
    {
        public IList<ChatTool> GetTools(ISet<String>? filterNames = null)
            => [new ChatTool { Function = new FunctionDefinition { Name = "echo", Description = "回显参数" } }];

        public Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
            => Task.FromResult<IToolResult>(new ToolResult("echo:" + arguments));
    }

    private sealed class StubToolSetting : IToolSetting
    {
        public Int32 ToolMaxIterations => 10;
        public Int32 ToolResultMaxChars => 0;
    }

    private sealed class RecordingPolicy(String name, IList<String> order, Action<StepRequestContext> apply) : IStepRequestPolicy
    {
        public Int32 Calls { get; private set; }

        public Task ApplyAsync(StepRequestContext context, CancellationToken cancellationToken = default)
        {
            Calls++;
            order.Add(name);
            apply(context);
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingObserver(String name, IList<String> order, Action<IChatRequest, IDictionary<String, Object?>> observe) : ITurnRequestObserver
    {
        public Int32 Calls { get; private set; }
        public IDictionary<String, Object?>? LastItems { get; private set; }

        public void Observe(IChatRequest request, IDictionary<String, Object?> items)
        {
            Calls++;
            LastItems = items;
            order.Add(name);
            observe(request, items);
        }
    }

    #endregion
}
