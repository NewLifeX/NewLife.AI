using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>工具循环状态隔离与调用编号唯一性测试。</summary>
[DisplayName("工具循环状态隔离测试")]
public class ToolLoopStateIsolationTests
{
    private sealed class RecordingClient : IChatClient
    {
        private readonly Queue<IChatResponse> _responses = new();

        public List<IChatRequest> Requests { get; } = [];

        public void Enqueue(IChatResponse response) => _responses.Enqueue(response);

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            return Task.FromResult(_responses.Dequeue());
        }

        public IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public void Dispose() { }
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

    [Fact]
    [DisplayName("硬上下文截断只改工作副本，不污染调用方原始消息")]
    public async Task HardTruncation_DoesNotMutateCallerMessage()
    {
        var large = new String('x', 40000);
        var originalMessage = new ChatMessage { Role = "user", Content = large };
        var request = new ChatRequest
        {
            Model = "test-model",
            Messages = [originalMessage],
        };
        // 预算高于工具表但低于初始 4000 字符；首轮检查必须通过硬截断才能继续调用模型。
        request["MaxInputTokens"] = 7000;
        var inner = new RecordingClient();
        inner.Enqueue(ToolRound(("c1", "echo", "{\"value\":1}")));
        inner.Enqueue(Final("已完成"));
        var registry = new ToolRegistry();
        registry.AddTool("echo", (args, _, _) => Task.FromResult(args ?? ""));
        using var client = new ToolChatClient(inner, registry);

        var response = await client.GetResponseAsync(request);

        Assert.Equal("已完成", response.Text);
        Assert.Equal(large, originalMessage.Content);
        Assert.Equal(large.Length, ((String)originalMessage.Content!).Length);
        var firstSent = (String)inner.Requests[0].Messages.Last(m => m.Role == "user").Content!;
        Assert.Contains("内容已因上下文窗口限制而截断", firstSent);
        Assert.True(firstSent.Length < large.Length);
    }

    [Fact]
    [DisplayName("重复 tool_call id 在执行前改为唯一编号，两个调用与结果均进入下一轮")]
    public async Task DuplicateToolCallIds_AreMadeUniqueBeforeExecution()
    {
        var inner = new RecordingClient();
        inner.Enqueue(ToolRound(("dup", "echo", "{\"value\":1}"), ("dup", "echo", "{\"value\":2}")));
        inner.Enqueue(Final("已完成"));
        var seenArguments = new List<String?>();
        var registry = new ToolRegistry();
        registry.AddTool("echo", (args, _, _) =>
        {
            seenArguments.Add(args);
            return Task.FromResult(args ?? "");
        });
        using var client = new ToolChatClient(inner, registry);

        var response = await client.GetResponseAsync(new ChatRequest
        {
            Model = "test-model",
            Messages = [new ChatMessage { Role = "user", Content = "调用两次" }],
        });

        Assert.Equal("已完成", response.Text);
        Assert.Equal(2, seenArguments.Count);
        Assert.Contains(seenArguments, a => a != null && a.Contains("\"value\":1"));
        Assert.Contains(seenArguments, a => a != null && a.Contains("\"value\":2"));

        var secondRequest = inner.Requests[1];
        var toolCalls = secondRequest.Messages.Where(m => m.Role == "assistant").SelectMany(m => m.ToolCalls ?? []).ToList();
        Assert.Equal(2, toolCalls.Count);
        Assert.Equal(2, toolCalls.Select(tc => tc.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal("dup", toolCalls[0].Id);
        var resultIds = secondRequest.Messages.Where(m => m.Role == "tool").Select(m => m.ToolCallId).ToList();
        Assert.Equal(toolCalls.Select(tc => tc.Id).ToArray(), resultIds.ToArray());
    }
}
