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
using NewLife.AI.Handlers;
using NewLife.AI.Models;
using NewLife.AI.Services;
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
        services.AddSingleton<IChatHandler>(new PersistMessageHandler(setting));
        return services.BuildServiceProvider();
    }

    private static void Cleanup(Int64 conversationId)
    {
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
}
