using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using NewLife.AI.Clients;
using NewLife.AI.Models;
using NewLife.AI.Turns;
using NewLife.ChatAI;
using NewLife.ChatAI.Entity;
using NewLife.ChatAI.Handlers;
using NewLife.ChatAI.Services;
using NewLife.Log;
using Xunit;
using XUnitTest.Gateway;
using XUnitTest.Helpers;

namespace XUnitTest.Services;

/// <summary>前台轮次与 HTTP 连接解耦、断线后跨请求续看与显式停止的集成测试。</summary>
public class ForegroundTurnResumeTests : IClassFixture<ChatAIWebAppFactory>
{
    private readonly ChatAIWebAppFactory _factory;

    public ForegroundTurnResumeTests(ChatAIWebAppFactory factory) => _factory = factory;

    [DatabaseFact]
    [DisplayName("前台断线—连接取消不终止生成，运行记录可整段回放与从序号续读")]
    public async Task StreamMessage_SubscriptionCancelled_GenerationContinuesAndCanAttach()
    {
        var services = _factory.Services;
        var modelService = services.GetRequiredService<ModelService>();
        var setting = services.GetRequiredService<ChatSetting>();
        var previousBackground = setting.BackgroundGeneration;
        var model = FindEnabledModel(modelService);
        var conversation = CreateConversation(model);
        var client = new GatedChatClient("断开后的回答");

        try
        {
            setting.BackgroundGeneration = false;
            var persist = new PersistMessageHandler(setting);
            using var handlerServices = new ServiceCollection()
                .AddSingleton<ITurnContributor>(persist)
                .AddSingleton<ITurnCompletedHandler>(persist)
                .BuildServiceProvider();
            var flow = new TestFlow(modelService, setting, client, handlerServices);
            var request = new SendMessageRequest("你好", ThinkingMode.Auto, null) { ClientRequestId = "resume-" + Guid.NewGuid().ToString("N") };

            using var subscription = new CancellationTokenSource();
            var received = new List<ChatStreamEvent>();
            var consumeTask = Task.Run(async () =>
            {
                await foreach (var ev in flow.StreamMessageAsync(conversation.Id, request, 1, subscription.Token))
                {
                    lock (received) received.Add(ev);
                }
            });

            await client.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await WaitUntilAsync(() =>
            {
                lock (received) return received.Any(e => e.Type == "message_start");
            });
            var assistantId = DbChatMessage.FindAllByConversationIdOrdered(conversation.Id).Last(e => e.Role == "assistant").Id;

            // 模拟浏览器断线：只取消订阅，不调用停止接口
            subscription.Cancel();
            await consumeTask.WaitAsync(TimeSpan.FromSeconds(5));
            client.Release.TrySetResult(true);

            var run = await WaitForTerminalRunAsync(flow, assistantId);
            Assert.NotNull(run);
            Assert.Equal(TurnStatus.Completed, run!.Status);

            var all = new List<ChatStreamEvent>();
            await foreach (var ev in flow.AttachTurnAsync(assistantId))
                all.Add(ev);
            Assert.Contains(all, e => e.Type == "content_delta" && e.Content == "断开后的回答");
            var done = Assert.Single(all, e => e.Type == "message_done");
            Assert.NotNull(done.Usage);
            Assert.Equal(2, done.Usage!.TotalTokens);
            Assert.Equal(Enumerable.Range(0, all.Count).ToArray(), all.Select(e => e.Seq!.Value).ToArray());
            Assert.Equal("message_done", all[^1].Type);

            var tail = new List<ChatStreamEvent>();
            await foreach (var ev in flow.AttachTurnAsync(assistantId, 1))
                tail.Add(ev);
            Assert.Equal(all.Skip(1).Select(e => e.Seq).ToArray(), tail.Select(e => e.Seq).ToArray());

            var saved = DbChatMessage.FindById(assistantId);
            Assert.NotNull(saved);
            Assert.Equal("断开后的回答", saved!.Content);
            Assert.Equal(TurnStatus.Completed, saved.TurnStatus);
        }
        finally
        {
            setting.BackgroundGeneration = previousBackground;
            Cleanup(conversation.Id);
        }
    }

    [DatabaseFact]
    [DisplayName("前台停止—取消正在等待的模型调用且不补发成功终态")]
    public async Task StopGenerate_Foreground_CancelsWithoutDone()
    {
        var services = _factory.Services;
        var modelService = services.GetRequiredService<ModelService>();
        var setting = services.GetRequiredService<ChatSetting>();
        var previousBackground = setting.BackgroundGeneration;
        var model = FindEnabledModel(modelService);
        var conversation = CreateConversation(model);
        var client = new GatedChatClient("不会输出的回答");

        try
        {
            setting.BackgroundGeneration = false;
            var persist = new PersistMessageHandler(setting);
            using var handlerServices = new ServiceCollection()
                .AddSingleton<ITurnContributor>(persist)
                .AddSingleton<ITurnCompletedHandler>(persist)
                .BuildServiceProvider();
            var flow = new TestFlow(modelService, setting, client, handlerServices);
            var request = new SendMessageRequest("你好", ThinkingMode.Auto, null) { ClientRequestId = "stop-" + Guid.NewGuid().ToString("N") };

            var consumeTask = Task.Run(async () =>
            {
                await foreach (var _ in flow.StreamMessageAsync(conversation.Id, request, 1, CancellationToken.None)) { }
            });

            await client.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            var assistantId = DbChatMessage.FindAllByConversationIdOrdered(conversation.Id).Last(e => e.Role == "assistant").Id;
            await flow.StopGenerateAsync(assistantId, CancellationToken.None);

            var run = await WaitForTerminalRunAsync(flow, assistantId);
            Assert.NotNull(run);
            Assert.Equal(TurnStatus.Cancelled, run!.Status);
            await consumeTask.WaitAsync(TimeSpan.FromSeconds(5));

            var events = new List<ChatStreamEvent>();
            await foreach (var ev in flow.AttachTurnAsync(assistantId))
                events.Add(ev);
            Assert.DoesNotContain(events, e => e.Type == "message_done");
        }
        finally
        {
            setting.BackgroundGeneration = previousBackground;
            Cleanup(conversation.Id);
        }
    }

    private static async Task<TurnRun?> WaitForTerminalRunAsync(MessageFlow flow, Int64 messageId)
    {
        TurnRun? run = null;
        for (var i = 0; i < 300; i++)
        {
            run = flow.GetTurnRun(messageId);
            if (run is { IsTerminal: true }) return run;
            await Task.Delay(20);
        }
        return run;
    }

    private static async Task WaitUntilAsync(Func<Boolean> condition)
    {
        for (var i = 0; i < 300; i++)
        {
            if (condition()) return;
            await Task.Delay(10);
        }
        Assert.True(condition(), "condition was not met in time");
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
            Title = "前台续看集成测试",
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

    private static void Cleanup(Int64 conversationId)
    {
        foreach (var message in DbChatMessage.FindAllByConversationIdOrdered(conversationId))
            message.Delete();
        Conversation.FindById(conversationId)?.Delete();
    }

    private sealed class TestFlow(ModelService modelService, ChatSetting setting, IChatClient client, IServiceProvider handlerServices)
        : MessageFlow(modelService, null, setting, null, Logger.Null, handlerServices)
    {
        protected override IChatClient? CreateClient(ModelConfig model) => client;
    }

    private sealed class GatedChatClient(String reply) : IChatClient
    {
        public TaskCompletionSource<Boolean> Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<Boolean> Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            Entered.TrySetResult(true);
            await Release.Task.WaitAsync(cancellationToken);

            var chunk = new ChatResponse { Object = "chat.completion.chunk" };
            chunk.AddDelta(reply, null, FinishReason.Stop);
            chunk.Usage = new UsageDetails { InputTokens = 1, OutputTokens = 1, TotalTokens = 2 };
            yield return chunk;
        }

        public void Dispose() { }
    }
}
