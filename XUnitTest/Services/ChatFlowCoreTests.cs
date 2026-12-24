using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Handlers;
using NewLife.AI.Models;
using NewLife.AI.Services;
using NewLife.AI.Tools;
using NewLife.AI.Turns;
using NewLife.ChatAI.Entity;
using NewLife.ChatAI.Services;
using Xunit;

namespace XUnitTest.Services;

/// <summary>对话流核心 <see cref="ChatFlowCore"/> 测试。验证 Chat / Stream 两条通道、窄插件位与零插件能力。</summary>
[DisplayName("ChatFlowCore 两条通道与零插件测试")]
public class ChatFlowCoreTests
{
    [Fact]
    [DisplayName("Chat 通道_零插件_能完成一次对话")]
    public async Task ChatAsync_NoPlugins_ReturnsContent()
    {
        var client = new FakeChatClient { Content = "你好" };
        var core = new ChatFlowCore(client);

        var result = await core.ChatAsync(CreateRequest());

        Assert.False(result.HasError);
        Assert.Equal("你好", result.Content);
        Assert.Equal(3, result.Usage?.TotalTokens);
        Assert.Equal(1, client.ChatCalls);
        Assert.Equal(1, client.LastRequest!.Messages.Count(m => m.Role == "user"));
    }

    [Fact]
    [DisplayName("IMessageFlow_ChatAsync_走薄通道")]
    public async Task MessageFlow_ChatAsync_UsesThinChannel()
    {
        var client = new FakeChatClient { Content = "薄通道" };
        var flow = new TestMessageFlow(client);

        var result = await flow.ChatAsync(CreateRequest());

        Assert.False(result.HasError);
        Assert.Equal("薄通道", result.Content);
        Assert.Equal(1, client.ChatCalls);
    }

    [Fact]
    [DisplayName("IMessageFlow_StreamAsync_走薄通道")]
    public async Task MessageFlow_StreamAsync_UsesThinChannel()
    {
        var client = new FakeChatClient();
        var flow = new TestMessageFlow(client);

        var events = new List<ChatStreamEvent>();
        await foreach (var ev in flow.StreamAsync(CreateRequest()))
            events.Add(ev);

        Assert.Equal("message_start", events.First().Type);
        Assert.Equal("message_done", events.Last().Type);
        Assert.Equal(1, client.StreamCalls);
    }

    [Fact]
    [DisplayName("Stream 通道_零插件_依次产出开始_增量_完成")]
    public async Task StreamAsync_NoPlugins_EmitsStartContentDone()
    {
        var client = new FakeChatClient();
        var core = new ChatFlowCore(client);

        var events = new List<ChatStreamEvent>();
        await foreach (var ev in core.StreamAsync(CreateRequest()))
            events.Add(ev);

        Assert.Equal("message_start", events.First().Type);
        Assert.Equal("message_done", events.Last().Type);
        Assert.Contains(events, e => e.Type == "content_delta");
        Assert.Equal("你好", String.Concat(events.Where(e => e.Type == "content_delta").Select(e => e.Content)));
        Assert.Equal(1, client.StreamCalls);
    }

    [Fact]
    [DisplayName("轮次贡献者_可通过上下文交换数据并注入系统片段")]
    public async Task Contributors_ShareItemsThroughContext()
    {
        var client = new FakeChatClient();
        String? seen = null;
        var completed = new DelegateTurnCompletedHandler(c => seen = c.Context?["token"] as String);
        var contributor = new DelegateTurnContributor(draft =>
        {
            draft.Context!["token"] = "ok";
            draft.SystemSegments.Add("CTX");
        });
        var core = new ChatFlowCore(client, contributors: [contributor], completedHandlers: [completed]);

        var result = await core.ChatAsync(CreateRequest());

        Assert.False(result.HasError);
        Assert.Equal("ok", seen);
        Assert.Contains(client.LastRequest!.Messages, m => m.Role == "system" && (m.Content as String)?.Contains("CTX") == true);
    }

    [Fact]
    [DisplayName("轮次贡献者_可读取 MessageFlowContext 的历史消息")]
    public async Task Contributor_CanReadMessageFlowContextHistory()
    {
        var client = new FakeChatClient();
        var historyCount = -1;
        var contributor = new DelegateTurnContributor(draft =>
        {
            if (draft.Context is MessageFlowContext flow) historyCount = flow.HistoryMessages.Count;
        });
        var core = new ChatFlowCore(client, contributors: [contributor]);

        var request = CreateRequest();
        request.HistoryMessages.Add(new DbChatMessage { Role = "assistant", Content = "previous" });

        await core.ChatAsync(request);

        Assert.Equal(1, historyCount);
    }

    [Fact]
    [DisplayName("轮次贡献者_可读取流程类型与技能编号")]
    public async Task Contributor_CanReadFlowKindAndSkillId()
    {
        FlowKind kind = default;
        var skillId = -1;
        var contributor = new DelegateTurnContributor(draft =>
        {
            kind = draft.Context!.Kind;
            skillId = draft.Context.SkillId;
        });
        var core = new ChatFlowCore(new FakeChatClient(), contributors: [contributor]);

        var request = CreateRequest();
        request.Kind = FlowKind.Regenerate;
        request.SkillId = 42;

        await core.ChatAsync(request);

        Assert.Equal(FlowKind.Regenerate, kind);
        Assert.Equal(42, skillId);
    }

    [Fact]
    [DisplayName("轮次贡献者_适配器未提供助手消息时上下文保持为空")]
    public async Task Contributor_SeesNoAssistantMessageWhenAbsent()
    {
        IChatMessage? assistant = null!;
        var contributor = new DelegateTurnContributor(draft => assistant = draft.Context!.AssistantMessage);
        var core = new ChatFlowCore(new FakeChatClient(), contributors: [contributor]);

        await core.ChatAsync(CreateRequest());

        Assert.Null(assistant);
    }

    [Fact]
    [DisplayName("请求观察者_在步骤请求策略之后与模型调用之前观察最终请求")]
    public async Task RequestObserver_RunsAfterRequestPolicyBeforeModel()
    {
        var client = new FakeChatClient();
        var order = new List<String>();
        var policy = new DelegateStepPolicy(ctx =>
        {
            ctx.Messages.Add(new AiChatMessage { Role = "user", Content = "SHAPED" });
            order.Add("policy");
        });
        var observer = new RecordingRequestObserver((request, items) =>
        {
            order.Add("observe");
            Assert.Contains(request.Messages, m => (m.Content as String) == "SHAPED");
            items["observed"] = true;
        });
        var core = new ChatFlowCore(client, requestPolicies: [policy], requestObservers: [observer]);

        var request = CreateRequest();
        var result = await core.ChatAsync(request);

        Assert.False(result.HasError);
        Assert.Equal(["policy", "observe"], order);
        Assert.Equal(1, policy.Calls);
        Assert.Equal(1, observer.Calls);
        Assert.Equal(true, observer.LastItems!["observed"]);
        Assert.Same(observer.LastRequest, client.LastRequest);
        Assert.Single(request.Messages);
        Assert.DoesNotContain(request.Messages, m => (m.Content as String) == "SHAPED");
        Assert.Contains(client.LastRequest!.Messages, m => (m.Content as String) == "SHAPED");
    }

    [Fact]
    [DisplayName("Stream 通道_透传服务端工具调用与引用事件")]
    public async Task StreamAsync_ServerToolsAndCitations_EmitEvents()
    {
        var client = new FakeChatClient
        {
            Annotations = [new { url = "https://example.com", title = "示例" }],
            ServerToolCalls = new { type = "web_search", signature = "sig" },
        };
        var core = new ChatFlowCore(client);

        var events = new List<ChatStreamEvent>();
        await foreach (var ev in core.StreamAsync(CreateRequest()))
            events.Add(ev);

        Assert.Contains(events, e => e.Type == "server_tool_calls" && !String.IsNullOrEmpty(e.ServerToolCalls));
        Assert.Contains(events, e => e.Type == "web_citation" && !String.IsNullOrEmpty(e.WebCitations));
    }

    [Fact]
    [DisplayName("Stream 通道_流观察者按 message_done 前与整轮结束后顺序执行")]
    public async Task StreamAsync_HooksRunBeforeAndAfterDone()
    {
        var observer = new DelegateStreamObserver(
            _ => CoreHookEvents("core-hook"),
            _ => CoreHookEvents("chain-hook"));
        var core = new ChatFlowCore(new FakeChatClient(), streamObservers: [observer]);

        var events = new List<ChatStreamEvent>();
        await foreach (var ev in core.StreamAsync(CreateRequest()))
            events.Add(ev);

        var coreHook = events.FindIndex(e => e.Content == "core-hook");
        var done = events.FindIndex(e => e.Type == "message_done");
        var chainHook = events.FindIndex(e => e.Content == "chain-hook");
        Assert.True(coreHook >= 0 && coreHook < done);
        Assert.True(chainHook > done);
    }

    [Fact]
    [DisplayName("Stream 通道_完成处理器只看到一份累积内容")]
    public async Task StreamAsync_TurnCompletedHandlerSeesContentOnce()
    {
        var completed = new DelegateTurnCompletedHandler(_ => { });
        var core = new ChatFlowCore(new FakeChatClient(), completedHandlers: [completed]);

        await foreach (var _ in core.StreamAsync(CreateRequest())) { }

        Assert.Equal("你好", completed.Last!.Content);
    }

    [Fact]
    [DisplayName("Stream 通道_透传模式_合并工具调用增量并输出完成事件")]
    public async Task StreamAsync_PassthroughToolDeltas_MergesAndEmitsDone()
    {
        var core = new ChatFlowCore(new ToolDeltaChatClient());

        var events = new List<ChatStreamEvent>();
        await foreach (var ev in core.StreamAsync(CreateRequest()))
            events.Add(ev);

        var start = Assert.Single(events.Where(e => e.Type == "tool_call_start"));
        Assert.Equal("call_1", start.ToolCallId);
        Assert.Equal("search", start.Name);

        var done = Assert.Single(events.Where(e => e.Type == "tool_call_done"));
        Assert.Equal("call_1", done.ToolCallId);
        Assert.Equal("{\"q\":\"x\"}", done.Result);
    }

    [Fact]
    [DisplayName("核心_关闭字节统计后不写入字节字段")]
    public async Task ChatAsync_DisableUsageByte_LeavesByteFieldsEmpty()
    {
        var request = CreateRequest();
        request.EnableUsageByte = false;

        var result = await new ChatFlowCore(new FakeChatClient()).ChatAsync(request);

        Assert.Equal(0, result.Usage!.InputBytes);
        Assert.Equal(0, result.Usage.OutputBytes);
    }

    [Fact]
    [DisplayName("Chat 通道_服务端工具调用与引用写入上下文")]
    public async Task ChatAsync_ServerToolsAndCitations_WriteContext()
    {
        var client = new FakeChatClient
        {
            Annotations = [new { url = "https://example.com", title = "示例" }],
            ServerToolCalls = new { type = "web_search", signature = "sig" },
        };
        var completed = new DelegateTurnCompletedHandler(_ => { });
        var core = new ChatFlowCore(client, completedHandlers: [completed]);

        var result = await core.ChatAsync(CreateRequest());

        var context = completed.Last!.Context!;
        var serverToolCalls = context["ServerToolCalls"] as String;
        var webCitations = context["WebCitations"] as String;
        Assert.False(String.IsNullOrEmpty(serverToolCalls));
        Assert.False(String.IsNullOrEmpty(webCitations));
        Assert.Equal(serverToolCalls, result.ServerToolCalls);
        Assert.Equal(webCitations, result.WebCitations);
    }

    [Fact]
    [DisplayName("输出守卫_改写正文后才下发并进入收集器")]
    public async Task StreamAsync_OutputGuard_RewritesBeforeYieldAndCollect()
    {
        var client = new FakeChatClient();
        var completed = new DelegateTurnCompletedHandler(_ => { });
        var guard = new DelegateOutputGuard(chunk => OutputGuardResult.Rewrite((chunk.Content ?? String.Empty).Replace("你", "A").Replace("好", "B")));
        var core = new ChatFlowCore(client, outputGuards: [guard], completedHandlers: [completed]);

        var events = new List<ChatStreamEvent>();
        await foreach (var ev in core.StreamAsync(CreateRequest()))
            events.Add(ev);

        Assert.Equal("AB", String.Concat(events.Where(e => e.Type == "content_delta").Select(e => e.Content)));
        Assert.Equal("AB", completed.Last!.Content);
        Assert.Equal(2, guard.Calls);
        Assert.All(guard.Seen, c => Assert.Equal("content_delta", c.Type));
    }

    [Fact]
    [DisplayName("输出守卫_拦截后停止下发并报输出错误")]
    public async Task StreamAsync_OutputGuard_BlockStopsAndReportsError()
    {
        var client = new FakeChatClient();
        var completed = new DelegateTurnCompletedHandler(_ => { });
        var guard = new DelegateOutputGuard(chunk => chunk.Content == "好" ? OutputGuardResult.Block() : OutputGuardResult.Allow());
        var core = new ChatFlowCore(client, outputGuards: [guard], completedHandlers: [completed]);

        var events = new List<ChatStreamEvent>();
        await foreach (var ev in core.StreamAsync(CreateRequest()))
            events.Add(ev);

        Assert.Equal("你", String.Concat(events.Where(e => e.Type == "content_delta").Select(e => e.Content)));
        Assert.Equal("你", completed.Last!.Content);
        Assert.Equal(TurnStatus.Failed, completed.Last.Status);
        Assert.DoesNotContain(events, e => e.Type == "message_done");
        var error = Assert.Single(events, e => e.Type == "error");
        Assert.Equal("OUTPUT_BLOCKED", error.Code);
    }

    [Fact]
    [DisplayName("轮次门禁_拒绝时在模型和处理器前返回错误")]
    public async Task StreamAsync_TurnGate_RejectsBeforeModel()
    {
        var client = new FakeChatClient();
        var gate = new DelegateTurnGate(_ => TurnGateResult.Reject("MAINTENANCE", "系统维护中"));
        var completed = new DelegateTurnCompletedHandler(_ => { });
        var core = new ChatFlowCore(client, turnGates: [gate], completedHandlers: [completed]);

        var events = new List<ChatStreamEvent>();
        await foreach (var ev in core.StreamAsync(CreateRequest("你好")))
            events.Add(ev);

        Assert.Equal(0, client.StreamCalls);
        Assert.Single(events, e => e.Type == "message_start");
        Assert.DoesNotContain(events, e => e.Type == "content_delta" || e.Type == "message_done");
        var error = Assert.Single(events, e => e.Type == "error");
        Assert.Equal("MAINTENANCE", error.Code);
        Assert.Equal("系统维护中", error.Message);
        Assert.Single(gate.Seen);
        Assert.Equal("你好", gate.Seen[0].Input);
        Assert.Equal(1, gate.Seen[0].UserId);
        Assert.Equal(1, gate.Seen[0].ConversationId);
        Assert.Equal(1, completed.Calls);
        Assert.Equal(TurnStatus.Failed, completed.Last!.Status);
        Assert.Equal("MAINTENANCE", completed.Last.ErrorCode);
    }

    [Fact]
    [DisplayName("轮次门禁_非流式通道拒绝时不调用模型")]
    public async Task ChatAsync_TurnGate_RejectsBeforeModel()
    {
        var client = new FakeChatClient();
        var core = new ChatFlowCore(client, turnGates: [new DelegateTurnGate(_ => TurnGateResult.Reject("DENIED"))]);

        var result = await core.ChatAsync(CreateRequest());

        Assert.True(result.HasError);
        Assert.Equal("DENIED", result.ErrorCode);
        Assert.Equal(0, client.ChatCalls);
    }

    [Fact]
    [DisplayName("轮次门禁_抛异常时返回门禁错误且不调用模型")]
    public async Task StreamAsync_TurnGate_ExceptionReportsGateError()
    {
        var client = new FakeChatClient();
        var gate = new DelegateTurnGate(_ => throw new InvalidOperationException("boom"));
        var core = new ChatFlowCore(client, turnGates: [gate]);

        var events = new List<ChatStreamEvent>();
        await foreach (var ev in core.StreamAsync(CreateRequest()))
            events.Add(ev);

        Assert.Equal(0, client.StreamCalls);
        var error = Assert.Single(events, e => e.Type == "error");
        Assert.Equal("GATE_ERROR", error.Code);
    }

    [Fact]
    [DisplayName("轮次门禁_放行后正常进入模型调用")]
    public async Task StreamAsync_TurnGate_AllowProceeds()
    {
        var client = new FakeChatClient();
        var gate = new DelegateTurnGate(_ => TurnGateResult.Allow());
        var core = new ChatFlowCore(client, turnGates: [gate]);

        var events = new List<ChatStreamEvent>();
        await foreach (var ev in core.StreamAsync(CreateRequest()))
            events.Add(ev);

        Assert.Equal(1, client.StreamCalls);
        Assert.Contains(events, e => e.Type == "content_delta");
        Assert.Contains(events, e => e.Type == "message_done");
        Assert.Single(gate.Seen);
    }

    [Fact]
    [DisplayName("轮次贡献者_补充的系统片段和尾部片段进入模型请求")]
    public async Task ChatAsync_TurnContributor_AddsSegments()
    {
        var client = new FakeChatClient();
        var contributor = new DelegateTurnContributor(draft =>
        {
            Assert.NotNull(draft.Context);
            draft.SystemSegments.Add("CTX_FROM_CONTRIBUTOR");
            draft.TailSegments.Add("TAIL_FROM_CONTRIBUTOR");
            draft.SelectedTools.Add("my_tool");
        });
        var core = new ChatFlowCore(client, contributors: [contributor]);

        var result = await core.ChatAsync(CreateRequest());

        Assert.False(result.HasError);
        Assert.Equal(1, contributor.Calls);
        Assert.Contains(client.LastRequest!.Messages, m => (m.Content as String)?.Contains("CTX_FROM_CONTRIBUTOR") == true);
        Assert.Contains(client.LastRequest.Messages, m => (m.Content as String)?.Contains("TAIL_FROM_CONTRIBUTOR") == true);
    }

    [Fact]
    [DisplayName("轮次贡献者_抛异常时返回贡献者错误且不调用模型")]
    public async Task StreamAsync_TurnContributor_ExceptionReportsError()
    {
        var client = new FakeChatClient();
        var core = new ChatFlowCore(client, contributors: [new DelegateTurnContributor(_ => throw new InvalidOperationException("bad contributor"))]);

        var events = new List<ChatStreamEvent>();
        await foreach (var ev in core.StreamAsync(CreateRequest()))
            events.Add(ev);

        Assert.Equal(0, client.StreamCalls);
        var error = Assert.Single(events, e => e.Type == "error");
        Assert.Equal("CONTRIBUTOR_ERROR", error.Code);
    }

    [Fact]
    [DisplayName("回答来源_命中时跳过模型并正常产出内容与完成事件")]
    public async Task StreamAsync_AnswerSource_ReturnsCachedAnswerWithoutModel()
    {
        var client = new FakeChatClient();
        var completed = new DelegateTurnCompletedHandler(_ => { });
        var source = new DelegateAnswerSource(_ => AnswerSourceResult.FromText("缓存答案"));
        var core = new ChatFlowCore(client, answerSources: [source], completedHandlers: [completed]);

        var events = new List<ChatStreamEvent>();
        await foreach (var ev in core.StreamAsync(CreateRequest("hello")))
            events.Add(ev);

        Assert.Equal(0, client.StreamCalls);
        Assert.Equal("缓存答案", String.Concat(events.Where(e => e.Type == "content_delta").Select(e => e.Content)));
        Assert.Equal("缓存答案", completed.Last!.Content);
        Assert.Contains(events, e => e.Type == "message_done");
        Assert.Single(source.Seen);
        Assert.Equal("hello", source.Seen[0].Input);
        Assert.Equal(1, source.Seen[0].UserId);
        Assert.Equal(1, source.Seen[0].ConversationId);
        Assert.Equal(FlowKind.Stream, source.Seen[0].Kind);
        Assert.NotNull(source.Seen[0].Context);
    }

    [Fact]
    [DisplayName("回答来源_非流式命中时直接返回缓存答案")]
    public async Task ChatAsync_AnswerSource_ReturnsCachedAnswer()
    {
        var client = new FakeChatClient();
        var core = new ChatFlowCore(client, answerSources: [new DelegateAnswerSource(_ => AnswerSourceResult.FromText("缓存答案"))]);

        var result = await core.ChatAsync(CreateRequest());

        Assert.False(result.HasError);
        Assert.Equal("缓存答案", result.Content);
        Assert.Equal(0, client.ChatCalls);
    }

    [Fact]
    [DisplayName("回答来源_直接答案仍经过输出守卫改写")]
    public async Task StreamAsync_AnswerSource_OutputGuardRewrites()
    {
        var client = new FakeChatClient();
        var completed = new DelegateTurnCompletedHandler(_ => { });
        var guard = new DelegateOutputGuard(_ => OutputGuardResult.Rewrite("安全答案"));
        var source = new DelegateAnswerSource(_ => AnswerSourceResult.FromText("敏感答案"));
        var core = new ChatFlowCore(client, outputGuards: [guard], answerSources: [source], completedHandlers: [completed]);

        var events = new List<ChatStreamEvent>();
        await foreach (var ev in core.StreamAsync(CreateRequest()))
            events.Add(ev);

        Assert.Equal(0, client.StreamCalls);
        Assert.Equal("安全答案", String.Concat(events.Where(e => e.Type == "content_delta").Select(e => e.Content)));
        Assert.Equal("安全答案", completed.Last!.Content);
    }

    [Fact]
    [DisplayName("回答来源_抛异常时返回回答来源错误且不调用模型")]
    public async Task StreamAsync_AnswerSource_ExceptionReportsError()
    {
        var client = new FakeChatClient();
        var core = new ChatFlowCore(client, answerSources: [new DelegateAnswerSource(_ => throw new InvalidOperationException("bad source"))]);

        var events = new List<ChatStreamEvent>();
        await foreach (var ev in core.StreamAsync(CreateRequest()))
            events.Add(ev);

        Assert.Equal(0, client.StreamCalls);
        Assert.DoesNotContain(events, e => e.Type == "content_delta" || e.Type == "message_done");
        var error = Assert.Single(events, e => e.Type == "error");
        Assert.Equal("ANSWER_SOURCE_ERROR", error.Code);
    }

    [Fact]
    [DisplayName("回答来源_返回空时回退到模型调用")]
    public async Task StreamAsync_AnswerSource_NullFallsBackToModel()
    {
        var client = new FakeChatClient();
        var core = new ChatFlowCore(client, answerSources: [new DelegateAnswerSource(_ => null)]);

        var events = new List<ChatStreamEvent>();
        await foreach (var ev in core.StreamAsync(CreateRequest()))
            events.Add(ev);

        Assert.Equal(1, client.StreamCalls);
        Assert.Equal("你好", String.Concat(events.Where(e => e.Type == "content_delta").Select(e => e.Content)));
    }

    [Fact]
    [DisplayName("回答来源_结构化结果回放思考/工具/引用并跳过贡献者")]
    public async Task StreamAsync_AnswerSource_ReplaysStructuredResultWithoutContributors()
    {
        var client = new FakeChatClient();
        var result = new AnswerSourceResult
        {
            Content = "缓存正文",
            ThinkingContent = "缓存思考",
            WebCitations = """[{"url_citation":{"url":"https://example.com","title":"Example"}}]""",
        };
        result.ToolCalls.Add(new ToolCallDto("call-1", "search_web", ToolCallStatus.Done, "{}", "结果"));
        var source = new DelegateAnswerSource(_ => result);
        var contributor = new DelegateTurnContributor(_ => throw new InvalidOperationException("contributor should not run"));
        var core = new ChatFlowCore(client, contributors: [contributor], answerSources: [source]);

        var events = new List<ChatStreamEvent>();
        await foreach (var ev in core.StreamAsync(CreateRequest()))
            events.Add(ev);

        Assert.Equal(0, client.StreamCalls);
        Assert.DoesNotContain(events, e => e.Type == "error");
        Assert.Contains(events, e => e.Type == "thinking_delta" && e.Content == "缓存思考");
        Assert.Contains(events, e => e.Type == "tool_call_start" && e.ToolCallId == "call-1");
        Assert.Contains(events, e => e.Type == "tool_call_done" && e.ToolCallId == "call-1");
        Assert.Equal("缓存正文", String.Concat(events.Where(e => e.Type == "content_delta").Select(e => e.Content)));
        Assert.Contains(events, e => e.Type == "web_citation" && e.WebCitations!.Contains("https://example.com"));
        Assert.Contains(events, e => e.Type == "message_done");
    }

    [Fact]
    [DisplayName("回答来源_非流式结构化结果写回正文/思考/工具/引用")]
    public async Task ChatAsync_AnswerSource_AppliesStructuredResult()
    {
        var client = new FakeChatClient();
        var result = new AnswerSourceResult
        {
            Content = "缓存正文",
            ThinkingContent = "缓存思考",
            WebCitations = """[{"url_citation":{"url":"https://example.com","title":"Example"}}]""",
        };
        result.ToolCalls.Add(new ToolCallDto("call-1", "search_web", ToolCallStatus.Done, "{}", "结果"));
        var core = new ChatFlowCore(client, answerSources: [new DelegateAnswerSource(_ => result)]);

        var reply = await core.ChatAsync(CreateRequest());

        Assert.False(reply.HasError);
        Assert.Equal(0, client.ChatCalls);
        Assert.Equal("缓存正文", reply.Content);
        Assert.Equal("缓存思考", reply.Thinking);
        var tool = Assert.Single(reply.ToolCalls);
        Assert.Equal("call-1", tool.Id);
        Assert.Equal("结果", tool.Result);
        Assert.Contains("https://example.com", reply.WebCitations);
    }

    [Fact]
    [DisplayName("轮次校验器_拿到完整结果并可写告警与元数据")]
    public async Task ChatAsync_TurnValidator_WritesOutcome()
    {
        var validator = new DelegateTurnValidator(outcome =>
        {
            outcome.Warnings.Add("引用不完整");
            outcome.Items["checked"] = true;
        });
        var core = new ChatFlowCore(new FakeChatClient(), validators: [validator]);

        var result = await core.ChatAsync(CreateRequest());

        Assert.False(result.HasError);
        Assert.Equal("你好", result.Content);
        Assert.Equal(1, validator.Calls);
        var outcome = validator.Last!;
        Assert.Equal("你好", outcome.Content);
        Assert.Equal(3, outcome.Usage?.TotalTokens);
        Assert.Contains("引用不完整", outcome.Warnings);
        Assert.Equal(true, outcome.Items["checked"]);
    }

    [Fact]
    [DisplayName("流式思考—下发分段与耗时写入上下文，供消息展示元数据持久化")]
    public async Task StreamAsync_ThinkingCapture_RecordsSegmentAndTime()
    {
        var completed = new DelegateTurnCompletedHandler(_ => { });
        var core = new ChatFlowCore(new ThinkingStreamClient(), completedHandlers: [completed]);

        await foreach (var _ in core.StreamAsync(CreateRequest()))
        {
        }

        var context = completed.Last!.Context!;
        var segments = Assert.IsType<List<ThinkingSegmentDto>>(context[ChatContextKeys.ThinkingSegments]);
        var segment = Assert.Single(segments);
        Assert.Equal("第一段思考第二段思考", segment.Content);
        Assert.True(segment.ThinkingTime is > 0);
        var thinkingTime = Assert.IsType<Int32>(context[ChatContextKeys.ThinkingTime]);
        Assert.True(thinkingTime > 0);
    }

    [Fact]
    [DisplayName("轮次校验器_异常只追加告警且不影响正常完成")]
    public async Task StreamAsync_TurnValidator_ExceptionDoesNotFailTurn()
    {
        var completed = new DelegateTurnCompletedHandler(_ => { });
        var validator = new DelegateTurnValidator(_ => throw new InvalidOperationException("bad check"));
        var core = new ChatFlowCore(new FakeChatClient(), validators: [validator], completedHandlers: [completed]);

        var events = new List<ChatStreamEvent>();
        await foreach (var ev in core.StreamAsync(CreateRequest()))
            events.Add(ev);

        Assert.Contains(events, e => e.Type == "message_done");
        Assert.DoesNotContain(events, e => e.Type == "error");
        Assert.NotNull(completed.Last!.Outcome);
        Assert.Contains(completed.Last.Outcome!.Warnings, w => w.Contains("Validator") && w.Contains("bad check"));
    }

    [Fact]
    [DisplayName("轮次结果改写器_非流式改写最终正文并写回结果")]
    public async Task ChatAsync_TurnResultRewriter_RewritesFinalContent()
    {
        var rewriter = new DelegateTurnResultRewriter(outcome => outcome.Content = "已安全改写");
        var core = new ChatFlowCore(new FakeChatClient(), resultRewriters: [rewriter]);

        var result = await core.ChatAsync(CreateRequest());

        Assert.False(result.HasError);
        Assert.Equal("已安全改写", result.Content);
        Assert.Equal(1, rewriter.Calls);
        Assert.Equal("已安全改写", rewriter.Last!.Content);
    }

    [Fact]
    [DisplayName("轮次结果改写器_流式改写持久化正文且不撤回已发增量")]
    public async Task StreamAsync_TurnResultRewriter_RewritesOutcomeBeforeCompletedHandlers()
    {
        var completed = new DelegateTurnCompletedHandler(_ => { });
        var rewriter = new DelegateTurnResultRewriter(outcome => outcome.Content = "已安全改写");
        var core = new ChatFlowCore(new FakeChatClient(), resultRewriters: [rewriter], completedHandlers: [completed]);

        var events = new List<ChatStreamEvent>();
        await foreach (var ev in core.StreamAsync(CreateRequest()))
            events.Add(ev);

        Assert.Contains(events, e => e.Type == "message_done");
        Assert.Equal("你好", String.Concat(events.Where(e => e.Type == "content_delta").Select(e => e.Content)));
        Assert.Equal(1, rewriter.Calls);
        Assert.Equal("已安全改写", completed.Last!.Content);
        Assert.Equal("已安全改写", completed.Last.Outcome!.Content);
        var flow = Assert.IsType<MessageFlowContext>(completed.Last.Context);
        Assert.Equal("已安全改写", flow.ContentBuilder.ToString());
    }

    [Fact]
    [DisplayName("轮次完成处理器_收到最终结果与用量")]
    public async Task ChatAsync_TurnCompletedHandler_ReceivesCompleted()
    {
        var completed = new DelegateTurnCompletedHandler(_ => { });
        var core = new ChatFlowCore(new FakeChatClient(), completedHandlers: [completed]);

        var result = await core.ChatAsync(CreateRequest());

        Assert.False(result.HasError);
        Assert.Equal("你好", result.Content);
        Assert.Equal(1, completed.Calls);
        var info = completed.Last!;
        Assert.Equal(TurnStatus.Completed, info.Status);
        Assert.True(info.Succeeded);
        Assert.Equal("你好", info.Content);
        Assert.Equal(3, info.Usage?.TotalTokens);
        Assert.Equal(ChatFlowSource.Web, info.Source);
        Assert.Equal(1, info.UserId);
        Assert.Equal(ThinkingMode.Auto, info.ThinkingMode);
        Assert.Null(info.TaskId);
        Assert.Equal("hello", info.UserInput);
        Assert.Null(info.UserMessage);
        Assert.Equal(1, info.Conversation?.Id);
        Assert.Equal("test-model", info.ModelConfig?.Code);
        Assert.Null(info.AssistantMessage);
    }

    [Fact]
    [DisplayName("轮次完成处理器_抛异常不影响本轮结果")]
    public async Task StreamAsync_TurnCompletedHandler_ExceptionDoesNotFailTurn()
    {
        var completed = new DelegateTurnCompletedHandler(_ => throw new InvalidOperationException("hook failed"));
        var core = new ChatFlowCore(new FakeChatClient(), completedHandlers: [completed]);

        var events = new List<ChatStreamEvent>();
        await foreach (var ev in core.StreamAsync(CreateRequest()))
            events.Add(ev);

        Assert.Contains(events, e => e.Type == "message_done");
        Assert.DoesNotContain(events, e => e.Type == "error");
        Assert.Equal(1, completed.Calls);
        Assert.Equal(TurnStatus.Completed, completed.Last!.Status);
    }

    [Fact]
    [DisplayName("TurnProfile_从请求写入上下文并可打印核对")]
    public async Task StreamAsync_TurnProfile_CopiedToContext()
    {
        var completed = new DelegateTurnCompletedHandler(_ => { });
        var profile = new TurnProfile { Name = "web-test", EnableTools = true, Persist = true };
        var core = new ChatFlowCore(new FakeChatClient(), completedHandlers: [completed]);
        var request = CreateRequest();
        request.Profile = profile;

        await foreach (var ev in core.StreamAsync(request)) { }

        var flow = Assert.IsType<MessageFlowContext>(completed.Last!.Context);
        Assert.Same(profile, flow.Profile);
        var text = profile.ToString();
        Assert.Contains("web-test", text);
        Assert.Contains("tools=True", text);
        Assert.Contains("guards=0", text);
        Assert.Contains("policies=0", text);
    }

    [Fact]
    [DisplayName("非流式输出守卫_整段正文被改写后返回")]
    public async Task ChatAsync_OutputGuard_RewritesContent()
    {
        var client = new FakeChatClient();
        var guard = new DelegateOutputGuard(chunk => OutputGuardResult.Rewrite((chunk.Content ?? String.Empty).Replace("你", "A").Replace("好", "B")));
        var core = new ChatFlowCore(client, outputGuards: [guard]);

        var result = await core.ChatAsync(CreateRequest());

        Assert.False(result.HasError);
        Assert.Equal("AB", result.Content);
        Assert.Equal(1, guard.Calls);
    }

    [Fact]
    [DisplayName("非流式输出守卫_拦截后返回输出错误且正文为空")]
    public async Task ChatAsync_OutputGuard_BlockMarksError()
    {
        var guard = new DelegateOutputGuard(_ => OutputGuardResult.Block());
        var core = new ChatFlowCore(new FakeChatClient(), outputGuards: [guard]);

        var result = await core.ChatAsync(CreateRequest());

        Assert.True(result.HasError);
        Assert.Equal("OUTPUT_BLOCKED", result.ErrorCode);
        Assert.True(String.IsNullOrEmpty(result.Content));
        Assert.Equal(1, guard.Calls);
    }

    [Fact]
    [DisplayName("步骤循环注入_启用工具时自定义循环替代内置工具循环")]
    public async Task StreamAsync_StepLoopFactory_ReplacesToolLoop()
    {
        var loop = new FakeStepLoop("替身回答");
        var core = new ChatFlowCore(new FakeChatClient(), tools: [new DummyToolProvider()], toolSetting: new StubToolSetting())
        {
            StepLoopFactory = (inner, providers) => loop,
        };
        var request = CreateRequest();
        request.EnableTools = true;

        var events = new List<ChatStreamEvent>();
        await foreach (var ev in core.StreamAsync(request))
            events.Add(ev);

        Assert.Equal(1, loop.Calls);
        Assert.Equal("替身回答", String.Concat(events.Where(e => e.Type == "content_delta").Select(e => e.Content)));
        Assert.Contains(events, e => e.Type == "message_done");
    }

    [Fact]
    [DisplayName("步骤循环注入_非流式路径也使用自定义循环")]
    public async Task ChatAsync_StepLoopFactory_UsesCustomLoop()
    {
        var loop = new FakeStepLoop("非流式替身");
        var core = new ChatFlowCore(new FakeChatClient(), tools: [new DummyToolProvider()], toolSetting: new StubToolSetting())
        {
            StepLoopFactory = (inner, providers) => loop,
        };
        var request = CreateRequest();
        request.EnableTools = true;

        var result = await core.ChatAsync(request);

        Assert.False(result.HasError);
        Assert.Equal("非流式替身", result.Content);
        Assert.Equal(1, loop.Calls);
    }

    [Theory]
    [InlineData(ToolLoopStopReason.ContextLimit, ChatErrorHelper.ContextTooLongCode)]
    [InlineData(ToolLoopStopReason.BudgetExhausted, "TOOL_BUDGET_EXHAUSTED")]
    [InlineData(ToolLoopStopReason.MaxConsecutiveErrors, "TOOL_CONSECUTIVE_ERRORS")]
    [InlineData(ToolLoopStopReason.Cancelled, "TOOL_CANCELLED")]
    [DisplayName("非流式步骤循环_上下文超限/预算耗尽/连续失败/取消转为失败终态")]
    public async Task ChatAsync_ToolLoopTerminalReasons_SetError(ToolLoopStopReason reason, String expectedCode)
    {
        var loop = new FakeStepLoop("部分回答", reason);
        var completed = new DelegateTurnCompletedHandler(_ => { });
        var core = new ChatFlowCore(new FakeChatClient(), tools: [new DummyToolProvider()], toolSetting: new StubToolSetting(), completedHandlers: [completed])
        {
            StepLoopFactory = (inner, providers) => loop,
        };
        var request = CreateRequest();
        request.EnableTools = true;

        var result = await core.ChatAsync(request);

        Assert.True(result.HasError);
        Assert.Equal(expectedCode, result.ErrorCode);
        Assert.Equal("error", result.FinishReason);
        Assert.Equal(1, completed.Calls);
        Assert.Equal(TurnStatus.Failed, completed.Last!.Status);
    }

    [Fact]
    [DisplayName("非流式异常_仍通知完成处理器并标记失败")]
    public async Task ChatAsync_ProviderException_NotifiesFailedCompletion()
    {
        var completed = new DelegateTurnCompletedHandler(_ => { });
        var core = new ChatFlowCore(new ThrowingChatClient(), completedHandlers: [completed]);

        var result = await core.ChatAsync(CreateRequest());

        Assert.True(result.HasError);
        Assert.Equal("CHAT_ERROR", result.ErrorCode);
        Assert.Equal(1, completed.Calls);
        Assert.Equal(TurnStatus.Failed, completed.Last!.Status);
        Assert.Equal("CHAT_ERROR", completed.Last.ErrorCode);
    }

    [Fact]
    [DisplayName("非流式调用方取消_仍通知完成处理器并标记取消")]
    public async Task ChatAsync_CallerCancellation_NotifiesCancelledCompletion()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var completed = new DelegateTurnCompletedHandler(_ => { });
        var core = new ChatFlowCore(new CancellingChatClient(), completedHandlers: [completed]);

        var result = await core.ChatAsync(CreateRequest(), cts.Token);

        Assert.True(result.HasError);
        Assert.Equal("CANCELED", result.ErrorCode);
        Assert.Equal(1, completed.Calls);
        Assert.Equal(TurnStatus.Cancelled, completed.Last!.Status);
        Assert.Equal("CANCELLED", completed.Last.ErrorCode);
    }

    [Fact]
    [DisplayName("复用已有上下文_仍从请求补写 TurnProfile")]
    public async Task ChatAsync_ExistingContext_InheritsRequestProfile()
    {
        var profile = new TurnProfile { Name = "adapter-profile" };
        var request = CreateRequest();
        request.Profile = profile;
        var completed = new DelegateTurnCompletedHandler(_ => { });
        var context = new MessageFlowContext
        {
            UserId = request.UserId,
            Conversation = new Conversation { Id = request.ConversationId },
            ModelConfig = (ModelConfig)request.Model!,
            ContextMessages = request.Messages,
            Options = request.Options,
            Source = request.Source,
        };
        var core = new ChatFlowCore(new FakeChatClient(), completedHandlers: [completed]) { Context = context };

        var result = await core.ChatAsync(request);

        Assert.False(result.HasError);
        Assert.Same(profile, context.Profile);
        Assert.Same(profile, Assert.IsType<MessageFlowContext>(completed.Last!.Context).Profile);
    }

    #region 辅助

    private static async IAsyncEnumerable<ChatStreamEvent> CoreHookEvents(String content)
    {
        yield return ChatStreamEvent.ContentDelta(content);
        await Task.CompletedTask;
    }

    private sealed class DelegateStreamObserver(Func<IChatContext, IAsyncEnumerable<ChatStreamEvent>> beforeDone, Func<IChatContext, IAsyncEnumerable<ChatStreamEvent>> afterStream) : ITurnStreamObserver
    {
        public IAsyncEnumerable<ChatStreamEvent> BeforeDoneAsync(IChatContext context, CancellationToken cancellationToken = default) => beforeDone(context);
        public IAsyncEnumerable<ChatStreamEvent> AfterStreamAsync(IChatContext context, CancellationToken cancellationToken = default) => afterStream(context);
    }

    private static ChatFlowRequest CreateRequest(String content = "hello") => new()
    {
        Model = new ModelConfig { Code = "test-model" },
        Messages = [new AiChatMessage { Role = "user", Content = content }],
        UserId = 1,
        ConversationId = 1,
    };

    private sealed class TestMessageFlow(IChatClient client) : MessageFlow(null!, null, new ChatSetting(), null, Logger.Null, null)
    {
        protected override IChatClient? CreateClient(ModelConfig model) => client;
    }

    private sealed class DelegateOutputGuard(Func<OutputChunk, OutputGuardResult> check) : IOutputGuard
    {
        public Int32 Calls { get; private set; }
        public List<OutputChunk> Seen { get; } = [];

        public ValueTask<OutputGuardResult> CheckAsync(OutputChunk chunk, CancellationToken cancellationToken = default)
        {
            Calls++;
            Seen.Add(new OutputChunk { Type = chunk.Type, Content = chunk.Content, MessageId = chunk.MessageId });
            return new ValueTask<OutputGuardResult>(check(chunk));
        }
    }

    private sealed class DelegateTurnGate(Func<TurnGateContext, TurnGateResult> check) : ITurnGate
    {
        public List<TurnGateContext> Seen { get; } = [];

        public ValueTask<TurnGateResult> CheckAsync(TurnGateContext context, CancellationToken cancellationToken = default)
        {
            Seen.Add(context);
            return new ValueTask<TurnGateResult>(check(context));
        }
    }

    private sealed class DelegateTurnContributor(Action<TurnDraft> contribute) : ITurnContributor
    {
        public Int32 Calls { get; private set; }

        public ValueTask ContributeAsync(TurnDraft draft, CancellationToken cancellationToken = default)
        {
            Calls++;
            contribute(draft);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class DelegateAnswerSource(Func<AnswerSourceContext, AnswerSourceResult?> answer) : IAnswerSource
    {
        public List<AnswerSourceContext> Seen { get; } = [];

        public ValueTask<AnswerSourceResult?> TryAnswerAsync(AnswerSourceContext context, CancellationToken cancellationToken = default)
        {
            Seen.Add(context);
            return new ValueTask<AnswerSourceResult?>(answer(context));
        }
    }

    private sealed class DelegateTurnValidator(Action<TurnOutcome> validate) : ITurnValidator
    {
        public Int32 Calls { get; private set; }
        public TurnOutcome? Last { get; private set; }

        public ValueTask ValidateAsync(TurnOutcome outcome, CancellationToken cancellationToken = default)
        {
            Calls++;
            Last = outcome;
            validate(outcome);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class DelegateTurnResultRewriter(Action<TurnOutcome> rewrite) : ITurnResultRewriter
    {
        public Int32 Calls { get; private set; }
        public TurnOutcome? Last { get; private set; }

        public ValueTask RewriteAsync(TurnOutcome outcome, CancellationToken cancellationToken = default)
        {
            Calls++;
            Last = outcome;
            rewrite(outcome);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class DelegateTurnCompletedHandler(Action<TurnCompleted> handle) : ITurnCompletedHandler
    {
        public Int32 Calls { get; private set; }
        public TurnCompleted? Last { get; private set; }

        public ValueTask HandleAsync(TurnCompleted completed, CancellationToken cancellationToken = default)
        {
            Calls++;
            Last = completed;
            handle(completed);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class DelegateStepPolicy(Action<StepRequestContext> apply) : IStepRequestPolicy
    {
        public Int32 Calls { get; private set; }

        public Task ApplyAsync(StepRequestContext context, CancellationToken cancellationToken = default)
        {
            Calls++;
            apply(context);
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingRequestObserver(Action<IChatRequest, IDictionary<String, Object?>> observe) : ITurnRequestObserver
    {
        public Int32 Calls { get; private set; }
        public IChatRequest? LastRequest { get; private set; }
        public IDictionary<String, Object?>? LastItems { get; private set; }

        public void Observe(IChatRequest request, IDictionary<String, Object?> items)
        {
            Calls++;
            LastRequest = request;
            LastItems = items;
            observe(request, items);
        }
    }

    private sealed class DummyToolProvider : IToolProvider
    {
        public IList<ChatTool> GetTools(ISet<String>? filterNames = null)
            => [new ChatTool { Function = new FunctionDefinition { Name = "demo_tool", Description = "测试工具" } }];

        public Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
            => Task.FromResult<IToolResult>(new ToolResult("ok"));
    }

    private sealed class StubToolSetting : IToolSetting
    {
        public Int32 ToolMaxIterations => 10;
        public Int32 ToolResultMaxChars => 0;
    }

    private sealed class FakeStepLoop(String reply, ToolLoopStopReason stopReason = ToolLoopStopReason.Completed) : IStepLoop
    {
        public Int32 Calls { get; private set; }

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            Calls++;
            var response = new ChatResponse
            {
                ToolRun = new ToolRunResult { StopReason = stopReason },
            };
            response.Add(reply, finishReason: FinishReason.Stop);
            return Task.FromResult<IChatResponse>(response);
        }

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            Calls++;
            var chunk = new ChatResponse();
            chunk.AddDelta(reply, finishReason: FinishReason.Stop);
            yield return chunk;
            await Task.CompletedTask;
        }

        public void Dispose() { }
    }

    private sealed class ThrowingChatClient : IChatClient
    {
        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("provider unavailable");

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;
            if (cancellationToken.IsCancellationRequested) yield break;
            throw new InvalidOperationException("provider unavailable");
        }

        public void Dispose() { }
    }

    private sealed class CancellingChatClient : IChatClient
    {
        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => throw new OperationCanceledException("caller cancelled", cancellationToken);

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;
            if (!cancellationToken.IsCancellationRequested)
                throw new OperationCanceledException("caller cancelled", cancellationToken);
            yield break;
        }

        public void Dispose() { }
    }

    private sealed class FakeChatClient : IChatClient
    {
        public String Content { get; set; } = "你好";
        public IList<Object>? Annotations { get; set; }
        public Object? ServerToolCalls { get; set; }
        public Int32 ChatCalls { get; private set; }
        public Int32 StreamCalls { get; private set; }
        public IChatRequest? LastRequest { get; private set; }

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            ChatCalls++;
            LastRequest = request;

            var response = new ChatResponse { Usage = new UsageDetails { InputTokens = 1, OutputTokens = 2, TotalTokens = 3 } };
            var choice = response.Add(Content, finishReason: FinishReason.Stop);
            if (choice?.Message != null)
            {
                choice.Message.Annotations = Annotations;
                choice.Message.ServerToolCalls = ServerToolCalls;
            }
            return Task.FromResult<IChatResponse>(response);
        }

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            StreamCalls++;
            LastRequest = request;

            var first = new ChatResponse();
            first.AddDelta("你");
            var second = new ChatResponse { Usage = new UsageDetails { TotalTokens = 3 } };
            second.AddDelta("好", finishReason: FinishReason.Stop);
            if (second.Messages?.FirstOrDefault()?.Delta is { } delta)
            {
                delta.Annotations = Annotations;
                delta.ServerToolCalls = ServerToolCalls;
            }

            yield return first;
            yield return second;
            await Task.CompletedTask;
        }

        public void Dispose() { }
    }

    private sealed class ThinkingStreamClient : IChatClient
    {
        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var first = new ChatResponse();
            first.AddDelta(null)!.Delta = new AiChatMessage { ReasoningContent = "第一段思考" };
            yield return first;

            await Task.Delay(20, cancellationToken);
            var second = new ChatResponse();
            second.AddDelta(null)!.Delta = new AiChatMessage { ReasoningContent = "第二段思考" };
            yield return second;

            var last = new ChatResponse { Usage = new UsageDetails { TotalTokens = 3 } };
            last.AddDelta("答", finishReason: FinishReason.Stop);
            yield return last;
        }

        public void Dispose() { }
    }

    private sealed class ToolDeltaChatClient : IChatClient
    {
        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var first = new ChatResponse();
            var firstChoice = first.AddDelta(null);
            firstChoice.Delta = new AiChatMessage
            {
                ToolCalls =
                [
                    new ToolCall
                    {
                        Id = "call_1",
                        Function = new FunctionCall { Name = "search", Arguments = "{\"q\":" },
                    },
                ],
            };
            yield return first;

            var second = new ChatResponse { Usage = new UsageDetails { TotalTokens = 1 } };
            var secondChoice = second.AddDelta(null, finishReason: FinishReason.ToolCalls);
            secondChoice.Delta = new AiChatMessage
            {
                ToolCalls =
                [
                    new ToolCall
                    {
                        Id = "call_1",
                        Function = new FunctionCall { Arguments = "\"x\"}" },
                    },
                ],
            };
            yield return second;

            await Task.CompletedTask;
        }

        public void Dispose() { }
    }

    #endregion
}
