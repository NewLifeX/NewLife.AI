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

    /// <summary>运行预算用尽</summary>
    BudgetExhausted,

    /// <summary>等待人工审批。审批响应写入 <see cref="TaskLoopOptions.ApprovalResponses"/> 后可从检查点恢复</summary>
    WaitingForApproval,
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

    /// <summary>任务级运行预算，模型/工具调用数与耗时为整个任务累计。为 null 时沿用 <see cref="IToolSetting"/> 实现上的预算</summary>
    /// <remarks>模型调用次数、工具调用总数、运行时长按任务累计；同名同参重复调用与连续错误状态跨外层轮次、审批恢复共享。</remarks>
    public RunBudget? Budget { get; set; }

    /// <summary>反馈消息的角色。默认 user</summary>
    public String FeedbackRole { get; set; } = "user";

    /// <summary>内层 Agent 的请求选项（模型、温度等）</summary>
    public ChatOptions? ChatOptions { get; set; }

    /// <summary>任务编号。设置后配合 <see cref="CheckpointStore"/> 保存/恢复进度</summary>
    public String? TaskId { get; set; }

    /// <summary>智能体编号。写入检查点，供宿主任务表映射</summary>
    public Int32 AgentId { get; set; }

    /// <summary>会话编号。写入检查点，供宿主任务表映射</summary>
    public Int64 ConversationId { get; set; }

    /// <summary>任务检查点存储。为 null 时不保存进度</summary>
    public ITaskCheckpointStore? CheckpointStore { get; set; }

    /// <summary>是否从已有检查点恢复。默认 true</summary>
    public Boolean Resume { get; set; } = true;

    /// <summary>任务自定义状态（计划、待办、产物清单等），会随检查点保存</summary>
    public IDictionary<String, Object?> State { get; set; } = new Dictionary<String, Object?>();

    /// <summary>是否延迟工具审批。默认 false；开启后内层 <see cref="ToolChatClient"/> 在需要审批时结束本轮并保存待审批单</summary>
    public Boolean DeferApprovals { get; set; }

    /// <summary>待审批工具调用。从检查点恢复时由 <see cref="TaskCheckpoint.PendingApprovals"/> 自动填充</summary>
    public IList<ToolApprovalRequest> PendingApprovals { get; set; } = [];

    /// <summary>审批响应。宿主在用户批准/拒绝后写入，再从检查点恢复任务</summary>
    public IList<ToolApprovalResponse> ApprovalResponses { get; set; } = [];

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
    private readonly Func<IList<ChatMessage>, CancellationToken, Task<IChatResponse>>? _runAgent;
    private readonly IChatClient? _client;
    private readonly IToolSetting? _toolSetting;
    private readonly IToolProvider[] _providers;

    /// <summary>任务循环选项</summary>
    public TaskLoopOptions Options { get; set; } = new();

    /// <summary>任务级运行预算的便捷入口。优先级低于 <see cref="TaskLoopOptions.Budget"/>，高于 <see cref="IToolRunBudgetSetting"/> 上的预算</summary>
    public RunBudget? Budget { get; set; }

    /// <summary>工具审批提供者。需要配合 <see cref="TaskLoopOptions.DeferApprovals"/> 使用</summary>
    public IToolApprovalProvider? ApprovalProvider { get; set; }

    /// <summary>使用自定义 Agent 执行委托构造任务循环</summary>
    /// <remarks>此入口只能按委托每次返回的响应计数（无 ToolRun 时记一次模型调用）；委托内部若自行进行多次模型/工具调用，
    /// 预算与重复调用治理由该委托负责。需要完整的任务级模型、工具、时长预算时，请使用接收 <see cref="IChatClient"/> 的构造入口。</remarks>
    /// <param name="runAgent">执行一轮 Agent 的委托；返回本轮模型响应</param>
    public TaskLoop(Func<IList<ChatMessage>, CancellationToken, Task<IChatResponse>> runAgent)
    {
        _runAgent = runAgent ?? throw new ArgumentNullException(nameof(runAgent));
        _providers = [];
    }

    /// <summary>使用底层对话客户端和工具提供者构造任务循环。每次 RunAsync 复用同一个 <see cref="ToolChatClient"/>，保留熔断状态，且不释放调用方传入的客户端</summary>
    /// <param name="client">底层对话客户端</param>
    /// <param name="toolSetting">工具循环配置</param>
    /// <param name="providers">工具提供者</param>
    public TaskLoop(IChatClient client, IToolSetting? toolSetting = null, params IToolProvider[] providers)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _toolSetting = toolSetting;
        _providers = providers ?? [];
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

        // 每次 RunAsync 复用一个工具包装器：熔断器与工具链状态跨外层轮次保留；
        // LeaveOpen 保证只借用调用方客户端，不把它的释放权交给包装器
        using ToolChatClient? toolClient = _client == null ? null : new ToolChatClient(_client, _providers)
        {
            ToolSetting = _toolSetting,
            LeaveOpen = true,
        };

        var budget = Options.Budget ?? Budget ?? (_toolSetting as IToolRunBudgetSetting)?.Budget;
        var budgetLedger = new ToolBudgetLedger();
        var budgetPolicy = new StepBudgetPolicy();
        var watch = Stopwatch.StartNew();
        var elapsedOffset = TimeSpan.Zero;
        TimeSpan Elapsed() => elapsedOffset + watch.Elapsed;
        var totalModelCalls = 0;
        var totalToolCalls = 0;

        Task<IChatResponse> RunAgentAsync(IList<ChatMessage> messages, CancellationToken token)
        {
            if (toolClient == null) return _runAgent!(messages, token);

            // 审批状态可能由宿主在两轮之间更新，每次调用前刷新
            toolClient.ApprovalProvider = ApprovalProvider;
            toolClient.DeferApprovals = Options.DeferApprovals;
            toolClient.PendingApprovals = Options.PendingApprovals;
            toolClient.ApprovalResponses = Options.ApprovalResponses;
            // 把任务级预算与已消耗基线注入本轮工具循环，使模型/工具/耗时/重复调用都按任务剩余额度约束。
            // 预算对象只读使用；0 仍表示该项不限制，因此不能把“剩余 0”折成 0 传给内层。
            toolClient.Budget = budget;
            toolClient.BudgetLedger = budget == null ? null : budgetLedger;
            if (budget != null)
            {
                budgetLedger.ModelCallsBefore = totalModelCalls;
                budgetLedger.ToolCallsBefore = totalToolCalls;
                budgetLedger.ElapsedBefore = Elapsed();
            }
            return toolClient.GetResponseAsync(ChatRequest.Create(messages, Options.ChatOptions), token);
        }

        var messages = new List<ChatMessage>();
        if (!systemPrompt.IsNullOrEmpty())
            messages.Add(new ChatMessage { Role = "system", Content = systemPrompt });
        messages.Add(new ChatMessage { Role = "user", Content = goal });

        var maxIterations = Options.MaxIterations > 0 ? Options.MaxIterations : 10;
        var maxNoProgress = Options.MaxConsecutiveNoProgress;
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
                if (budget == null) budget = CloneBudget(checkpoint.Budget);
                if (checkpoint.ToolCallCounts is { Count: > 0 })
                {
                    budgetLedger.CallCounts.Clear();
                    foreach (var item in checkpoint.ToolCallCounts)
                        budgetLedger.CallCounts[item.Key] = item.Value;
                }
                budgetLedger.Failure.ConsecutiveFailureRounds = checkpoint.ConsecutiveFailureRounds;
                budgetLedger.Failure.ConsecutiveErrorRounds = checkpoint.ConsecutiveErrorRounds;
                if (checkpoint.State is { Count: > 0 })
                {
                    Options.State.Clear();
                    foreach (var item in checkpoint.State)
                        Options.State[item.Key] = item.Value;
                }

                if (checkpoint.StopReason != null)
                {
                    // 等待审批的任务：有审批响应时重跑同一轮，让内层工具循环先执行已审批的调用
                    if (checkpoint.StopReason == TaskLoopStopReason.WaitingForApproval && Options.ApprovalResponses.Count > 0)
                    {
                        startIteration = checkpoint.Iteration > 0 ? checkpoint.Iteration : 1;
                        Options.PendingApprovals = checkpoint.PendingApprovals;
                    }
                    else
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

        Boolean IsBudgetExhausted()
        {
            if (budget == null) return false;
            var elapsed = Elapsed();
            return budgetPolicy.IsModelBudgetExhausted(budget, totalModelCalls, elapsed)
                || !budgetPolicy.TryReserveToolCall(budget, totalToolCalls, elapsed);
        }

        Boolean CanResumeApprovals(Int32 iteration)
        {
            if (iteration != startIteration || Options.PendingApprovals.Count == 0 || budget == null) return false;

            // 审批恢复执行的是上一轮已经由模型发起的挂起调用：只允许在模型额度恰好用尽时继续，
            // 工具额度与时长仍必须有余量；进入内层后仍会重新检查同一套守卫。
            return budget.MaxModelCalls > 0
                && totalModelCalls >= budget.MaxModelCalls
                && (budget.MaxDuration <= TimeSpan.Zero || Elapsed() < budget.MaxDuration)
                && (budget.MaxToolCalls <= 0 || totalToolCalls < budget.MaxToolCalls);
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
                    AgentId = Options.AgentId,
                    ConversationId = Options.ConversationId,
                    MaxIterations = maxIterations,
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
                    Budget = CloneBudget(budget),
                    ToolCallCounts = new Dictionary<String, Int32>(budgetLedger.CallCounts, StringComparer.Ordinal),
                    ConsecutiveFailureRounds = budgetLedger.Failure.ConsecutiveFailureRounds,
                    ConsecutiveErrorRounds = budgetLedger.Failure.ConsecutiveErrorRounds,
                    State = Options.State,
                    PendingApprovals = currentStep.ToolRun?.PendingApprovals?.ToList() ?? Options.PendingApprovals,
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

            if (IsBudgetExhausted() && !CanResumeApprovals(iteration))
            {
                var budgetStep = new TaskStep
                {
                    Iteration = iteration,
                    StopReason = TaskLoopStopReason.BudgetExhausted,
                    TotalModelCalls = totalModelCalls,
                    TotalToolCalls = totalToolCalls,
                    Elapsed = Elapsed(),
                };
                await SaveCheckpointAsync(iteration, budgetStep).ConfigureAwait(false);
                yield return budgetStep;
                yield break;
            }

            async Task<(TaskStep Step, Boolean Stop)> RunIterationAsync(Int32 current)
            {
                var response = await RunAgentAsync(messages, cancellationToken).ConfigureAwait(false);
                var output = response?.Text;
                var toolRun = (response as ChatResponse)?.ToolRun;
                if (toolRun != null)
                {
                    totalModelCalls += toolRun.ModelCalls;
                    totalToolCalls += toolRun.ToolCalls;
                    // 工具循环的完整工作消息（assistant tool_calls + tool 结果）是下一轮与审批恢复的真实上下文，
                    // 只保存外层消息会在恢复时找不到待审批调用所挂的 assistant 消息
                    if (toolRun.Messages is { Count: > 0 })
                        messages = toolRun.Messages.ToList();
                    // 已消费的旧待审批单不能带入下一轮重复执行；保留本次工具循环新产生的待审批单
                    Options.PendingApprovals = toolRun.PendingApprovals?.ToList() ?? [];
                }
                else
                {
                    // 自定义 RunAgent 或未进入工具循环的普通响应：一次返回视为一次模型调用
                    totalModelCalls++;
                }

                if (!output.IsNullOrEmpty())
                    messages.Add(new ChatMessage { Role = "assistant", Content = output });

                var currentStep = new TaskStep
                {
                    Iteration = current,
                    Output = output,
                    ToolRun = toolRun,
                    TotalModelCalls = totalModelCalls,
                    TotalToolCalls = totalToolCalls,
                    Elapsed = Elapsed(),
                };

                // 内层工具循环的终止原因优先决定任务是否继续：等待审批/取消/预算耗尽时不再调用评估器
                if (toolRun?.StopReason == ToolLoopStopReason.WaitingForApproval)
                {
                    currentStep.StopReason = TaskLoopStopReason.WaitingForApproval;
                    return (currentStep, true);
                }
                if (toolRun?.StopReason == ToolLoopStopReason.Cancelled)
                {
                    currentStep.StopReason = TaskLoopStopReason.Cancelled;
                    return (currentStep, true);
                }
                if (toolRun?.StopReason is ToolLoopStopReason.BudgetExhausted or ToolLoopStopReason.MaxConsecutiveErrors)
                {
                    currentStep.StopReason = TaskLoopStopReason.BudgetExhausted;
                    return (currentStep, true);
                }

                // 任务级预算在每轮返回后重新按累计值检查；达到上限即停止，不再发起下一轮或调用评估器
                if (IsBudgetExhausted())
                {
                    currentStep.StopReason = TaskLoopStopReason.BudgetExhausted;
                    return (currentStep, true);
                }

                var evaluation = await evaluator.EvaluateAsync(new TaskEvaluationContext
                {
                    Goal = goal,
                    Iteration = current,
                    Output = output,
                    Messages = messages,
                    ToolRun = toolRun,
                }, cancellationToken).ConfigureAwait(false);

                currentStep.Evaluation = evaluation;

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

    /// <summary>复制运行预算，避免检查点与内层运行共享可变配置引用</summary>
    /// <param name="budget">原预算，可为 null</param>
    /// <returns>预算副本；原值为 null 时返回 null</returns>
    private static RunBudget? CloneBudget(RunBudget? budget)
    {
        if (budget == null) return null;

        return new RunBudget
        {
            MaxModelCalls = budget.MaxModelCalls,
            MaxToolCalls = budget.MaxToolCalls,
            MaxDuration = budget.MaxDuration,
            MaxRepeatedCalls = budget.MaxRepeatedCalls,
            MaxConsecutiveErrorRounds = budget.MaxConsecutiveErrorRounds,
        };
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

/// <summary>LLM 评委评估器。用另一个模型判断本轮输出是否达成目标，适合主观任务</summary>
/// <remarks>
/// 评委返回的首行以 DONE/PASS/YES/完成/通过 开头视为完成，其余内容作为下一轮反馈。
/// 只建议用于无法用编译、测试等确定性信号判断的任务；确定性任务优先使用 <see cref="ProcessExitEvaluator"/>。
/// </remarks>
public class LlmJudgeEvaluator : ITaskEvaluator
{
    private readonly Func<String, String, CancellationToken, Task<String>> _judge;

    /// <summary>评委提示词。第一个参数是提示词，第二个参数是本轮输出</summary>
    public String Prompt { get; set; } = "判断下面的任务输出是否已经达成目标。只回答一行：DONE 或 CONTINUE + 原因。";

    /// <summary>使用评委委托构造</summary>
    /// <param name="judge">评委委托：输入提示词与本轮输出，返回判断文本</param>
    public LlmJudgeEvaluator(Func<String, String, CancellationToken, Task<String>> judge)
    {
        _judge = judge ?? throw new ArgumentNullException(nameof(judge));
    }

    /// <inheritdoc/>
    public async ValueTask<TaskEvaluation> EvaluateAsync(TaskEvaluationContext context, CancellationToken cancellationToken = default)
    {
        var output = context.Output ?? "";
        var verdict = await _judge(Prompt, output, cancellationToken).ConfigureAwait(false);
        var text = verdict?.Trim() ?? "";

        var firstLine = text.Split('\n')[0].Trim();
        var done = firstLine.StartsWith("DONE", StringComparison.OrdinalIgnoreCase)
            || firstLine.StartsWith("PASS", StringComparison.OrdinalIgnoreCase)
            || firstLine.StartsWith("YES", StringComparison.OrdinalIgnoreCase)
            || firstLine.StartsWith("完成", StringComparison.Ordinal)
            || firstLine.StartsWith("通过", StringComparison.Ordinal);

        if (done) return TaskEvaluation.Done(text);

        return TaskEvaluation.Continue(text.IsNullOrEmpty()
            ? "The judge did not confirm completion. Continue working toward the task goal."
            : text);
    }
}

/// <summary>组合评估器。把多个评估器组合成一个结论</summary>
public class CompositeEvaluator : ITaskEvaluator
{
    /// <summary>子评估器列表</summary>
    public IList<ITaskEvaluator> Evaluators { get; } = [];

    /// <summary>是否要求全部通过。true=全部完成才算完成；false=任一完成即完成。默认 true</summary>
    public Boolean RequireAll { get; set; } = true;

    /// <summary>使用子评估器构造</summary>
    /// <param name="evaluators">子评估器</param>
    public CompositeEvaluator(params ITaskEvaluator[] evaluators)
    {
        if (evaluators != null)
        {
            foreach (var evaluator in evaluators)
            {
                if (evaluator != null) Evaluators.Add(evaluator);
            }
        }
    }

    /// <inheritdoc/>
    public async ValueTask<TaskEvaluation> EvaluateAsync(TaskEvaluationContext context, CancellationToken cancellationToken = default)
    {
        if (Evaluators.Count == 0) return TaskEvaluation.Done("No evaluators configured");

        var results = new List<TaskEvaluation>(Evaluators.Count);
        foreach (var evaluator in Evaluators)
            results.Add(await evaluator.EvaluateAsync(context, cancellationToken).ConfigureAwait(false));

        if (RequireAll)
        {
            var failed = results.Where(r => !r.IsDone).ToList();
            if (failed.Count == 0) return TaskEvaluation.Done("All evaluators passed");

            var feedback = String.Join("\n", failed.Select(r => r.Feedback.IsNullOrEmpty() ? r.Reason : r.Feedback));
            return TaskEvaluation.Continue(feedback.IsNullOrEmpty() ? "One or more evaluators did not pass" : feedback);
        }

        var passed = results.FirstOrDefault(r => r.IsDone);
        if (passed != null) return TaskEvaluation.Done(passed.Reason);

        var allFeedback = String.Join("\n", results.Select(r => r.Feedback.IsNullOrEmpty() ? r.Reason : r.Feedback).Where(r => !r.IsNullOrEmpty()));
        return TaskEvaluation.Continue(allFeedback.IsNullOrEmpty() ? "No evaluator passed" : allFeedback);
    }
}
