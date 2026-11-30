using System.Diagnostics;
using System.Runtime.CompilerServices;
using NewLife.AI.Clients;
using NewLife.AI.Models;
using NewLife.AI.Services;
using NewLife.AI.Tools;

namespace NewLife.AI.Agents;

/// <summary>任务循环终止原因</summary>
public enum TaskLoopStopReason
{
    /// <summary>任务完成（评估器判定达成目标）</summary>
    Completed = 0,

    /// <summary>达到最大任务轮数</summary>
    MaxIterations,

    /// <summary>达到最大运行时长</summary>
    MaxDuration,

    /// <summary>连续多轮没有进展</summary>
    NoProgress,

    /// <summary>用户取消</summary>
    Cancelled,

    /// <summary>执行出错</summary>
    Error,
}

/// <summary>任务循环选项</summary>
public class TaskLoopOptions
{
    /// <summary>最大任务轮数。默认 10</summary>
    public Int32 MaxIterations { get; set; } = 10;

    /// <summary>最大运行时长。为 <see cref="TimeSpan.Zero"/> 时不限制</summary>
    public TimeSpan MaxDuration { get; set; }

    /// <summary>连续无进展轮数上限。默认 3；0 或负数表示不检测</summary>
    public Int32 MaxConsecutiveNoProgress { get; set; } = 3;

    /// <summary>反馈消息的角色。默认 user</summary>
    public String FeedbackRole { get; set; } = "user";

    /// <summary>内层 Agent 的请求选项（模型、温度等）</summary>
    public ChatOptions? ChatOptions { get; set; }

    /// <summary>任务编号。设置后配合 <see cref="CheckpointStore"/> 保存/恢复进度</summary>
    public String? TaskId { get; set; }

    /// <summary>任务检查点存储。为 null 时不保存进度</summary>
    public ITaskCheckpointStore? CheckpointStore { get; set; }

    /// <summary>是否从已有检查点恢复。默认 true</summary>
    public Boolean Resume { get; set; } = true;

    /// <summary>任务自定义状态（计划、待办、产物清单等），会随检查点保存</summary>
    public IDictionary<String, Object?> State { get; set; } = new Dictionary<String, Object?>();

    /// <summary>检查点保存失败时的回调。为 null 时忽略保存异常，不中断任务</summary>
    public Action<Exception>? OnCheckpointError { get; set; }
}

/// <summary>任务评估上下文</summary>
public class TaskEvaluationContext
{
    /// <summary>任务目标</summary>
    public String Goal { get; set; } = "";

    /// <summary>当前任务轮次（从 1 开始）</summary>
    public Int32 Iteration { get; set; }

    /// <summary>本轮 Agent 的最终文本</summary>
    public String? Output { get; set; }

    /// <summary>本轮完整消息</summary>
    public IList<ChatMessage> Messages { get; set; } = [];

    /// <summary>本轮工具循环结果。未经过 ToolChatClient 时为 null</summary>
    public ToolRunResult? ToolRun { get; set; }
}

/// <summary>任务评估结果</summary>
public class TaskEvaluation
{
    /// <summary>是否已经达成目标</summary>
    public Boolean IsDone { get; set; }

    /// <summary>未达成时给下一轮的反馈</summary>
    public String? Feedback { get; set; }

    /// <summary>判定原因，便于记录和展示</summary>
    public String? Reason { get; set; }

    /// <summary>可选评分，供上层展示或排序</summary>
    public Double? Score { get; set; }

    /// <summary>创建“已完成”结果</summary>
    /// <param name="reason">完成原因</param>
    /// <returns>评估结果</returns>
    public static TaskEvaluation Done(String? reason = null) => new() { IsDone = true, Reason = reason };

    /// <summary>创建“继续”结果</summary>
    /// <param name="feedback">给下一轮的反馈</param>
    /// <param name="reason">判定原因</param>
    /// <returns>评估结果</returns>
    public static TaskEvaluation Continue(String feedback, String? reason = null)
        => new() { IsDone = false, Feedback = feedback, Reason = reason };
}

/// <summary>任务评估器。决定“这一轮做完后，任务是否已经达到目标”</summary>
public interface ITaskEvaluator
{
    /// <summary>评估当前轮次</summary>
    /// <param name="context">评估上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>评估结果</returns>
    ValueTask<TaskEvaluation> EvaluateAsync(TaskEvaluationContext context, CancellationToken cancellationToken = default);
}

/// <summary>任务循环的单轮快照</summary>
public class TaskStep
{
    /// <summary>当前任务轮次（从 1 开始）</summary>
    public Int32 Iteration { get; set; }

    /// <summary>本轮 Agent 的最终文本</summary>
    public String? Output { get; set; }

    /// <summary>本轮工具循环结果</summary>
    public ToolRunResult? ToolRun { get; set; }

    /// <summary>本轮评估结果</summary>
    public TaskEvaluation? Evaluation { get; set; }

    /// <summary>本轮结束原因。null 表示还会继续下一轮</summary>
    public TaskLoopStopReason? StopReason { get; set; }

    /// <summary>出错信息</summary>
    public String? Error { get; set; }

    /// <summary>累计模型调用次数</summary>
    public Int32 TotalModelCalls { get; set; }

    /// <summary>累计工具调用次数</summary>
    public Int32 TotalToolCalls { get; set; }

    /// <summary>累计耗时</summary>
    public TimeSpan Elapsed { get; set; }
}

/// <summary>任务循环。在“轮次/工具循环”之上再加一层：每轮结束后评估目标是否达成，未达成则带反馈重跑</summary>
/// <remarks>
/// <para>
/// 典型用法：内层 Agent 写代码/改文件，外层评估器跑编译和测试；失败日志作为反馈进入下一轮。
/// </para>
/// <para>
/// 本类只负责“外层任务循环”，不负责具体工具执行；工具循环由传入的 <c>runAgent</c> 委托或 <see cref="ToolChatClient"/> 完成。
/// 任务存档/恢复由 <see cref="ITaskCheckpointStore"/> 承接，设置 <see cref="TaskLoopOptions.TaskId"/> 和
/// <see cref="TaskLoopOptions.CheckpointStore"/> 后每轮自动保存。
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var store = new FileTaskCheckpointStore("./checkpoints");
/// var loop = new TaskLoop(client, new ToolSetting { ToolMaxIterations = 20 }, codingTools)
/// {
///     Options = new TaskLoopOptions
///     {
///         MaxIterations = 5,
///         TaskId = "fix-build",
///         CheckpointStore = store,
///     },
/// };
/// var evaluator = new ProcessExitEvaluator("dotnet", "test MyApp.sln", "./src");
/// await foreach (var step in loop.RunAsync("修复编译和测试失败", systemPrompt, evaluator))
/// {
///     Console.WriteLine($"第 {step.Iteration} 轮：{step.StopReason}");
/// }
/// </code>
/// </example>
public class TaskLoop
{
    private readonly Func<IList<ChatMessage>, CancellationToken, Task<IChatResponse>> _runAgent;

    /// <summary>任务循环选项</summary>
    public TaskLoopOptions Options { get; set; } = new();

    /// <summary>使用自定义 Agent 执行委托构造任务循环</summary>
    /// <param name="runAgent">执行一轮 Agent 的委托；返回本轮模型响应</param>
    public TaskLoop(Func<IList<ChatMessage>, CancellationToken, Task<IChatResponse>> runAgent)
    {
        _runAgent = runAgent ?? throw new ArgumentNullException(nameof(runAgent));
    }

    /// <summary>使用底层对话客户端和工具提供者构造任务循环。每轮内部走 <see cref="ToolChatClient"/> 工具循环</summary>
    /// <param name="client">底层对话客户端</param>
    /// <param name="toolSetting">工具循环配置</param>
    /// <param name="providers">工具提供者</param>
    public TaskLoop(IChatClient client, IToolSetting? toolSetting = null, params IToolProvider[] providers)
    {
        if (client == null) throw new ArgumentNullException(nameof(client));

        _runAgent = async (messages, cancellationToken) =>
        {
            using var toolClient = new ToolChatClient(client, providers) { ToolSetting = toolSetting };
            return await toolClient.GetResponseAsync(ChatRequest.Create(messages, Options.ChatOptions), cancellationToken).ConfigureAwait(false);
        };
    }

    /// <summary>运行任务循环，流式返回每一轮的快照</summary>
    /// <param name="goal">任务目标</param>
    /// <param name="systemPrompt">系统提示词，可为 null</param>
    /// <param name="evaluator">任务评估器</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>任务轮次快照序列</returns>
    public async IAsyncEnumerable<TaskStep> RunAsync(
        String goal,
        String? systemPrompt,
        ITaskEvaluator evaluator,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (goal == null) throw new ArgumentNullException(nameof(goal));
        if (evaluator == null) throw new ArgumentNullException(nameof(evaluator));

        var messages = new List<ChatMessage>();
        if (!systemPrompt.IsNullOrEmpty())
            messages.Add(new ChatMessage { Role = "system", Content = systemPrompt });
        messages.Add(new ChatMessage { Role = "user", Content = goal });

        var watch = Stopwatch.StartNew();
        var elapsedOffset = TimeSpan.Zero;
        TimeSpan Elapsed() => elapsedOffset + watch.Elapsed;

        var maxIterations = Options.MaxIterations > 0 ? Options.MaxIterations : 10;
        var maxNoProgress = Options.MaxConsecutiveNoProgress;
        var totalModelCalls = 0;
        var totalToolCalls = 0;
        var noProgress = 0;
        String? lastOutput = null;
        String? lastFeedback = null;
        var startIteration = 1;

        // 从检查点恢复：消息、轮次、计数、未完成状态
        if (Options.CheckpointStore != null && !Options.TaskId.IsNullOrEmpty() && Options.Resume)
        {
            var checkpoint = await Options.CheckpointStore.LoadAsync(Options.TaskId!, cancellationToken).ConfigureAwait(false);
            if (checkpoint != null)
            {
                if (checkpoint.Messages is { Count: > 0 })
                    messages = checkpoint.Messages.ToList();
                startIteration = checkpoint.Iteration + 1;
                totalModelCalls = checkpoint.TotalModelCalls;
                totalToolCalls = checkpoint.TotalToolCalls;
                lastOutput = checkpoint.LastOutput;
                lastFeedback = checkpoint.LastEvaluation?.Feedback;
                elapsedOffset = TimeSpan.FromMilliseconds(checkpoint.ElapsedMs);
                if (checkpoint.State is { Count: > 0 })
                {
                    Options.State.Clear();
                    foreach (var item in checkpoint.State)
                        Options.State[item.Key] = item.Value;
                }

                if (checkpoint.StopReason != null)
                {
                    yield return new TaskStep
                    {
                        Iteration = checkpoint.Iteration,
                        Output = checkpoint.LastOutput,
                        ToolRun = checkpoint.LastToolRun,
                        Evaluation = checkpoint.LastEvaluation,
                        StopReason = checkpoint.StopReason,
                        TotalModelCalls = totalModelCalls,
                        TotalToolCalls = totalToolCalls,
                        Elapsed = Elapsed(),
                    };
                    yield break;
                }
            }
        }

        if (startIteration > maxIterations)
        {
            yield return new TaskStep
            {
                Iteration = maxIterations,
                StopReason = TaskLoopStopReason.MaxIterations,
                TotalModelCalls = totalModelCalls,
                TotalToolCalls = totalToolCalls,
                Elapsed = Elapsed(),
            };
            yield break;
        }

        async Task SaveCheckpointAsync(Int32 current, TaskStep currentStep)
        {
            var store = Options.CheckpointStore;
            var taskId = Options.TaskId;
            if (store == null || taskId.IsNullOrEmpty()) return;

            try
            {
                await store.SaveAsync(new TaskCheckpoint
                {
                    TaskId = taskId,
                    Goal = goal,
                    SystemPrompt = systemPrompt,
                    Iteration = current,
                    Messages = messages.ToList(),
                    LastOutput = currentStep.Output,
                    LastEvaluation = currentStep.Evaluation,
                    LastToolRun = currentStep.ToolRun,
                    StopReason = currentStep.StopReason,
                    TotalModelCalls = totalModelCalls,
                    TotalToolCalls = totalToolCalls,
                    ElapsedMs = (Int64)Elapsed().TotalMilliseconds,
                    State = Options.State,
                }, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Options.OnCheckpointError?.Invoke(ex);
            }
        }

        for (var iteration = startIteration; iteration <= maxIterations; iteration++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (Options.MaxDuration > TimeSpan.Zero && Elapsed() >= Options.MaxDuration)
            {
                var timeoutStep = new TaskStep
                {
                    Iteration = iteration,
                    StopReason = TaskLoopStopReason.MaxDuration,
                    TotalModelCalls = totalModelCalls,
                    TotalToolCalls = totalToolCalls,
                    Elapsed = Elapsed(),
                };
                await SaveCheckpointAsync(iteration, timeoutStep).ConfigureAwait(false);
                yield return timeoutStep;
                yield break;
            }
            async Task<(TaskStep Step, Boolean Stop)> RunIterationAsync(Int32 current)
            {
                var response = await _runAgent(messages, cancellationToken).ConfigureAwait(false);
                var output = response?.Text;
                var toolRun = (response as ChatResponse)?.ToolRun;
                if (toolRun != null)
                {
                    totalModelCalls += toolRun.ModelCalls;
                    totalToolCalls += toolRun.ToolCalls;
                }

                if (!output.IsNullOrEmpty())
                    messages.Add(new ChatMessage { Role = "assistant", Content = output });

                var evaluation = await evaluator.EvaluateAsync(new TaskEvaluationContext
                {
                    Goal = goal,
                    Iteration = current,
                    Output = output,
                    Messages = messages,
                    ToolRun = toolRun,
                }, cancellationToken).ConfigureAwait(false);

                var currentStep = new TaskStep
                {
                    Iteration = current,
                    Output = output,
                    ToolRun = toolRun,
                    Evaluation = evaluation,
                    TotalModelCalls = totalModelCalls,
                    TotalToolCalls = totalToolCalls,
                    Elapsed = Elapsed(),
                };

                if (evaluation.IsDone)
                {
                    currentStep.StopReason = TaskLoopStopReason.Completed;
                    return (currentStep, true);
                }

                // 无进展检测：输出与反馈都没变化时累计，防止评估器一直说“继续”但 Agent 原地打转
                if (maxNoProgress > 0 && output == lastOutput && evaluation.Feedback == lastFeedback)
                {
                    noProgress++;
                    if (noProgress >= maxNoProgress)
                    {
                        currentStep.StopReason = TaskLoopStopReason.NoProgress;
                        return (currentStep, true);
                    }
                }
                else
                {
                    noProgress = 0;
                }

                lastOutput = output;
                lastFeedback = evaluation.Feedback;

                if (current >= maxIterations)
                {
                    currentStep.StopReason = TaskLoopStopReason.MaxIterations;
                    return (currentStep, true);
                }

                var feedback = evaluation.Feedback.IsNullOrEmpty()
                    ? "Continue working toward the task goal."
                    : evaluation.Feedback!;
                messages.Add(new ChatMessage { Role = Options.FeedbackRole, Content = feedback });

                return (currentStep, false);
            }

            (TaskStep Step, Boolean Stop) result;
            try
            {
                result = await RunIterationAsync(iteration).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                result = (new TaskStep
                {
                    Iteration = iteration,
                    StopReason = TaskLoopStopReason.Cancelled,
                    TotalModelCalls = totalModelCalls,
                    TotalToolCalls = totalToolCalls,
                    Elapsed = Elapsed(),
                }, true);
            }
            catch (Exception ex)
            {
                result = (new TaskStep
                {
                    Iteration = iteration,
                    StopReason = TaskLoopStopReason.Error,
                    Error = ex.Message,
                    TotalModelCalls = totalModelCalls,
                    TotalToolCalls = totalToolCalls,
                    Elapsed = Elapsed(),
                }, true);
            }

            await SaveCheckpointAsync(iteration, result.Step).ConfigureAwait(false);
            yield return result.Step;
            if (result.Stop) yield break;
        }
    }
}

/// <summary>完成标记评估器。回答中出现指定标记即视为完成</summary>
public class CompletionMarkerEvaluator : ITaskEvaluator
{
    /// <summary>完成标记</summary>
    public String Marker { get; }

    /// <summary>使用完成标记构造评估器</summary>
    /// <param name="marker">完成标记，例如 DONE</param>
    public CompletionMarkerEvaluator(String marker)
    {
        if (marker.IsNullOrEmpty()) throw new ArgumentNullException(nameof(marker));
        Marker = marker;
    }

    /// <inheritdoc/>
    public ValueTask<TaskEvaluation> EvaluateAsync(TaskEvaluationContext context, CancellationToken cancellationToken = default)
    {
        if (context.Output != null && context.Output.IndexOf(Marker, StringComparison.Ordinal) >= 0)
            return new ValueTask<TaskEvaluation>(TaskEvaluation.Done($"Completion marker '{Marker}' found"));

        return new ValueTask<TaskEvaluation>(TaskEvaluation.Continue($"The completion marker '{Marker}' was not found. Continue working toward the task goal."));
    }
}

/// <summary>委托评估器。把评估逻辑交给外部函数，便于测试和宿主自定义</summary>
public class DelegateTaskEvaluator : ITaskEvaluator
{
    private readonly Func<TaskEvaluationContext, CancellationToken, ValueTask<TaskEvaluation>> _evaluate;

    /// <summary>使用评估委托构造</summary>
    /// <param name="evaluate">评估委托</param>
    public DelegateTaskEvaluator(Func<TaskEvaluationContext, CancellationToken, ValueTask<TaskEvaluation>> evaluate)
    {
        _evaluate = evaluate ?? throw new ArgumentNullException(nameof(evaluate));
    }

    /// <inheritdoc/>
    public ValueTask<TaskEvaluation> EvaluateAsync(TaskEvaluationContext context, CancellationToken cancellationToken = default)
        => _evaluate(context, cancellationToken);
}

/// <summary>进程退出码评估器。运行编译/测试命令，退出码为 0 才算完成；失败输出作为下一轮反馈</summary>
public class ProcessExitEvaluator : ITaskEvaluator
{
    /// <summary>可执行文件，例如 dotnet</summary>
    public String FileName { get; set; }

    /// <summary>命令参数，例如 build MyApp.sln</summary>
    public String Arguments { get; set; }

    /// <summary>工作目录</summary>
    public String? WorkingDirectory { get; set; }

    /// <summary>超时秒数。默认 600</summary>
    public Int32 TimeoutSeconds { get; set; } = 600;

    /// <summary>反馈给下一轮的最大字符数。默认 8000；0 表示不限制</summary>
    public Int32 MaxFeedbackChars { get; set; } = 8000;

    /// <summary>使用命令构造评估器</summary>
    /// <param name="fileName">可执行文件</param>
    /// <param name="arguments">命令参数</param>
    /// <param name="workingDirectory">工作目录</param>
    public ProcessExitEvaluator(String fileName, String arguments, String? workingDirectory = null)
    {
        FileName = fileName ?? throw new ArgumentNullException(nameof(fileName));
        Arguments = arguments ?? "";
        WorkingDirectory = workingDirectory;
    }

    /// <inheritdoc/>
    public async ValueTask<TaskEvaluation> EvaluateAsync(TaskEvaluationContext context, CancellationToken cancellationToken = default)
    {
        var psi = new ProcessStartInfo
        {
            FileName = FileName,
            Arguments = Arguments,
            WorkingDirectory = WorkingDirectory ?? "",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        using var process = Process.Start(psi);
        if (process == null)
            return TaskEvaluation.Continue($"Failed to start command: {FileName} {Arguments}");

        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();
        var timeoutMs = Math.Max(1, TimeoutSeconds) * 1000;
        using var registration = cancellationToken.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(); } catch { }
        });
        var exited = await Task.Run(() => process.WaitForExit(timeoutMs), cancellationToken).ConfigureAwait(false);
        if (!exited)
        {
            try { process.Kill(); } catch { }
            return TaskEvaluation.Continue($"Command timed out after {TimeoutSeconds}s: {FileName} {Arguments}");
        }

        var stdout = await stdoutTask.ConfigureAwait(false);
        var stderr = await stderrTask.ConfigureAwait(false);
        if (process.ExitCode == 0)
            return TaskEvaluation.Done($"Command exited with code 0: {FileName} {Arguments}");

        var details = $"STDOUT:\n{stdout}\nSTDERR:\n{stderr}";
        if (MaxFeedbackChars > 0 && details.Length > MaxFeedbackChars)
            details = details.Substring(0, MaxFeedbackChars) + "\n...(output truncated)";

        return TaskEvaluation.Continue(
            $"Command failed with exit code {process.ExitCode}: {FileName} {Arguments}\n{details}");
    }
}
