#nullable enable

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
using Xunit;

namespace XUnitTest.Tools;

/// <summary>流式工具轮后空正文终局：与非流式一致地补一次无工具最终回答，并尊重预算/上下文/取消守卫</summary>
[DisplayName("流式工具循环空终局兜底测试")]
public class ToolStreamingFinalReplyTests
{
    private sealed class ScriptedStreamClient : IChatClient
    {
        private readonly Queue<IChatResponse[]> _streams = new();

        public List<IChatRequest> Requests { get; } = [];

        public Action<Int32, IChatRequest>? OnRequest { get; set; }

        public void EnqueueStream(params IChatResponse[] chunks) => _streams.Enqueue(chunks);

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            OnRequest?.Invoke(Requests.Count, request);
            foreach (var chunk in _streams.Dequeue())
                yield return chunk;
            await Task.CompletedTask;
        }

        public void Dispose() { }
    }

    private sealed class ToolProvider : IToolProvider
    {
        public Int32 Calls { get; private set; }

        public IList<ChatTool> GetTools(ISet<String>? filterNames = null)
            =>
            [
                new ChatTool
                {
                    Type = "function",
                    Function = new FunctionDefinition
                    {
                        Name = "test_tool",
                        Description = "测试工具",
                        Parameters = new Dictionary<String, Object> { ["type"] = "object" },
                    },
                }
            ];

        public Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult<IToolResult>(new ToolResult("ok"));
        }
    }

    private sealed class UserOnlyToolProvider : IToolProvider
    {
        public Int32 Calls { get; private set; }

        public IList<ChatTool> GetTools(ISet<String>? filterNames = null)
            => new ToolProvider().GetTools(filterNames);

        public Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult<IToolResult>(new ToolResult(ToolContent.ForUser("仅界面卡片")));
        }
    }

    private static ChatResponse ToolChunk(UsageDetails? usage = null)
    {
        var response = new ChatResponse { Object = "chat.completion.chunk", Usage = usage };
        response.AddToolCallDelta("c1", "test_tool", "{}", FinishReason.ToolCalls);
        return response;
    }

    private static ChatResponse EmptyStopChunk(UsageDetails? usage = null)
    {
        var response = new ChatResponse { Object = "chat.completion.chunk", Usage = usage };
        response.AddDelta(null, null, FinishReason.Stop);
        return response;
    }

    private static ChatResponse TextChunk(String text, UsageDetails? usage = null)
    {
        var response = new ChatResponse { Object = "chat.completion.chunk", Usage = usage };
        response.AddDelta(text, null, FinishReason.Stop);
        return response;
    }

    private static ChatResponse EmptyToolCallsChunk()
    {
        var response = new ChatResponse { Object = "chat.completion.chunk" };
        response.AddDelta(null, null, FinishReason.ToolCalls);
        return response;
    }

    private static ChatRequest NewRequest()
    {
        var request = new ChatRequest
        {
            Model = "test",
            Messages = [new ChatMessage { Role = "user", Content = "测试" }],
        };
        // 保留一个共享 Item，使内层请求与工具循环使用同一个 Items 字典（测试中动态调整上下文预算）
        request["TestMarker"] = true;
        return request;
    }

    private static async Task<List<IChatResponse>> DrainAsync(IChatClient client, IChatRequest request, CancellationToken cancellationToken = default)
    {
        var chunks = new List<IChatResponse>();
        await foreach (var chunk in client.GetStreamingResponseAsync(request, cancellationToken))
            chunks.Add(chunk);
        return chunks;
    }

    [Fact]
    [DisplayName("流式：工具轮后空正文 stop 触发一次无工具最终文本并累计 usage")]
    public async Task EmptyStop_ForcesOneToolFreeFinalAnswerAndAccumulatesUsage()
    {
        var inner = new ScriptedStreamClient();
        inner.EnqueueStream(ToolChunk(new UsageDetails { InputTokens = 10, OutputTokens = 2, TotalTokens = 12 }));
        inner.EnqueueStream(EmptyStopChunk(new UsageDetails { InputTokens = 20, OutputTokens = 3, TotalTokens = 23 }));
        inner.EnqueueStream(TextChunk("最终回答", new UsageDetails { InputTokens = 30, OutputTokens = 4, TotalTokens = 34 }));
        var provider = new ToolProvider();
        using var client = new ToolChatClient(inner, provider);

        var chunks = await DrainAsync(client, NewRequest());

        Assert.Equal(1, provider.Calls);
        Assert.Equal(3, inner.Requests.Count);
        Assert.True(inner.Requests[2].Tools == null || inner.Requests[2].Tools!.Count == 0);
        var finalMessages = inner.Requests[2].Messages!;
        Assert.Equal("user", finalMessages[^1].Role);
        Assert.NotEqual("测试", finalMessages[^1].Content as String);
        Assert.Contains(chunks, c => c.Text == "最终回答");
        Assert.Contains(chunks, c => c.Usage?.TotalTokens == 69);

        var terminals = chunks.OfType<ChatResponse>().Where(c => c.ToolRun != null).ToList();
        var terminal = Assert.Single(terminals);
        var run = terminal.ToolRun!;
        Assert.Equal(ToolLoopStopReason.Completed, run.StopReason);
        Assert.Equal(1, run.ToolCalls);
        Assert.Equal(3, run.ModelCalls);
        Assert.NotNull(run.Usage);
        Assert.Equal(60, run.Usage!.InputTokens);
        Assert.Equal(9, run.Usage.OutputTokens);
        Assert.Equal(69, run.Usage.TotalTokens);
    }

    [Fact]
    [DisplayName("流式：工具仅返回用户受众结果时仍补发无工具最终回答")]
    public async Task UserOnlyToolResult_ForcesToolFreeFinalAnswer()
    {
        var inner = new ScriptedStreamClient();
        inner.EnqueueStream(ToolChunk(new UsageDetails { InputTokens = 10, OutputTokens = 2, TotalTokens = 12 }));
        inner.EnqueueStream(TextChunk("最终回答", new UsageDetails { InputTokens = 20, OutputTokens = 3, TotalTokens = 23 }));
        var provider = new UserOnlyToolProvider();
        using var client = new ToolChatClient(inner, provider);

        var chunks = await DrainAsync(client, NewRequest());

        Assert.Equal(1, provider.Calls);
        Assert.Equal(2, inner.Requests.Count);
        Assert.True(inner.Requests[1].Tools == null || inner.Requests[1].Tools!.Count == 0);
        Assert.Contains(chunks, c => c.Text == "最终回答");
        var terminal = Assert.Single(chunks.OfType<ChatResponse>().Where(c => c.ToolRun != null));
        Assert.Equal(ToolLoopStopReason.Completed, terminal.ToolRun!.StopReason);
    }

    [Fact]
    [DisplayName("流式：模型只声明 tool_calls 结束却未给任何工具调用时，补一次无工具最终回答")]
    public async Task EmptyDeclaredToolRound_ForcesToolFreeFinalAnswer()
    {
        var inner = new ScriptedStreamClient();
        inner.EnqueueStream(EmptyToolCallsChunk());
        inner.EnqueueStream(TextChunk("最终回答"));
        var provider = new ToolProvider();
        using var client = new ToolChatClient(inner, provider);

        var chunks = await DrainAsync(client, NewRequest());

        Assert.Equal(0, provider.Calls);
        Assert.Equal(2, inner.Requests.Count);
        Assert.True(inner.Requests[1].Tools == null || inner.Requests[1].Tools!.Count == 0);
        Assert.Contains(chunks, c => c.Text == "最终回答");
    }

    [Fact]
    [DisplayName("流式空终局兜底：模型预算耗尽时不再调用模型")]
    public async Task EmptyStop_BudgetExhausted_DoesNotForceAnotherCall()
    {
        var inner = new ScriptedStreamClient();
        inner.EnqueueStream(ToolChunk());
        inner.EnqueueStream(EmptyStopChunk());
        var provider = new ToolProvider();
        using var client = new ToolChatClient(inner, provider)
        {
            Budget = new RunBudget { MaxModelCalls = 2 },
        };

        var chunks = await DrainAsync(client, NewRequest());

        Assert.Equal(2, inner.Requests.Count);
        var terminal = Assert.Single(chunks.OfType<ChatResponse>().Where(c => c.ToolRun != null));
        Assert.Equal(ToolLoopStopReason.BudgetExhausted, terminal.ToolRun!.StopReason);
        Assert.Equal(2, terminal.ToolRun.ModelCalls);
    }

    [Fact]
    [DisplayName("流式空终局兜底：上下文超限时不再调用模型")]
    public async Task EmptyStop_ContextLimit_DoesNotForceAnotherCall()
    {
        var inner = new ScriptedStreamClient();
        inner.EnqueueStream(ToolChunk());
        inner.EnqueueStream(EmptyStopChunk());
        var provider = new ToolProvider();
        using var client = new ToolChatClient(inner, provider);
        var request = NewRequest();
        request["MaxInputTokens"] = 100_000;
        inner.OnRequest = (count, current) =>
        {
            // 第二轮流已开始、空正文 stop 尚待兜底时收紧上下文预算，模拟兜底前守卫拒绝追加回答
            if (count == 2) current["MaxInputTokens"] = 1;
        };

        var chunks = await DrainAsync(client, request);

        Assert.Equal(2, inner.Requests.Count);
        var terminal = Assert.Single(chunks.OfType<ChatResponse>().Where(c => c.ToolRun != null));
        Assert.Equal(ToolLoopStopReason.ContextLimit, terminal.ToolRun!.StopReason);
    }

    [Fact]
    [DisplayName("流式空终局兜底：取消令牌已触发时不再调用模型")]
    public async Task EmptyStop_Cancelled_DoesNotForceAnotherCall()
    {
        var inner = new ScriptedStreamClient();
        inner.EnqueueStream(ToolChunk());
        inner.EnqueueStream(EmptyStopChunk());
        var provider = new ToolProvider();
        using var client = new ToolChatClient(inner, provider);
        using var cts = new CancellationTokenSource();
        inner.OnRequest = (count, current) =>
        {
            if (count == 2) cts.Cancel();
        };

        var chunks = await DrainAsync(client, NewRequest(), cts.Token);

        Assert.Equal(2, inner.Requests.Count);
        var terminal = Assert.Single(chunks.OfType<ChatResponse>().Where(c => c.ToolRun != null));
        Assert.Equal(2, terminal.ToolRun!.ModelCalls);
    }
}
