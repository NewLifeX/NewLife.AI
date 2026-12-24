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
using NewLife.AI.Services;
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
    [DisplayName("前台断线—会话互斥仍由生产任务持有，同会话第二条消息不得在首轮结束前进入模型")]
    public async Task StreamMessage_SubscriptionCancelled_SecondSendWaitsForProducer()
    {
        var services = _factory.Services;
        var modelService = services.GetRequiredService<ModelService>();
        var setting = services.GetRequiredService<ChatSetting>();
        var previousBackground = setting.BackgroundGeneration;
        var model = FindEnabledModel(modelService);
        var conversation = CreateConversation(model);
        var client = new GatedChatClient("互斥测试回答");

        try
        {
            setting.BackgroundGeneration = false;
            var persist = new PersistMessageHandler(setting);
            using var handlerServices = new ServiceCollection()
                .AddSingleton<ITurnContributor>(persist)
                .AddSingleton<ITurnCompletedHandler>(persist)
                .BuildServiceProvider();
            var flow = new TestFlow(modelService, setting, client, handlerServices);
            var first = new SendMessageRequest("第一轮", ThinkingMode.Auto, null) { ClientRequestId = "serial-first-" + Guid.NewGuid().ToString("N") };
            var second = new SendMessageRequest("第二轮", ThinkingMode.Auto, null) { ClientRequestId = "serial-second-" + Guid.NewGuid().ToString("N") };

            using var subscription = new CancellationTokenSource();
            var consumeTask = Task.Run(async () =>
            {
                await foreach (var _ in flow.StreamMessageAsync(conversation.Id, first, 1, subscription.Token)) { }
            });

            await client.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(1, client.Calls);
            subscription.Cancel();
            await consumeTask.WaitAsync(TimeSpan.FromSeconds(5));
            var beforeSecond = DbChatMessage.FindAllByConversationIdOrdered(conversation.Id).Count;

            // 第一条连接已断开，但独立生产任务仍在等待模型。第二条消息必须等待同一会话锁，
            // 不能在首轮结束前插入消息或并行进入模型。
            var secondTask = Task.Run(async () =>
            {
                await foreach (var _ in flow.StreamMessageAsync(conversation.Id, second, 1, CancellationToken.None)) { }
            });
            await Task.Delay(200);
            Assert.Equal(1, client.Calls);
            Assert.Equal(beforeSecond, DbChatMessage.FindAllByConversationIdOrdered(conversation.Id).Count);
            Assert.False(secondTask.IsCompleted);

            client.Release.TrySetResult(true);
            await secondTask.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.Equal(2, client.Calls);

            var messages = DbChatMessage.FindAllByConversationIdOrdered(conversation.Id);
            Assert.Equal(2, messages.Count(e => e.Role == "assistant" && e.TurnStatus == TurnStatus.Completed));
        }
        finally
        {
            setting.BackgroundGeneration = previousBackground;
            client.Release.TrySetResult(true);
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

    [DatabaseFact]
    [DisplayName("前台在门禁等待时停止—完成处理器仍收口，消息不能停留在进行中")]
    public async Task StopGenerate_DuringGate_PersistsCancelled()
    {
        var services = _factory.Services;
        var modelService = services.GetRequiredService<ModelService>();
        var setting = services.GetRequiredService<ChatSetting>();
        var previousBackground = setting.BackgroundGeneration;
        var model = FindEnabledModel(modelService);
        var conversation = CreateConversation(model);
        var gate = new BlockingGate();
        var client = new GatedChatClient("不应调用模型");
        var completion = new RecordingCompletedHandler();

        try
        {
            setting.BackgroundGeneration = false;
            var persist = new PersistMessageHandler(setting);
            using var handlerServices = new ServiceCollection()
                .AddSingleton<ITurnGate>(gate)
                .AddSingleton<ITurnContributor>(persist)
                .AddSingleton<ITurnCompletedHandler>(persist)
                .AddSingleton<ITurnCompletedHandler>(completion)
                .BuildServiceProvider();
            var flow = new TestFlow(modelService, setting, client, handlerServices);
            var request = new SendMessageRequest("门禁等待中停止", ThinkingMode.Auto, null) { ClientRequestId = "gate-stop-" + Guid.NewGuid().ToString("N") };

            var consumeTask = Task.Run(async () =>
            {
                await foreach (var _ in flow.StreamMessageAsync(conversation.Id, request, 1, CancellationToken.None)) { }
            });
            await gate.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            var assistantId = DbChatMessage.FindAllByConversationIdOrdered(conversation.Id).Last(e => e.Role == "assistant").Id;
            Assert.Equal(TurnStatus.Running, DbChatMessage.FindById(assistantId)!.TurnStatus);

            await flow.StopGenerateAsync(assistantId, CancellationToken.None);
            await consumeTask.WaitAsync(TimeSpan.FromSeconds(10));
            var run = await WaitForTerminalRunAsync(flow, assistantId);
            Assert.NotNull(run);
            Assert.Equal(TurnStatus.Cancelled, run!.Status);
            Assert.Equal(0, client.Calls);
            // 显式停止会先把 TurnRun 迁到取消终态，再等待生产任务结束；完成处理器与落库允许稍晚，
            // 但必须在有限时间内收口，不能一直停留在 Running。
            await WaitUntilAsync(() => completion.Calls == 1 && completion.LastStatus == TurnStatus.Cancelled);
            await WaitUntilAsync(() => DbChatMessage.FindById(assistantId)?.TurnStatus == TurnStatus.Cancelled);
            Assert.Equal("CANCELLED", DbChatMessage.FindById(assistantId)!.ErrorCode);
        }
        finally
        {
            setting.BackgroundGeneration = previousBackground;
            Cleanup(conversation.Id);
        }
    }

    [DatabaseFact]
    [DisplayName("后台成功—TurnRun 含唯一 message_done 与用量，元数据含 TurnProfile")]
    public async Task StreamMessage_BackgroundSuccess_RunContainsDoneAndUsage()
    {
        var services = _factory.Services;
        var modelService = services.GetRequiredService<ModelService>();
        var setting = services.GetRequiredService<ChatSetting>();
        var background = services.GetRequiredService<BackgroundGenerationService>();
        var previousBackground = setting.BackgroundGeneration;
        var model = FindEnabledModel(modelService);
        var conversation = CreateConversation(model);
        var client = new GatedChatClient("后台完成回答");

        try
        {
            setting.BackgroundGeneration = true;
            var persist = new PersistMessageHandler(setting);
            using var handlerServices = new ServiceCollection()
                .AddSingleton<ITurnContributor>(persist)
                .AddSingleton<ITurnCompletedHandler>(persist)
                .AddSingleton<ITurnHost>(new CompositeTurnHost(new InMemoryTurnHost(), background))
                .BuildServiceProvider();
            var flow = new TestFlow(modelService, setting, client, handlerServices, background);
            var request = new SendMessageRequest("你好", ThinkingMode.Auto, null) { ClientRequestId = "bg-ok-" + Guid.NewGuid().ToString("N") };

            var events = new List<ChatStreamEvent>();
            var consumeTask = Task.Run(async () =>
            {
                await foreach (var ev in flow.StreamMessageAsync(conversation.Id, request, 1, CancellationToken.None))
                {
                    lock (events) events.Add(ev);
                }
            });

            await client.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            var assistantId = DbChatMessage.FindAllByConversationIdOrdered(conversation.Id).Last(e => e.Role == "assistant").Id;
            client.Release.TrySetResult(true);
            await consumeTask.WaitAsync(TimeSpan.FromSeconds(20));

            var done = Assert.Single(events, e => e.Type == "message_done");
            Assert.Equal(2, done.Usage?.TotalTokens);
            var run = await WaitForTerminalRunAsync(flow, assistantId);
            Assert.NotNull(run);
            Assert.Equal(TurnStatus.Completed, run!.Status);
            Assert.Equal(2, run.Usage?.TotalTokens);

            var runEvents = new List<ChatStreamEvent>();
            await foreach (var ev in flow.AttachTurnAsync(assistantId))
                runEvents.Add(ev);
            var runDone = Assert.Single(runEvents, e => e.Type == "message_done");
            Assert.Equal(runEvents.Count - 1, runDone.Seq);
            Assert.Equal(2, runDone.Usage?.TotalTokens);

            var task = background.GetTask(assistantId);
            Assert.NotNull(task);
            Assert.Equal(2, task!.Usage?.TotalTokens);
            Assert.Equal(2, task.Run.Usage?.TotalTokens);

            await WaitUntilAsync(() =>
            {
                var saved = DbChatMessage.FindById(assistantId);
                var user = DbChatMessage.FindAllByConversationIdOrdered(conversation.Id).FirstOrDefault(e => e.Role == "user");
                return saved?.TurnStatus == TurnStatus.Completed && user?.ContextMeta?.Contains("TestFlow", StringComparison.Ordinal) == true;
            });
            var stored = DbChatMessage.FindById(assistantId);
            Assert.NotNull(stored);
            Assert.Equal("后台完成回答", stored!.Content);
            var storedUser = DbChatMessage.FindAllByConversationIdOrdered(conversation.Id).First(e => e.Role == "user");
            Assert.Contains("TestFlow", storedUser.ContextMeta);
        }
        finally
        {
            setting.BackgroundGeneration = previousBackground;
            client.Release.TrySetResult(true);
            Cleanup(conversation.Id);
        }
    }

    [DatabaseFact]
    [DisplayName("后台断线—后台生成收尾前同会话第二条消息必须等待，生产任务结束后正常释放锁")]
    public async Task StreamMessage_BackgroundSubscriptionCancelled_SecondSendWaitsForProducer()
    {
        var services = _factory.Services;
        var modelService = services.GetRequiredService<ModelService>();
        var setting = services.GetRequiredService<ChatSetting>();
        var background = services.GetRequiredService<BackgroundGenerationService>();
        var previousBackground = setting.BackgroundGeneration;
        var model = FindEnabledModel(modelService);
        var conversation = CreateConversation(model);
        var client = new GatedChatClient("后台互斥回答");

        try
        {
            setting.BackgroundGeneration = true;
            var persist = new PersistMessageHandler(setting);
            using var handlerServices = new ServiceCollection()
                .AddSingleton<ITurnContributor>(persist)
                .AddSingleton<ITurnCompletedHandler>(persist)
                .AddSingleton<ITurnHost>(new CompositeTurnHost(new InMemoryTurnHost(), background))
                .BuildServiceProvider();
            var flow = new TestFlow(modelService, setting, client, handlerServices, background);
            var first = new SendMessageRequest("后台第一轮", ThinkingMode.Auto, null) { ClientRequestId = "bg-serial-first-" + Guid.NewGuid().ToString("N") };
            var second = new SendMessageRequest("后台第二轮", ThinkingMode.Auto, null) { ClientRequestId = "bg-serial-second-" + Guid.NewGuid().ToString("N") };

            using var subscription = new CancellationTokenSource();
            var firstTask = Task.Run(async () =>
            {
                await foreach (var _ in flow.StreamMessageAsync(conversation.Id, first, 1, subscription.Token)) { }
            });
            await client.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            subscription.Cancel();
            await firstTask.WaitAsync(TimeSpan.FromSeconds(5));
            var beforeSecond = DbChatMessage.FindAllByConversationIdOrdered(conversation.Id).Count;

            var secondTask = Task.Run(async () =>
            {
                await foreach (var _ in flow.StreamMessageAsync(conversation.Id, second, 1, CancellationToken.None)) { }
            });
            await Task.Delay(200);
            Assert.Equal(1, client.Calls);
            Assert.Equal(beforeSecond, DbChatMessage.FindAllByConversationIdOrdered(conversation.Id).Count);
            Assert.False(secondTask.IsCompleted);

            client.Release.TrySetResult(true);
            await secondTask.WaitAsync(TimeSpan.FromSeconds(20));
            Assert.Equal(2, client.Calls);
            await WaitUntilAsync(() => DbChatMessage.FindAllByConversationIdOrdered(conversation.Id)
                .Count(e => e.Role == "assistant" && e.TurnStatus == TurnStatus.Completed) == 2);
        }
        finally
        {
            setting.BackgroundGeneration = previousBackground;
            client.Release.TrySetResult(true);
            Cleanup(conversation.Id);
        }
    }

    [DatabaseFact]
    [DisplayName("后台错误事件—Run/Task/消息均落 Failed，不被 Completed 覆盖")]
    public async Task StreamMessage_BackgroundErrorEvent_RemainsFailed()
    {
        var services = _factory.Services;
        var modelService = services.GetRequiredService<ModelService>();
        var setting = services.GetRequiredService<ChatSetting>();
        var background = services.GetRequiredService<BackgroundGenerationService>();
        var previousBackground = setting.BackgroundGeneration;
        var model = FindEnabledModel(modelService);
        var conversation = CreateConversation(model);

        try
        {
            setting.BackgroundGeneration = true;
            var persist = new PersistMessageHandler(setting);
            using var handlerServices = new ServiceCollection()
                .AddSingleton<ITurnContributor>(persist)
                .AddSingleton<ITurnCompletedHandler>(persist)
                .AddSingleton<ITurnHost>(new CompositeTurnHost(new InMemoryTurnHost(), background))
                .BuildServiceProvider();
            var flow = new TestFlow(modelService, setting, new ThrowingChatClient("后台模型失败"), handlerServices, background);
            var request = new SendMessageRequest("你好", ThinkingMode.Auto, null) { ClientRequestId = "bg-error-" + Guid.NewGuid().ToString("N") };

            var events = new List<ChatStreamEvent>();
            await foreach (var ev in flow.StreamMessageAsync(conversation.Id, request, 1, CancellationToken.None))
                events.Add(ev);

            var error = Assert.Single(events, e => e.Type == "error");
            Assert.False(String.IsNullOrEmpty(error.Code));
            var expectedCode = error.Code!;
            var assistantId = DbChatMessage.FindAllByConversationIdOrdered(conversation.Id).Last(e => e.Role == "assistant").Id;
            var run = await WaitForTerminalRunAsync(flow, assistantId);
            Assert.NotNull(run);
            Assert.Equal(TurnStatus.Failed, run!.Status);
            Assert.Equal(expectedCode, run.ErrorCode);
            Assert.False(String.IsNullOrEmpty(run.ErrorMessage));

            await WaitUntilAsync(() => background.GetTask(assistantId) is { Status: BackgroundTaskStatus.Failed });
            var task = background.GetTask(assistantId)!;
            Assert.Equal(TurnStatus.Failed, task.Run.Status);
            Assert.Equal(expectedCode, task.Run.ErrorCode);
            Assert.Equal("后台模型失败", task.Error);

            await WaitUntilAsync(() => DbChatMessage.FindById(assistantId)?.TurnStatus == TurnStatus.Failed);
            var saved = DbChatMessage.FindById(assistantId)!;
            Assert.Equal(TurnStatus.Failed, saved.TurnStatus);
            Assert.Equal(expectedCode, saved.ErrorCode);

            var runEvents = new List<ChatStreamEvent>();
            await foreach (var ev in flow.AttachTurnAsync(assistantId))
                runEvents.Add(ev);
            Assert.DoesNotContain(runEvents, e => e.Type == "message_done");
            Assert.Contains(runEvents, e => e.Type == "error");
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

    private sealed class TestFlow(ModelService modelService, ChatSetting setting, IChatClient client, IServiceProvider handlerServices, BackgroundGenerationService? backgroundService = null)
        : MessageFlow(modelService, backgroundService, setting, null, Logger.Null, handlerServices)
    {
        protected override IChatClient? CreateClient(ModelConfig model) => client;
    }

    private sealed class GatedChatClient(String reply) : IChatClient
    {
        private Int32 _calls;

        public TaskCompletionSource<Boolean> Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<Boolean> Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Int32 Calls => Volatile.Read(ref _calls);

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _calls);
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

    private sealed class BlockingGate : ITurnGate
    {
        public TaskCompletionSource<Boolean> Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async ValueTask<TurnGateResult> CheckAsync(TurnGateContext context, CancellationToken cancellationToken = default)
        {
            Entered.TrySetResult(true);
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return TurnGateResult.Allow();
        }
    }

    private sealed class RecordingCompletedHandler : ITurnCompletedHandler
    {
        public Int32 Calls;
        public TurnStatus? LastStatus;

        public ValueTask HandleAsync(TurnCompleted completed, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref Calls);
            LastStatus = completed.Status;
            return ValueTask.CompletedTask;
        }
    }
}
