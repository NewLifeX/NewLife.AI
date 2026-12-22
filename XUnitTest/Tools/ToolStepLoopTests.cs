using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>ToolStepLoop 独立入口与 ToolChatClient 兼容性测试</summary>
[DisplayName("工具步骤循环类测试")]
public class ToolStepLoopTests
{
    private sealed class EchoProvider : IToolProvider
    {
        public Int32 Calls { get; private set; }

        public IList<ChatTool> GetTools(ISet<String>? filterNames = null)
            => [new ChatTool { Function = new FunctionDefinition { Name = "test_tool", Description = "测试工具" } }];

        public Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult<IToolResult>(new ToolResult("工具结果"));
        }
    }

    private sealed class ToolThenFinalClient : IChatClient
    {
        public Int32 Calls { get; private set; }

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            Calls++;
            if (Calls == 1)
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
                            Function = new FunctionCall { Name = "test_tool", Arguments = "{}" },
                        }
                    ],
                };
                return Task.FromResult<IChatResponse>(response);
            }

            var final = new ChatResponse { Object = "chat.completion" };
            final.Add("完成", null, FinishReason.Stop);
            return Task.FromResult<IChatResponse>(final);
        }

        public IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public void Dispose() { }
    }

    [Fact]
    [DisplayName("ToolStepLoop 可独立运行非流式循环并调用工具")]
    public async Task ToolStepLoop_RunsLoopAndReturnsFinalResponse()
    {
        var inner = new ToolThenFinalClient();
        var provider = new EchoProvider();
        using var loop = new ToolStepLoop(inner, provider);

        var response = await loop.GetResponseAsync(new ChatRequest
        {
            Model = "test-model",
            Messages = [new ChatMessage { Role = "user", Content = "请执行工具" }],
        });

        Assert.Equal("完成", response.Text);
        Assert.Equal(1, provider.Calls);
        Assert.Equal(2, inner.Calls);
        Assert.IsAssignableFrom<IStepLoop>(loop);
    }

    [Fact]
    [DisplayName("ToolChatClient 保留兼容入口并继承 ToolStepLoop")]
    public void ToolChatClient_IsCompatibleSubclass()
    {
        using var loopClient = new ToolStepLoop(new ToolThenFinalClient());
        using var compatClient = new ToolChatClient(new ToolThenFinalClient());

        Assert.IsAssignableFrom<ToolStepLoop>(compatClient);
        Assert.IsAssignableFrom<IStepLoop>(loopClient);
        Assert.IsAssignableFrom<IStepLoop>(compatClient);
    }
}
