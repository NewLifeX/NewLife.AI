#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Handlers;
using NewLife.AI.Models;
using NewLife.AI.Turns;
using NewLife.ChatAI;
using NewLife.ChatAI.Entity;
using NewLife.ChatAI.Handlers;
using NewLife.ChatAI.Services;
using Xunit;
using XUnitTest.Gateway;
using XUnitTest.Helpers;

namespace XUnitTest.Handlers;

/// <summary>推荐问题缓存共享测试：推荐问题缓存按问题内容跨用户复用，但不跨非推荐问题。</summary>
public class SuggestedCacheOwnershipTests : IClassFixture<ChatAIWebAppFactory>
{
    private readonly ChatAIWebAppFactory _factory;

    public SuggestedCacheOwnershipTests(ChatAIWebAppFactory factory) => _factory = factory;

    [DatabaseFact]
    [DisplayName("推荐问题缓存—其他用户命中同题时共享推荐答案")]
    public async Task DifferentUser_ReusesRecommendedCache()
    {
        var question = "SHARED_QUESTION_" + Guid.NewGuid().ToString("N");
        var conversation = CreateConversation(1);
        var source = MessageStore.CreateAssistant(conversation.Id, ThinkingMode.Auto);
        source.Content = "SHARED_RECOMMENDED_ANSWER";
        source.Update();
        var cached = CreateCache(question, conversation.Id, source.Id);
        try
        {
            var context = new MessageFlowContext
            {
                Kind = FlowKind.Stream,
                UserId = 2,
                UserMessage = new DbChatMessage { Content = question },
            };

            var result = await new SuggestedCacheHandler(ChatSetting.Current).TryAnswerAsync(new AnswerSourceContext
            {
                Kind = context.Kind,
                Input = question,
                Context = context,
            }, CancellationToken.None);

            Assert.NotNull(result);
            Assert.Equal("SHARED_RECOMMENDED_ANSWER", result!.Content);
            var hit = Assert.IsType<SuggestedQuestion>(context["SuggestedHit"]);
            Assert.Equal(cached.Id, hit.Id);
        }
        finally
        {
            Cleanup(cached, conversation.Id);
        }
    }

    [DatabaseFact]
    [DisplayName("推荐问题缓存—非推荐问题不命中缓存")]
    public async Task DifferentQuestion_DoesNotReuseCache()
    {
        var question = "SHARED_QUESTION_" + Guid.NewGuid().ToString("N");
        var conversation = CreateConversation(1);
        var source = MessageStore.CreateAssistant(conversation.Id, ThinkingMode.Auto);
        source.Content = "SHARED_RECOMMENDED_ANSWER";
        source.Update();
        var cached = CreateCache(question, conversation.Id, source.Id);
        try
        {
            var context = new MessageFlowContext
            {
                Kind = FlowKind.Stream,
                UserId = 2,
                UserMessage = new DbChatMessage { Content = question + "_OTHER" },
            };

            var result = await new SuggestedCacheHandler(ChatSetting.Current).TryAnswerAsync(new AnswerSourceContext
            {
                Kind = context.Kind,
                Input = question + "_OTHER",
                Context = context,
            }, CancellationToken.None);

            Assert.Null(result);
            Assert.Null(context["SuggestedHit"]);
        }
        finally
        {
            Cleanup(cached, conversation.Id);
        }
    }

    [DatabaseFact]
    [DisplayName("推荐问题缓存—同一用户仍可命中自己的缓存")]
    public async Task SameUser_StillHitsCache()
    {
        var question = "OWNER_QUESTION_" + Guid.NewGuid().ToString("N");
        var conversation = CreateConversation(1);
        var source = MessageStore.CreateAssistant(conversation.Id, ThinkingMode.Auto);
        source.Content = "OWNER_PRIVATE_ANSWER";
        source.Update();
        var cached = CreateCache(question, conversation.Id, source.Id);
        try
        {
            var context = new MessageFlowContext
            {
                Kind = FlowKind.Stream,
                UserId = 1,
                UserMessage = new DbChatMessage { Content = question },
            };

            var result = await new SuggestedCacheHandler(ChatSetting.Current).TryAnswerAsync(new AnswerSourceContext
            {
                Kind = context.Kind,
                Input = question,
                Context = context,
            }, CancellationToken.None);

            Assert.NotNull(result);
            Assert.Equal("OWNER_PRIVATE_ANSWER", result!.Content);
            var hit = Assert.IsType<SuggestedQuestion>(context["SuggestedHit"]);
            Assert.Equal(cached.Id, hit.Id);
            await Task.Delay(100);
        }
        finally
        {
            Cleanup(cached, conversation.Id);
        }
    }

    [DatabaseFact]
    [DisplayName("推荐问题缓存—修改问题文案后清空旧缓存绑定")]
    public async Task EditingQuestion_ClearsCachedBinding()
    {
        var question = "EDIT_QUESTION_" + Guid.NewGuid().ToString("N");
        var conversation = CreateConversation(1);
        var source = MessageStore.CreateAssistant(conversation.Id, ThinkingMode.Auto);
        source.Content = "OLD_QUESTION_ANSWER";
        source.Update();
        var cached = CreateCache(question, conversation.Id, source.Id);
        try
        {
            cached.Question = question + "_NEW";
            cached.Update();
            SuggestedQuestion.Meta.Cache.Clear("SuggestedCacheOwnershipTests", true);

            var reloaded = SuggestedQuestion.FindById(cached.Id);
            Assert.NotNull(reloaded);
            Assert.Equal(0, reloaded!.MessageId);
            Assert.Equal(0, reloaded.ConversationId);
            await Task.CompletedTask;
        }
        finally
        {
            Cleanup(cached, conversation.Id);
        }
    }

    private Conversation CreateConversation(Int32 userId)
    {
        _ = _factory.Services;
        var conversation = new Conversation
        {
            UserId = userId,
            UserName = "tester" + userId,
            Title = "推荐缓存归属测试",
            Source = "Web",
            LastMessageTime = DateTime.Now,
            Enable = true,
        };
        conversation.Insert();
        Assert.True(conversation.Id > 0);
        return conversation;
    }

    private static SuggestedQuestion CreateCache(String question, Int64 conversationId, Int64 messageId)
    {
        var cached = new SuggestedQuestion
        {
            Question = question,
            Title = "测试缓存",
            ConversationId = conversationId,
            MessageId = messageId,
            Enable = true,
            CacheDuration = 0,
        };
        cached.Insert();
        Assert.True(cached.Id > 0);
        SuggestedQuestion.Meta.Cache.Clear("SuggestedCacheOwnershipTests", true);
        return cached;
    }

    private static void Cleanup(SuggestedQuestion cached, Int64 conversationId)
    {
        cached.Delete();
        SuggestedQuestion.Meta.Cache.Clear("SuggestedCacheOwnershipTests", true);
        foreach (var message in DbChatMessage.FindAllByConversationIdOrdered(conversationId))
            message.Delete();
        Conversation.FindById(conversationId)?.Delete();
    }
}
