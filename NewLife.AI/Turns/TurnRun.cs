using System.Runtime.CompilerServices;
using NewLife.AI.Models;

namespace NewLife.AI.Turns;

/// <summary>一轮对话的运行时记录。统一承载事件记录、状态、用量和完成通知，供前台与后台共用。</summary>
/// <remarks>
/// 第一版只在进程内保存事件；状态由宿主写入助手消息。订阅者从指定位置读取事件，运行中等待新事件，
/// 结束时读完剩余事件后退出。终止状态一旦写入不再改变。
/// </remarks>
/// <param name="messageId">助手消息编号，同时作为本轮编号</param>
/// <param name="conversationId">会话编号</param>
public sealed class TurnRun(Int64 messageId, Int64 conversationId = 0)
{
    #region 字段
    private readonly Object _lock = new();
    private readonly List<ChatStreamEvent> _events = [];
    private TurnStatus _status = TurnStatus.Running;
    private UsageDetails? _usage;
    private String? _errorCode;
    private String? _errorMessage;
#if NET45
    private volatile TaskCompletionSource<Boolean> _signal = new();
#else
    private volatile TaskCompletionSource<Boolean> _signal = new(TaskCreationOptions.RunContinuationsAsynchronously);
#endif
    #endregion

    #region 属性
    /// <summary>助手消息编号，也就是本轮编号</summary>
    public Int64 MessageId { get; } = messageId;

    /// <summary>会话编号</summary>
    public Int64 ConversationId { get; } = conversationId;

    /// <summary>开始时间</summary>
    public DateTime StartTime { get; } = DateTime.Now;

    /// <summary>结束时间，未结束时为默认值</summary>
    public DateTime EndTime { get; private set; }

    /// <summary>当前状态</summary>
    public TurnStatus Status { get { lock (_lock) return _status; } }

    /// <summary>是否已经结束（完成、失败或取消）</summary>
    public Boolean IsTerminal => Status != TurnStatus.Running;

    /// <summary>最终用量；尚未完成时为空</summary>
    public UsageDetails? Usage { get { lock (_lock) return _usage; } }

    /// <summary>失败或取消的错误码</summary>
    public String? ErrorCode { get { lock (_lock) return _errorCode; } }

    /// <summary>失败或取消的错误信息</summary>
    public String? ErrorMessage { get { lock (_lock) return _errorMessage; } }

    /// <summary>已记录的事件总数</summary>
    public Int32 EventCount { get { lock (_lock) return _events.Count; } }
    #endregion

    #region 事件
    /// <summary>读取指定位置的事件</summary>
    /// <param name="index">事件位置，从 0 开始</param>
    /// <returns>事件</returns>
    public ChatStreamEvent GetEvent(Int32 index)
    {
        lock (_lock) return _events[index];
    }

    /// <summary>追加一个事件并通知订阅者。已经结束的轮次不再接受事件。</summary>
    /// <param name="ev">事件</param>
    public void Append(ChatStreamEvent ev)
    {
        if (ev == null) throw new ArgumentNullException(nameof(ev));

        lock (_lock)
        {
            if (_status != TurnStatus.Running) return;
            _events.Add(ev);
            if (ev.Type == "message_done" && ev.Usage != null) _usage = ev.Usage;
        }

        Notify();
    }

    /// <summary>从指定位置开始读取事件：先回放已有事件，运行中等待新事件，结束后读完剩余事件再退出。</summary>
    /// <param name="fromIndex">起始事件位置，从 0 开始</param>
    /// <param name="cancellationToken">订阅取消令牌，只影响本次订阅，不改变轮次状态</param>
    /// <returns>事件序列</returns>
    public async IAsyncEnumerable<ChatStreamEvent> ReadEventsAsync(Int32 fromIndex, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (fromIndex < 0) throw new ArgumentOutOfRangeException(nameof(fromIndex));

        var index = fromIndex;
        while (!cancellationToken.IsCancellationRequested)
        {
            var signal = SignalTask;
            while (true)
            {
                ChatStreamEvent? ev = null;
                lock (_lock)
                {
                    if (index < _events.Count) ev = _events[index];
                }
                if (ev == null) break;

                index++;
                yield return ev;
            }

            if (Status != TurnStatus.Running) yield break;

            try
            {
                await WaitForChangeAsync(signal, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                yield break;
            }
        }
    }
    #endregion

    #region 状态迁移
    /// <summary>标记完成并写入最终用量；只有进行中的轮次可以完成。</summary>
    /// <param name="usage">最终用量，为空时保留事件中携带的用量</param>
    /// <returns>是否成功迁移到完成状态</returns>
    public Boolean TryComplete(UsageDetails? usage = null)
    {
        lock (_lock)
        {
            if (_status != TurnStatus.Running) return false;

            _status = TurnStatus.Completed;
            if (usage != null) _usage = usage;
            EndTime = DateTime.Now;
        }
        Notify();
        return true;
    }

    /// <summary>标记失败；只有进行中的轮次可以失败。</summary>
    /// <param name="errorMessage">错误信息</param>
    /// <param name="errorCode">错误码</param>
    /// <returns>是否成功迁移到失败状态</returns>
    public Boolean TryFail(String errorMessage, String? errorCode = null)
    {
        lock (_lock)
        {
            if (_status != TurnStatus.Running) return false;

            _status = TurnStatus.Failed;
            _errorMessage = errorMessage;
            _errorCode = errorCode;
            EndTime = DateTime.Now;
        }
        Notify();
        return true;
    }

    /// <summary>取消本轮；只有进行中的轮次可以取消。</summary>
    /// <returns>是否成功迁移到取消状态</returns>
    public Boolean TryCancel()
    {
        lock (_lock)
        {
            if (_status != TurnStatus.Running) return false;

            _status = TurnStatus.Cancelled;
            _errorCode = "CANCELLED";
            EndTime = DateTime.Now;
        }
        Notify();
        return true;
    }
    #endregion

    #region 通知
    /// <summary>当前等待句柄的 Task 快照。订阅者必须在读取事件之前取快照，避免丢失通知。</summary>
    internal Task SignalTask => _signal.Task;

    private void Notify()
    {
#if NET45
        var old = Interlocked.Exchange(ref _signal, new TaskCompletionSource<Boolean>());
#else
        var old = Interlocked.Exchange(ref _signal, new TaskCompletionSource<Boolean>(TaskCreationOptions.RunContinuationsAsynchronously));
#endif
        old.TrySetResult(true);
    }

    private async Task WaitForChangeAsync(Task signalTask, CancellationToken cancellationToken)
    {
        if (signalTask.IsCompleted) return;

#if NET45
        var tcs = new TaskCompletionSource<Boolean>();
#else
        var tcs = new TaskCompletionSource<Boolean>(TaskCreationOptions.RunContinuationsAsynchronously);
#endif
        using var _ = cancellationToken.Register(static s => ((TaskCompletionSource<Boolean>)s!).TrySetResult(default), tcs);
        await Task.WhenAny(signalTask, tcs.Task).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
    }
    #endregion
}
