#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using NewLife.AI.Clients;
using NewLife.AI.Clients.Anthropic;
using NewLife.AI.Clients.OpenAI;
using NewLife.AI.Handlers;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using NewLife.AI.Turns;
using NewLife.ChatAI;
using NewLife.ChatAI.Entity;
using NewLife.ChatAI.Services;
using NewLife.Log;
using Xunit;

namespace XUnitTest.Gateway;

/// <summary>网关流式工具增量合并与内部工具事件隔离测试</summary>
[DisplayName("网关工具协议：共享 index 累积与内部工具隔离")]
public class GatewayToolProtocolTests
{
    [Fact]
    [DisplayName("流式累积：首片 id+name，后续只有 index+arguments，只产生一个完整调用")]
    public void Accumulator_IndexOnlyContinuations_MergeIntoSingleCall()
    {
        var accumulator = new ToolStreamRoundAccumulator((_, usage) => usage);

        accumulator.Observe(ToolDelta(0, "call_1", "get_weather", ""));
        accumulator.Observe(ToolDelta(0, "", "", "{\"city\":"));
        accumulator.Observe(ToolDelta(0, "", "", "\"北京\"}"));

        var call = Assert.Single(accumulator.ToolCalls);
        Assert.Equal("call_1", call.Id);
        Assert.Equal(0, call.Index);
        Assert.Equal("get_weather", call.Function?.Name);
        Assert.Equal("{\"city\":\"北京\"}", call.Function?.Arguments);
    }

    [Fact]
    [DisplayName("流式累积：并行交错分片按 index 各归各位，不串参数")]
    public void Accumulator_ParallelInterleavedChunks_MergeByIndex()
    {
        var accumulator = new ToolStreamRoundAccumulator((_, usage) => usage);

        accumulator.Observe(ToolDelta(1, "call_b", "beta", ""));
        accumulator.Observe(ToolDelta(0, "call_a", "alpha", ""));
        accumulator.Observe(ToolDelta(1, "", "", "{\"y\":"));
        accumulator.Observe(ToolDelta(0, "", "", "{\"x\":"));
        accumulator.Observe(ToolDelta(1, "", "", "2}"));
        accumulator.Observe(ToolDelta(0, "", "", "1}"));

        Assert.Equal(2, accumulator.ToolCalls.Count);
        var a = Assert.Single(accumulator.ToolCalls, t => t.Index == 0);
        var b = Assert.Single(accumulator.ToolCalls, t => t.Index == 1);
        Assert.Equal("call_a", a.Id);
        Assert.Equal("alpha", a.Function?.Name);
        Assert.Equal("{\"x\":1}", a.Function?.Arguments);
        Assert.Equal("call_b", b.Id);
        Assert.Equal("beta", b.Function?.Name);
        Assert.Equal("{\"y\":2}", b.Function?.Arguments);
    }

    [Fact]
    [DisplayName("流式累积：无 index 的续片按 id 兜底，两者都缺时按顺序兜底")]
    public void Accumulator_IdAndSequentialFallbacks_MergeWithoutLosingArguments()
    {
        var accumulator = new ToolStreamRoundAccumulator((_, usage) => usage);

        // 首片只有 id（index 缺失），后续片只带 index 与参数
        accumulator.Observe(ToolDelta(null, "call_1", "get_weather", ""));
        accumulator.Observe(ToolDelta(0, "", "", "{\"city\":\"北京\"}"));
        // 两者都缺失的网关：按最后一条顺序兜底
        accumulator.Observe(ToolDelta(null, "", "", "}"));

        var call = Assert.Single(accumulator.ToolCalls);
        Assert.Equal("call_1", call.Id);
        Assert.Equal("get_weather", call.Function?.Name);
        Assert.Equal("{\"city\":\"北京\"}}", call.Function?.Arguments);
    }

    [Fact]
    [DisplayName("流式累积：并行首片都缺 index，后续 index 续片仍各归各位")]
    public void Accumulator_ParallelCallsWithoutInitialIndex_MapByOriginalOrder()
    {
        var accumulator = new ToolStreamRoundAccumulator((_, usage) => usage);

        accumulator.Observe(ToolDelta(null, "call_a", "alpha", ""));
        accumulator.Observe(ToolDelta(null, "call_b", "beta", ""));
        accumulator.Observe(ToolDelta(0, "", "", "{\"x\":"));
        accumulator.Observe(ToolDelta(1, "", "", "{\"y\":"));
        accumulator.Observe(ToolDelta(0, "", "", "1}"));
        accumulator.Observe(ToolDelta(1, "", "", "2}"));

        Assert.Equal(2, accumulator.ToolCalls.Count);
        var a = Assert.Single(accumulator.ToolCalls, t => t.Id == "call_a");
        var b = Assert.Single(accumulator.ToolCalls, t => t.Id == "call_b");
        Assert.Equal(0, a.Index);
        Assert.Equal(1, b.Index);
        Assert.Equal("{\"x\":1}", a.Function?.Arguments);
        Assert.Equal("{\"y\":2}", b.Function?.Arguments);
    }

    [Fact]
    [DisplayName("流式累积：首片缺 index 的并行调用遇到 1 基编号，仍按首次出现顺序归属")]
    public void Accumulator_ParallelCallsWithoutInitialIndex_OneBasedIndexesStillMapInOrder()
    {
        var accumulator = new ToolStreamRoundAccumulator((_, usage) => usage);

        accumulator.Observe(ToolDelta(null, "call_a", "alpha", ""));
        accumulator.Observe(ToolDelta(null, "call_b", "beta", ""));
        accumulator.Observe(ToolDelta(1, "", "", "{\"x\":"));
        accumulator.Observe(ToolDelta(2, "", "", "{\"y\":"));
        accumulator.Observe(ToolDelta(1, "", "", "1}"));
        accumulator.Observe(ToolDelta(2, "", "", "2}"));

        var a = Assert.Single(accumulator.ToolCalls, t => t.Id == "call_a");
        var b = Assert.Single(accumulator.ToolCalls, t => t.Id == "call_b");
        Assert.Equal(1, a.Index);
        Assert.Equal(2, b.Index);
        Assert.Equal("{\"x\":1}", a.Function?.Arguments);
        Assert.Equal("{\"y\":2}", b.Function?.Arguments);
    }

    [Fact]
    [DisplayName("网关默认透传：真实分片形状得到完整参数，只发一个完整终态和一次 finish_reason")]
    public async Task GatewayPassThrough_RealisticChunks_EmitsOneCompleteDoneAndOneFinishReason()
    {
        var client = new ScriptedStreamClient(
        [
            [
                ToolDelta(0, "call_1", "get_weather", ""),
                ToolDelta(0, "", "", "{\"city\":"),
                ToolDelta(0, "", "", "\"北京\"}"),
                TextChunk("", FinishReason.ToolCalls),
            ],
        ]);
        var core = new ChatFlowCore(client);
        var request = CreateRequest(new ModelConfig { Code = "gateway-test" });
        var events = await CollectAsync(core.StreamAsync(request));

        var start = Assert.Single(events, e => e.Type == "tool_call_start");
        Assert.Equal("call_1", start.ToolCallId);
        Assert.Equal("get_weather", start.Name);
        var done = Assert.Single(events, e => e.Type == "tool_call_done");
        Assert.Equal("call_1", done.ToolCallId);
        Assert.Equal("{\"city\":\"北京\"}", done.Result);
        Assert.False(start.IsInternal);
        Assert.False(done.IsInternal);

        var messageDone = Assert.Single(events, e => e.Type == "message_done");
        Assert.Equal("tool_calls", messageDone.FinishReason);

        // 经网关三种协议外形共用的块转换：参数只下发一次、finish_reason 只在唯一终态出现
        var chunks = ConvertGatewayChunks(events);
        var toolArguments = String.Concat(chunks
            .SelectMany(c => c.Messages ?? [])
            .SelectMany(m => m.Delta?.ToolCalls ?? [])
            .Select(tc => tc.Function?.Arguments ?? ""));
        Assert.Equal("{\"city\":\"北京\"}", toolArguments);
        var finished = chunks
            .SelectMany(c => c.Messages ?? [])
            .Where(m => m.FinishReason != null)
            .ToList();
        var finish = Assert.Single(finished);
        Assert.Equal(FinishReason.ToolCalls, finish.FinishReason);
    }

    [Fact]
    [DisplayName("服务端工具循环：内部工具事件带标记且保留在 Web 事件流，网关标准输出无工具调用、无提前结束")]
    public async Task ServerToolLoop_InternalToolEvents_AreMarkedAndHiddenFromGateway()
    {
        var provider = new CountingToolProvider(("server_tool", false));
        var client = new ScriptedStreamClient(
        [
            [ToolDelta(0, "call_s1", "server_tool", "{}", FinishReason.ToolCalls)],
            [TextChunk("完成", FinishReason.Stop)],
        ]);
        var core = new ChatFlowCore(client, tools: [provider], toolSetting: new StubToolSetting(), contributors: [new SelectToolsContributor("server_tool")]);
        var request = CreateRequest(new ModelConfig { Code = "gateway-test" });
        request.EnableTools = true;
        request.EnableUsageByte = false;

        var events = await CollectAsync(core.StreamAsync(request));

        Assert.Equal(1, provider.Calls);
        var toolEvents = events.Where(e => e.Type is "tool_call_start" or "tool_call_done" or "tool_call_error").ToList();
        Assert.NotEmpty(toolEvents);
        Assert.All(toolEvents, e => Assert.True(e.IsInternal));
        // Web 轨迹仍保留完整内部工具事件（带标记），不丢结果
        Assert.Contains(toolEvents, e => e.Type == "tool_call_done" && e.ToolCallId == "call_s1");
        Assert.Equal("完成", String.Concat(events.Where(e => e.Type == "content_delta").Select(e => e.Content)));
        var messageDone = Assert.Single(events, e => e.Type == "message_done");
        Assert.Equal("stop", messageDone.FinishReason);

        // 网关协议输出：跳过内部工具事件后没有任何 tool_calls / tool_use / function_call，也不会提前 tool_calls 结束
        var gatewayEvents = events.Where(e => !e.IsInternal).ToList();
        Assert.DoesNotContain(gatewayEvents, e => e.Type is "tool_call_start" or "tool_call_done" or "tool_call_error");
        Assert.All(
            gatewayEvents.Where(e => e.Type.StartsWith("tool_call", StringComparison.Ordinal)),
            e => Assert.Null(GatewayService.ConvertEventToChunk(e, "gateway-test")));
        var chunks = ConvertGatewayChunks(gatewayEvents);
        Assert.DoesNotContain(chunks.SelectMany(c => c.Messages ?? []), m => m.Delta?.ToolCalls is { Count: > 0 });
        var finish = Assert.Single(chunks.SelectMany(c => c.Messages ?? []).Where(m => m.FinishReason != null));
        Assert.Equal(FinishReason.Stop, finish.FinishReason);
    }

    [Fact]
    [DisplayName("网关流式成功终态在完成处理器之后发出，给私有轨迹保存留出时序")]
    public async Task GatewayStream_MessageDone_IsLastAfterCompletionHandlers()
    {
        var handler = new SeenCompletedHandler();
        var services = new ServiceCollection()
            .AddSingleton<ITurnCompletedHandler>(handler)
            .BuildServiceProvider();
        var client = new ScriptedStreamClient(streamRounds:
        [
            new IChatResponse[] { TextChunk("最终回答", FinishReason.Stop) },
        ]);
        var flow = new RecordingGatewayFlow(client, services, new CountingToolProvider(("noop", false)));

        var events = await CollectAsync(flow.StreamGatewayAsync(
            [new AiChatMessage { Role = "user", Content = "你好" }],
            new ModelConfig { Code = "gateway-test", Name = "gateway-test" },
            0, 0, null, CancellationToken.None));

        Assert.True(handler.Seen);
        Assert.True(handler.SawToolRun);
        Assert.Equal("message_done", events[^1].Type);
        Assert.DoesNotContain(events.Take(events.Count - 1), e => e.Type == "message_done");
    }

    [Fact]
    [DisplayName("服务端工具循环非流式：只返回最终答案，ClientToolCalls 为空但 ToolCalls 仍保留内部执行记录")]
    public async Task ServerToolLoop_NonStream_ReturnsFinalAnswerWithNoClientToolCalls()
    {
        var provider = new CountingToolProvider(("server_tool", false));
        var client = new ScriptedStreamClient(
            streamRounds: [],
            responses:
            [
                ToolMessage("call_s1", "server_tool", "{}"),
                TextMessage("完成"),
            ]);
        var core = new ChatFlowCore(client, tools: [provider], toolSetting: new StubToolSetting(), contributors: [new SelectToolsContributor("server_tool")]);
        var request = CreateRequest(new ModelConfig { Code = "gateway-test" });
        request.EnableTools = true;
        request.EnableUsageByte = false;

        var result = await core.ChatAsync(request);

        Assert.False(result.HasError);
        Assert.Equal(1, provider.Calls);
        Assert.Equal("完成", result.Content);
        Assert.Empty(result.ClientToolCalls);
        Assert.Contains(result.ToolCalls, t => t.Id == "call_s1" && t.Status == ToolCallStatus.Done);
    }

    [Fact]
    [DisplayName("网关非流式：服务端循环执行工具后只向客户端返回最终文本，finish_reason=stop，不带 tool_calls")]
    public async Task GatewayNonStream_ServerToolLoop_ReturnsFinalTextOnly()
    {
        var provider = new CountingToolProvider(("server_tool", false));
        var client = new ScriptedStreamClient(
            streamRounds: [],
            responses:
            [
                ToolMessage("call_s1", "server_tool", "{}"),
                TextMessage("完成"),
            ]);
        var flow = new ServerToolGatewayFlow(client, provider);

        var response = await flow.CompletionGatewayAsync(
            [new AiChatMessage { Role = "user", Content = "执行服务端工具" }],
            new ModelConfig { Code = "gateway-test", Name = "gateway-test" },
            0,
            0,
            null,
            CancellationToken.None);

        Assert.Equal(1, provider.Calls);
        var choice = Assert.Single(response.Messages!);
        Assert.Equal(FinishReason.Stop, choice.FinishReason);
        Assert.Equal("完成", choice.Message!.Content);
        Assert.True(choice.Message!.ToolCalls == null || choice.Message!.ToolCalls!.Count == 0);
    }

    [Fact]
    [DisplayName("非流式客户端工具缺 ID：自动补齐并保留为客户端待执行，不能静默丢失")]
    public async Task GatewayNonStream_ClientToolWithoutId_IsPreserved()
    {
        var client = new ScriptedStreamClient(
            streamRounds: [],
            responses: [ToolMessage("", "client_tool", "{\"x\":1}")]);
        var core = new ChatFlowCore(client);
        var request = CreateRequest(new ModelConfig { Code = "gateway-test" });

        var result = await core.ChatAsync(request);

        var call = Assert.Single(result.ClientToolCalls);
        Assert.False(String.IsNullOrEmpty(call.Id));
        Assert.Equal("client_tool", call.Name);
        Assert.Equal("{\"x\":1}", call.Arguments);
        Assert.Equal("client_tool", Assert.Single(result.ToolCalls).Name);
    }

    [Fact]
    [DisplayName("混合调用轮：先执行服务端工具，客户端只收到自己的工具事件")]
    public async Task MixedClientToolRound_ExecutesServerAndExposesOnlyClientTool()
    {
        var provider = new CountingToolProvider(("server_tool", false));
        var client = new ScriptedStreamClient(
        [
            [
                ToolDelta(0, "call_s", "server_tool", "{}"),
                ToolDelta(1, "call_c", "client_tool", "{\"q\":1}", FinishReason.ToolCalls),
            ],
        ]);
        var core = new ChatFlowCore(client, tools: [provider], toolSetting: new StubToolSetting(), contributors: [new SelectToolsContributor("server_tool")]);
        var request = CreateRequest(new ModelConfig { Code = "gateway-test" });
        request.EnableTools = true;
        request.EnableUsageByte = false;
        request.Options.Tools = [new ChatTool { Type = "function", Function = new FunctionDefinition { Name = "client_tool" } }];

        var events = await CollectAsync(core.StreamAsync(request));

        Assert.Equal(1, provider.Calls);
        var toolEvents = events.Where(e => e.Type is "tool_call_start" or "tool_call_done").ToList();
        Assert.NotEmpty(toolEvents);
        // 服务端的提前预览与完整事件都必须是内部事件，不能从网关协议出去
        var serverEvents = toolEvents.Where(e => e.ToolCallId == "call_s").ToList();
        Assert.NotEmpty(serverEvents);
        Assert.All(serverEvents, e => Assert.True(e.IsInternal));
        // 只有客户端自己声明的调用不带内部标记
        var clientEvents = toolEvents.Where(e => !e.IsInternal).ToList();
        Assert.Contains(clientEvents, e => e.Type == "tool_call_done" && e.ToolCallId == "call_c");
        Assert.Contains(clientEvents, e => e.Type == "tool_call_start" && e.ToolCallId == "call_c");
        Assert.DoesNotContain(clientEvents, e => e.ToolCallId == "call_s");
        Assert.Equal("tool_calls", Assert.Single(events, e => e.Type == "message_done").FinishReason);
    }

    [Fact]
    [DisplayName("非流式混合调用：执行服务端工具，只把客户端调用列为待执行")]
    public async Task MixedClientToolRound_NonStream_ExecutesServerAndReturnsOnlyClientPending()
    {
        var provider = new CountingToolProvider(("server_tool", false));
        var client = new ScriptedStreamClient(streamRounds: [], responses:
        [
            MixedToolMessage(("call_s", "server_tool", "{}"), ("call_c", "client_tool", "{\"q\":1}")),
        ]);
        var core = new ChatFlowCore(client, tools: [provider], toolSetting: new StubToolSetting(), contributors: [new SelectToolsContributor("server_tool")]);
        var request = CreateRequest(new ModelConfig { Code = "gateway-test" });
        request.EnableTools = true;
        request.EnableUsageByte = false;
        request.Options.Tools = [new ChatTool { Type = "function", Function = new FunctionDefinition { Name = "client_tool" } }];

        var result = await core.ChatAsync(request);

        Assert.False(result.HasError);
        Assert.Equal(1, provider.Calls);
        Assert.Equal("tool_calls", result.FinishReason);
        var pending = Assert.Single(result.ClientToolCalls);
        Assert.Equal("call_c", pending.Id);
        Assert.Equal("client_tool", pending.Name);
        Assert.Contains(result.ToolCalls, t => t.Id == "call_s" && t.Status == ToolCallStatus.Done);
        Assert.DoesNotContain(result.ClientToolCalls, t => t.Id == "call_s");
    }

    [Fact]
    [DisplayName("Anthropic / Responses 编码器：内部工具事件不产生 tool_use / function_call 输出")]
    public void ProtocolEncoders_InternalToolEvents_AreIgnored()
    {
        var start = ChatStreamEvent.ToolCallStart("call_s1", "server_tool", "{}");
        start.IsInternal = true;
        var done = ChatStreamEvent.ToolCallDone("call_s1", "工具结果");
        done.IsInternal = true;

        var anthropic = new AnthropicStreamEncoder("msg_test", "gateway-test");
        Assert.Empty(anthropic.OnEvent(start));
        Assert.Empty(anthropic.OnEvent(done));

        var responses = new OpenAIResponsesStreamEncoder("resp_test", "gateway-test");
        Assert.Empty(responses.OnEvent(start));
        Assert.Empty(responses.OnEvent(done));
    }

    #region 辅助
    private static ChatFlowRequest CreateRequest(ModelConfig model) => new()
    {
        Source = ChatFlowSource.Gateway,
        Model = model,
        Messages = [new AiChatMessage { Role = "user", Content = "请用工具" }],
        EnableUsageByte = false,
    };

    private static ChatResponse ToolDelta(Int32? index, String id, String name, String? arguments, FinishReason? finishReason = null)
    {
        var response = new ChatResponse { Object = "chat.completion.chunk" };
        response.AddToolCallDelta(id, name, arguments, finishReason, index ?? 0);
        // AddToolCallDelta 始终写 index；模拟“首片缺 index”的网关时还原为 null
        if (index == null && response.Messages?.FirstOrDefault()?.Delta?.ToolCalls is { Count: > 0 } calls)
            calls[0].Index = null;
        return response;
    }

    private static ChatResponse TextChunk(String text, FinishReason? finishReason = null)
    {
        var response = new ChatResponse { Object = "chat.completion.chunk" };
        response.AddDelta(text, finishReason: finishReason);
        return response;
    }

    private static ChatResponse ToolMessage(String id, String name, String arguments)
    {
        var response = new ChatResponse { Object = "chat.completion" };
        var choice = response.Add(null, null, FinishReason.ToolCalls);
        choice.Message = new AiChatMessage
        {
            Role = "assistant",
            ToolCalls =
            [
                new ToolCall
                {
                    Id = id,
                    Type = "function",
                    Function = new FunctionCall { Name = name, Arguments = arguments },
                },
            ],
        };
        return response;
    }

    private static ChatResponse MixedToolMessage(params (String Id, String Name, String Arguments)[] calls)
    {
        var response = new ChatResponse { Object = "chat.completion" };
        var choice = response.Add(null, null, FinishReason.ToolCalls);
        choice.Message = new AiChatMessage
        {
            Role = "assistant",
            ToolCalls = calls.Select(call => new ToolCall
            {
                Id = call.Id,
                Type = "function",
                Function = new FunctionCall { Name = call.Name, Arguments = call.Arguments },
            }).ToList(),
        };
        return response;
    }

    private static ChatResponse TextMessage(String text)
    {
        var response = new ChatResponse { Object = "chat.completion" };
        response.Add(text, finishReason: FinishReason.Stop);
        return response;
    }

    private static async Task<List<ChatStreamEvent>> CollectAsync(IAsyncEnumerable<ChatStreamEvent> source)
    {
        var events = new List<ChatStreamEvent>();
        await foreach (var ev in source)
            events.Add(ev);
        return events;
    }

    /// <summary>按真实控制器同样的规则把事件转成网关流式块：跳过内部事件，仅按非内部工具事件计算 hasToolCalls 与 index</summary>
    private static List<ChatResponse> ConvertGatewayChunks(IList<ChatStreamEvent> events)
    {
        var chunks = new List<ChatResponse>();
        var hasToolCalls = false;
        var indexes = new Dictionary<String, Int32>(StringComparer.Ordinal);
        foreach (var ev in events)
        {
            if (ev.Type is "tool_call_start" or "tool_call_done" or "tool_call_error") hasToolCalls = true;
            var toolIndex = 0;
            if (!String.IsNullOrEmpty(ev.ToolCallId) && !indexes.TryGetValue(ev.ToolCallId!, out toolIndex))
            {
                toolIndex = indexes.Count;
                indexes[ev.ToolCallId!] = toolIndex;
            }
            var chunk = GatewayService.ConvertEventToChunk(ev, "gateway-test", hasToolCalls, toolIndex);
            if (chunk != null) chunks.Add(chunk);
        }
        return chunks;
    }

    private sealed class ScriptedStreamClient : IChatClient
    {
        private readonly Queue<IReadOnlyList<IChatResponse>> _streamRounds;
        private readonly Queue<IChatResponse> _responses;

        public ScriptedStreamClient(IEnumerable<IReadOnlyList<IChatResponse>>? streamRounds = null, IEnumerable<IChatResponse>? responses = null)
        {
            _streamRounds = new Queue<IReadOnlyList<IChatResponse>>(streamRounds ?? []);
            _responses = new Queue<IChatResponse>(responses ?? []);
        }

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(_responses.Dequeue());

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var round = _streamRounds.Count > 0 ? _streamRounds.Dequeue() : [];
            foreach (var chunk in round)
                yield return chunk;
            await Task.CompletedTask;
        }

        public void Dispose() { }
    }

    private sealed class CountingToolProvider(params (String Name, Boolean System)[] tools) : IToolProvider
    {
        public Int32 Calls { get; private set; }

        public IList<ChatTool> GetTools(ISet<String>? filterNames = null)
        {
            var list = new List<ChatTool>();
            foreach (var (name, system) in tools)
            {
                if (filterNames == null || filterNames.Count == 0 || system || filterNames.Contains(name))
                    list.Add(new ChatTool { Type = "function", Function = new FunctionDefinition { Name = name, Description = name } });
            }
            return list;
        }

        public Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult<IToolResult>(new ToolResult("工具结果"));
        }
    }

    private sealed class StubToolSetting : IToolSetting
    {
    }

    private sealed class SelectToolsContributor(params String[] names) : ITurnContributor
    {
        public ValueTask ContributeAsync(TurnDraft draft, CancellationToken cancellationToken = default)
        {
            foreach (var name in names)
                draft.SelectedTools.Add(name);
            return ValueTask.CompletedTask;
        }
    }

    /// <summary>启用工具循环并注入测试提供者的网关流程，用于验证 MessageFlowForGateway 非流式响应组装</summary>
    private sealed class ServerToolGatewayFlow : MessageFlowForGateway
    {
        private readonly IChatClient _client;

        public ServerToolGatewayFlow(IChatClient client, IToolProvider provider)
            : base(null!, new ChatSetting(), null, Logger.Null, null)
        {
            _client = client;
            ToolProviders = [provider];
        }

        protected override IChatClient? CreateClient(ModelConfig model) => _client;

        protected override TurnProfile CreateTurnProfile(ChatFlowRequest request)
        {
            var profile = base.CreateTurnProfile(request);
            profile.EnableTools = true;
            return profile;
        }
    }

    private sealed class RecordingGatewayFlow : MessageFlowForGateway
    {
        private readonly IChatClient _client;
        private readonly IToolProvider? _provider;

        public RecordingGatewayFlow(IChatClient client, IServiceProvider services, IToolProvider? provider = null)
            : base(null!, new ChatSetting(), null, Logger.Null, services)
        {
            _client = client;
            _provider = provider;
            if (provider != null) ToolProviders = [provider];
        }

        protected override TurnProfile CreateTurnProfile(ChatFlowRequest request)
        {
            var profile = base.CreateTurnProfile(request);
            profile.EnableTools = _provider != null;
            return profile;
        }

        protected override IChatClient? CreateClient(ModelConfig model) => _client;
    }

    private sealed class SeenCompletedHandler : ITurnCompletedHandler, ITurnSourceScope
    {
        public Boolean Seen { get; private set; }

        public Boolean SawToolRun { get; private set; }

        public ChatFlowSource SupportedSources => ChatFlowSource.Gateway;

        public ValueTask HandleAsync(TurnCompleted completed, CancellationToken cancellationToken = default)
        {
            Seen = true;
            SawToolRun = completed.Context?["ToolRun"] is ToolRunResult;
            return ValueTask.CompletedTask;
        }
    }
    #endregion
}
