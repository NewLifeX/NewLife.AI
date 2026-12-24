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
using NewLife.AI.Turns;
using NewLife.ChatAI.Entity;
using NewLife.ChatAI.Services;
using Xunit;

namespace XUnitTest.Services;

/// <summary>模型请求增量能力与保守回退测试</summary>
[DisplayName("模型请求增量能力与保守回退")]
public class ChatRequestCapabilityTests
{
    [Fact]
    [DisplayName("能力默认值_全部关闭_策略为顶部合并与全量工具")]
    public void Capabilities_Default_IsConservative()
    {
        var capabilities = new ChatRequestCapabilities();

        Assert.False(capabilities.SystemInHistory);
        Assert.False(capabilities.ToolAdditionOnly);
        Assert.False(capabilities.ToolsInHistory);
        Assert.Equal(ChatSystemUpdateMode.MergeAtTop, capabilities.SystemMode);
        Assert.Equal(ChatToolUpdateMode.FullList, capabilities.ToolMode);
    }

    [Fact]
    [DisplayName("工具能力同时声明时_优先历史内追加")]
    public void Capabilities_ToolMode_PrefersInHistory()
    {
        var capabilities = new ChatRequestCapabilities { ToolAdditionOnly = true, ToolsInHistory = true };

        Assert.Equal(ChatToolUpdateMode.InHistory, capabilities.ToolMode);
        Assert.Equal(ChatSystemUpdateMode.MergeAtTop, capabilities.SystemMode);
    }

    [Theory]
    [InlineData("qwen3.6-plus", null, false, ChatToolUpdateMode.FullList)]
    [InlineData("qwen3.6-plus", "{}", false, ChatToolUpdateMode.FullList)]
    [InlineData("qwen3.6-plus", "{\"SystemUpdateMode\":\"in-history\"}", true, ChatToolUpdateMode.FullList)]
    [InlineData("test-model", "{\"ToolUpdateMode\":\"addition-only\"}", false, ChatToolUpdateMode.AdditionOnly)]
    [InlineData("test-model", "{\"ToolUpdateMode\":\"in-history\"}", false, ChatToolUpdateMode.InHistory)]
    [InlineData("test-model", "{\"SystemUpdateMode\":\"in-history\",\"ToolUpdateMode\":\"in-history\"}", true, ChatToolUpdateMode.InHistory)]
    [InlineData("test-model", "{\"SystemUpdateMode\":\"auto\",\"ToolUpdateMode\":\"full\"}", false, ChatToolUpdateMode.FullList)]
    [InlineData("test-model", "{bad json", false, ChatToolUpdateMode.FullList)]
    [DisplayName("能力解析_只认显式声明_未知值和Qwen默认回退")]
    public void Resolve_OnlyExplicitDeclaration_UnknownAndQwenFallback(String code, String? settings, Boolean expectedSystemInHistory, ChatToolUpdateMode expectedToolMode)
    {
        var model = new ModelConfig { Code = code, Settings = settings };

        var capabilities = ChatModelCapabilities.Resolve(model);

        Assert.Equal(expectedSystemInHistory, capabilities.SystemInHistory);
        Assert.Equal(expectedToolMode, capabilities.ToolMode);
        if (!expectedSystemInHistory)
            Assert.Equal(ChatSystemUpdateMode.MergeAtTop, capabilities.SystemMode);
    }

    [Fact]
    [DisplayName("能力解析_设置值忽略大小写和首尾空白")]
    public void Resolve_TrimsAndIgnoresCase()
    {
        var model = new ModelConfig
        {
            Code = "custom-model",
            Settings = "{\"SystemUpdateMode\":\" In-History \",\"ToolUpdateMode\":\" Addition-Only \"}",
        };

        var capabilities = ChatModelCapabilities.Resolve(model);

        Assert.True(capabilities.SystemInHistory);
        Assert.True(capabilities.ToolAdditionOnly);
        Assert.False(capabilities.ToolsInHistory);
        Assert.Equal(ChatSystemUpdateMode.InHistory, capabilities.SystemMode);
        Assert.Equal(ChatToolUpdateMode.AdditionOnly, capabilities.ToolMode);
    }

    [Fact]
    [DisplayName("仅 DeepSeek 客户端确认 Flash 系列历史内 system—其他内置协议客户端不误报")]
    public void SystemHistory_DeepSeekClientConfirmsOnlyFlashModels()
    {
        var claimants = typeof(ChatRequestCapabilities).Assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && typeof(ISystemHistorySupport).IsAssignableFrom(t))
            .Select(t => t.FullName)
            .ToList();

        Assert.Equal([typeof(NewLife.AI.Clients.OpenAI.DeepSeekChatClient).FullName], claimants);

        using var client = new NewLife.AI.Clients.OpenAI.DeepSeekChatClient("test-key");
        var support = Assert.IsAssignableFrom<ISystemHistorySupport>(client);
        Assert.True(support.GetSystemHistorySupport("deepseek-flash").Supported);
        Assert.True(support.GetSystemHistorySupport("deepseek-v4.1-flash").Supported);
        Assert.False(support.GetSystemHistorySupport("deepseek-v4-pro").Supported);
        Assert.False(support.GetSystemHistorySupport("qwen3.6-plus").Supported);
    }

    [Theory]
    [InlineData("deepseek-flash", null, true)]
    [InlineData("deepseek-v4.1-flash", null, true)]
    [InlineData("deepseek-v4-pro", null, false)]
    [InlineData("deepseek-flash", "{\"SystemUpdateMode\":\"auto\"}", false)]
    [InlineData("deepseek-flash", "{\"SystemUpdateMode\":\"in-history\"}", true)]
    [DisplayName("能力默认值_DeepSeekFlash默认历史内_显式关闭或其他模型回退")]
    public void Resolve_DeepSeekFlashDefaultInHistory(String code, String? settings, Boolean expected)
    {
        var model = new ModelConfig { Code = code, Settings = settings };

        var capabilities = ChatModelCapabilities.Resolve(model);

        Assert.Equal(expected, capabilities.SystemInHistory);
        Assert.Equal(expected ? ChatSystemUpdateMode.InHistory : ChatSystemUpdateMode.MergeAtTop, capabilities.SystemMode);
    }

    [Theory]
    [InlineData("test-model", null)]
    [InlineData("qwen3.6-plus", null)]
    [InlineData("qwen3.6-plus", "{\"SystemUpdateMode\":\"auto\"}")]
    [InlineData("qwen3.6-plus", "{bad json")]
    [DisplayName("系统更新_未声明或Qwen_合并到首条system")]
    public async Task SystemUpdate_UndeclaredOrQwen_MergesIntoTopSystem(String code, String? settings)
    {
        var client = new CapturingChatClient();
        var contributor = new DelegateTurnContributor(draft =>
        {
            draft.SystemSegments.Add("UPDATE");
            draft.TailSegments.Add("TAIL");
        });
        var core = new ChatFlowCore(client, contributors: [contributor]);
        var request = CreateRequest(code, settings, includeHead: true);

        var result = await core.ChatAsync(request);

        Assert.False(result.HasError);
        var chatRequest = Assert.IsType<ChatRequest>(client.LastRequest);
        Assert.Equal(ChatSystemUpdateMode.MergeAtTop, chatRequest.Capabilities!.SystemMode);
        Assert.Equal(2, chatRequest.Messages.Count);
        Assert.Equal("system", chatRequest.Messages[0].Role);
        var head = chatRequest.Messages[0].Content as String;
        Assert.StartsWith("BASE\n\n", head);
        Assert.Contains("UPDATE", head);
        Assert.DoesNotContain("TAIL", head);
        Assert.Equal("user", chatRequest.Messages[^1].Role);
        Assert.Equal("q\n\nTAIL", chatRequest.Messages[^1].Content as String);
    }

    [Fact]
    [DisplayName("系统更新_声明in-history且协议确认_保留顶部system并追加到历史末尾")]
    public async Task SystemUpdate_InHistory_AppendsSystemMessageAfterHistory()
    {
        var client = new CapturingChatClient { ConfirmSystemHistory = true };
        var contributor = new DelegateTurnContributor(draft =>
        {
            draft.SystemSegments.Add("UPDATE");
            draft.TailSegments.Add("TAIL");
        });
        var core = new ChatFlowCore(client, contributors: [contributor]);
        var request = CreateRequest("custom-model", "{\"SystemUpdateMode\":\"in-history\"}");
        request.Messages.Insert(0, new AiChatMessage { Role = "system", Content = "BASE" });
        request.Messages.Add(new AiChatMessage { Role = "assistant", Content = "a1" });
        request.Messages.Add(new AiChatMessage { Role = "user", Content = "q2" });

        var result = await core.ChatAsync(request);

        Assert.False(result.HasError);
        var chatRequest = Assert.IsType<ChatRequest>(client.LastRequest);
        Assert.Equal(ChatSystemUpdateMode.InHistory, chatRequest.Capabilities!.SystemMode);
        var messages = chatRequest.Messages;
        Assert.Equal(6, messages.Count);
        Assert.Equal("system", messages[0].Role);
        Assert.Equal("BASE", messages[0].Content as String);
        Assert.Equal("assistant", messages[2].Role);
        Assert.Equal("q2", messages[3].Content as String);
        Assert.Equal("system", messages[4].Role);
        Assert.Equal("UPDATE", messages[4].Content as String);
        var tail = messages[5];
        Assert.Equal("system", tail.Role);
        Assert.Equal("TAIL", tail.Content as String);

        var record = Assert.IsType<SystemSetUpdate>(chatRequest[ChatContextKeys.SystemSetUpdate]);
        Assert.Equal(ChatSystemUpdateMode.InHistory, record.RequestedMode);
        Assert.Equal(ChatSystemUpdateMode.InHistory, record.EffectiveMode);
        Assert.Null(record.FallbackReason);
        Assert.Equal(1, record.Segments);
        Assert.True(record.Applied);
    }

    [Fact]
    [DisplayName("系统更新_声明in-history但协议未确认_合并到顶部并记录降级原因")]
    public async Task SystemUpdate_InHistory_WithoutProtocolSupport_FallsBackAndRecords()
    {
        var client = new CapturingChatClient();
        var contributor = new DelegateTurnContributor(draft =>
        {
            draft.SystemSegments.Add("UPDATE");
            draft.TailSegments.Add("TAIL");
        });
        var core = new ChatFlowCore(client, contributors: [contributor]);
        var request = CreateRequest("custom-model", "{\"SystemUpdateMode\":\"in-history\"}");
        request.Messages.Insert(0, new AiChatMessage { Role = "system", Content = "BASE" });
        request.Messages.Add(new AiChatMessage { Role = "assistant", Content = "a1" });
        request.Messages.Add(new AiChatMessage { Role = "user", Content = "q2" });

        var result = await core.ChatAsync(request);

        Assert.False(result.HasError);
        var chatRequest = Assert.IsType<ChatRequest>(client.LastRequest);
        var messages = chatRequest.Messages;
        // 协议未确认支持：不得先把 system 追加到历史末尾再被协议层合并；实际就是顶部合并。
        Assert.Equal(4, messages.Count);
        Assert.Equal(1, messages.Count(m => m.Role == "system"));
        Assert.Equal("BASE\n\nUPDATE", messages[0].Content as String);
        Assert.Equal("q2\n\nTAIL", messages[^1].Content as String);

        var record = Assert.IsType<SystemSetUpdate>(chatRequest[ChatContextKeys.SystemSetUpdate]);
        Assert.Equal(ChatSystemUpdateMode.InHistory, record.RequestedMode);
        Assert.Equal(ChatSystemUpdateMode.MergeAtTop, record.EffectiveMode);
        Assert.Equal(SystemHistoryFallbackReasons.NotSupported, record.FallbackReason);
        Assert.Equal(1, record.Segments);
        Assert.True(record.Applied);
    }

    [Fact]
    [DisplayName("系统更新_观察者清空待记录项后_结果仍保留实际降级模式")]
    public async Task SystemUpdate_ResultSurvivesObserverConsumingEventRecord()
    {
        var client = new CapturingChatClient();
        var contributor = new DelegateTurnContributor(draft => draft.SystemSegments.Add("UPDATE"));
        var core = new ChatFlowCore(client, contributors: [contributor], requestObservers: [new ClearingObserver()]);
        var request = CreateRequest("custom-model", "{\"SystemUpdateMode\":\"in-history\"}");

        var result = await core.ChatAsync(request);

        Assert.False(result.HasError);
        var record = Assert.IsType<SystemSetUpdate>(result.SystemSetUpdate);
        Assert.Equal(ChatSystemUpdateMode.InHistory, record.RequestedMode);
        Assert.Equal(ChatSystemUpdateMode.MergeAtTop, record.EffectiveMode);
        Assert.Equal(SystemHistoryFallbackReasons.NotSupported, record.FallbackReason);
    }

    [Fact]
    [DisplayName("系统更新_调用方显式声明能力_优先于模型设置")]
    public async Task SystemUpdate_ExplicitCallerCapabilities_TakePrecedence()
    {
        var client = new CapturingChatClient { ConfirmSystemHistory = true };
        var contributor = new DelegateTurnContributor(draft => draft.SystemSegments.Add("UPDATE"));
        var core = new ChatFlowCore(client, contributors: [contributor]);
        var request = CreateRequest("qwen3.6-plus", null, includeHead: true);
        request.Options.Capabilities = new ChatRequestCapabilities { SystemInHistory = true };

        await core.ChatAsync(request);

        var chatRequest = Assert.IsType<ChatRequest>(client.LastRequest);
        Assert.Equal("BASE", chatRequest.Messages[0].Content as String);
        var appended = Assert.Single(chatRequest.Messages.Skip(1), m => m.Role == "system");
        Assert.Equal("UPDATE", appended.Content as String);
    }

    [Fact]
    [DisplayName("流式系统更新_声明in-history_同样追加到历史末尾")]
    public async Task StreamSystemUpdate_InHistory_AppendsSystemMessageAfterHistory()
    {
        var client = new CapturingChatClient { ConfirmSystemHistory = true };
        var contributor = new DelegateTurnContributor(draft => draft.SystemSegments.Add("UPDATE"));
        var core = new ChatFlowCore(client, contributors: [contributor]);
        var request = CreateRequest("custom-model", "{\"SystemUpdateMode\":\"in-history\"}", includeHead: true);

        await foreach (var _ in core.StreamAsync(request)) { }

        var chatRequest = Assert.IsType<ChatRequest>(client.LastRequest);
        Assert.Equal(ChatSystemUpdateMode.InHistory, chatRequest.Capabilities!.SystemMode);
        Assert.Equal("BASE", chatRequest.Messages[0].Content as String);
        Assert.Equal("system", chatRequest.Messages[^1].Role);
        Assert.Equal("UPDATE", chatRequest.Messages[^1].Content as String);
    }

    [Theory]
    [InlineData(null, ChatToolUpdateMode.FullList)]
    [InlineData("{\"ToolUpdateMode\":\"addition-only\"}", ChatToolUpdateMode.AdditionOnly)]
    [InlineData("{\"ToolUpdateMode\":\"in-history\"}", ChatToolUpdateMode.InHistory)]
    [DisplayName("工具装配_声明能力_首个请求始终发送完整初始工具表")]
    public async Task ToolAssembly_DeclaredCapability_StillSendsFullToolList(String? settings, ChatToolUpdateMode expectedMode)
    {
        var client = new CapturingChatClient();
        var core = new ChatFlowCore(client, tools: [new FixedToolProvider("alpha", "beta")], toolSetting: new StubToolSetting());
        var request = CreateRequest("custom-model", settings);
        request.EnableTools = true;

        var result = await core.ChatAsync(request);

        Assert.False(result.HasError);
        var chatRequest = Assert.IsType<ChatRequest>(client.LastRequest);
        Assert.Equal(expectedMode, chatRequest.Capabilities!.ToolMode);
        Assert.Equal(["alpha", "beta"], chatRequest.Tools!.Select(t => t.Function!.Name).ToArray());
    }

    [Fact]
    [DisplayName("工具装配_未知模型和Qwen_发送当前完整工具表")]
    public async Task ToolAssembly_UndeclaredAndQwen_SendsCurrentFullToolList()
    {
        var client = new CapturingChatClient();
        var core = new ChatFlowCore(client, tools: [new FixedToolProvider("alpha", "beta")], toolSetting: new StubToolSetting());
        var request = CreateRequest("qwen3.6-plus", null);
        request.EnableTools = true;

        var result = await core.ChatAsync(request);

        Assert.False(result.HasError);
        var chatRequest = Assert.IsType<ChatRequest>(client.LastRequest);
        Assert.Equal(ChatToolUpdateMode.FullList, chatRequest.Capabilities!.ToolMode);
        Assert.Equal(["alpha", "beta"], chatRequest.Tools!.Select(t => t.Function!.Name).ToArray());
    }

    [Fact]
    [DisplayName("能力字段_随ChatRequest与工具循环逐步骤保留")]
    public async Task Capabilities_FlowThroughRequestAndToolLoopSteps()
    {
        var declared = new ChatRequestCapabilities { SystemInHistory = true, ToolAdditionOnly = true };
        var client = new CapturingChatClient();
        var core = new ChatFlowCore(client, tools: [new FixedToolProvider("alpha")], toolSetting: new StubToolSetting());
        var request = CreateRequest("test-model", null);
        request.EnableTools = true;
        request.Options.Capabilities = declared;

        await core.ChatAsync(request);

        var chatRequest = Assert.IsType<ChatRequest>(client.LastRequest);
        Assert.Equal(ChatSystemUpdateMode.InHistory, chatRequest.Capabilities!.SystemMode);
        Assert.Equal(ChatToolUpdateMode.AdditionOnly, chatRequest.Capabilities.ToolMode);
    }

    private static ChatFlowRequest CreateRequest(String code, String? settings, Boolean includeHead = false)
    {
        var messages = new List<AiChatMessage>
        {
            new AiChatMessage { Role = "user", Content = "q" },
        };
        if (includeHead)
            messages.Insert(0, new AiChatMessage { Role = "system", Content = "BASE" });

        return new ChatFlowRequest
        {
            Model = new ModelConfig { Code = code, Settings = settings },
            Messages = messages,
            UserId = 1,
            ConversationId = 1,
        };
    }

    private sealed class CapturingChatClient : IChatClient, ISystemHistorySupport
    {
        public IChatRequest? LastRequest { get; private set; }

        /// <summary>模拟协议客户端明确确认支持历史内 system；默认不确认</summary>
        public Boolean ConfirmSystemHistory { get; init; }

        public SystemHistorySupport GetSystemHistorySupport(String? model)
            => ConfirmSystemHistory ? SystemHistorySupport.Enabled : SystemHistorySupport.Unsupported(SystemHistoryFallbackReasons.NotSupported);

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            LastRequest = request;
            var response = new ChatResponse();
            response.Add("ok", finishReason: FinishReason.Stop);
            return Task.FromResult<IChatResponse>(response);
        }

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            LastRequest = request;
            var chunk = new ChatResponse();
            chunk.AddDelta("ok", finishReason: FinishReason.Stop);
            yield return chunk;
            await Task.CompletedTask;
        }

        public void Dispose() { }
    }

    private sealed class FixedToolProvider(params String[] names) : IToolProvider
    {
        public IList<ChatTool> GetTools(ISet<String>? filterNames = null)
            => names.Select(n => new ChatTool
            {
                Type = "function",
                Function = new FunctionDefinition { Name = n, Description = n },
            }).ToList();

        public Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
            => Task.FromResult<IToolResult>(new ToolResult("ok"));
    }

    private sealed class StubToolSetting : IToolSetting
    {
        public Int32 ToolMaxIterations => 10;
        public Int32 ToolResultMaxChars => 0;
    }

    private sealed class DelegateTurnContributor(Action<TurnDraft> contribute) : ITurnContributor
    {
        public ValueTask ContributeAsync(TurnDraft draft, CancellationToken cancellationToken = default)
        {
            contribute(draft);
            return ValueTask.CompletedTask;
        }
    }

    /// <summary>模拟会话轨迹观察者消费待记录项，验证结果对象仍保留最终系统更新模式</summary>
    private sealed class ClearingObserver : ITurnRequestObserver
    {
        public void Observe(IChatRequest request, IDictionary<String, Object?> items)
            => items[ChatContextKeys.SystemSetUpdate] = null;
    }
}
