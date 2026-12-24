#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using NewLife.AI.Clients;
using NewLife.AI.Handlers;
using NewLife.AI.Models;
using NewLife.AI.Services;
using NewLife.AI.Turns;
using NewLife.Caching;
using NewLife.ChatAI;
using NewLife.ChatAI.Entity;
using NewLife.ChatAI.Handlers;
using NewLife.ChatAI.Services;
using NewLife.Log;
using Xunit;
using XUnitTest.Gateway;
using XUnitTest.Helpers;

namespace XUnitTest.Services;

/// <summary>消息编辑重发与重新生成的数据库集成测试：验证后续消息裁剪与上下文边界。</summary>
public class MessageFlowEditRegenerateTests : IClassFixture<ChatAIWebAppFactory>
{
    private readonly ChatAIWebAppFactory _factory;

    public MessageFlowEditRegenerateTests(ChatAIWebAppFactory factory) => _factory = factory;

    [DatabaseFact]
    [DisplayName("编辑重发—删除后续消息且请求上下文不含旧后续轮次")]
    public async Task EditAndResend_DeletesFollowingMessagesAndContext()
    {
        var services = _factory.Services;
        var modelService = services.GetRequiredService<ModelService>();
        var setting = services.GetRequiredService<ChatSetting>();
        var model = FindEnabledModel(modelService);
        var conversation = CreateConversation(model);
        var q1 = AddUserMessage(conversation.Id, "ORIGINAL_Q1_7C1A", model);
        var a1 = AddAssistantMessage(conversation.Id, "ORIGINAL_A1_7C1A", model);
        var q2 = AddUserMessage(conversation.Id, "ORIGINAL_Q2_7C1A", model);
        var a2 = AddAssistantMessage(conversation.Id, "ORIGINAL_A2_7C1A", model);
        var client = new ScriptedChatClient("新回答");
        using var handlerServices = CreateHandlerServices(setting);
        var flow = new TestFlow(modelService, setting, client, handlerServices);

        var events = new List<ChatStreamEvent>();
        await foreach (var ev in flow.EditAndResendStreamAsync(q1.Id, "编辑后的问题", 1, CancellationToken.None))
            events.Add(ev);

        AssertNoError(events);
        var request = Assert.Single(client.Requests);
        var userTexts = request.Messages.Where(m => m.Role == "user").Select(m => m.Content?.ToString() ?? "").ToList();
        Assert.Contains(userTexts, t => t.Contains("编辑后的问题"));
        Assert.DoesNotContain(request.Messages, m => (m.Content?.ToString() ?? "").Contains("ORIGINAL_A1_7C1A"));
        Assert.DoesNotContain(request.Messages, m => (m.Content?.ToString() ?? "").Contains("ORIGINAL_Q2_7C1A"));
        Assert.DoesNotContain(request.Messages, m => (m.Content?.ToString() ?? "").Contains("ORIGINAL_A2_7C1A"));

        var active = DbChatMessage.FindAllByConversationIdOrdered(conversation.Id);
        Assert.Equal(2, active.Count);
        Assert.Equal(q1.Id, active[0].Id);
        Assert.Equal("编辑后的问题", active[0].Content);
        Assert.Equal("assistant", active[1].Role);
        Assert.Equal("新回答", active[1].Content);
        Assert.True(active[1].Id > q1.Id);
        Assert.True(a2.Id > q2.Id);

        Cleanup(conversation.Id);
    }

    [DatabaseFact]
    [DisplayName("重新生成较早回复—只带此前历史且原位替换")]
    public async Task RegenerateEarlierReply_UsesPrefixContextAndKeepsPosition()
    {
        var services = _factory.Services;
        var modelService = services.GetRequiredService<ModelService>();
        var setting = services.GetRequiredService<ChatSetting>();
        var model = FindEnabledModel(modelService);
        var conversation = CreateConversation(model);
        var q1 = AddUserMessage(conversation.Id, "ORIGINAL_Q1_8D2B", model);
        var a1 = AddAssistantMessage(conversation.Id, "ORIGINAL_A1_8D2B", model);
        var q2 = AddUserMessage(conversation.Id, "ORIGINAL_Q2_8D2B", model);
        var a2 = AddAssistantMessage(conversation.Id, "ORIGINAL_A2_8D2B", model);
        var client = new ScriptedChatClient("新回答");
        using var handlerServices = CreateHandlerServices(setting);
        var flow = new TestFlow(modelService, setting, client, handlerServices);

        var events = new List<ChatStreamEvent>();
        await foreach (var ev in flow.RegenerateStreamAsync(a1.Id, 1, CancellationToken.None))
            events.Add(ev);

        AssertNoError(events);
        var start = events.First(e => e.Type == "message_start");
        Assert.Equal(a1.Id, start.MessageId);
        var request = Assert.Single(client.Requests);
        Assert.DoesNotContain(request.Messages, m => (m.Content?.ToString() ?? "").Contains("ORIGINAL_A1_8D2B"));
        Assert.DoesNotContain(request.Messages, m => (m.Content?.ToString() ?? "").Contains("ORIGINAL_Q2_8D2B"));
        Assert.DoesNotContain(request.Messages, m => (m.Content?.ToString() ?? "").Contains("ORIGINAL_A2_8D2B"));
        var userTexts = request.Messages.Where(m => m.Role == "user").Select(m => m.Content?.ToString() ?? "").ToList();
        Assert.Contains(userTexts, t => t.Contains("ORIGINAL_Q1_8D2B"));

        var active = DbChatMessage.FindAllByConversationIdOrdered(conversation.Id);
        Assert.Equal([q1.Id, a1.Id, q2.Id, a2.Id], active.Select(e => e.Id).ToArray());
        Assert.Equal("新回答", active[1].Content);
        Assert.Equal("ORIGINAL_Q2_8D2B", active[2].Content);
        Assert.Equal("ORIGINAL_A2_8D2B", active[3].Content);

        Cleanup(conversation.Id);
    }

    [DatabaseFact]
    [DisplayName("并发重生成—同一消息仅允许一个生产者")]
    public async Task RegenerateStream_ConcurrentSameMessage_OnlyOneProducer()
    {
        var services = _factory.Services;
        var modelService = services.GetRequiredService<ModelService>();
        var setting = services.GetRequiredService<ChatSetting>();
        var model = FindEnabledModel(modelService);
        var conversation = CreateConversation(model);
        var user = AddUserMessage(conversation.Id, "并发重生成问题", model);
        var assistant = AddAssistantMessage(conversation.Id, "旧回答", model);
        var client = new GatedChatClient("并发重生成回答");
        try
        {
            using var handlerServices = CreateHandlerServices(setting);
            var flow1 = new TestFlow(modelService, setting, client, handlerServices);
            var flow2 = new TestFlow(modelService, setting, client, handlerServices);
            var firstEvents = new ConcurrentQueue<ChatStreamEvent>();
            var secondEvents = new ConcurrentQueue<ChatStreamEvent>();

            var firstTask = Task.Run(async () =>
            {
                await foreach (var ev in flow1.RegenerateStreamAsync(assistant.Id, 1, CancellationToken.None))
                    firstEvents.Enqueue(ev);
            });
            await client.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            var secondTask = Task.Run(async () =>
            {
                await foreach (var ev in flow2.RegenerateStreamAsync(assistant.Id, 1, CancellationToken.None))
                    secondEvents.Enqueue(ev);
            });

            // 第二个调用应当立即报“进行中”；旧实现则会进入同一个模型客户端并阻塞。
            for (var i = 0; i < 250 && secondEvents.IsEmpty && Volatile.Read(ref client.Calls) <= 1; i++)
                await Task.Delay(20);

            client.Release.TrySetResult(true);
            await Task.WhenAll(firstTask, secondTask).WaitAsync(TimeSpan.FromSeconds(20));

            Assert.Equal(1, client.Calls);
            var rejected = Assert.Single(secondEvents);
            Assert.Equal("error", rejected.Type);
            Assert.Equal("TURN_IN_PROGRESS", rejected.Code);
            AssertNoError(firstEvents.ToArray());
            Assert.Single(firstEvents, e => e.Type == "message_done");
            var saved = DbChatMessage.FindById(assistant.Id);
            Assert.NotNull(saved);
            Assert.Equal("并发重生成回答", saved!.Content);
            Assert.Equal(TurnStatus.Completed, saved.TurnStatus);
        }
        finally
        {
            client.Release.TrySetResult(true);
            Cleanup(conversation.Id);
        }
    }

    [DatabaseFact]
    [DisplayName("并发：普通生成进行中编辑历史消息会等待整轮结束，不删除正在写入的助手消息")]
    public async Task EditAndResend_WaitsForActiveTurn()
    {
        var services = _factory.Services;
        var modelService = services.GetRequiredService<ModelService>();
        var setting = services.GetRequiredService<ChatSetting>();
        var model = FindEnabledModel(modelService);
        var conversation = CreateConversation(model);
        var original = AddUserMessage(conversation.Id, "ORIGINAL_Q1_WAIT", model);
        var previous = AddAssistantMessage(conversation.Id, "ORIGINAL_A1_WAIT", model);
        var client = new GatedChatClient("新回答");
        try
        {
            using var handlerServices = CreateHandlerServices(setting);
            var flow = new TestFlow(modelService, setting, client, handlerServices);

            var firstTask = Task.Run(async () =>
            {
                await foreach (var _ in flow.StreamMessageAsync(conversation.Id,
                    new SendMessageRequest("第二轮", ThinkingMode.Auto, null), 1, CancellationToken.None))
                {
                }
            });
            await client.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            var activeBeforeEdit = DbChatMessage.FindAllByConversationIdOrdered(conversation.Id);
            Assert.Equal(4, activeBeforeEdit.Count);

            var editEvents = new ConcurrentQueue<ChatStreamEvent>();
            var editTask = Task.Run(async () =>
            {
                await foreach (var ev in flow.EditAndResendStreamAsync(original.Id, "编辑后的问题", 1, CancellationToken.None))
                    editEvents.Enqueue(ev);
            });
            await Task.Delay(200);

            // 仍在生成的第一轮持有会话锁：编辑不得先删消息、改原文或进入模型。
            Assert.Equal(1, Volatile.Read(ref client.Calls));
            Assert.False(editTask.IsCompleted);
            var duringEdit = DbChatMessage.FindAllByConversationIdOrdered(conversation.Id);
            Assert.Equal(4, duringEdit.Count);
            Assert.Equal("ORIGINAL_Q1_WAIT", DbChatMessage.FindById(original.Id)!.Content);
            Assert.Equal(TurnStatus.Running, DbChatMessage.FindById(activeBeforeEdit[3].Id)!.TurnStatus);

            client.Release.TrySetResult(true);
            await Task.WhenAll(firstTask, editTask).WaitAsync(TimeSpan.FromSeconds(20));

            Assert.Equal(2, Volatile.Read(ref client.Calls));
            AssertNoError(editEvents.ToArray());
            var active = DbChatMessage.FindAllByConversationIdOrdered(conversation.Id);
            Assert.Equal(2, active.Count);
            Assert.Equal(original.Id, active[0].Id);
            Assert.Equal("编辑后的问题", active[0].Content);
            Assert.Equal("新回答", active[1].Content);
            Assert.True(previous.Id > original.Id);
        }
        finally
        {
            client.Release.TrySetResult(true);
            Cleanup(conversation.Id);
        }
    }

    [DatabaseFact]
    [DisplayName("非流式重生成失败—完成处理器收口为 Failed，不留 Running 占位")]
    public async Task RegenerateMessage_ProviderFailure_PersistsFailed()
    {
        var services = _factory.Services;
        var modelService = services.GetRequiredService<ModelService>();
        var setting = services.GetRequiredService<ChatSetting>();
        var model = FindEnabledModel(modelService);
        var conversation = CreateConversation(model);
        var user = AddUserMessage(conversation.Id, "失败重生成问题", model);
        var assistant = AddAssistantMessage(conversation.Id, "旧回答", model);
        try
        {
            using var handlerServices = CreateHandlerServices(setting);
            var flow = new TestFlow(modelService, setting, new ThrowingChatClient("provider down"), handlerServices);

            var result = await flow.RegenerateMessageAsync(assistant.Id, 1, CancellationToken.None);

            Assert.Null(result);
            var saved = DbChatMessage.FindById(assistant.Id);
            Assert.NotNull(saved);
            Assert.Equal(TurnStatus.Failed, saved!.TurnStatus);
            Assert.Equal("CHAT_ERROR", saved.ErrorCode);
            Assert.Equal("error", saved.FinishReason);
        }
        finally
        {
            Cleanup(conversation.Id);
        }
    }

    [DatabaseFact]
    [DisplayName("重复发送—同编号同内容接回已完成轮次且不重复调用模型")]
    public async Task StreamMessage_SameClientRequestId_ReusesCompletedTurn()
    {
        var services = _factory.Services;
        var modelService = services.GetRequiredService<ModelService>();
        var setting = services.GetRequiredService<ChatSetting>();
        var model = FindEnabledModel(modelService);
        var conversation = CreateConversation(model);
        try
        {
            var client = new ScriptedChatClient("第一次回答");
            using var handlerServices = CreateHandlerServices(setting);
            var flow = new TestFlow(modelService, setting, client, handlerServices);
            var key = "idem-" + Guid.NewGuid().ToString("N");
            var request = new SendMessageRequest("你好", ThinkingMode.Auto, null) { ClientRequestId = key };

            var firstEvents = new List<ChatStreamEvent>();
            await foreach (var ev in flow.StreamMessageAsync(conversation.Id, request, 1, CancellationToken.None))
                firstEvents.Add(ev);
            AssertNoError(firstEvents);
            Assert.Single(client.Requests);

            var active = DbChatMessage.FindAllByConversationIdOrdered(conversation.Id);
            Assert.Equal(2, active.Count);
            Assert.Equal("第一次回答", active[1].Content);
            Assert.Equal(key, active[1].ClientRequestId);
            var assistantId = active[1].Id;

            var secondEvents = new List<ChatStreamEvent>();
            await foreach (var ev in flow.StreamMessageAsync(conversation.Id, request, 1, CancellationToken.None))
                secondEvents.Add(ev);
            AssertNoError(secondEvents);
            Assert.Single(client.Requests);
            var start = Assert.Single(secondEvents, e => e.Type == "message_start");
            Assert.Equal(assistantId, start.MessageId);
            Assert.Contains("第一次回答", String.Concat(secondEvents.Where(e => e.Type == "content_delta").Select(e => e.Content)));
            Assert.Contains(secondEvents, e => e.Type == "message_done");
            Assert.Equal(2, DbChatMessage.FindAllByConversationIdOrdered(conversation.Id).Count);
        }
        finally
        {
            Cleanup(conversation.Id);
        }
    }

    [DatabaseFact]
    [DisplayName("重复发送—同编号不同内容被拒绝且不生成新消息")]
    public async Task StreamMessage_SameClientRequestId_DifferentContent_Rejected()
    {
        var services = _factory.Services;
        var modelService = services.GetRequiredService<ModelService>();
        var setting = services.GetRequiredService<ChatSetting>();
        var model = FindEnabledModel(modelService);
        var conversation = CreateConversation(model);
        try
        {
            var client = new ScriptedChatClient("第一次回答");
            using var handlerServices = CreateHandlerServices(setting);
            var flow = new TestFlow(modelService, setting, client, handlerServices);
            var key = "idem-" + Guid.NewGuid().ToString("N");
            var firstRequest = new SendMessageRequest("你好", ThinkingMode.Auto, null) { ClientRequestId = key };
            await foreach (var ev in flow.StreamMessageAsync(conversation.Id, firstRequest, 1, CancellationToken.None)) { }
            Assert.Single(client.Requests);

            var secondRequest = new SendMessageRequest("另一个问题", ThinkingMode.Auto, null) { ClientRequestId = key };
            var events = new List<ChatStreamEvent>();
            await foreach (var ev in flow.StreamMessageAsync(conversation.Id, secondRequest, 1, CancellationToken.None))
                events.Add(ev);

            var error = Assert.Single(events, e => e.Type == "error");
            Assert.Equal("REQUEST_ID_CONFLICT", error.Code);
            Assert.Single(client.Requests);
            Assert.Equal(2, DbChatMessage.FindAllByConversationIdOrdered(conversation.Id).Count);
        }
        finally
        {
            Cleanup(conversation.Id);
        }
    }

    [DatabaseFact]
    [DisplayName("重复发送—相同编号且正文相同但关键入参不同也被拒绝")]
    public async Task StreamMessage_SameClientRequestId_DifferentOptions_Rejected()
    {
        var services = _factory.Services;
        var modelService = services.GetRequiredService<ModelService>();
        var setting = services.GetRequiredService<ChatSetting>();
        var model = FindEnabledModel(modelService);
        var conversation = CreateConversation(model);
        try
        {
            var client = new ScriptedChatClient("第一次回答");
            using var handlerServices = CreateHandlerServices(setting);
            var flow = new TestFlow(modelService, setting, client, handlerServices);
            var key = "idem-" + Guid.NewGuid().ToString("N");
            var firstRequest = new SendMessageRequest("你好", ThinkingMode.Auto, null) { ClientRequestId = key };
            await foreach (var ev in flow.StreamMessageAsync(conversation.Id, firstRequest, 1, CancellationToken.None)) { }
            Assert.Single(client.Requests);

            SendMessageRequest[] changedRequests =
            [
                new("你好", ThinkingMode.Auto, null) { ClientRequestId = key, SkillCode = "another-skill" },
                new("你好", ThinkingMode.Think, null) { ClientRequestId = key },
                new("你好", ThinkingMode.Auto, ["1"]) { ClientRequestId = key },
                new("你好", ThinkingMode.Auto, null) { ClientRequestId = key, ReasoningEffort = "high" },
                new("你好", ThinkingMode.Auto, null) { ClientRequestId = key, EnableWebSearch = true },
            ];
            foreach (var changed in changedRequests)
            {
                var events = new List<ChatStreamEvent>();
                await foreach (var ev in flow.StreamMessageAsync(conversation.Id, changed, 1, CancellationToken.None))
                    events.Add(ev);

                var error = Assert.Single(events, e => e.Type == "error");
                Assert.Equal("REQUEST_ID_CONFLICT", error.Code);
            }
            Assert.Single(client.Requests);
            Assert.Equal(2, DbChatMessage.FindAllByConversationIdOrdered(conversation.Id).Count);
        }
        finally
        {
            Cleanup(conversation.Id);
        }
    }

    [DatabaseFact]
    [DisplayName("重复发送—并发同编号只调用一次模型并共享结果")]
    public async Task StreamMessage_SameClientRequestId_Concurrent_OnlyOneTurn()
    {
        var services = _factory.Services;
        var modelService = services.GetRequiredService<ModelService>();
        var setting = services.GetRequiredService<ChatSetting>();
        var model = FindEnabledModel(modelService);
        var conversation = CreateConversation(model);
        var client = new GatedChatClient("并发回答");
        try
        {
            using var handlerServices = CreateHandlerServices(setting);
            var flow = new TestFlow(modelService, setting, client, handlerServices);
            var key = "idem-" + Guid.NewGuid().ToString("N");
            var request = new SendMessageRequest("你好", ThinkingMode.Auto, null) { ClientRequestId = key };
            var firstEvents = new List<ChatStreamEvent>();
            var secondEvents = new List<ChatStreamEvent>();

            var firstTask = Task.Run(async () =>
            {
                await foreach (var ev in flow.StreamMessageAsync(conversation.Id, request, 1, CancellationToken.None))
                    firstEvents.Add(ev);
            });
            await client.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));

            var secondTask = Task.Run(async () =>
            {
                await foreach (var ev in flow.StreamMessageAsync(conversation.Id, request, 1, CancellationToken.None))
                    secondEvents.Add(ev);
            });
            await Task.Delay(150);
            client.Release.TrySetResult(true);
            await Task.WhenAll(firstTask, secondTask).WaitAsync(TimeSpan.FromSeconds(20));

            AssertNoError(firstEvents);
            AssertNoError(secondEvents);
            Assert.Equal(1, client.Calls);
            Assert.Contains("并发回答", String.Concat(secondEvents.Where(e => e.Type == "content_delta").Select(e => e.Content)));
            Assert.Contains(secondEvents, e => e.Type == "message_done");
            Assert.Equal(2, DbChatMessage.FindAllByConversationIdOrdered(conversation.Id).Count);
        }
        finally
        {
            client.Release.TrySetResult(true);
            Cleanup(conversation.Id);
        }
    }

    [DatabaseFact]
    [DisplayName("发送去重—认领表记录会话、请求编号与两条消息编号")]
    public async Task StreamMessage_ClientRequestId_CreatesClaimLinkingMessages()
    {
        var services = _factory.Services;
        var modelService = services.GetRequiredService<ModelService>();
        var setting = services.GetRequiredService<ChatSetting>();
        var model = FindEnabledModel(modelService);
        var conversation = CreateConversation(model);
        var key = "claim-" + Guid.NewGuid().ToString("N");
        try
        {
            using var handlerServices = CreateHandlerServices(setting);
            var flow = new TestFlow(modelService, setting, new ScriptedChatClient("认领后的回答"), handlerServices);
            var request = new SendMessageRequest("你好", ThinkingMode.Auto, null) { ClientRequestId = key };

            var events = new List<ChatStreamEvent>();
            await foreach (var ev in flow.StreamMessageAsync(conversation.Id, request, 1, CancellationToken.None))
                events.Add(ev);

            AssertNoError(events);
            var active = DbChatMessage.FindAllByConversationIdOrdered(conversation.Id);
            Assert.Equal(2, active.Count);
            var claim = MemoryCache.Instance.Get<TurnRequestClaim>(MessageFlow.GetRequestClaimKey(conversation.Id, key));
            Assert.NotNull(claim);
            Assert.Equal(active[0].Id, claim!.UserMessageId);
            Assert.Equal(active[1].Id, claim.AssistantMessageId);
            Assert.Equal(MessageFlow.ComputeRequestHash(request), claim.RequestHash);
        }
        finally
        {
            Cleanup(conversation.Id, key);
        }
    }

    [DatabaseFact]
    [DisplayName("多实例发送—已有未完成认领时同编号请求被拒绝且不生成消息")]
    public async Task StreamMessage_ExistingUnfinishedClaim_RejectedWithoutMessages()
    {
        var services = _factory.Services;
        var modelService = services.GetRequiredService<ModelService>();
        var setting = services.GetRequiredService<ChatSetting>();
        var model = FindEnabledModel(modelService);
        var conversation = CreateConversation(model);
        var key = "claim-" + Guid.NewGuid().ToString("N");
        try
        {
            var cacheKey = MessageFlow.GetRequestClaimKey(conversation.Id, key);
            var claim = new TurnRequestClaim
            {
                RequestHash = MessageFlow.ComputeRequestHash(new SendMessageRequest("你好", ThinkingMode.Auto, null) { ClientRequestId = key }),
            };
            Assert.True(MemoryCache.Instance.Add(cacheKey, claim, 3600));

            using var handlerServices = CreateHandlerServices(setting);
            var client = new ScriptedChatClient("不应回答");
            var flow = new TestFlow(modelService, setting, client, handlerServices);
            var request = new SendMessageRequest("你好", ThinkingMode.Auto, null) { ClientRequestId = key };

            var events = new List<ChatStreamEvent>();
            await foreach (var ev in flow.StreamMessageAsync(conversation.Id, request, 1, CancellationToken.None))
                events.Add(ev);

            var error = Assert.Single(events);
            Assert.Equal("error", error.Type);
            Assert.Equal("TURN_NOT_ATTACHABLE", error.Code);
            Assert.Empty(client.Requests);
            Assert.Empty(DbChatMessage.FindAllByConversationIdOrdered(conversation.Id));

            Assert.False(MemoryCache.Instance.Add(cacheKey, new TurnRequestClaim { RequestHash = claim.RequestHash }, 3600));
        }
        finally
        {
            Cleanup(conversation.Id, key);
        }
    }

    [DatabaseFact]
    [DisplayName("发送去重—已有认领指向已完成消息时直接接回而不调用模型")]
    public async Task StreamMessage_ClaimWithCompletedAssistant_ReplaysWithoutModel()
    {
        var services = _factory.Services;
        var modelService = services.GetRequiredService<ModelService>();
        var setting = services.GetRequiredService<ChatSetting>();
        var model = FindEnabledModel(modelService);
        var conversation = CreateConversation(model);
        var key = "claim-" + Guid.NewGuid().ToString("N");
        try
        {
            var assistant = MessageStore.CreateAssistant(conversation.Id, ThinkingMode.Auto, model.Code);
            assistant.Content = "认领接回的回答";
            assistant.TurnStatus = TurnStatus.Completed;
            assistant.Update();
            var request = new SendMessageRequest("你好", ThinkingMode.Auto, null) { ClientRequestId = key };
            MemoryCache.Instance.Set(MessageFlow.GetRequestClaimKey(conversation.Id, key), new TurnRequestClaim
            {
                RequestHash = MessageFlow.ComputeRequestHash(request),
                AssistantMessageId = assistant.Id,
            }, 3600);

            using var handlerServices = CreateHandlerServices(setting);
            var client = new ScriptedChatClient("不应回答");
            var flow = new TestFlow(modelService, setting, client, handlerServices);

            var events = new List<ChatStreamEvent>();
            await foreach (var ev in flow.StreamMessageAsync(conversation.Id, request, 1, CancellationToken.None))
                events.Add(ev);

            AssertNoError(events);
            Assert.Contains("认领接回的回答", String.Concat(events.Where(e => e.Type == "content_delta").Select(e => e.Content)));
            Assert.Contains(events, e => e.Type == "message_done");
            Assert.Empty(client.Requests);
        }
        finally
        {
            Cleanup(conversation.Id, key);
        }
    }

    [DatabaseFact]
    [DisplayName("用量迁移—消息流完成后由 ITurnCompletedHandler 写入一次用量")]
    public async Task StreamMessage_RecordsUsageThroughCompletedHandler()
    {
        var services = _factory.Services;
        var modelService = services.GetRequiredService<ModelService>();
        var setting = services.GetRequiredService<ChatSetting>();
        var model = FindEnabledModel(modelService);
        var conversation = CreateConversation(model);
        try
        {
            var usageService = new CountingUsageService(setting);
            var persist = new PersistMessageHandler(setting);
            using var handlerServices = new ServiceCollection()
                .AddSingleton<ITurnContributor>(persist)
                .AddSingleton<ITurnCompletedHandler>(persist)
                .AddSingleton<ITurnCompletedHandler>(new UsageRecordHandler(usageService))
                .BuildServiceProvider();
            var client = new ScriptedChatClient("用量测试回答");
            var flow = new TestFlow(modelService, setting, client, handlerServices);
            var request = new SendMessageRequest("你好", ThinkingMode.Auto, null) { ClientRequestId = "usage-" + Guid.NewGuid().ToString("N") };

            var events = new List<ChatStreamEvent>();
            await foreach (var ev in flow.StreamMessageAsync(conversation.Id, request, 1, CancellationToken.None))
                events.Add(ev);

            AssertNoError(events);
            Assert.Equal(1, usageService.Count);
            Assert.Equal("Chat", usageService.LastSource);
        }
        finally
        {
            Cleanup(conversation.Id);
        }
    }

    private static ModelConfig FindEnabledModel(ModelService modelService)
    {
        var model = ModelConfig.FindAll().FirstOrDefault(e => e.Enable && modelService.ResolveModel(e.Id) != null);
        Assert.NotNull(model);
        return model!;
    }

    private static Conversation CreateConversation(ModelConfig model)
    {
        var conversation = new Conversation
        {
            UserId = 1,
            UserName = "tester",
            Title = "消息流集成测试",
            ModelId = model.Id,
            ModelName = model.Name,
            Source = "Web",
            LastMessageTime = DateTime.Now,
            Enable = true,
        };
        conversation.Insert();
        Assert.True(conversation.Id > 0);
        return conversation;
    }

    private static DbChatMessage AddUserMessage(Int64 conversationId, String content, ModelConfig model)
    {
        var message = MessageStore.CreateUser(conversationId, content, ThinkingMode.Auto, model.Code);
        Assert.True(message.Id > 0);
        return message;
    }

    private static DbChatMessage AddAssistantMessage(Int64 conversationId, String content, ModelConfig model)
    {
        var message = MessageStore.CreateAssistant(conversationId, ThinkingMode.Auto, model.Code);
        message.Content = content;
        message.Update();
        Assert.True(message.Id > 0);
        return message;
    }

    private static ServiceProvider CreateHandlerServices(ChatSetting setting)
    {
        var services = new ServiceCollection();
        var persist = new PersistMessageHandler(setting);
        services.AddSingleton<ITurnContributor>(persist);
        services.AddSingleton<ITurnCompletedHandler>(persist);
        services.AddSingleton<ITurnHost>(new InMemoryTurnHost());
        return services.BuildServiceProvider();
    }

    private static void Cleanup(Int64 conversationId, params String[] cacheKeys)
    {
        foreach (var key in cacheKeys)
            MemoryCache.Instance.Remove(MessageFlow.GetRequestClaimKey(conversationId, key));
        foreach (var message in DbChatMessage.FindAllByConversationIdOrdered(conversationId))
            message.Delete();
        Conversation.FindById(conversationId)?.Delete();
    }

    private static void AssertNoError(IReadOnlyList<ChatStreamEvent> events)
    {
        var error = events.FirstOrDefault(e => e.Type == "error");
        Assert.True(error == null, $"Unexpected error event: {error?.Code} {error?.Message}");
    }

    private sealed class TestFlow(ModelService modelService, ChatSetting setting, IChatClient client, IServiceProvider handlerServices)
        : MessageFlow(modelService, null, setting, null, Logger.Null, handlerServices)
    {
        protected override IChatClient? CreateClient(ModelConfig model) => client;
    }

    private sealed class ScriptedChatClient(String reply) : IChatClient
    {
        public List<IChatRequest> Requests { get; } = [];

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            var response = new ChatResponse { Object = "chat.completion" };
            response.Add(reply, null, FinishReason.Stop);
            return Task.FromResult<IChatResponse>(response);
        }

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            var chunk = new ChatResponse { Object = "chat.completion.chunk" };
            chunk.AddDelta(reply, null, FinishReason.Stop);
            chunk.Usage = new UsageDetails { InputTokens = 1, OutputTokens = 1, TotalTokens = 2 };
            yield return chunk;
            await Task.CompletedTask;
        }

        public void Dispose() { }
    }

    private sealed class GatedChatClient(String reply) : IChatClient
    {
        public Int32 Calls;
        public TaskCompletionSource<Boolean> Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<Boolean> Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref Calls);
            Entered.TrySetResult(true);
            await Release.Task.WaitAsync(cancellationToken);

            var chunk = new ChatResponse { Object = "chat.completion.chunk" };
            chunk.AddDelta(reply, null, FinishReason.Stop);
            chunk.Usage = new UsageDetails { InputTokens = 1, OutputTokens = 1, TotalTokens = 2 };
            yield return chunk;
        }

        public void Dispose() { }
    }

    private sealed class ThrowingChatClient(String message) : IChatClient
    {
        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException(message);

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            if (cancellationToken.IsCancellationRequested) yield break;
            throw new InvalidOperationException(message);
        }

        public void Dispose() { }
    }

    private sealed class CountingUsageService(ChatSetting setting) : UsageService(setting, Logger.Null)
    {
        public Int32 Count { get; private set; }
        public String? LastSource { get; private set; }

        public override UsageRecord? Record(IConversation conversation, IChatMessage? message, IAppKey? appKey, IModelConfig? model, UsageDetails usage, String source)
        {
            Count++;
            LastSource = source;
            return null;
        }
    }
}
