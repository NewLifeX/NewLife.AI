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

/// <summary>工具规范输出校验接入测试：Schema 不匹配时回喂结构化错误</summary>
[DisplayName("工具规范输出接入测试")]
public class ToolOutputEnforcementTests
{
    private sealed class InvalidOutputProvider : IToolProvider
    {
        public IList<ChatTool> GetTools(ISet<String>? filterNames = null)
            => [new ChatTool { Function = new FunctionDefinition { Name = "bad_tool", Description = "返回非法输出" } }];

        public Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
            => Task.FromResult<IToolResult>(new ToolResult("完成")
            {
                Output = new ToolOutput("""{"age":"not-a-number"}""", """{"type":"object","properties":{"age":{"type":"integer"}},"required":["age"]}"""),
            });
    }

    private sealed class ScriptedClient : IChatClient
    {
        private Int32 _calls;

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken ct = default)
        {
            _calls++;
            if (_calls == 1)
            {
                var call = new ToolCall
                {
                    Id = "call_1",
                    Type = "function",
                    Function = new FunctionCall { Name = "bad_tool", Arguments = "{}" },
                };
                return Task.FromResult<IChatResponse>(new ChatResponse
                {
                    Messages = [new ChatChoice { Message = new ChatMessage { Role = "assistant", ToolCalls = [call] } }]
                });
            }

            return Task.FromResult<IChatResponse>(new ChatResponse
            {
                Messages = [new ChatChoice { Message = new ChatMessage { Role = "assistant", Content = "已修正" } }]
            });
        }

        public IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, CancellationToken ct = default)
            => throw new NotImplementedException();

        public void Dispose() { }
    }

    [Fact]
    [DisplayName("Schema不匹配_标记为INVALID_TOOL_OUTPUT错误")]
    public async Task InvalidOutput_ReturnsStructuredError()
    {
        var client = new ToolChatClient(new ScriptedClient(), new InvalidOutputProvider());
        ToolCallEventArgs? captured = null;
        client.OnToolExecuted = args =>
        {
            captured = args;
            return Task.CompletedTask;
        };

        var request = new ChatRequest
        {
            Model = "test-model",
            Messages = [new ChatMessage { Role = "user", Content = "执行工具" }],
        };

        var response = await client.GetResponseAsync(request, default);

        Assert.Equal("已修正", response.Text);
        Assert.NotNull(captured);
        Assert.True(captured!.IsError);
        Assert.Contains("INVALID_TOOL_OUTPUT", captured.ResultSummary);
    }
}
