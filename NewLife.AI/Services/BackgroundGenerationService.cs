using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text;
using NewLife.AI.Models;
using NewLife.AI.Turns;
using NewLife.Log;

namespace NewLife.AI.Services;

/// <summary>后台继续生成服务。浏览器关闭后模型继续生成，结果持久化到数据库</summary>
/// <remarks>
/// 工作机制：
/// 1. Register 启动后台消费，事件写入 BackgroundTask.Events 列表
/// 2. Subscribe 返回 IAsyncEnumerable，从 Events[0] 开始读取，任务运行中则等待新事件
/// 3. 首次连接和断线重连均使用同一个 Subscribe，天然支持从头回放
/// 4. 任务完成后触发 onComplete 回调，将完整内容持久化到数据库
/// </remarks>
/// <param name="log">日志</param>
public class BackgroundGenerationService(ILog log)
{
    #region 属性
    private readonly ConcurrentDictionary<Int64, BackgroundTask> _tasks = new();
    private readonly ConcurrentDictionary<Int64, CancellationTokenSource> _cancellations = new();
    #endregion

    #region 任务管理
    /// <summary>注册后台生成任务。启动后台消费，事件存入 BackgroundTask 供 Subscribe 读取</summary>
    /// <param name="messageId">AI 回复消息编号</param>
    /// <param name="eventStream">管道事件流异步枚举</param>
    /// <param name="onComplete">任务完成回调（成功/失败/取消均触发）</param>
    public void Register(Int64 messageId, IAsyncEnumerable<ChatStreamEvent> eventStream, Func<BackgroundTask, Task>? onComplete = null)
    {
        // A-47：重复注册同 messageId 时，先取消并释放旧 CTS，避免资源泄漏与旧回调干扰
        if (_cancellations.TryRemove(messageId, out var oldCts))
        {
            oldCts.Cancel();
            oldCts.Dispose();
        }
        if (_tasks.TryRemove(messageId, out var oldTask))
            oldTask.Run.TryCancel();

        var cts = new CancellationTokenSource();
        var task = new BackgroundTask
        {
            MessageId = messageId,
            StartTime = DateTime.Now,
            Status = BackgroundTaskStatus.Running,
            Run = new TurnRun(messageId),
        };

        _tasks[messageId] = task;
        _cancellations[messageId] = cts;

        // 启动后台消费任务
        _ = ConsumeAsync(task, eventStream, onComplete, cts);
    }

    /// <summary>订阅事件流。从头回放全部已有事件，任务运行中则继续等待实时事件</summary>
    /// <param name="messageId">消息编号</param>
    /// <param name="cancellationToken">取消令牌（客户端断连时取消）</param>
    /// <returns>事件流（历史+实时），任务不存在则返回空流</returns>
    public async IAsyncEnumerable<ChatStreamEvent> Subscribe(Int64 messageId, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await foreach (var ev in Subscribe(messageId, 0, cancellationToken).ConfigureAwait(false))
            yield return ev;
    }

    /// <summary>订阅事件流。从指定序号回放已有事件，任务运行中则继续等待实时事件</summary>
    /// <param name="messageId">消息编号</param>
    /// <param name="fromIndex">起始事件序号，从 0 开始</param>
    /// <param name="cancellationToken">取消令牌（客户端断连时取消）</param>
    /// <returns>事件流（历史+实时），任务不存在则返回空流</returns>
    public async IAsyncEnumerable<ChatStreamEvent> Subscribe(Int64 messageId, Int32 fromIndex, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (!_tasks.TryGetValue(messageId, out var task)) yield break;
        await foreach (var ev in task.Run.ReadEventsAsync(fromIndex, cancellationToken).ConfigureAwait(false))
            yield return ev;
    }

    /// <summary>停止后台生成任务</summary>
    /// <param name="messageId">消息编号</param>
    public void Stop(Int64 messageId)
    {
        if (_cancellations.TryRemove(messageId, out var cts))
        {
            cts.Cancel();
            cts.Dispose();
        }

        if (_tasks.TryGetValue(messageId, out var task))
        {
            // 已完成/已失败的任务在保留期内仍可查询；迟到的停止请求不能把终态伪装成取消。
            if (task.Run.TryCancel()) task.Status = BackgroundTaskStatus.Cancelled;
        }
    }

    /// <summary>获取后台任务状态</summary>
    /// <param name="messageId">消息编号</param>
    /// <returns>后台任务信息，不存在返回 null</returns>
    public BackgroundTask? GetTask(Int64 messageId)
    {
        _tasks.TryGetValue(messageId, out var task);
        return task;
    }

    /// <summary>是否有正在运行的后台任务</summary>
    /// <param name="messageId">消息编号</param>
    /// <returns></returns>
    public Boolean IsRunning(Int64 messageId)
    {
        return _tasks.TryGetValue(messageId, out var task) && task.Run.Status == TurnStatus.Running;
    }

    /// <summary>获取后台任务的运行时记录</summary>
    /// <param name="messageId">消息编号</param>
    /// <returns>轮次运行记录，任务不存在返回 null</returns>
    public TurnRun? GetRun(Int64 messageId)
        => _tasks.TryGetValue(messageId, out var task) ? task.Run : null;
    #endregion

    #region 辅助
    /// <summary>后台消费事件流。将事件写入 BackgroundTask 供订阅者读取，同时收集完整内容供回调持久化</summary>
    private async Task ConsumeAsync(BackgroundTask task, IAsyncEnumerable<ChatStreamEvent> eventStream, Func<BackgroundTask, Task>? onComplete, CancellationTokenSource cts)
    {
        var cancellationToken = cts.Token;
        var hasDone = false;
        String? errorCode = null;
        String? errorMessage = null;
        try
        {
            await foreach (var ev in eventStream.WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                // 写入轮次运行记录并通知订阅者
                task.Run.Append(ev);

                // 收集完整结果（不受前端连接状态影响）
                switch (ev.Type)
                {
                    case "content_delta" when ev.Content != null:
                        task.ContentBuilder.Append(ev.Content);
                        break;
                    case "thinking_delta" when ev.Content != null:
                        task.ThinkingBuilder.Append(ev.Content);
                        break;
                    case "tool_call_start":
                        // 去重：流式 earlyStart（无参预览）与 Step1 完整参数 start 按 toolCallId 合并，
                        // 已存在则仅更新名称与参数，避免持久化重复条目（与 MessageFlow.CoreStreamAsync 保持一致）
                        var tcId = ev.ToolCallId + "";
                        var existingTc = task.ToolCalls.FirstOrDefault(t => t.Id == tcId);
                        if (existingTc != null)
                        {
                            if (!ev.Name.IsNullOrEmpty()) existingTc.Name = ev.Name;
                            if (!ev.Arguments.IsNullOrEmpty()) existingTc.Arguments = ev.Arguments;
                        }
                        else
                            task.ToolCalls.Add(new BackgroundToolCall(tcId, ev.Name + "", ev.Arguments));
                        break;
                    case "tool_call_done":
                        UpdateToolCall(task.ToolCalls, ev.ToolCallId, ev.Name, true, ev.Result);
                        break;
                    case "tool_call_error":
                        UpdateToolCall(task.ToolCalls, ev.ToolCallId, ev.Name, false, ev.Error);
                        break;
                    case "message_done":
                        hasDone = true;
                        task.Usage = ev.Usage;
                        break;
                    case "error":
                        errorCode = ev.Code ?? "STREAM_ERROR";
                        errorMessage = ev.Error ?? ev.Message ?? "STREAM_ERROR";
                        task.Error = errorMessage;
                        break;
                }
            }

            if (errorMessage != null)
            {
                // error 事件是协议级失败终态，不能按普通 EOF 补成功。
                task.Run.TryFail(errorMessage, errorCode);
            }
            else
            {
                // 统一保证成功轮次带唯一的 message_done；MessageFlow 会在更外层提供含最终 Usage 的版本。
                if (!hasDone && task.Run.Status == TurnStatus.Running)
                {
                    task.Run.Append(new ChatStreamEvent
                    {
                        Type = "message_done",
                        MessageId = task.MessageId,
                        Usage = task.Usage,
                    });
                }
                task.Run.TryComplete(task.Usage);
            }
            task.Status = ToBackgroundStatus(task.Run.Status);
            log?.Info("Background generation finished, message {0}, status {1}, content length {2}", task.MessageId, task.Run.Status, task.ContentBuilder.Length);
        }
        catch (OperationCanceledException)
        {
            task.Run.TryCancel();
            task.Status = ToBackgroundStatus(task.Run.Status);
        }
        catch (Exception ex)
        {
            task.Run.TryFail(ex.Message, "STREAM_ERROR");
            task.Status = ToBackgroundStatus(task.Run.Status);
            task.Error = ex.Message;
            log?.Error("Background generation failed, message {0}: {1}", task.MessageId, ex.Message);
        }
        finally
        {
            task.EndTime = DateTime.Now;
            // A-73：仅移除并释放自己持有的 CTS。若同 messageId 已重注册新任务，
            // 当前条目属于新任务，不得误删（否则新任务永久失去取消能力）
            if (_cancellations.TryGetValue(task.MessageId, out var current) && ReferenceEquals(current, cts)
                && _cancellations.TryRemove(task.MessageId, out var removed) && ReferenceEquals(removed, cts))
                removed.Dispose();

            // 任务完成后延迟清理，给最后的订阅者回放机会（5分钟后移除，释放 StringBuilder 和事件列表）
            // A-46：校验移除的是当前任务实例，防止同 messageId 新任务被旧清理回调误清空
            _ = Task.Delay(TimeSpan.FromMinutes(5)).ContinueWith(_ =>
            {
                if (_tasks.TryGetValue(task.MessageId, out var current) && ReferenceEquals(current, task)
                    && _tasks.TryRemove(task.MessageId, out var removed) && ReferenceEquals(removed, task))
                {
                    removed.ContentBuilder.Clear();
                    removed.ThinkingBuilder.Clear();
                }
            });

            // 同 messageId 已重注册时旧任务不再是当前任务，禁止旧回调覆盖新轮次结果。
            if (onComplete != null
                && _tasks.TryGetValue(task.MessageId, out var currentTask)
                && ReferenceEquals(currentTask, task))
            {
                try
                {
                    await onComplete(task).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    log?.Error("Background generation callback failed: {0}", ex.Message);
                }
            }
        }
    }

    private static BackgroundTaskStatus ToBackgroundStatus(TurnStatus status) => status switch
    {
        TurnStatus.Running => BackgroundTaskStatus.Running,
        TurnStatus.Completed => BackgroundTaskStatus.Completed,
        TurnStatus.Failed => BackgroundTaskStatus.Failed,
        TurnStatus.Cancelled => BackgroundTaskStatus.Cancelled,
        _ => BackgroundTaskStatus.Running,
    };

    /// <summary>更新工具调用列表中指定 id 的结果；名称缺失时补名，缺失记录时补建（done 先于 start 到达的乱序场景）</summary>
    private static void UpdateToolCall(List<BackgroundToolCall> calls, String? id, String? name, Boolean success, String? value)
    {
        for (var i = calls.Count - 1; i >= 0; i--)
        {
            if (calls[i].Id == id)
            {
                if (calls[i].Name.IsNullOrEmpty() && !name.IsNullOrEmpty()) calls[i].Name = name;
                calls[i].Done = true;
                calls[i].Success = success;
                calls[i].Result = value;
                return;
            }
        }

        if (id.IsNullOrEmpty()) return;

        calls.Add(new BackgroundToolCall(id, name + "", null) { Done = true, Success = success, Result = value });
    }
    #endregion
}

/// <summary>后台生成任务信息</summary>
public class BackgroundTask
{
    /// <summary>消息编号</summary>
    public Int64 MessageId { get; set; }

    /// <summary>任务状态</summary>
    public BackgroundTaskStatus Status { get; set; }

    /// <summary>开始时间</summary>
    public DateTime StartTime { get; set; }

    /// <summary>结束时间</summary>
    public DateTime EndTime { get; set; }

    /// <summary>正文内容</summary>
    public StringBuilder ContentBuilder { get; } = new();

    /// <summary>思考内容</summary>
    public StringBuilder ThinkingBuilder { get; } = new();

    /// <summary>工具调用记录</summary>
    public List<BackgroundToolCall> ToolCalls { get; } = [];

    /// <summary>用量统计</summary>
    public UsageDetails? Usage { get; set; }

    /// <summary>错误信息</summary>
    public String? Error { get; set; }

    /// <summary>底层轮次运行记录，统一承载事件、状态与取消</summary>
    public TurnRun Run { get; internal set; } = new(0);

    /// <summary>读取指定位置的事件</summary>
    /// <param name="index">事件索引</param>
    /// <returns>事件</returns>
    public ChatStreamEvent GetEvent(Int32 index) => Run.GetEvent(index);
}

/// <summary>后台任务工具调用信息</summary>
/// <remarks>实例化</remarks>
/// <param name="id">调用编号</param>
/// <param name="name">工具名称</param>
/// <param name="arguments">调用参数</param>
public class BackgroundToolCall(String id, String name, String? arguments)
{
    /// <summary>调用编号</summary>
    public String Id { get; set; } = id;

    /// <summary>工具名称</summary>
    public String Name { get; set; } = name;

    /// <summary>调用参数</summary>
    public String? Arguments { get; set; } = arguments;

    /// <summary>是否已完成</summary>
    public Boolean Done { get; set; }

    /// <summary>是否成功</summary>
    public Boolean Success { get; set; } = true;

    /// <summary>返回结果或错误信息</summary>
    public String? Result { get; set; }
}

/// <summary>后台任务状态</summary>
public enum BackgroundTaskStatus
{
    /// <summary>运行中</summary>
    Running = 0,

    /// <summary>已完成</summary>
    Completed = 1,

    /// <summary>已失败</summary>
    Failed = 2,

    /// <summary>已取消</summary>
    Cancelled = 3,
}
