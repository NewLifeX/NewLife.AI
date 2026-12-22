#nullable enable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using NewLife.AI.Agents;
using NewLife.AI.Clients;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using NewLife.ChatAI;
using NewLife.ChatAI.Services;
using NewLife.Log;
using Xunit;
using ModelConfig = NewLife.ChatAI.Entity.ModelConfig;

namespace XUnitTest.Services;

/// <summary>工具审批与结果存储装配测试：MessageFlow.CreateCore 必须把 DI 中的提供者交给新核心与工具循环管道。</summary>
[DisplayName("工具审批与结果存储装配")]
public class ToolApprovalWiringTests
{
    [Fact]
    [DisplayName("CreateCore 从 DI 接线审批提供者与结果存储")]
    public void CreateCore_WiresApprovalAndStorage()
    {
        var approval = new FakeApprovalProvider();
        var storage = new FakeStorage();
        var services = new ServiceCollection();
        services.AddSingleton<IToolApprovalProvider>(approval);
        services.AddSingleton<IToolResultStorage>(storage);
        using var provider = services.BuildServiceProvider();

        var flow = new TestFlow(provider);
        var core = flow.BuildCore(new ScriptedClient(), new ChatFlowRequest { Model = new ModelConfig { Code = "test-model" } });

        Assert.Same(approval, core.ApprovalProvider);
        Assert.Same(storage, core.ResultStorage);
    }

    [Fact]
    [DisplayName("ChatFlowCore 工具调用经过注入的审批提供者，拒绝后不执行工具")]
    public async Task ChatAsync_UsesApprovalProviderForToolCalls()
    {
        var toolProvider = new TestToolProvider();
        var approval = new FakeApprovalProvider();
        var services = new ServiceCollection();
        services.AddSingleton<IToolProvider>(toolProvider);
        services.AddSingleton<IToolApprovalProvider>(approval);
        using var sp = services.BuildServiceProvider();
        var inner = new ScriptedClient();
        inner.Enqueue(ToolRound("danger"));
        inner.Enqueue(Final("done"));
        var flow = new TestFlow(sp);
        var request = new ChatFlowRequest
        {
            Model = new ModelConfig { Code = "test-model" },
            EnableTools = true,
            Messages = [new AiChatMessage { Role = "user", Content = "请执行" }],
            UserId = 1,
            ConversationId = 1,
        };

        var core = flow.BuildCore(inner, request);
        var result = await core.ChatAsync(request);

        Assert.False(result.HasError);
        Assert.Equal("done", result.Content);
        Assert.Contains("danger", approval.TierQueries);
        Assert.Equal(1, approval.RequestCount);
        Assert.Equal(0, toolProvider.Calls);
        Assert.Equal(2, inner.Requests.Count);
    }

    private sealed class TestFlow(IServiceProvider services) : MessageFlow(null!, null, new ChatSetting(), null, Logger.Null, services)
    {
        public ChatFlowCore BuildCore(IChatClient rawClient, ChatFlowRequest request) => CreateCore(rawClient, request);
    }

    private sealed class TestToolProvider : IToolProvider
    {
        public Int32 Calls { get; private set; }

        public IList<ChatTool> GetTools(ISet<String>? filterNames = null)
            => [new ChatTool { Function = new FunctionDefinition { Name = "danger", Description = "危险工具" } }];

        public Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult<IToolResult>(new ToolResult("ok"));
        }
    }

    private sealed class FakeApprovalProvider : IToolApprovalProvider, IToolTierProvider
    {
        public Int32 RequestCount { get; private set; }
        public List<String> TierQueries { get; } = [];

        public ToolApprovalTier GetToolTier(String toolName)
        {
            TierQueries.Add(toolName);
            return ToolApprovalTier.Ask;
        }

        public Task<ToolApprovalResult> RequestApprovalAsync(String toolName, String? argumentsJson, CancellationToken cancellationToken = default)
        {
            RequestCount++;
            return Task.FromResult(ToolApprovalResult.Deny);
        }
    }

    private sealed class FakeStorage : IToolResultStorage
    {
        public ToolResultPointer? Save(String conversationId, String toolCallId, String toolName, String content) => null;

        public ToolResultReadResult? Read(String conversationId, String toolCallId, Int32 offset, Int32 limit) => null;
    }

    private sealed class ScriptedClient : IChatClient
    {
        private readonly Queue<IChatResponse> _responses = new();

        public List<IChatRequest> Requests { get; } = [];

        public void Enqueue(IChatResponse response) => _responses.Enqueue(response);

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            return Task.FromResult(_responses.Dequeue());
        }

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            yield return _responses.Dequeue();
            await Task.CompletedTask;
        }

        public void Dispose() { }
    }

    private static ChatResponse ToolRound(String toolName)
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
                    Function = new FunctionCall { Name = toolName, Arguments = "{}" },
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
}
