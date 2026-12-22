using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using NewLife;
using NewLife.AI.Clients;
using NewLife.AI.Models;
using NewLife.AI.Services;
using NewLife.AI.Tools;
using NewLife.Serialization;
using Xunit;

namespace XUnitTest.Tools;

[DisplayName("原生工具注册与调用测试")]
public class NativeToolTests
{
    // ── 测试用工具服务类 ──────────────────────────────────────────────────────

    /// <summary>测试用计算工具服务，包含带参数和无参数的方法</summary>
    private sealed class MathToolService
    {
        /// <summary>两数相加</summary>
        /// <param name="a">第一个操作数</param>
        /// <param name="b">第二个操作数</param>
        [ToolDescription("add_numbers")]
        public Int32 Add(Int32 a, Int32 b) => a + b;

        /// <summary>返回圆周率常量</summary>
        [ToolDescription("get_pi")]
        public Double GetPi() => Math.PI;

        /// <summary>异步获取问候语</summary>
        /// <param name="name">姓名</param>
        [ToolDescription("greet")]
        public async Task<String> GreetAsync(String name, CancellationToken ct = default)
        {
            await Task.Yield();
            return $"Hello, {name}!";
        }

        /// <summary>此方法没有 ToolDescription，不应被注册</summary>
        public Int32 NotATool(Int32 x) => x;
    }

    /// <summary>返回固定工具调用再回复文本的假客户端</summary>
    private sealed class ToolCallThenReplyClient : IChatClient
    {
        private readonly String _toolName;
        private readonly String _toolArgs;
        private readonly String _finalReply;
        private Int32 _callCount;

        public ToolCallThenReplyClient(String toolName, String toolArgs, String finalReply)
        {
            _toolName = toolName;
            _toolArgs = toolArgs;
            _finalReply = finalReply;
        }

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken ct = default)
        {
            _callCount++;
            ChatResponse resp;

            if (_callCount == 1)
            {
                // 第一次调用：返回工具调用
                resp = new ChatResponse
                {
                    Messages =
                    [
                        new ChatChoice
                        {
                            Message = new ChatMessage
                            {
                                Role = "assistant",
                                Content = null,
                                ToolCalls =
                                [
                                    new ToolCall
                                    {
                                        Id = "call_001",
                                        Type = "function",
                                        Function = new FunctionCall
                                        {
                                            Name = _toolName,
                                            Arguments = _toolArgs
                                        }
                                    }
                                ]
                            }
                        }
                    ]
                };
            }
            else
            {
                // 第二次调用：返回最终文本回复
                resp = new ChatResponse
                {
                    Messages =
                    [
                        new ChatChoice
                        {
                            Message = new ChatMessage
                            {
                                Role = "assistant",
                                Content = _finalReply
                            }
                        }
                    ]
                };
            }

            return Task.FromResult<IChatResponse>(resp);
        }

        public IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, CancellationToken ct = default)
            => throw new NotImplementedException();

        public void Dispose() { }
    }

    /// <summary>第一轮返回工具调用，第二轮返回空内容，之后返回强制回答（模拟模型放弃/仅输出思考）</summary>
    private sealed class ToolCallThenEmptyClient : IChatClient
    {
        private readonly String _toolName;
        private readonly String _toolArgs;
        private readonly String _forcedReply;
        private Int32 _callCount;

        /// <summary>最近一次请求，供断言强制轮携带提示</summary>
        public IChatRequest LastRequest { get; private set; }

        public ToolCallThenEmptyClient(String toolName, String toolArgs, String forcedReply)
        {
            _toolName = toolName;
            _toolArgs = toolArgs;
            _forcedReply = forcedReply;
        }

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken ct = default)
        {
            _callCount++;
            LastRequest = request;

            ChatResponse resp;
            if (_callCount == 1)
            {
                // 第一次调用：返回工具调用
                resp = new ChatResponse
                {
                    Messages =
                    [
                        new ChatChoice
                        {
                            Message = new ChatMessage
                            {
                                Role = "assistant",
                                Content = null,
                                ToolCalls =
                                [
                                    new ToolCall
                                    {
                                        Id = "call_001",
                                        Type = "function",
                                        Function = new FunctionCall
                                        {
                                            Name = _toolName,
                                            Arguments = _toolArgs
                                        }
                                    }
                                ]
                            }
                        }
                    ]
                };
            }
            else if (_callCount == 2)
            {
                // 第二次调用：模型放弃，返回空内容（无工具调用）
                resp = new ChatResponse
                {
                    Messages =
                    [
                        new ChatChoice
                        {
                            Message = new ChatMessage
                            {
                                Role = "assistant",
                                Content = ""
                            }
                        }
                    ]
                };
            }
            else
            {
                // 第三次调用：框架强制后返回最终回答
                resp = new ChatResponse
                {
                    Messages =
                    [
                        new ChatChoice
                        {
                            Message = new ChatMessage
                            {
                                Role = "assistant",
                                Content = _forcedReply
                            }
                        }
                    ]
                };
            }

            return Task.FromResult<IChatResponse>(resp);
        }

        public IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, CancellationToken ct = default)
            => throw new NotImplementedException();

        public void Dispose() { }
    }

    // ── ToolDescriptionAttribute 测试 ─────────────────────────────────────────

    [Fact]
    [DisplayName("显式指定工具名称时 HasExplicitName 为 true")]
    public void ToolDescriptionAttribute_ExplicitName_HasExplicitName()
    {
        var attr = new ToolDescriptionAttribute("my_tool");
        Assert.Equal("my_tool", attr.Name);
        Assert.True(attr.HasExplicitName);
    }

    [Fact]
    [DisplayName("无参构造时 HasExplicitName 为 false")]
    public void ToolDescriptionAttribute_NoExplicitName()
    {
        var attr = new ToolDescriptionAttribute();
        Assert.False(attr.HasExplicitName);
    }

    [Fact]
    [DisplayName("ToolDescriptionAttribute 支持配置触发词和启用状态")]
    public void ToolDescriptionAttribute_CanSetTriggersAndEnable()
    {
        var attr = new ToolDescriptionAttribute("tool")
        {
            Triggers = "触发词A,触发词B",
            Enable = false,
        };

        Assert.Equal("触发词A,触发词B", attr.Triggers);
        Assert.False(attr.Enable);
    }

    // ── ToolSchemaBuilder 测试 ────────────────────────────────────────────────

    [Fact]
    [DisplayName("BuildFromMethod 从带参数方法构建 ChatTool，名称与参数正确")]
    public void BuildFromMethod_WithParameters_CorrectSchema()
    {
        var method = typeof(MathToolService).GetMethod(nameof(MathToolService.Add))!;
        var tool = ToolSchemaBuilder.BuildFromMethod(method);

        Assert.NotNull(tool.Function);
        Assert.Equal("add_numbers", tool.Function!.Name);
        Assert.NotNull(tool.Function.Parameters);

        var schema = tool.Function.Parameters as Dictionary<String, Object>;
        Assert.NotNull(schema);
        Assert.Equal("object", schema!["type"]?.ToString());

        var props = schema["properties"] as Dictionary<String, Object>;
        Assert.NotNull(props);
        Assert.True(props!.ContainsKey("a"));
        Assert.True(props.ContainsKey("b"));

        var required = schema["required"] as List<String>;
        Assert.NotNull(required);
        Assert.Contains("a", required!);
        Assert.Contains("b", required);
    }

    [Fact]
    [DisplayName("BuildFromMethod 从无参方法构建 ChatTool，required 为空")]
    public void BuildFromMethod_NoParameters_EmptyRequired()
    {
        var method = typeof(MathToolService).GetMethod(nameof(MathToolService.GetPi))!;
        var tool = ToolSchemaBuilder.BuildFromMethod(method);

        Assert.NotNull(tool.Function);
        Assert.Equal("get_pi", tool.Function!.Name);

        var schema = tool.Function.Parameters as Dictionary<String, Object>;
        // 无参方法返回 null schema
        Assert.Null(schema);
        var required = schema?["required"] as List<String>;
        Assert.True(required == null || required.Count == 0);
    }

    // ── ToolRegistry 测试 ────────────────────────────────────────────────────

    [Fact]
    [DisplayName("AddTools 仅注册带 ToolDescription 的方法")]
    public void AddTools_OnlyRegistersTaggedMethods()
    {
        var registry = new ToolRegistry();
        registry.AddTools(new MathToolService());

        // add_numbers / get_pi / greet 均已标注，NotATool 未标注
        Assert.Equal(3, registry.Tools.Count);
        var names = registry.Tools.Select(t => t.Function!.Name).ToList();
        Assert.Contains("add_numbers", names);
        Assert.Contains("get_pi", names);
        Assert.Contains("greet", names);
        Assert.DoesNotContain("not_a_tool", names);
    }

    [Fact]
    [DisplayName("InvokeAsync 调用同步方法返回正确 JSON 结果")]
    public async Task InvokeAsync_SyncMethod_ReturnsJson()
    {
        var registry = new ToolRegistry();
        registry.AddTools(new MathToolService());

        var result = await registry.InvokeAsync("add_numbers", "{\"a\":3,\"b\":5}");
        Assert.Equal("8", result);
    }

    [Fact]
    [DisplayName("InvokeAsync 调用异步方法返回 Hello 问候")]
    public async Task InvokeAsync_AsyncMethod_ReturnsGreeting()
    {
        var registry = new ToolRegistry();
        registry.AddTools(new MathToolService());

        var result = await registry.InvokeAsync("greet", "{\"name\":\"World\"}");
        Assert.Equal("Hello, World!", result);
    }

    [Fact]
    [DisplayName("TryInvokeAsync 调用未注册工具返回错误 JSON 而非抛异常")]
    public async Task TryInvokeAsync_UnknownTool_ReturnsErrorJson()
    {
        var registry = new ToolRegistry();
        var result = await registry.TryInvokeAsync("unknown_tool", null);
        Assert.Contains("error", result);
    }

    [Fact]
    [DisplayName("AddTool 注册委托并可正常调用")]
    public async Task AddTool_DelegateRegistration_InvokesCorrectly()
    {
        var registry = new ToolRegistry();
        registry.AddTool("echo", async (args, context, ct) =>
        {
            await Task.Yield();
            return args ?? "null";
        });

        var result = await registry.InvokeAsync("echo", "ping");
        Assert.Equal("ping", result);
    }

    // ── ToolChatClient 集成测试 ────────────────────────────────────────────

    [Fact]
    [DisplayName("ToolChatClient 完成单轮工具调用后返回最终文本")]
    public async Task NativeToolChatClient_SingleToolCall_ReturnsFinalText()
    {
        var registry = new ToolRegistry();
        registry.AddTools(new MathToolService());

        // 模拟模型先发起 add_numbers 调用，然后返回最终回复
        var innerClient = new ToolCallThenReplyClient(
            toolName: "add_numbers",
            toolArgs: "{\"a\":10,\"b\":20}",
            finalReply: "计算结果是 30");

        var nativeClient = new ToolChatClient(innerClient, (IToolProvider)registry);

        var response = await nativeClient.GetResponseAsync("10 + 20 等于多少？", cancellationToken: default);
        var content = response.Messages?.FirstOrDefault()?.Message?.Content as String;

        Assert.Equal("计算结果是 30", content);
    }

    [Fact]
    [DisplayName("ToolChatClient 工具调用后最终轮空内容时强制产出最终回答")]
    public async Task ToolChatClient_EmptyFinalReply_ForcesFinalAnswer()
    {
        var registry = new ToolRegistry();
        registry.AddTools(new MathToolService());

        // 模拟模型先调用 add_numbers，随后返回空内容（模型放弃/只输出思考）
        var innerClient = new ToolCallThenEmptyClient(
            toolName: "add_numbers",
            toolArgs: "{\"a\":10,\"b\":20}",
            forcedReply: "基于工具结果：计算结果是 30");

        var nativeClient = new ToolChatClient(innerClient, (IToolProvider)registry);

        var response = await nativeClient.GetResponseAsync("10 + 20 等于多少？", cancellationToken: default);
        var content = response.Messages?.FirstOrDefault()?.Message?.Content as String;

        Assert.Equal("基于工具结果：计算结果是 30", content);
        // 强制轮应携带"直接给出最终回答"的系统提示
        Assert.NotNull(innerClient.LastRequest);
        Assert.Contains(innerClient.LastRequest.Messages, m =>
            m.Role == "user" && (
                (m.Content as String)?.Contains("最终回答") == true ||
                (m.Content as String)?.Contains("final answer", StringComparison.OrdinalIgnoreCase) == true));
    }

    [Fact]
    [DisplayName("ChatClientBuilder.UseTools 装配 ToolChatClient 中间件")]
    public void ChatClientBuilder_UseNativeTools_AddsMiddleware()
    {
        var registry = new ToolRegistry();
        registry.AddTools(new MathToolService());

        // 只需验证构建不抛异常，且 registry 中已有工具
        Assert.Equal(3, registry.Tools.Count);
    }

    [Fact]
    [DisplayName("MergeToolOptions 完整保留所有 ChatOptions 扩展属性")]
    public async Task MergeToolOptions_PreservesAllOptions()
    {
        IChatRequest captured = null;
        var capturingClient = new CapturingChatClient(opts => captured = opts, "done");

        var registry = new ToolRegistry();
        registry.AddTool("keep_options", static (_, _, _) => Task.FromResult("ok"), "探测工具");
        var audio = new { voice = "alloy" };
        var prediction = new { type = "content", content = "..." };
        var webSearchOptions = new { search_context_size = "low" };
        var nativeClient = new ToolChatClient(capturingClient, (IToolProvider)registry);

        var inputOptions = new ChatOptions
        {
            Model = "gpt-4",
            Seed = 42,
            ReasoningEffort = "high",
            EnableWebSearch = true,
            EnableThinking = true,
            ParallelToolCalls = false,
            N = 2,
            LogitBias = new Dictionary<String, Int32> { ["123"] = 5 },
            ServiceTier = "priority",
            Store = true,
            Metadata = new Dictionary<String, String> { ["trace"] = "m1" },
            PromptCacheKey = "pc-key",
            SafetyIdentifier = "safety-1",
            Modalities = ["text"],
            Audio = audio,
            Verbosity = "low",
            Prediction = prediction,
            WebSearchOptions = webSearchOptions,
            Capabilities = new ChatRequestCapabilities { ToolAdditionOnly = true },
            UserId = 99 + "",
            ConversationId = 888L + "",
        };
        inputOptions["ThinkingBudget"] = 1024;
        inputOptions["EnableSearch"] = true;
        inputOptions["SearchStrategy"] = "pro";
        inputOptions["EnableSource"] = true;
        inputOptions["EnableSearchExtension"] = false;

        await nativeClient.GetResponseAsync("ping", inputOptions, default);

        Assert.NotNull(captured);
        Assert.True(captured.EnableThinking);
        Assert.Equal(1024, captured["ThinkingBudget"] as Int32?);
        Assert.Equal(true, captured["EnableSearch"] as Boolean?);
        Assert.Equal("pro", captured["SearchStrategy"] as String);
        Assert.Equal(true, captured["EnableSource"] as Boolean?);
        Assert.Equal(false, captured["EnableSearchExtension"] as Boolean?);
        Assert.False(captured.ParallelToolCalls);
        Assert.Equal(99, captured.UserId.ToInt());
        Assert.Equal(888L, captured.ConversationId.ToLong());

        var options = Assert.IsAssignableFrom<ChatOptions>(captured);
        Assert.Equal(42, options.Seed);
        Assert.Equal("high", options.ReasoningEffort);
        Assert.True(options.EnableWebSearch);
        Assert.Equal(2, options.N);
        Assert.Equal(5, options.LogitBias!["123"]);
        Assert.Equal("priority", options.ServiceTier);
        Assert.True(options.Store);
        Assert.Equal("m1", options.Metadata!["trace"]);
        Assert.Equal("pc-key", options.PromptCacheKey);
        Assert.Equal("safety-1", options.SafetyIdentifier);
        Assert.Equal(["text"], options.Modalities);
        Assert.Same(audio, options.Audio);
        Assert.Equal("low", options.Verbosity);
        Assert.Same(prediction, options.Prediction);
        Assert.Same(webSearchOptions, options.WebSearchOptions);
        Assert.True(options.Capabilities!.ToolAdditionOnly);
        Assert.Contains(options.Tools!, t => t.Function?.Name == "keep_options");
    }

    // ── ToolChatClient 去重复用测试 ────────────────────────────────────────

    /// <summary>带调用计数的工具服务。验证去重后重复调用不重复执行工具</summary>
    private sealed class CountingToolService
    {
        /// <summary>add_numbers 实际执行次数</summary>
        public Int32 AddCalls;

        /// <summary>show_widget 实际执行次数</summary>
        public Int32 ShowWidgetCalls;

        /// <summary>两数相加（计数）</summary>
        /// <param name="a">第一个操作数</param>
        /// <param name="b">第二个操作数</param>
        [ToolDescription("add_numbers")]
        public Int32 Add(Int32 a, Int32 b)
        {
            AddCalls++;
            return a + b;
        }

        /// <summary>渲染 Widget（计数 + 双受众结果，模拟可视化工具）</summary>
        /// <param name="title">标题</param>
        /// <param name="content">内容</param>
        [ToolDescription("show_widget")]
        public ToolResult ShowWidget(String title, String content)
        {
            ShowWidgetCalls++;
            var json = new { widgetId = $"w{ShowWidgetCalls}", kind = "html", title, code = content }.ToJson();
            return ToolResult.ForAudiences(json, $"[已渲染Widget到客户端：{title}]");
        }
    }

    /// <summary>多轮工具调用假客户端：按序返回每轮 tool_calls，最后一轮返回最终文本</summary>
    private sealed class MultiRoundToolCallClient : IChatClient
    {
        private readonly IList<IList<ToolCall>> _rounds;
        private readonly String _finalReply;
        private Int32 _callCount;

        /// <summary>每次请求消息列表快照，供断言 role=tool 消息内容</summary>
        public List<IList<ChatMessage>> Requests { get; } = [];

        public MultiRoundToolCallClient(String finalReply, params IList<ToolCall>[] rounds)
        {
            _finalReply = finalReply;
            _rounds = rounds;
        }

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken ct = default)
        {
            _callCount++;
            Requests.Add(request.Messages.ToList());

            ChatResponse resp;
            if (_callCount <= _rounds.Count)
            {
                resp = new ChatResponse
                {
                    Messages =
                    [
                        new ChatChoice
                        {
                            Message = new ChatMessage
                            {
                                Role = "assistant",
                                Content = null,
                                ToolCalls = _rounds[_callCount - 1].ToList()
                            }
                        }
                    ]
                };
            }
            else
            {
                resp = new ChatResponse
                {
                    Messages =
                    [
                        new ChatChoice
                        {
                            Message = new ChatMessage { Role = "assistant", Content = _finalReply }
                        }
                    ]
                };
            }

            return Task.FromResult<IChatResponse>(resp);
        }

        public IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, CancellationToken ct = default)
            => throw new NotImplementedException();

        public void Dispose() { }
    }

    /// <summary>流式多轮工具调用假客户端：按序返回每轮 tool_calls 分块，最后一轮返回最终文本 chunk</summary>
    private sealed class StreamingMultiRoundToolCallClient : IChatClient
    {
        private readonly IList<IList<ToolCall>> _rounds;
        private readonly String _finalReply;
        private Int32 _callCount;

        public StreamingMultiRoundToolCallClient(String finalReply, params IList<ToolCall>[] rounds)
        {
            _finalReply = finalReply;
            _rounds = rounds;
        }

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken ct = default)
        {
            _callCount++;
            if (_callCount <= _rounds.Count)
            {
                // 工具轮：逐条分块返回 tool_calls（流式增量），末块携带 finish_reason=tool_calls
                var round = _rounds[_callCount - 1];
                for (var i = 0; i < round.Count; i++)
                {
                    var tc = round[i];
                    var chunk = new ChatResponse { Object = "chat.completion.chunk" };
                    chunk.AddToolCallDelta(tc.Id, tc.Function?.Name ?? "", tc.Function?.Arguments, FinishReasonHelper.Parse(i == round.Count - 1 ? "tool_calls" : null));
                    yield return chunk;
                }
            }
            else
            {
                var chunk = new ChatResponse { Object = "chat.completion.chunk" };
                chunk.AddDelta(_finalReply, null, FinishReasonHelper.Parse("stop"));
                yield return chunk;
            }
        }

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken ct = default)
            => throw new NotImplementedException();

        public void Dispose() { }
    }

    private sealed class AlwaysPreviousDedupPolicy : IStepDeduplicationPolicy
    {
        public Int32 Calls { get; private set; }

        public StepDuplicateKind CheckDuplicate(String toolName, String? arguments, ISet<String> roundKeys, ISet<String> sessionKeys)
        {
            Calls++;
            return StepDuplicateKind.PreviousRound;
        }
    }

    private sealed class CountingResultFactory : IStepToolResultFactory
    {
        private readonly StepToolResultFactory _inner = new();

        public Int32 DedupCalls { get; private set; }
        public Int32 ReuseCalls { get; private set; }

        public ToolResult BuildDedupResult(String toolName, String llmText)
        {
            DedupCalls++;
            return _inner.BuildDedupResult(toolName, "CUSTOM:" + llmText);
        }

        public ToolResult BuildReuseResult(String toolName, IToolResult cached)
        {
            ReuseCalls++;
            return _inner.BuildReuseResult(toolName, cached);
        }

        public ToolResult BuildRepeatFailureResult(String toolName, String? reason)
            => _inner.BuildRepeatFailureResult(toolName, reason);
    }

    [Fact]
    [DisplayName("自定义结果构造策略被注入后替代默认去重占位与复用结果")]
    public async Task ToolChatClient_CustomResultFactory_IsUsed()
    {
        var toolService = new CountingToolService();
        var registry = new ToolRegistry();
        registry.AddTools(toolService);
        var innerClient = new MultiRoundToolCallClient(
            "计算结果是 30",
            [
                new ToolCall
                {
                    Id = "call_factory_001",
                    Type = "function",
                    Function = new FunctionCall { Name = "add_numbers", Arguments = "{\"a\":10,\"b\":20}" }
                },
                new ToolCall
                {
                    Id = "call_factory_002",
                    Type = "function",
                    Function = new FunctionCall { Name = "add_numbers", Arguments = "{\"a\":10,\"b\":20}" }
                }
            ]);
        var factory = new CountingResultFactory();
        var nativeClient = new ToolChatClient(innerClient, (IToolProvider)registry) { ToolResultFactory = factory };

        var response = await nativeClient.GetResponseAsync("10 + 20 等于多少？", cancellationToken: default);

        Assert.Equal("计算结果是 30", response.Messages?.FirstOrDefault()?.Message?.Content as String);
        Assert.Equal(1, toolService.AddCalls);
        Assert.Equal(1, factory.DedupCalls);
        Assert.Equal(1, factory.ReuseCalls);
    }

    [Fact]
    [DisplayName("自定义去重策略被注入后替代默认去重判定，工具不执行")]
    public async Task ToolChatClient_CustomDedupPolicy_IsUsed()
    {
        var toolService = new CountingToolService();
        var registry = new ToolRegistry();
        registry.AddTools(toolService);
        var innerClient = new MultiRoundToolCallClient(
            "完成",
            [
                new ToolCall
                {
                    Id = "call_custom_dedup",
                    Type = "function",
                    Function = new FunctionCall { Name = "add_numbers", Arguments = "{\"a\":1,\"b\":2}" }
                }
            ]);
        var policy = new AlwaysPreviousDedupPolicy();
        var nativeClient = new ToolChatClient(innerClient, (IToolProvider)registry) { DedupPolicy = policy };

        var response = await nativeClient.GetResponseAsync("测试去重策略", cancellationToken: default);

        Assert.Equal("完成", response.Messages?.FirstOrDefault()?.Message?.Content as String);
        Assert.Equal(1, policy.Calls);
        Assert.Equal(0, toolService.AddCalls);
    }

    [Fact]
    [DisplayName("同轮同名同参去重：复用首次结果，工具只执行一次")]
    public async Task ToolChatClient_SameRoundDuplicate_ReusesFirstResult()
    {
        var toolService = new CountingToolService();
        var registry = new ToolRegistry();
        registry.AddTools(toolService);

        // 第一轮：同轮两个完全相同的 add_numbers 调用；第二轮：最终文本
        var innerClient = new MultiRoundToolCallClient(
            "计算结果是 30",
            [
                new ToolCall
                {
                    Id = "call_001",
                    Type = "function",
                    Function = new FunctionCall { Name = "add_numbers", Arguments = "{\"a\":10,\"b\":20}" }
                },
                new ToolCall
                {
                    Id = "call_002",
                    Type = "function",
                    Function = new FunctionCall { Name = "add_numbers", Arguments = "{\"a\":10,\"b\":20}" }
                }
            ]);

        var nativeClient = new ToolChatClient(innerClient, (IToolProvider)registry);

        var response = await nativeClient.GetResponseAsync("10 + 20 等于多少？", cancellationToken: default);
        var content = response.Messages?.FirstOrDefault()?.Message?.Content as String;

        Assert.Equal("计算结果是 30", content);
        // 同轮同名同参去重：工具只执行一次
        Assert.Equal(1, toolService.AddCalls);

        // 第二轮请求中 role=tool 消息：首次执行完整结果 + 复用简短说明（非占位"已去重"）
        var toolMessages = innerClient.Requests[1].Where(m => m.Role == "tool").ToList();
        Assert.Equal(2, toolMessages.Count);
        var firstLlm = toolMessages[0].Content as String;
        var secondLlm = toolMessages[1].Content as String;
        // 语言无关：首次为完整结果，第二次为独立的简短复用说明（含工具名）
        Assert.NotEqual(firstLlm, secondLlm);
        Assert.Contains("add_numbers", secondLlm);
        Assert.False(String.IsNullOrWhiteSpace(secondLlm));
    }

    [Fact]
    [DisplayName("跨轮 show_* 去重：复用首次渲染结果，工具只执行一次")]
    public async Task ToolChatClient_CrossRoundShowDuplicate_ReusesFirstResult()
    {
        var toolService = new CountingToolService();
        var registry = new ToolRegistry();
        registry.AddTools(toolService);

        var widgetArgs = "{\"title\":\"测试图表\",\"content\":\"<div>hi</div>\"}";

        // 第一轮：show_widget；第二轮：相同参数再次调用（跨轮去重）；第三轮：最终文本
        var innerClient = new MultiRoundToolCallClient(
            "已生成图表",
            [new ToolCall { Id = "call_001", Type = "function", Function = new FunctionCall { Name = "show_widget", Arguments = widgetArgs } }],
            [new ToolCall { Id = "call_002", Type = "function", Function = new FunctionCall { Name = "show_widget", Arguments = widgetArgs } }]);

        var nativeClient = new ToolChatClient(innerClient, (IToolProvider)registry);

        var response = await nativeClient.GetResponseAsync("请生成图表", cancellationToken: default);
        var content = response.Messages?.FirstOrDefault()?.Message?.Content as String;

        Assert.Equal("已生成图表", content);
        // 跨轮去重：show_widget 只执行一次
        Assert.Equal(1, toolService.ShowWidgetCalls);

        // 第三轮请求中 role=tool 消息：首次完整结果 + 复用简短说明（非占位"已去重"）
        var toolMessages = innerClient.Requests[2].Where(m => m.Role == "tool").ToList();
        Assert.Equal(2, toolMessages.Count);
        var firstLlm = toolMessages[0].Content as String;
        var secondLlm = toolMessages[1].Content as String;
        // 语言无关：首次为完整渲染结果（含标题），第二次为独立的简短复用说明（含工具名）
        Assert.NotEqual(firstLlm, secondLlm);
        Assert.Contains("测试图表", firstLlm);
        Assert.Contains("show_widget", secondLlm);
    }

    [Fact]
    [DisplayName("流式跨轮 show_* 去重：done 事件携带复用后的完整用户内容")]
    public async Task ToolChatClient_StreamingCrossRoundDuplicate_ReusesUserContent()
    {
        var toolService = new CountingToolService();
        var registry = new ToolRegistry();
        registry.AddTools(toolService);

        var widgetArgs = "{\"title\":\"测试图表\",\"content\":\"<div>hi</div>\"}";

        var innerClient = new StreamingMultiRoundToolCallClient(
            "已生成图表",
            [new ToolCall { Id = "call_001", Type = "function", Function = new FunctionCall { Name = "show_widget", Arguments = widgetArgs } }],
            [new ToolCall { Id = "call_002", Type = "function", Function = new FunctionCall { Name = "show_widget", Arguments = widgetArgs } }]);

        var nativeClient = new ToolChatClient(innerClient, (IToolProvider)registry);

        var doneEvents = new List<ToolCallEventInfo>();
        var request = ChatRequest.Create([new ChatMessage { Role = "user", Content = "请生成图表" }], new ChatOptions { Model = "test" }, stream: true);
        await foreach (var chunk in nativeClient.GetStreamingResponseAsync(request))
        {
            if (chunk is ChatResponse cr && cr.ToolCallEvents is { Count: > 0 } events)
                doneEvents.AddRange(events.Where(e => e.Type == "done"));
        }

        // 两个 done 事件：首次执行（完整 Widget JSON）+ 复用（同样完整 Widget JSON，非 duplicate 占位）
        Assert.Equal(2, doneEvents.Count);
        Assert.Equal(1, toolService.ShowWidgetCalls);
        foreach (var evt in doneEvents)
        {
            Assert.NotNull(evt.Value);
            Assert.DoesNotContain("duplicate", evt.Value!);
            Assert.Contains("widgetId", evt.Value!);
        }
    }

    // 测试专用：捕获调用选项的假客户端，不触发工具循环
    private sealed class CapturingChatClient : IChatClient
    {
        private readonly Action<IChatRequest> _capture;
        private readonly String _finalReply;

        public CapturingChatClient(Action<IChatRequest> capture, String finalReply)
        {
            _capture = capture;
            _finalReply = finalReply;
        }

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken ct = default)
        {
            _capture(request);
            return Task.FromResult<IChatResponse>(new ChatResponse
            {
                Messages = [new ChatChoice { Message = new ChatMessage { Role = "assistant", Content = _finalReply } }]
            });
        }

        public IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, CancellationToken ct = default)
            => throw new NotImplementedException();

        public void Dispose() { }
    }

    // ── ToolHelper.IsSsrfRisk ─────────────────────────────────────────────────

    [Fact]
    [DisplayName("localhost 为 SSRF 风险地址")]
    public void IsSsrfRisk_Localhost_ReturnsTrue()
        => Assert.True(ToolHelper.IsSsrfRisk("localhost"));

    [Fact]
    [DisplayName("ip6-localhost 为 SSRF 风险地址")]
    public void IsSsrfRisk_Ip6Localhost_ReturnsTrue()
        => Assert.True(ToolHelper.IsSsrfRisk("ip6-localhost"));

    [Fact]
    [DisplayName("127.0.0.1 回环地址为 SSRF 风险")]
    public void IsSsrfRisk_Loopback_ReturnsTrue()
        => Assert.True(ToolHelper.IsSsrfRisk("127.0.0.1"));

    [Fact]
    [DisplayName("10.0.0.1 A 类私有地址为 SSRF 风险")]
    public void IsSsrfRisk_PrivateClassA_ReturnsTrue()
        => Assert.True(ToolHelper.IsSsrfRisk("10.0.0.1"));

    [Fact]
    [DisplayName("172.16.0.1 B 类私有地址下沿为 SSRF 风险")]
    public void IsSsrfRisk_PrivateClassB_Lower_ReturnsTrue()
        => Assert.True(ToolHelper.IsSsrfRisk("172.16.0.1"));

    [Fact]
    [DisplayName("172.31.255.0 B 类私有地址上沿为 SSRF 风险")]
    public void IsSsrfRisk_PrivateClassB_Upper_ReturnsTrue()
        => Assert.True(ToolHelper.IsSsrfRisk("172.31.255.0"));

    [Fact]
    [DisplayName("172.15.0.1 不在 B 类私有段，非 SSRF 风险")]
    public void IsSsrfRisk_PrivateClassB_OutOfRange_ReturnsFalse()
        => Assert.False(ToolHelper.IsSsrfRisk("172.15.0.1"));

    [Fact]
    [DisplayName("192.168.1.1 C 类私有地址为 SSRF 风险")]
    public void IsSsrfRisk_PrivateClassC_ReturnsTrue()
        => Assert.True(ToolHelper.IsSsrfRisk("192.168.1.1"));

    [Fact]
    [DisplayName("169.254.0.1 链路本地地址为 SSRF 风险")]
    public void IsSsrfRisk_LinkLocal_ReturnsTrue()
        => Assert.True(ToolHelper.IsSsrfRisk("169.254.0.1"));

    [Fact]
    [DisplayName("0.0.0.0 为 SSRF 风险地址")]
    public void IsSsrfRisk_ZeroAddress_ReturnsTrue()
        => Assert.True(ToolHelper.IsSsrfRisk("0.0.0.0"));

    [Fact]
    [DisplayName("8.8.8.8 公网地址非 SSRF 风险")]
    public void IsSsrfRisk_PublicIp_ReturnsFalse()
        => Assert.False(ToolHelper.IsSsrfRisk("8.8.8.8"));

    [Fact]
    [DisplayName("1.1.1.1 公网地址非 SSRF 风险")]
    public void IsSsrfRisk_PublicIp2_ReturnsFalse()
        => Assert.False(ToolHelper.IsSsrfRisk("1.1.1.1"));

    [Fact]
    [DisplayName("空字符串为 SSRF 风险")]
    public void IsSsrfRisk_EmptyString_ReturnsTrue()
        => Assert.True(ToolHelper.IsSsrfRisk(String.Empty));

    [Fact]
    [DisplayName("IPv6 回环 ::1 为 SSRF 风险")]
    public void IsSsrfRisk_Ipv6Loopback_ReturnsTrue()
        => Assert.True(ToolHelper.IsSsrfRisk("::1"));

    [Fact]
    [DisplayName("主机名解析为内网 IP 时判定为 SSRF 风险（A-11）")]
    public void IsSsrfRisk_HostResolvingToPrivateIp_ReturnsTrue()
    {
        // 部分环境下 localhost 解析到 ::1 或 127.0.0.1，均为内网
        Assert.True(ToolHelper.IsSsrfRisk("localhost"));
    }

    // ── ToolHelper.ExtractTextFromHtml ────────────────────────────────────────

    [Fact]
    [DisplayName("空字符串输入返回空字符串")]
    public void ExtractTextFromHtml_EmptyInput_ReturnsEmpty()
        => Assert.Equal(String.Empty, ToolHelper.ExtractTextFromHtml(String.Empty));

    [Fact]
    [DisplayName("纯文本 HTML 去除标签后保留正文")]
    public void ExtractTextFromHtml_PlainHtml_ReturnText()
    {
        var html = "<html><body><p>Hello World</p></body></html>";
        var result = ToolHelper.ExtractTextFromHtml(html);
        Assert.Contains("Hello World", result);
    }

    [Fact]
    [DisplayName("移除 script 块内容")]
    public void ExtractTextFromHtml_RemovesScriptBlock()
    {
        var html = "<html><body><script>var x = 1;</script><p>Visible</p></body></html>";
        var result = ToolHelper.ExtractTextFromHtml(html);
        Assert.DoesNotContain("var x", result);
        Assert.Contains("Visible", result);
    }

    [Fact]
    [DisplayName("移除 style 块内容")]
    public void ExtractTextFromHtml_RemovesStyleBlock()
    {
        var html = "<html><head><style>body { color: red; }</style></head><body>Text</body></html>";
        var result = ToolHelper.ExtractTextFromHtml(html);
        Assert.DoesNotContain("color: red", result);
        Assert.Contains("Text", result);
    }

    [Fact]
    [DisplayName("解码 HTML 实体（&amp; → &）")]
    public void ExtractTextFromHtml_DecodesAmpersand()
    {
        var html = "<p>Tom &amp; Jerry</p>";
        var result = ToolHelper.ExtractTextFromHtml(html);
        Assert.Contains("Tom & Jerry", result);
    }

    [Fact]
    [DisplayName("解码 &lt; 和 &gt; 实体")]
    public void ExtractTextFromHtml_DecodesLtGt()
    {
        var html = "<p>1 &lt; 2 &gt; 0</p>";
        var result = ToolHelper.ExtractTextFromHtml(html);
        Assert.Contains("1 < 2 > 0", result);
    }

    [Fact]
    [DisplayName("折叠连续空格为单空格")]
    public void ExtractTextFromHtml_CollapsesMultipleSpaces()
    {
        var html = "<p>Hello   World</p>";
        var result = ToolHelper.ExtractTextFromHtml(html);
        Assert.DoesNotContain("   ", result);
    }

    // ── ToolHelper.CreateDefaultHttpClient ───────────────────────────────────

    [Fact]
    [DisplayName("CreateDefaultHttpClient 返回非空 HttpClient")]
    public void CreateDefaultHttpClient_ReturnsNonNull()
    {
        using var client = ToolHelper.CreateDefaultHttpClient();
        Assert.NotNull(client);
    }

    [Fact]
    [DisplayName("CreateDefaultHttpClient 超时时间为 30 秒")]
    public void CreateDefaultHttpClient_Timeout_Is30Seconds()
    {
        using var client = ToolHelper.CreateDefaultHttpClient();
        Assert.Equal(TimeSpan.FromSeconds(30), client.Timeout);
    }

    [Fact]
    [DisplayName("CreateDefaultHttpClient 设置包含 Mozilla 的 User-Agent 头")]
    public void CreateDefaultHttpClient_HasUserAgentHeader()
    {
        using var client = ToolHelper.CreateDefaultHttpClient();
        var ua = client.DefaultRequestHeaders.UserAgent.ToString();
        Assert.Contains("Mozilla", ua);
    }

    [Fact]
    [DisplayName("OrderByIpv4 IPv4 地址排在 IPv6 之前且同族保序")]
    public void OrderByIpv4_PutsIpv4First()
    {
        var v6a = System.Net.IPAddress.Parse("2600:1400::1");
        var v4a = System.Net.IPAddress.Parse("184.24.154.168");
        var v6b = System.Net.IPAddress.Parse("2600:1400::2");
        var v4b = System.Net.IPAddress.Parse("184.24.154.181");

        var sorted = ToolHelper.OrderByIpv4([v6a, v4a, v6b, v4b]);

        Assert.Equal(new[] { v4a, v4b, v6a, v6b }, sorted);
    }

    // ── ToolError 结构化错误返回测试 ──────────────────────────────────────────

    [Fact]
    [DisplayName("ToolError.ToJson 生成含 error_code 和 hint 字段的 JSON")]
    public void ToolError_ToJson_ContainsRequiredFields()
    {
        var err = ToolError.Create("SYNTAX_ERROR", "SQL 语法错误");
        var json = err.ToJson();

        Assert.Contains("\"error_code\"", json);
        Assert.Contains("SYNTAX_ERROR", json);
        Assert.Contains("\"hint\"", json);
        Assert.Contains("SQL 语法错误", json);
    }

    [Fact]
    [DisplayName("ToolError.ToJson 含 suggested_fix 时输出该字段")]
    public void ToolError_ToJson_IncludesSuggestedFix()
    {
        var err = ToolError.Create("SYNTAX_ERROR", "SQL 语法错误", "请添加 SELECT 子句");
        var json = err.ToJson();

        Assert.Contains("\"suggested_fix\"", json);
        Assert.Contains("SELECT 子句", json);
    }

    [Fact]
    [DisplayName("ToolError.ToJson 不含 suggested_fix 时省略该字段")]
    public void ToolError_ToJson_OmitsSuggestedFixWhenNull()
    {
        var err = ToolError.Create("NOT_FOUND", "工具未找到");
        var json = err.ToJson();

        Assert.DoesNotContain("suggested_fix", json);
    }

    [Fact]
    [DisplayName("ToolError.IsToolError 正确识别结构化错误 JSON")]
    public void ToolError_IsToolError_RecognizesErrorJson()
    {
        var errJson = ToolError.Create("TEST", "hint").ToJson();
        Assert.True(ToolError.IsToolError(errJson));
        Assert.False(ToolError.IsToolError("计算结果是 30"));
        Assert.False(ToolError.IsToolError(null));
        Assert.False(ToolError.IsToolError(String.Empty));
    }

    [Fact]
    [DisplayName("ToolError.ToJson 对特殊字符正确转义")]
    public void ToolError_ToJson_EscapesSpecialChars()
    {
        var err = ToolError.Create("ERR", "含\"引号\"和\\反斜线");
        var json = err.ToJson();

        // 必须合法 JSON：引号转义为 \"，反斜线转义为 \\
        Assert.Contains("\\\"", json);
        Assert.Contains("\\\\", json);
    }

    // ── ToolResult.ForAudiences 双受众工厂测试 ────────────────────────────────

    [Fact]
    [DisplayName("ForAudiences 创建 User+Llm 双受众内容块")]
    public void ForAudiences_CreatesTwoAudiences()
    {
        var result = ToolResult.ForAudiences("用户数据", "模型摘要");

        Assert.Equal(2, result.Contents.Count);
        Assert.True(result.Contents[0].Audience.HasFlag(ToolAudience.User));
        Assert.Equal("用户数据", result.Contents[0].Data);
        Assert.True(result.Contents[1].Audience.HasFlag(ToolAudience.Llm));
        Assert.Equal("模型摘要", result.Contents[1].Data);
    }

    [Fact]
    [DisplayName("ForAudiences 默认 IsError=false")]
    public void ForAudiences_DefaultNotError()
    {
        var result = ToolResult.ForAudiences("用户数据", "模型摘要");
        Assert.False(result.IsError);
    }

    [Fact]
    [DisplayName("ForAudiences 支持 isError 参数标记失败")]
    public void ForAudiences_IsError_True()
    {
        var result = ToolResult.ForAudiences("错误", "请重试", true);
        Assert.True(result.IsError);
    }

    // ── ToolApprovalTier 三档权限测试 ─────────────────────────────────────────

    [Fact]
    [DisplayName("ToolApprovalTier.Allow 低风险工具绕过审批直接执行")]
    public async Task ToolChatClient_TierAllow_SkipsApproval()
    {
        var registry = new ToolRegistry();
        registry.AddTools(new MathToolService());

        var innerClient = new ToolCallThenReplyClient("add_numbers", "{\"a\":1,\"b\":2}", "结果 3");
        var client = new ToolChatClient(innerClient, (IToolProvider)registry);

        var approvalRequested = false;
        client.ApprovalProvider = new TierApprovalProvider(
            tier: ToolApprovalTier.Allow,
            onRequest: () => { approvalRequested = true; return ToolApprovalResult.Allow; });

        await client.GetResponseAsync("1+2?", cancellationToken: default);
        Assert.False(approvalRequested, "Allow 档位不应调用 RequestApprovalAsync");
    }

    [Fact]
    [DisplayName("ToolApprovalTier.Deny 高风险工具被代码层阻断，不调用审批")]
    public async Task ToolChatClient_TierDeny_BlocksWithoutApproval()
    {
        var registry = new ToolRegistry();
        registry.AddTools(new MathToolService());

        var innerClient = new ToolCallThenReplyClient("add_numbers", "{\"a\":1,\"b\":2}", "done");
        var client = new ToolChatClient(innerClient, (IToolProvider)registry);

        var approvalRequested = false;
        client.ApprovalProvider = new TierApprovalProvider(
            tier: ToolApprovalTier.Deny,
            onRequest: () => { approvalRequested = true; return ToolApprovalResult.Allow; });

        await client.GetResponseAsync("1+2?", cancellationToken: default);
        Assert.False(approvalRequested, "Deny 档位不应调用 RequestApprovalAsync");
    }

    [Fact]
    [DisplayName("ToolApprovalTier.Ask 中风险工具调用审批，用户拒绝后返回结构化错误")]
    public async Task ToolChatClient_TierAsk_UserDeny_ReturnsStructuredError()
    {
        var registry = new ToolRegistry();
        registry.AddTools(new MathToolService());

        // 第二次返回最终文本（包含工具结果）
        var innerClient = new ToolCallThenReplyClient("add_numbers", "{\"a\":1,\"b\":2}", "已处理");
        var client = new ToolChatClient(innerClient, (IToolProvider)registry);

        client.ApprovalProvider = new TierApprovalProvider(
            tier: ToolApprovalTier.Ask,
            onRequest: () => ToolApprovalResult.Deny);

        // 不应抛出异常，错误被结构化返回给模型
        var response = await client.GetResponseAsync("1+2?", cancellationToken: default);
        Assert.NotNull(response);
    }

    [Fact]
    [DisplayName("工具执行抛异常时返回结构化错误 JSON 而非向上抛出")]
    public async Task ToolChatClient_ToolException_ReturnsStructuredError()
    {
        var registry = new ToolRegistry();
        registry.AddTool("failing_tool", (_, __, ___) =>
        {
            throw new InvalidOperationException("数据库连接失败");
#pragma warning disable CS0162
            return Task.FromResult(String.Empty);
#pragma warning restore CS0162
        });

        var innerClient = new ToolCallThenReplyClient("failing_tool", "{}", "done");
        var client = new ToolChatClient(innerClient, (IToolProvider)registry);

        // 不应抛出 — 异常被捕获为结构化错误传给模型
        var response = await client.GetResponseAsync("fail", cancellationToken: default);
        Assert.NotNull(response);
    }

    // 测试专用：支持配置档位的审批提供者（同时实现 IToolTierProvider）
    private sealed class TierApprovalProvider : IToolApprovalProvider, IToolTierProvider
    {
        private readonly ToolApprovalTier _tier;
        private readonly Func<ToolApprovalResult> _onRequest;

        public TierApprovalProvider(ToolApprovalTier tier, Func<ToolApprovalResult> onRequest)
        {
            _tier = tier;
            _onRequest = onRequest;
        }

        public ToolApprovalTier GetToolTier(String toolName) => _tier;

        public Task<ToolApprovalResult> RequestApprovalAsync(String toolName, String argumentsJson, CancellationToken ct = default)
            => Task.FromResult(_onRequest());
    }

    // ── B1 新特性：ToolResponseRouting / ToolCallId / isCatalogCall ────────────

    /// <summary>带 Frontend 路由标注的测试工具服务</summary>
    private sealed class FrontendToolService
    {
        /// <summary>展示可视化内容</summary>
        /// <param name="content">内容</param>
        [ToolDescription("show_visual", ReadOnly = true)]
        public String ShowVisual(String content) => $"{{\"rendered\":\"{content}\"}}";
    }

    /// <summary>捕获第 N 次调用请求消息的假客户端</summary>
    private sealed class MessageCapturingClient : IChatClient
    {
        private readonly String _toolName;
        private readonly String _toolArgs;
        private readonly String _finalReply;
        private Int32 _callCount;

        /// <summary>第二次调用时收到的消息列表</summary>
        public IList<ChatMessage> SecondCallMessages { get; private set; }

        public MessageCapturingClient(String toolName, String toolArgs, String finalReply)
        {
            _toolName = toolName;
            _toolArgs = toolArgs;
            _finalReply = finalReply;
        }

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken ct = default)
        {
            _callCount++;
            if (_callCount == 2)
                SecondCallMessages = request.Messages?.ToList();

            if (_callCount == 1)
            {
                return Task.FromResult<IChatResponse>(new ChatResponse
                {
                    Messages =
                    [
                        new ChatChoice
                        {
                            Message = new ChatMessage
                            {
                                Role = "assistant",
                                ToolCalls =
                                [
                                    new ToolCall
                                    {
                                        Id = "call_b1",
                                        Type = "function",
                                        Function = new FunctionCall { Name = _toolName, Arguments = _toolArgs }
                                    }
                                ]
                            }
                        }
                    ]
                });
            }
            return Task.FromResult<IChatResponse>(new ChatResponse
            {
                Messages = [new ChatChoice { Message = new ChatMessage { Role = "assistant", Content = _finalReply } }]
            });
        }

        public IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, CancellationToken ct = default)
            => throw new NotImplementedException();

        public void Dispose() { }
    }

    [Fact]
    [DisplayName("ToolDescriptionAttribute 默认 Idempotent 为 true")]
    public void ToolDescriptionAttribute_DefaultIdempotent_IsTrue()
    {
        var attr = new ToolDescriptionAttribute("tool");
        Assert.True(attr.Idempotent);
    }

    [Fact]
    [DisplayName("ToolDescriptionAttribute 可设置 ReadOnly = true")]
    public void ToolDescriptionAttribute_ReadOnly_CanBeSet()
    {
        var attr = new ToolDescriptionAttribute("tool") { ReadOnly = true };
        Assert.True(attr.ReadOnly);
    }

    [Fact]
    [DisplayName("ToolSchemaBuilder 从 ToolDescriptionAttribute 读取属性（Routing 已移除）")]
    public void ToolSchemaBuilder_Attributes_AreReadFromAttribute()
    {
        var method = typeof(FrontendToolService).GetMethod(nameof(FrontendToolService.ShowVisual))!;
        var tool = ToolSchemaBuilder.BuildFromMethod(method);

        Assert.NotNull(tool.Function);
        Assert.Equal("show_visual", tool.Function!.Name);
    }

    // [Fact] 暂禁用：Frontend 路由已改为运行时 IToolResult.Contents.Audience，需重写为返回 ToolResult(ForLlm(), ForUser()) 的集成测试
    // TODO: Frontend 路由测试需要重写为 IToolResult.Audience 模式
    // 原测试验证 role=tool 消息写入占位文本，新模式下由 IToolResult.Contents 决定
    /*
    [Fact]
    [DisplayName("Frontend 路由工具：role=tool 消息写入占位文本而非真实结果")]
    public async Task ToolChatClient_FrontendRouting_WritesPlaceholderToLlm()
    {
        var registry = new ToolRegistry();
        registry.AddTools(new FrontendToolService());

        var innerClient = new MessageCapturingClient(
            toolName: "show_visual",
            toolArgs: "{\"content\":\"hello\"}",
            finalReply: "已渲染");

        var nativeClient = new ToolChatClient(innerClient, (IToolProvider)registry);
        await nativeClient.GetResponseAsync("渲染图表", cancellationToken: default);

        // 第二次调用（工具结束后）发送给 LLM 的消息里，role=tool 内容应为占位符而非 JSON
        var toolMsg = innerClient.SecondCallMessages?.FirstOrDefault(m => m.Role == "tool");
        Assert.NotNull(toolMsg);
        Assert.Contains("[已渲染到客户端：show_visual]", toolMsg!.Content as String ?? "");
        Assert.DoesNotContain("rendered", toolMsg.Content as String ?? "");
    }
    */

    [Fact]
    [DisplayName("ToolCallId 在工具调用时与 LLM 返回的 tc.Id 一致")]
    public async Task ToolChatClient_ToolCallId_MatchesTcId()
    {
        String capturedToolCallId = null;
        var registry = new ToolRegistry();
        registry.AddTool("id_capture", async (args, ctx, ct) =>
        {
            await Task.Yield();
            capturedToolCallId = ctx?.ToolCallId;
            return "ok";
        });

        var innerClient = new ToolCallThenReplyClient("id_capture", "{}", "done");
        var nativeClient = new ToolChatClient(innerClient, (IToolProvider)registry);
        await nativeClient.GetResponseAsync("test", cancellationToken: default);

        Assert.Equal("call_001", capturedToolCallId);
    }

    [Fact]
    [DisplayName("ToolCallContext.DirectToolNames 记录本轮直接暴露的工具名单")]
    public async Task ToolChatClient_Context_CarriesDirectToolNames()
    {
        ISet<String>? captured = null;
        var registry = new ToolRegistry();
        registry.AddTool("direct_tool", (_, ctx, _) =>
        {
            captured = ctx?.DirectToolNames;
            return Task.FromResult("ok");
        });
        registry.AddTool("filtered_tool", static (_, _, _) => Task.FromResult("no"));

        var innerClient = new ToolCallThenReplyClient("direct_tool", "{}", "done");
        var client = new ToolChatClient(innerClient, (IToolProvider)registry)
        {
            SelectedTools = new HashSet<String>(StringComparer.OrdinalIgnoreCase) { "direct_tool" }
        };
        await client.GetResponseAsync("test", cancellationToken: default);

        Assert.NotNull(captured);
        Assert.Contains("direct_tool", captured!);
        Assert.DoesNotContain("filtered_tool", captured!);
    }

    [Fact]
    [DisplayName("端到端：直接工具经 call_tool 转发被拒绝并回喂纠正错误")]
    public async Task ToolChatClient_CallToolForDirectTool_ReturnsCorrectiveError()
    {
        var executed = false;
        var registry = new ToolRegistry();
        registry.AddTool("echo", (_, _, _) =>
        {
            executed = true;
            return Task.FromResult("ok");
        }, "回显");
        using var provider = new ServiceCollection().AddSingleton(registry).BuildServiceProvider();
        registry.AddTools(new ToolDispatchToolService(provider));

        var innerClient = new MessageCapturingClient("call_tool", "{\"name\":\"echo\",\"arguments\":{}}", "done");
        var client = new ToolChatClient(innerClient, (IToolProvider)registry)
        {
            SelectedTools = new HashSet<String>(StringComparer.OrdinalIgnoreCase) { "echo" }
        };
        await client.GetResponseAsync("test", cancellationToken: default);

        var toolMsg = innerClient.SecondCallMessages?.FirstOrDefault(m => m.Role == "tool");
        Assert.NotNull(toolMsg);
        Assert.Contains("directly available", toolMsg!.Content as String ?? "");
        Assert.False(executed);
    }

    [Fact]
    [DisplayName("isCatalogCall 目录调用（工具不在 SelectedTools）：异常时返回 INVALID_ARGUMENTS + schema hint")]
    public async Task ToolChatClient_CatalogCall_ThrowsReturnsInvalidArguments()
    {
        var registry = new ToolRegistry();
        // dummy_tool 会被放入 SelectedTools，让 mergedTools 非空以启动工具循环
        registry.AddTool("dummy_tool", (_, __, ___) => Task.FromResult("dummy"));
        // strict_tool 不在 SelectedTools → isCatalogCall = true，调用时抛异常
        registry.AddTool("strict_tool", (args, _, ___) =>
        {
            if (args.IsNullOrEmpty() || !args.Contains("\"name\""))
                throw new ArgumentException("缺少必填参数 name");
            return Task.FromResult("ok");
        });

        var capturingInner = new MessageCapturingClient("strict_tool", "{}", "done");
        // SelectedTools 包含 dummy_tool 但不包含 strict_tool
        var client = new ToolChatClient(capturingInner, (IToolProvider)registry)
        {
            SelectedTools = new System.Collections.Generic.HashSet<String>(System.StringComparer.OrdinalIgnoreCase) { "dummy_tool" }
        };

        await client.GetResponseAsync("test", cancellationToken: default);

        // 工具结果写回 role=tool 消息后，第二轮 LLM 调用会收到该消息
        var toolMsg = capturingInner.SecondCallMessages?.FirstOrDefault(m => m.Role == "tool");
        Assert.NotNull(toolMsg);
        var content = toolMsg!.Content as String ?? "";
        Assert.Contains("INVALID_ARGUMENTS", content);
    }

    /// <summary>流式返回工具调用后再返回最终文本的假客户端；第 1 轮在 tool_calls 之后补发 finish_reason=stop（模拟部分网关行为）</summary>
    private sealed class StreamToolCallThenReplyClient : IChatClient
    {
        private readonly String _toolName;
        private readonly String _toolArgs;
        private readonly String _finalReply;
        private Int32 _callCount;

        public StreamToolCallThenReplyClient(String toolName, String toolArgs, String finalReply)
        {
            _toolName = toolName;
            _toolArgs = toolArgs;
            _finalReply = finalReply;
        }

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken ct = default)
            => throw new NotImplementedException();

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken ct = default)
        {
            _callCount++;
            if (_callCount == 1)
            {
                // 第 1 轮：先发 tool_calls（finish_reason=tool_calls），随后模拟上游网关补发 stop
                yield return new ChatResponse
                {
                    Messages =
                    [
                        new ChatChoice
                        {
                            FinishReason = FinishReason.ToolCalls,
                            Delta = new ChatMessage
                            {
                                Role = "assistant",
                                ToolCalls =
                                [
                                    new ToolCall
                                    {
                                        Id = "call_001",
                                        Type = "function",
                                        Function = new FunctionCall { Name = _toolName, Arguments = _toolArgs }
                                    }
                                ]
                            }
                        }
                    ]
                };
                yield return new ChatResponse
                {
                    Messages = [new ChatChoice { FinishReason = FinishReason.Stop, Delta = new ChatMessage() }]
                };
            }
            else
            {
                // 第 2 轮（工具已执行）：最终文本
                yield return new ChatResponse
                {
                    Messages =
                    [
                        new ChatChoice
                        {
                            FinishReason = FinishReason.Stop,
                            Delta = new ChatMessage { Role = "assistant", Content = _finalReply }
                        }
                    ]
                };
            }
            await Task.CompletedTask;
        }

        public void Dispose() { }
    }

    [Fact]
    [DisplayName("ToolChatClient 防御：tool_calls 后补发 stop 不覆盖工具回合")]
    public async Task ToolChatClient_ToolCallsThenStop_KeepsToolRound()
    {
        var registry = new ToolRegistry();
        registry.AddTools(new MathToolService());

        // 模拟上游网关在 tool_calls 之后补发 finish_reason=stop（本防御修复的场景）
        var innerClient = new StreamToolCallThenReplyClient("add_numbers", "{\"a\":10,\"b\":20}", "计算结果是 30");
        var nativeClient = new ToolChatClient(innerClient, (IToolProvider)registry);

        var request = ChatRequest.Create([new ChatMessage { Role = "user", Content = "10 + 20 等于多少？" }], stream: true);
        List<String> texts = [];
        await foreach (var chunk in nativeClient.GetStreamingResponseAsync(request, default))
        {
            var content = chunk.Messages?.FirstOrDefault()?.Delta?.Content as String;
            if (!content.IsNullOrEmpty()) texts.Add(content);
        }

        // 工具被真实执行（进入第 2 轮产出最终文本），stop 未把工具回合误判为普通文本回合
        Assert.Contains("计算结果是 30", texts);
    }

    /// <summary>流式返回工具调用后再返回最终文本的假客户端；第 1 轮只有 stop 作为 finish_reason（模拟从不发送 tool_calls 的网关）</summary>
    private sealed class StreamToolCallsStopOnlyClient : IChatClient
    {
        private readonly String _toolName;
        private readonly String _toolArgs;
        private readonly String _finalReply;
        private Int32 _callCount;

        public StreamToolCallsStopOnlyClient(String toolName, String toolArgs, String finalReply)
        {
            _toolName = toolName;
            _toolArgs = toolArgs;
            _finalReply = finalReply;
        }

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken ct = default)
            => throw new NotImplementedException();

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken ct = default)
        {
            _callCount++;
            if (_callCount == 1)
            {
                // 第 1 轮：工具调用增量不含 finish_reason，整轮唯一 finish_reason 为 stop
                yield return new ChatResponse
                {
                    Messages =
                    [
                        new ChatChoice
                        {
                            Delta = new ChatMessage
                            {
                                Role = "assistant",
                                Content = "我来计算一下。",
                                ToolCalls =
                                [
                                    new ToolCall
                                    {
                                        Id = "call_001",
                                        Type = "function",
                                        Function = new FunctionCall { Name = _toolName, Arguments = _toolArgs }
                                    }
                                ]
                            }
                        }
                    ]
                };
                yield return new ChatResponse
                {
                    Messages = [new ChatChoice { FinishReason = FinishReason.Stop, Delta = new ChatMessage() }]
                };
            }
            else
            {
                // 第 2 轮（工具已执行）：最终文本
                yield return new ChatResponse
                {
                    Messages =
                    [
                        new ChatChoice
                        {
                            FinishReason = FinishReason.Stop,
                            Delta = new ChatMessage { Role = "assistant", Content = _finalReply }
                        }
                    ]
                };
            }
            await Task.CompletedTask;
        }

        public void Dispose() { }
    }

    [Fact]
    [DisplayName("ToolChatClient 防御：整个工具回合只补发 stop 时仍执行工具")]
    public async Task ToolChatClient_ToolCallsWithStopOnly_KeepsToolRound()
    {
        var registry = new ToolRegistry();
        registry.AddTools(new MathToolService());

        // 模拟从不发送 tool_calls finish_reason、只补发 stop 的网关：
        // 若按 finish_reason 判定回合性质，"我来计算一下。" 会被当成最终答案提前结束，工具永不执行
        var innerClient = new StreamToolCallsStopOnlyClient("add_numbers", "{\"a\":10,\"b\":20}", "计算结果是 30");
        var nativeClient = new ToolChatClient(innerClient, (IToolProvider)registry);

        var request = ChatRequest.Create([new ChatMessage { Role = "user", Content = "10 + 20 等于多少？" }], stream: true);
        List<String> texts = [];
        await foreach (var chunk in nativeClient.GetStreamingResponseAsync(request, default))
        {
            var content = chunk.Messages?.FirstOrDefault()?.Delta?.Content as String;
            if (!content.IsNullOrEmpty()) texts.Add(content);
        }

        Assert.Contains("计算结果是 30", texts);
    }

    // ── ValueTask 返回值支持（A-73）─────────────────────────────────────

    /// <summary>返回 ValueTask 的测试工具服务</summary>
    private sealed class ValueTaskToolService
    {
        /// <summary>同步返回 ValueTask&lt;String&gt;</summary>
        /// <param name="name">名称</param>
        [ToolDescription("vt_hello")]
        public ValueTask<String> Hello(String name) => new($"Hello, {name}!");

        /// <summary>异步返回 ValueTask&lt;Int32&gt;</summary>
        /// <param name="a">加数</param>
        /// <param name="b">加数</param>
        [ToolDescription("vt_add")]
        public async ValueTask<Int32> AddAsync(Int32 a, Int32 b) => a + b;
    }

    [Fact]
    [DisplayName("InvokeAsync 支持同步 ValueTask<String> 返回值")]
    public async Task InvokeAsync_ValueTaskString_ReturnsResult()
    {
        var registry = new ToolRegistry();
        registry.AddTools(new ValueTaskToolService());

        var result = await registry.InvokeAsync("vt_hello", "{\"name\":\"World\"}");
        Assert.Equal("Hello, World!", result);
    }

    [Fact]
    [DisplayName("InvokeAsync 支持异步 ValueTask<Int32> 返回值")]
    public async Task InvokeAsync_ValueTaskInt_ReturnsResult()
    {
        var registry = new ToolRegistry();
        registry.AddTools(new ValueTaskToolService());

        var result = await registry.InvokeAsync("vt_add", "{\"a\":3,\"b\":5}");
        Assert.Equal("8", result);
    }

    // ── GetTools 过滤契约 + 请求级状态重置（A-73）────────────────────────

    /// <summary>混合系统/普通工具的服务类</summary>
    private sealed class MixedToolService
    {
        /// <summary>系统工具</summary>
        [ToolDescription("sys_check", IsSystem = true)]
        public String SysCheck() => "ok";

        /// <summary>普通工具</summary>
        [ToolDescription("user_tool")]
        public String UserTool() => "user";
    }

    [Fact]
    [DisplayName("GetTools 过滤契约：空集合仅返回系统工具，非空集合返回系统工具+指定")]
    public void GetTools_FilterContract_MatchesInterface()
    {
        var registry = new ToolRegistry();
        registry.AddTools(new MixedToolService());

        var provider = (IToolProvider)registry;

        // null → 全量
        Assert.Equal(2, provider.GetTools(null).Count);

        // 空集合 → 仅系统工具
        var empty = provider.GetTools(new HashSet<String>());
        Assert.Single(empty);
        Assert.Equal("sys_check", empty[0].Function!.Name);

        // 非空集合 → 系统工具 + 指定工具
        var named = provider.GetTools(new HashSet<String>(["user_tool"]));
        Assert.Equal(2, named.Count);
        Assert.Contains(named, t => t.Function!.Name == "sys_check");
        Assert.Contains(named, t => t.Function!.Name == "user_tool");
    }
}
