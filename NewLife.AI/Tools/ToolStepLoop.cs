using System.Diagnostics;
using System.Runtime.CompilerServices;
using NewLife.AI.Agents;
using NewLife.AI.Clients;
using NewLife.AI.Handlers;
using NewLife.AI.Models;
using NewLife.AI.Services;
using NewLife.Collections;
using NewLife.Log;
using NewLife.Serialization;

namespace NewLife.AI.Tools;

/// <summary>工具步骤循环。注入多个 <see cref="IToolProvider"/> 的工具定义，并自动处理多轮工具调用回路</summary>
/// <remarks>
/// 工作流（非流式 / 流式统一）：
/// <list type="number">
/// <item>请求前，聚合所有 <see cref="Providers"/> 的工具定义与 <c>ChatOptions.Tools</c></item>
/// <item>调用内层客户端获取响应</item>
/// <item>若响应含 <c>tool_calls</c>，按工具名路由到对应 Provider 执行 <see cref="ExecuteToolAsync"/></item>
/// <item>循环重新调用模型，直到无更多工具调用（不设轮次上限；靠模型自然结束、取消与上下文守卫退出）</item>
/// </list>
/// 使用方式：
/// <code>
/// var client = provider.CreateClient(providerOptions)
///     .AsBuilder()
///     .UseTools(registry, mcpProvider)  // 多个 IToolProvider 按工具名路由
///     .Build();
/// </code>
/// </remarks>
/// <remarks>初始化工具对话客户端中间件</remarks>
/// <param name="innerClient">内层客户端</param>
/// <param name="providers">工具提供者列表（按工具名路由；未找到则抛 <see cref="InvalidOperationException"/>）</param>
public class ToolStepLoop(IChatClient innerClient, params IToolProvider[] providers) : DelegatingChatClient(innerClient), ILogFeature, ITracerFeature, IStepLoop
{
    #region 属性
    /// <summary>工具提供者列表（按工具名直接路由执行工具调用）</summary>
    public IReadOnlyList<IToolProvider> Providers { get; } = (providers ?? []).ToList().AsReadOnly();

    /// <summary>工具调用配置。仅用于读取显式运行预算，轮次与结果字符上限使用固定策略</summary>
    public IToolSetting? ToolSetting { get; set; }

    /// <summary>工具调用循环终止原因。对标 LangChain 结构化终止（AgentFinish/AgentAction）与
    /// OpenAI Agents SDK 的 run 终态，供上层结构化判断循环结束形态。循环内部各中断点在终止时赋值一次；
    /// 上层判断是否因轮次上限/上下文预算触发中断时，直接与本枚举对应值比较
    /// （如 <c>StopReason == ToolLoopStopReason.ContextLimit</c>），无需便捷布尔属性（2-属性简化收敛为单一枚举状态）</summary>
    /// <remarks>该属性是客户端实例上的最后一次快照。并发请求请优先读取响应上的 <see cref="ChatResponse.ToolRun"/>。</remarks>
    public ToolLoopStopReason StopReason { get; set; } = ToolLoopStopReason.Completed;

    /// <summary>最近一次工具循环的运行结果。并发场景请优先读取响应上的 <see cref="ChatResponse.ToolRun"/></summary>
    public ToolRunResult? LastRun { get; private set; }

    /// <summary>工具循环运行预算。为 null 时使用 <see cref="ToolSetting"/> 中的预算；都为空表示不限制</summary>
    public RunBudget? Budget { get; set; }

    /// <summary>任务级预算账本。由 <see cref="TaskLoop"/> 注入，用于跨外层轮次与审批恢复共享预算基线和重复调用状态</summary>
    internal ToolBudgetLedger? BudgetLedger { get; set; }

    /// <summary>同一逻辑轮次在审批恢复前已消耗的模型调用数；由宿主在恢复时传入，预算、步骤编号与运行结果据此续接</summary>
    public Int32 PriorModelCalls { get; set; }

    /// <summary>同一逻辑轮次在审批恢复前已消耗的工具调用数；由宿主在恢复时传入</summary>
    public Int32 PriorToolCalls { get; set; }

    /// <summary>同一逻辑轮次在审批恢复前已消耗的运行时长；由宿主在恢复时传入</summary>
    public TimeSpan PriorElapsed { get; set; }

    /// <summary>步骤预算策略。默认按运行时长、模型调用次数与工具调用总数上限判断</summary>
    public IStepBudgetPolicy BudgetPolicy { get; set; } = new StepBudgetPolicy();

    /// <summary>去重结果构造策略。默认生成占位、复用与重复失败三种结果</summary>
    public IStepToolResultFactory ToolResultFactory { get; set; } = new StepToolResultFactory();

    /// <summary>工具调用去重判定策略。默认同名同参一轮一次，show_* 跨轮一次，ask_user 豁免</summary>
    public IStepDeduplicationPolicy DedupPolicy { get; set; } = new StepDeduplicationPolicy();

    /// <summary>上下文折叠策略。默认把早期已消费工具步压缩为摘要，保留最近一组完整</summary>
    public IStepContextFoldPolicy ContextFoldPolicy { get; set; } = new StepContextFoldPolicy();

    /// <summary>连续失败处理策略。默认整轮全失败才计数，达阈值注入换思路提示，达预算上限终止循环</summary>
    public IStepFailurePolicy FailurePolicy { get; set; } = new StepFailurePolicy();

    /// <summary>工具审批提供者。设置后在每次工具执行前请求审批，未设置时直接执行</summary>
    public IToolApprovalProvider? ApprovalProvider { get; set; }

    /// <summary>可选工具审批策略。非空时优先于 <see cref="ApprovalProvider"/>，用于替换权限查询、当场审批与延迟审批单</summary>
    public IStepToolApprovalPolicy? ApprovalPolicy { get; set; }

    /// <summary>工具执行器。为空时使用内置执行器，按提供者路由、审批策略与熔断配置执行</summary>
    public IToolExecutor? ToolExecutor { get; set; }

    private IToolExecutor? _defaultToolExecutor;
    private IToolExecutor DefaultToolExecutor => _defaultToolExecutor ??= new ToolExecutor();

    /// <summary>是否延迟审批。开启后，需要审批的工具不等待结果，而是创建审批单并以 <see cref="ToolLoopStopReason.WaitingForApproval"/> 结束；
    /// 审批通过后把响应放入 <see cref="ApprovalResponses"/>、待审批单放入 <see cref="PendingApprovals"/> 再调用即可恢复</summary>
    public Boolean DeferApprovals { get; set; }

    /// <summary>待审批工具调用。恢复时由检查点传入，与工作消息中的 assistant(tool_calls) 按 <see cref="ToolApprovalRequest.ToolCallId"/> 配对</summary>
    public IList<ToolApprovalRequest> PendingApprovals { get; set; } = [];

    /// <summary>审批响应。恢复时由宿主传入，按 <see cref="ToolApprovalResponse.RequestId"/> 与待审批单匹配</summary>
    public IList<ToolApprovalResponse> ApprovalResponses { get; set; } = [];

    /// <summary>工具结果外部化存储。设置后超长结果会写盘，上下文只保留指针；未设置或保存失败时回退为头尾截断</summary>
    public IToolResultStorage? ResultStorage { get; set; }

    /// <summary>本次请求的工具可见性过滤集合。null 表示全量；空集合仅保留系统工具；非空集合保留系统工具 + 指定工具。
    /// 由 <see cref="ToolRequestComposer"/> 传入各 <see cref="IToolProvider.GetTools"/>，实现会话级工具范围控制</summary>
    public ISet<String>? SelectedTools { get; set; }

    private Int32 _failureThreshold = 5;
    /// <summary>单 Provider 熔断失败阈值。连续失败达此数后触发熔断（Open），请求将返回降级错误而非继续调用。默认 5；设为 0 或负数时自动回退为 5</summary>
    public Int32 FailureThreshold { get => _failureThreshold; set => _failureThreshold = value > 0 ? value : 5; }

    private Int32 _cooldownSeconds = 60;
    /// <summary>熔断冷却秒数。Open 状态持续此时长后允许一次 HalfOpen 探测，探测成功则恢复 Closed。默认 60</summary>
    public Int32 CooldownSeconds { get => _cooldownSeconds; set => _cooldownSeconds = value > 0 ? value : 60; }

    /// <summary>工具执行回调。每次工具调用完成后触发，供外部监听工具调用情况。回调异常不中断工具执行</summary>
    public Func<ToolCallEventArgs, Task>? OnToolExecuted { get; set; }

    /// <summary>工具循环观察者。承接检查点、制品登记等业务回调，异常只记日志不中断循环</summary>
    public IList<IToolLoopObserver> ToolObservers { get; } = [];

    private Int32 _escalationThreshold = 3;
    /// <summary>连续失败升级阈值。整轮工具调用连续失败达到此次数后，向 LLM 注入警告提示换思路。默认 3；设为 0 或负数时禁用升级检测</summary>
    public Int32 EscalationThreshold { get => _escalationThreshold; set => _escalationThreshold = value > 0 ? value : 3; }

    /// <summary>工具循环迭代回调。每轮工具执行完成后触发（在所有工具结果收集完毕、下轮 LLM 调用之前）。
    /// 回调参数包含当前迭代状态（轮次、累计 Token、工具调用历史），供外部做检查点持久化等操作。回调异常不中断循环。</summary>
    public Func<ToolLoopState, CancellationToken, Task>? OnLoopIteration { get; set; }

    /// <summary>工具开始执行前的回调。回调拿到与接下来传给工具的同一个上下文，可写入会话元数据；回调异常只记日志，不阻断执行</summary>
    public Func<String, String?, ToolCallContext, CancellationToken, Task>? OnToolStarting { get; set; }

    /// <summary>工具执行后回调。参数为工具名、参数 JSON 与原始结构化结果；回调异常不中断工具执行</summary>
    public Func<String, String?, IToolResult, CancellationToken, Task>? OnToolCompleted { get; set; }

    /// <summary>工具轮次结束回调。每轮工具结果写入消息后、下一次模型调用前触发；可向上下文消息追加下一轮提示。
    /// 与 <see cref="OnLoopIteration"/> 不同，本回调会被等待，适合注入工作便签、完成验证等必须影响下一轮请求的逻辑。</summary>
    public Func<ToolLoopTurnContext, CancellationToken, Task>? OnTurnEnd { get; set; }

    /// <summary>工具结果判定回调。任一本轮结果返回 true 时，在结果完整回传后停止循环（如 ask_user 超时）</summary>
    public Func<IToolResult, Boolean>? ShouldStopAfterTool { get; set; }

    /// <summary>需要人工审批时的回调。参数为包含待审批单与工作消息的运行结果，供宿主立即保存检查点</summary>
    public Func<ToolRunResult, CancellationToken, Task>? OnApprovalRequired { get; set; }

    #endregion

    #region 方法

    /// <summary>非流式对话完成。注入工具定义并自动处理工具调用回路</summary>
    /// <param name="request">内部对话请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    public override async Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));

        // 请求级状态随方法局部变量创建，不在共享客户端实例上保存，避免并发请求互相污染
        // 兼容属性只保留最后一次快照；并发调用请读取响应上的 ChatResponse.ToolRun
        StopReason = ToolLoopStopReason.Completed;
        var hasPendingApprovals = PendingApprovals.Count > 0;
        var state = new ToolStepRunState(BudgetLedger, PriorModelCalls, PriorToolCalls, PriorElapsed);
        request[ChatContextKeys.StepIndex] = hasPendingApprovals && state.PriorModelCalls > 0 ? state.PriorModelCalls - 1 : state.PriorModelCalls;
        var budget = ResolveBudget();
        var resultPipeline = CreateResultPipeline();
        var runGuard = CreateRunGuard();

        // 每次请求独占一份可写快照：后续装载只改快照，绝不修改调用方集合并避免并发请求互相污染
        var selectedTools = SnapshotSelectedTools(SelectedTools);
        state.SelectedTools = selectedTools;
        var requestComposer = new ToolRequestComposer(Providers, () => selectedTools, () => Tracer, WriteLog);
        var plan = requestComposer.CreatePlan(request);
        var definitionRequests = selectedTools == null ? null : new ToolDefinitionRequests(selectedTools, name => ToolNameHelper.Resolve(name, Providers));
        definitionRequests?.Update(plan.ProviderToolNames, plan.HiddenToolNames);
        if (plan.MergedTools.Count == 0)
        {
            request[ChatContextKeys.StepIndex] = hasPendingApprovals && state.PriorModelCalls > 0 ? state.PriorModelCalls - 1 : state.PriorModelCalls;
            return await InnerClient.GetResponseAsync(request, cancellationToken).ConfigureAwait(false);
        }

        var toolMap = plan.ToolMap;
        using var span = Tracer?.NewSpan($"ai:tool:loop");

        // 合并工具定义到选项（不修改调用方的原始选项）
        var workOptions = plan.Options;
        var workMessages = CloneWorkMessages(request.Messages);
        state.Messages = workMessages;
        state.InitialMessageCount = workMessages.Count;

        var toolsTokens = plan.ToolsTokens;

        // 工具更新投影：以首步工具表为基线，步骤间重新扫描提供者。旧工具定义不变且出现新增时统一追加到末尾；
        // 只有删除、同名定义变化或未命名/重复等结构异常才回退当前完整工具表并重建基线，提供者扫描重排不改变已发送顺序。
        // InHistory 只有协议客户端确认支持并命中模型白名单时才保持原生追加；否则由投影器降级为 AdditionOnly 并记录原因。
        var toolUpdateMode = workOptions.Capabilities?.ToolMode ?? ChatToolUpdateMode.FullList;
        var toolHistorySupport = ResolveToolHistorySupport(innerClient, request.Model ?? workOptions.Model);
        var toolBaseline = new List<ChatTool>(plan.MergedTools);
        var topLevelTools = new List<ChatTool>(plan.MergedTools);
        var declaredTools = new List<ChatTool>();
        // 进入新的工具循环时，上一次调用遗留的内部工具声明不再作为基线的一部分，清理后以当前完整工具表重新开始
        ToolHistoryHelper.RemoveToolAdditions(workMessages);
        void ApplyToolSetUpdate()
        {
            request[ChatContextKeys.ToolSetUpdate] = null;

            // 历史内声明若被折叠/截断丢失或位置非法，立即停用原生追加并回退顶层完整工具表，清理全部内部声明
            if (toolUpdateMode == ChatToolUpdateMode.InHistory && toolHistorySupport.Supported
                && !ToolHistoryHelper.IsValid(workMessages, topLevelTools, toolBaseline))
            {
                var fallbackUpdate = BuildHistoryFallbackUpdate(toolBaseline, topLevelTools);
                toolHistorySupport = ToolHistorySupport.Unsupported(ToolHistoryFallbackReasons.HistoryDeclarationsLost);
                topLevelTools = [.. toolBaseline];
                declaredTools.Clear();
                ToolHistoryHelper.RemoveToolAdditions(workMessages);
                workOptions.Tools = topLevelTools;
                toolsTokens = TokenEstimator.EstimateTokens(topLevelTools);
                request[ChatContextKeys.SendToolsTokens] = toolsTokens;
                request[ChatContextKeys.ToolSetUpdate] = fallbackUpdate;
                return;
            }

            var currentPlan = requestComposer.CreatePlan(request);
            var update = ToolSetProjector.Build(toolBaseline, currentPlan.MergedTools, toolUpdateMode, toolHistorySupport);
            if (update.Change is ToolSetChange.Unchanged or ToolSetChange.Initial) return;

            toolBaseline = [.. update.Tools];
            plan = currentPlan;
            toolMap = currentPlan.ToolMap;

            if (update.EffectiveMode == ChatToolUpdateMode.InHistory && update.Change == ToolSetChange.Append)
            {
                if (ToolHistoryHelper.CanAppendToolAddition(workMessages))
                {
                    // 原生历史内追加：顶层 tools 保持首轮基线不变，新增定义作为内部标记的 system 消息放到工具结果之后
                    declaredTools.AddRange(update.Added);
                    workOptions.Tools = topLevelTools;
                    workMessages.Add(ToolHistoryHelper.BuildAdditionMessage(update.Added));
                    // 以提供者当前顺序作为下一步变化比较基线，避免被移到末尾的新增工具在下一步被误判为工具重排；
                    // 对外记录的逻辑累计表仍按“顶层基线 + 已声明追加顺序”排列。
                    toolBaseline = [.. currentPlan.MergedTools];
                    var logicalTools = new List<ChatTool>(topLevelTools.Count + declaredTools.Count);
                    logicalTools.AddRange(topLevelTools);
                    logicalTools.AddRange(declaredTools);
                    update = new ToolSetUpdate
                    {
                        RequestedMode = update.RequestedMode,
                        EffectiveMode = update.EffectiveMode,
                        Change = update.Change,
                        Tools = logicalTools,
                        Added = update.Added,
                        Removed = update.Removed,
                        Changed = update.Changed,
                        Reordered = update.Reordered,
                        FallbackReason = update.FallbackReason,
                    };
                }
                else
                {
                    // 当前历史末尾不是 user/tool 结果（如配对修复丢弃了结果），不能合法追加 system 声明：
                    // 立即降级为顶层完整工具表并清理已有声明。
                    declaredTools.Clear();
                    topLevelTools = [.. update.Tools];
                    toolBaseline = [.. update.Tools];
                    workOptions.Tools = topLevelTools;
                    ToolHistoryHelper.RemoveToolAdditions(workMessages);
                    toolHistorySupport = ToolHistorySupport.Unsupported(ToolHistoryFallbackReasons.HistoryDeclarationsLost);
                    update = new ToolSetUpdate
                    {
                        RequestedMode = ChatToolUpdateMode.InHistory,
                        EffectiveMode = ChatToolUpdateMode.FullList,
                        Change = ToolSetChange.Reset,
                        Tools = topLevelTools,
                        Added = update.Added,
                        Removed = update.Removed,
                        Changed = update.Changed,
                        Reordered = update.Reordered,
                        FallbackReason = ToolHistoryFallbackReasons.HistoryDeclarationsLost,
                    };
                }
            }
            else
            {
                // Reset 或降级：回退当前完整顶层工具表，并清理历史中所有内部工具声明
                topLevelTools = [.. update.Tools];
                declaredTools.Clear();
                workOptions.Tools = topLevelTools;
                ToolHistoryHelper.RemoveToolAdditions(workMessages);
            }

            toolsTokens = TokenEstimator.EstimateTokens(topLevelTools);
            request[ChatContextKeys.SendToolsTokens] = toolsTokens;
            request[ChatContextKeys.ToolSetUpdate] = update;
        }

        IChatResponse response = null!;
        var iterations = 0;
        var executedAnyTool = false;
        var declaredEmptyToolRound = false;
        UsageDetails? accumulatedUsage = null;

        // 请求级跨轮去重集合（局部变量，天然隔离并发请求的共享状态）
        var sessionDedupKeys = new HashSet<String>(StringComparer.Ordinal);

        // 请求级去重复用缓存：同名同参工具首次执行结果，去重命中时复用给用户完整展示（局部变量，天然隔离并发请求）
        var dedupCache = new Dictionary<String, IToolResult>(StringComparer.Ordinal);

        // 从检查点恢复：先把已审批的待审批调用执行掉，仍有未审批项则继续等待
        if (await ResumePendingApprovalsAsync(workMessages, toolMap, definitionRequests, request, span, state, runGuard, resultPipeline, cancellationToken).ConfigureAwait(false))
        {
            var waitingRun = BuildRunResult(state, null);
            return AttachRunResult(new ChatResponse(), waitingRun);
        }

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // 运行预算检查：模型调用次数与总时长
            if (runGuard.IsModelBudgetExhausted(budget, state))
            {
                if (response == null)
                {
                    // 审批恢复可能已经执行并回填了工具结果，只是预算不允许再发起模型调用；此时应返回运行结果而不是当作入口异常
                    if (hasPendingApprovals)
                        return AttachRunResult(new ChatResponse(), BuildRunResult(state, null));
                    BuildRunResult(state, null);
                    throw new InvalidOperationException("The run budget was exhausted before the first model call");
                }
                break;
            }

            // 上下文窗口预算检查（Token 守卫）：工具结果逐轮累积进消息列表，超限时折叠/截断，仍超限中断循环
            if (runGuard.CheckContextLimit(workMessages, toolsTokens, request, state))
            {
                // 入口首次即超预算（尚未产生任何响应）：直接 break 会返回 null，下游 ChatResponse.From(null)
                // 读取 response.Id 抛 NRE——抛类型化异常，上层经 ChatErrorHelper 映射为 CONTEXT_TOO_LONG 友好错误
                if (response == null)
                {
                    if (hasPendingApprovals)
                        return AttachRunResult(new ChatResponse(), BuildRunResult(state, null));
                    BuildRunResult(state, null);
                    throw new ContextLengthExceededException(400, "Input exceeds the model context window budget; tool calls cannot be started");
                }
                break;
            }
            if (span != null) span.Value++;

            span?.AppendTag($"workMessages: {workMessages.Count}");
            // 并行工具执行后当前上下文可能残留已结束的工具 span，每轮调用内层模型前重新挂载 loop span
            if (span != null) DefaultSpan.Current = span;

            // 发送前兜底修复 assistant(tool_calls) 与 tool(result) 配对（宿主压缩/裁剪可能拆散）
            RepairWorkMessages(workMessages);
            if (definitionRequests != null && selectedTools != null)
            {
                foreach (var name in definitionRequests.Drain())
                    selectedTools.Add(name);
            }
            ApplyToolSetUpdate();
            workOptions.Items[ChatContextKeys.StepIndex] = state.PriorModelCalls + state.ModelCalls;
            state.ModelCalls++;
            response = await InnerClient.GetResponseAsync(ChatRequest.Create(workMessages, workOptions), cancellationToken).ConfigureAwait(false);

            // 累加每轮 LLM 调用的 Token 用量（N 次工具调用 = N+1 次 LLM 调用，每轮都有独立 Usage）
            accumulatedUsage = ToolUsageAccumulator.AccumulateResponseUsage(accumulatedUsage, response, workMessages, toolsTokens, state);

            // 从第一个 Choice 中获取工具调用
            var assistantMessage = response.Messages?.FirstOrDefault()?.Message;
            var toolCalls = assistantMessage?.ToolCalls;
            if (toolCalls == null || toolCalls.Count == 0)
            {
                // 某些网关只回 finish_reason=tool_calls 却不给工具调用；没有可执行调用时补一次无工具最终回答。
                declaredEmptyToolRound = response.Messages?.FirstOrDefault()?.FinishReason == FinishReason.ToolCalls;
                break;
            }
            ToolCallIdHelper.Ensure(toolCalls);

            var toolNames = String.Join(",", toolCalls.Where(t => t.Function?.Name != null).Select(t => t.Function!.Name));
            span?.AppendTag($"toolCalls: {toolNames}");

            // 客户端工具分流：只由客户端执行的轮次直接透传。混合轮次继续走下面的服务端执行路径，
            // 先把服务端调用执行完，再把剩下的客户端调用交出去；不能因为出现客户端工具就泄漏服务端调用。
            var clientCalls = toolCalls.Where(plan.IsClientToolCall).ToList();
            var serverCalls = toolCalls.Where(tc => !plan.IsClientToolCall(tc)).ToList();
            if (clientCalls.Count > 0 && serverCalls.Count == 0)
            {
                state.StopReason = ToolLoopStopReason.Passthrough;
                WriteLog("This turn contains only client-side tool calls; passing through: {0}", toolNames);
                break;
            }

            // 追加 assistant 消息（含工具调用，ToolCalls 浅拷贝隔离后续修改）
            // DeepSeek 思考模式要求：有工具调用时必须将 reasoning_content 一并回传，否则 API 返回 400
            workMessages.Add(new ChatMessage
            {
                Role = "assistant",
                Content = assistantMessage?.Content,
                ReasoningContent = assistantMessage?.ReasoningContent,
                ToolCalls = toolCalls.Select(tc => new ToolCall { Id = tc.Id, Type = tc.Type, Function = tc.Function }).ToList(),
                Items = ToolReplayItems.CopyFrom(assistantMessage?.Items),
            });

            // 延迟审批：本轮需要审批时不执行任何工具，保存待审批单并结束请求。
            // 客户端调用不由服务端审批，混合轮次只检查服务端那一份。
            if (await CreateDeferredApprovalsAsync(serverCalls, state, request, cancellationToken).ConfigureAwait(false))
            {
                await ToolLoopEventDispatcher.FireApprovalRequiredAsync(BuildRunResult(state, accumulatedUsage), cancellationToken, request, OnApprovalRequired, ToolObservers, WriteLog).ConfigureAwait(false);
                break;
            }

            executedAnyTool = true;

            // Phase 1：构造与 toolCalls 等长的任务数组，并行启动（Function 为 null 则坑位留 null，Phase 2 跳过）
            var dedupKeys = new HashSet<String>(StringComparer.Ordinal);
            var tasks = new Task<IToolResult>[toolCalls.Count];
            for (var i = 0; i < tasks.Length; i++)
            {
                var tc = toolCalls[i];
                if (tc.Function == null) continue;
                if (plan.IsClientToolCall(tc)) continue;

                // 去重/失败拦截命中：直接返回占位任务（不执行）；否则启动真实执行
                var skip = resultPipeline.TrySkipToolCall(tc, dedupKeys, sessionDedupKeys, state);
                if (skip != null)
                    tasks[i] = Task.FromResult(skip);
                else if (!runGuard.TryReserveToolCall(budget, state))
                {
                    state.RejectedCalls++;
                    tasks[i] = Task.FromResult<IToolResult>(ToolResultHelper.Error("TOOL_BUDGET_EXHAUSTED", L.T("The run budget for tool calls or duration is exhausted; this call was not executed.")));
                }
                else
                {
                    // 先建上下文再回调，回调中写入的会话信息，工具执行时能直接读到
                    var ctx = new ToolCallContext { Request = request, Response = response, ToolCallId = tc.Id, DefinitionRequests = definitionRequests };
                    await ToolLoopEventDispatcher.FireToolStartingAsync(tc.Function.Name, tc.Function.Arguments, ctx, cancellationToken, request, OnToolStarting, ToolObservers, WriteLog).ConfigureAwait(false);
                    tasks[i] = ExecuteToolAsync(tc.Function.Name, tc.Function.Arguments, toolMap, ctx, span, cancellationToken);
                }
            }

            // Phase 2：顺序 await 并处理结果（埋点与异常处理已在 ExecuteToolAsync 内完成，此处无需 try/catch）。
            // 去重复用/失败登记/回喂消息收敛于 CollectToolResult（返回值供流式产出 done 事件，同步忽略）
            var toolResults = new Dictionary<String, IToolResult>(StringComparer.OrdinalIgnoreCase);
            var roundSummaries = new List<ToolCallSummary>();
            var roundResults = new List<IToolResult>();
            for (var i = 0; i < tasks.Length; i++)
            {
                if (tasks[i] == null) continue;
                var tc = toolCalls[i];
                if (tc.Function == null) continue;

                var toolResult = await tasks[i].ConfigureAwait(false);
                roundResults.Add(toolResult);
                await ToolLoopEventDispatcher.FireToolCompletedAsync(tc.Function.Name, tc.Function.Arguments, toolResult, cancellationToken, request, OnToolCompleted, ToolObservers, WriteLog).ConfigureAwait(false);
                resultPipeline.CollectToolResult(workMessages, dedupCache, tc, toolResult, toolResults, roundSummaries, sessionDedupKeys, iterations + 1, request, state);
            }

            // 连续失败检测：整轮所有工具均失败时递增，任一成功则归零。达到升级阈值时注入警告消息
            runGuard.EvaluateFailureAndEscalate(roundSummaries, workMessages, state);

            // 工具结果主动停止（如 ask_user 超时）：结果已完整回传，不再发起下一轮模型调用
            if (ShouldStopAfterTool != null && roundResults.Any(ShouldStopAfterTool))
            {
                state.StopReason = ToolLoopStopReason.Cancelled;
                state.BudgetExhausted = true;
            }

            // 触发循环迭代回调（检查点持久化等），回调异常不中断循环
            ToolLoopEventDispatcher.FireLoopIteration(iterations, accumulatedUsage, state.Steps, cancellationToken, state, request, OnLoopIteration, ToolObservers, WriteLog);

            // 轮次结束回调：允许宿主注入工作便签/完成验证，影响下一次模型请求
            await ToolLoopEventDispatcher.FireTurnEndAsync(new ToolLoopTurnContext
            {
                Iteration = iterations + 1,
                Response = response,
                ToolCalls = toolCalls,
                ToolResults = roundSummaries,
                Messages = workMessages,
            }, cancellationToken, OnTurnEnd, WriteLog).ConfigureAwait(false);

            // 混合轮次：服务端调用已经执行并回填，但本轮仍欠客户端一份结果，不能继续向模型提问。
            // 对外只留下客户端调用；服务端调用和结果已经进入私有工作消息，网关可按需要保存。
            if (clientCalls.Count > 0 && state.StopReason == ToolLoopStopReason.Completed)
            {
                state.StopReason = ToolLoopStopReason.Passthrough;
                assistantMessage!.ToolCalls = clientCalls;
                response.Messages![0].FinishReason = FinishReason.ToolCalls;
                WriteLog("Mixed tool round: executed {0} server call(s), returning {1} client call(s)", serverCalls.Count, clientCalls.Count);
                break;
            }

            // 预算或连续错误硬上限已触发：本轮工具结果已完整回传，结束循环
            if (state.BudgetExhausted) break;

            // 若本轮所有工具结果均无 LLM 受众内容，继续循环无意义，直接退出
            if (toolCalls.All(call => call.Function?.Name is not null && !ToolResultPipeline.HasLlmAudience(toolResults, call.Function.Name))) break;

            // 记录已完成的工具轮次，供迭代回调和本轮结束回调使用；不设轮次上限。
            iterations++;
        }

        // 兜底：执行过工具但最终轮未产出正文（模型只输出思考/工具调用即结束），
        // 追加提示并移除工具声明，再做一次 LLM 调用强制产出最终回答（仅一次，防死循环；预算/上下文超限时不追加）
        if (ShouldForceFinalReply(state.StopReason, executedAnyTool || declaredEmptyToolRound, !response.Text.IsNullOrEmpty())
            && !cancellationToken.IsCancellationRequested
            // 兜底前再做一次预算守卫：最后一批工具结果追加后可能已逼近预算，追加提示前先折叠/截断；
            // 若仍无法降到预算内则放弃兜底（CheckContextLimit 已置 ContextLimit 终止原因）
            && !runGuard.CheckContextLimit(workMessages, toolsTokens, request, state)
            && !runGuard.IsModelBudgetExhausted(budget, state))
        {
            WriteLog("Final reply was empty; removing tools and forcing a final answer");
            PrepareForcedFinalRequest(workMessages);
            // 兜底调用前同样重挂 loop span（并行工具执行后当前上下文可能残留已结束的工具 span）
            if (span != null) DefaultSpan.Current = span;

            RepairWorkMessages(workMessages);
            var finalOptions = CreateForcedFinalOptions(requestComposer, request, state);
            // 工具声明移除后模型只能输出文字，避免最后一轮又返回一个无法执行的 tool_calls
            response = await InnerClient.GetResponseAsync(ChatRequest.Create(workMessages, finalOptions), cancellationToken).ConfigureAwait(false);
            accumulatedUsage = ToolUsageAccumulator.AccumulateResponseUsage(accumulatedUsage, response, workMessages, toolsTokens, state);
        }

        // 将所有轮次的 Token 用量累加值写回最终 response，供上层（如 InvokeLlmDirectAsync）使用
        if (accumulatedUsage != null) response.Usage = accumulatedUsage;

        var run = BuildRunResult(state, accumulatedUsage);
        return AttachRunResult(response, run);
    }

    /// <summary>流式对话完成。注入工具定义，流式执行多轮工具调用回路，对外透明</summary>
    /// <param name="request">内部对话请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    public override async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(
        IChatRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));

        // 请求级状态随方法局部变量创建，不在共享客户端实例上保存
        // 兼容属性只保留最后一次快照；并发调用请读取响应上的 ChatResponse.ToolRun
        StopReason = ToolLoopStopReason.Completed;
        var hasPendingApprovals = PendingApprovals.Count > 0;
        var state = new ToolStepRunState(BudgetLedger, PriorModelCalls, PriorToolCalls, PriorElapsed);
        request[ChatContextKeys.StepIndex] = hasPendingApprovals && state.PriorModelCalls > 0 ? state.PriorModelCalls - 1 : state.PriorModelCalls;
        var budget = ResolveBudget();
        var resultPipeline = CreateResultPipeline();
        var runGuard = CreateRunGuard();

        // 每次请求独占一份可写快照：后续装载只改快照，绝不修改调用方集合并避免并发请求互相污染
        var selectedTools = SnapshotSelectedTools(SelectedTools);
        state.SelectedTools = selectedTools;
        var requestComposer = new ToolRequestComposer(Providers, () => selectedTools, () => Tracer, WriteLog);
        var plan = requestComposer.CreatePlan(request);
        var definitionRequests = selectedTools == null ? null : new ToolDefinitionRequests(selectedTools, name => ToolNameHelper.Resolve(name, Providers));
        definitionRequests?.Update(plan.ProviderToolNames, plan.HiddenToolNames);
        if (plan.MergedTools.Count == 0)
        {
            request[ChatContextKeys.StepIndex] = hasPendingApprovals && state.PriorModelCalls > 0 ? state.PriorModelCalls - 1 : state.PriorModelCalls;
            await foreach (var chunk in InnerClient.GetStreamingResponseAsync(request, cancellationToken).ConfigureAwait(false))
                yield return chunk;
            yield break;
        }

        var toolMap = plan.ToolMap;
        using var span = Tracer?.NewSpan($"ai:tool:loop");

        // 合并工具定义到选项（不修改调用方的原始选项）
        var workOptions = plan.Options;
        var workMessages = CloneWorkMessages(request.Messages);
        state.Messages = workMessages;
        state.InitialMessageCount = workMessages.Count;

        var toolsTokens = plan.ToolsTokens;

        // 工具更新投影：步骤间重新扫描提供者；旧前缀定义不变时把新增工具统一放到末尾，删除或定义变化才回退完整工具表。
        // InHistory 只有协议客户端确认支持并命中模型白名单时才保持原生追加；否则由投影器降级为 AdditionOnly 并记录原因。
        var toolUpdateMode = workOptions.Capabilities?.ToolMode ?? ChatToolUpdateMode.FullList;
        var toolHistorySupport = ResolveToolHistorySupport(innerClient, request.Model ?? workOptions.Model);
        var toolBaseline = new List<ChatTool>(plan.MergedTools);
        var topLevelTools = new List<ChatTool>(plan.MergedTools);
        var declaredTools = new List<ChatTool>();
        // 进入新的工具循环时，上一次调用遗留的内部工具声明不再作为基线的一部分，清理后以当前完整工具表重新开始
        ToolHistoryHelper.RemoveToolAdditions(workMessages);
        void ApplyToolSetUpdate()
        {
            request[ChatContextKeys.ToolSetUpdate] = null;

            // 历史内声明若被折叠/截断丢失或位置非法，立即停用原生追加并回退顶层完整工具表，清理全部内部声明
            if (toolUpdateMode == ChatToolUpdateMode.InHistory && toolHistorySupport.Supported
                && !ToolHistoryHelper.IsValid(workMessages, topLevelTools, toolBaseline))
            {
                var fallbackUpdate = BuildHistoryFallbackUpdate(toolBaseline, topLevelTools);
                toolHistorySupport = ToolHistorySupport.Unsupported(ToolHistoryFallbackReasons.HistoryDeclarationsLost);
                topLevelTools = [.. toolBaseline];
                declaredTools.Clear();
                ToolHistoryHelper.RemoveToolAdditions(workMessages);
                workOptions.Tools = topLevelTools;
                toolsTokens = TokenEstimator.EstimateTokens(topLevelTools);
                request[ChatContextKeys.SendToolsTokens] = toolsTokens;
                request[ChatContextKeys.ToolSetUpdate] = fallbackUpdate;
                return;
            }

            var currentPlan = requestComposer.CreatePlan(request);
            var update = ToolSetProjector.Build(toolBaseline, currentPlan.MergedTools, toolUpdateMode, toolHistorySupport);
            if (update.Change is ToolSetChange.Unchanged or ToolSetChange.Initial) return;

            toolBaseline = [.. update.Tools];
            plan = currentPlan;
            toolMap = currentPlan.ToolMap;

            if (update.EffectiveMode == ChatToolUpdateMode.InHistory && update.Change == ToolSetChange.Append)
            {
                if (ToolHistoryHelper.CanAppendToolAddition(workMessages))
                {
                    // 原生历史内追加：顶层 tools 保持首轮基线不变，新增定义作为内部标记的 system 消息放到工具结果之后
                    declaredTools.AddRange(update.Added);
                    workOptions.Tools = topLevelTools;
                    workMessages.Add(ToolHistoryHelper.BuildAdditionMessage(update.Added));
                    // 以提供者当前顺序作为下一步变化比较基线，避免被移到末尾的新增工具在下一步被误判为工具重排；
                    // 对外记录的逻辑累计表仍按“顶层基线 + 已声明追加顺序”排列。
                    toolBaseline = [.. currentPlan.MergedTools];
                    var logicalTools = new List<ChatTool>(topLevelTools.Count + declaredTools.Count);
                    logicalTools.AddRange(topLevelTools);
                    logicalTools.AddRange(declaredTools);
                    update = new ToolSetUpdate
                    {
                        RequestedMode = update.RequestedMode,
                        EffectiveMode = update.EffectiveMode,
                        Change = update.Change,
                        Tools = logicalTools,
                        Added = update.Added,
                        Removed = update.Removed,
                        Changed = update.Changed,
                        Reordered = update.Reordered,
                        FallbackReason = update.FallbackReason,
                    };
                }
                else
                {
                    // 当前历史末尾不是 user/tool 结果（如配对修复丢弃了结果），不能合法追加 system 声明：
                    // 立即降级为顶层完整工具表并清理已有声明。
                    declaredTools.Clear();
                    topLevelTools = [.. update.Tools];
                    toolBaseline = [.. update.Tools];
                    workOptions.Tools = topLevelTools;
                    ToolHistoryHelper.RemoveToolAdditions(workMessages);
                    toolHistorySupport = ToolHistorySupport.Unsupported(ToolHistoryFallbackReasons.HistoryDeclarationsLost);
                    update = new ToolSetUpdate
                    {
                        RequestedMode = ChatToolUpdateMode.InHistory,
                        EffectiveMode = ChatToolUpdateMode.FullList,
                        Change = ToolSetChange.Reset,
                        Tools = topLevelTools,
                        Added = update.Added,
                        Removed = update.Removed,
                        Changed = update.Changed,
                        Reordered = update.Reordered,
                        FallbackReason = ToolHistoryFallbackReasons.HistoryDeclarationsLost,
                    };
                }
            }
            else
            {
                // Reset 或降级：回退当前完整顶层工具表，并清理历史中所有内部工具声明
                topLevelTools = [.. update.Tools];
                declaredTools.Clear();
                workOptions.Tools = topLevelTools;
                ToolHistoryHelper.RemoveToolAdditions(workMessages);
            }

            toolsTokens = TokenEstimator.EstimateTokens(topLevelTools);
            request[ChatContextKeys.SendToolsTokens] = toolsTokens;
            request[ChatContextKeys.ToolSetUpdate] = update;
        }

        UsageDetails? accumulatedUsage = null;
        var executedAnyTool = false;
        var emittedAnyChunk = false;

        // 请求级跨轮去重集合（局部变量，天然隔离并发请求的共享状态）
        var sessionDedupKeys = new HashSet<String>(StringComparer.Ordinal);

        // 请求级去重复用缓存：同名同参工具首次执行结果，去重命中时复用给用户完整展示（局部变量，天然隔离并发请求）
        var dedupCache = new Dictionary<String, IToolResult>(StringComparer.Ordinal);

        // 从检查点恢复：先把已审批的待审批调用执行掉，仍有未审批项则继续等待
        if (await ResumePendingApprovalsAsync(workMessages, toolMap, definitionRequests, request, span, state, runGuard, resultPipeline, cancellationToken).ConfigureAwait(false))
        {
            yield return new ChatResponse { ToolRun = BuildRunResult(state, accumulatedUsage) };
            yield break;
        }

        for (var iteration = 0; ; iteration++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // 运行预算检查：模型调用次数与总时长。尚未产生任何 chunk 时不额外补结果块，保持流式契约干净
            if (runGuard.IsModelBudgetExhausted(budget, state))
            {
                var exhaustedRun = BuildRunResult(state, accumulatedUsage);
                if (emittedAnyChunk || hasPendingApprovals)
                    yield return new ChatResponse { ToolRun = exhaustedRun };
                yield break;
            }

            // 上下文窗口预算检查（Token 守卫）：工具结果逐轮累积进消息列表，超限时折叠/截断，仍超限中断循环
            if (runGuard.CheckContextLimit(workMessages, toolsTokens, request, state))
            {
                var limitedRun = BuildRunResult(state, accumulatedUsage);
                if (emittedAnyChunk || hasPendingApprovals)
                    yield return new ChatResponse { ToolRun = limitedRun };
                yield break;
            }
            if (span != null) span.Value++;

            var round = new ToolStreamRoundAccumulator(MergeChunkUsage);
            var toolCalls = round.ToolCalls;

            span?.AppendTag($"workMessages: {workMessages.Count}");
            // async iterator 跨 yield 不保留 AsyncLocal：本方法首段设置的 ai:tool:loop 上下文在首个 chunk 后失效，
            // 每轮发起内层模型流式调用前重新挂载，使各轮 ai:Streaming:{model} 都正确成为 ai:tool:loop 的子级
            if (span != null) DefaultSpan.Current = span;

            // 发送前兜底修复 assistant(tool_calls) 与 tool(result) 配对（宿主压缩/裁剪可能拆散）
            RepairWorkMessages(workMessages);
            if (definitionRequests != null && selectedTools != null)
            {
                foreach (var name in definitionRequests.Drain())
                    selectedTools.Add(name);
            }
            ApplyToolSetUpdate();
            workOptions.Items[ChatContextKeys.StepIndex] = state.PriorModelCalls + iteration;
            state.ModelCalls++;
            await foreach (var chunk in InnerClient.GetStreamingResponseAsync(ChatRequest.Create(workMessages, workOptions, stream: true), cancellationToken).ConfigureAwait(false))
            {
                var earlyEvents = round.Observe(chunk);
                if (earlyEvents != null)
                {
                    foreach (var earlyEvent in earlyEvents)
                    {
                        emittedAnyChunk = true;
                        yield return new ChatResponse { ToolCallEvents = [earlyEvent with { IsInternal = true }] };
                    }
                }

                // 始终透传原始 chunk，不做任何抑制
                emittedAnyChunk = true;
                yield return chunk;

                // 尽早原则：多轮场景下（有历史轮累计量），每个含 Usage 的 chunk 后
                // 立即追加一个运行时累计总量 chunk，让消费方随时能获取到正确的跨轮累计值
                if (chunk.Usage != null && accumulatedUsage != null)
                    yield return new ChatResponse { Usage = accumulatedUsage.Add(round.Usage!) };
            }

            // 跨轮 Token 累加：将本轮 Usage 加到全局累加值。
            // 部分本地 OpenAI 兼容网关不支持 stream_options.include_usage，整轮无 Usage，
            // 此时按请求消息与输出文本估算，保证前端仍能展示 Token 消耗（标记 Estimated）
            var usageEstimated = round.TryEstimateUsage(workMessages, toolsTokens);
            accumulatedUsage = ToolUsageAccumulator.AccumulateUsage(accumulatedUsage, round.Usage, workMessages, state);

            // 已流式累积到工具调用即为工具回合：少数网关整个回合只补发 finish_reason=stop（从不发送 tool_calls），
            // 若再按 finish_reason 判定，会把该轮的中间叙述误当最终答案提前收尾，工具也不会执行。
            // 与非流式路径一致：只看是否收到工具调用
            var isToolRound = toolCalls.Count > 0 || round.FinishReason.EqualIgnoreCase("tool_calls");
            var declaredEmptyToolRound = toolCalls.Count == 0 && round.FinishReason.EqualIgnoreCase("tool_calls");

            if (!isToolRound || toolCalls.Count == 0)
            {
                var roundText = round.TakeContent();
                round.ReleaseBuffers();

                // 与非流式对齐：执行过工具但最终正文为空时，在预算/上下文/取消守卫允许下做一次无工具最终回答
                if (ShouldForceFinalReply(state.StopReason, executedAnyTool || declaredEmptyToolRound, !roundText.IsNullOrEmpty())
                    && !cancellationToken.IsCancellationRequested
                    && !runGuard.CheckContextLimit(workMessages, toolsTokens, request, state)
                    && !runGuard.IsModelBudgetExhausted(budget, state))
                {
                    WriteLog("Final reply was empty; removing tools and forcing a final answer");
                    PrepareForcedFinalRequest(workMessages);
                    if (span != null) DefaultSpan.Current = span;
                    RepairWorkMessages(workMessages);

                    var finalOptions = CreateForcedFinalOptions(requestComposer, request, state);
                    var finalRound = new ToolStreamRoundAccumulator(MergeChunkUsage);
                    await foreach (var chunk in InnerClient.GetStreamingResponseAsync(
                        ChatRequest.Create(workMessages, finalOptions, stream: true), cancellationToken).ConfigureAwait(false))
                    {
                        emittedAnyChunk = true;
                        finalRound.Observe(chunk);
                        yield return chunk;
                    }

                    finalRound.TryEstimateUsage(workMessages, 0);
                    accumulatedUsage = ToolUsageAccumulator.AccumulateUsage(accumulatedUsage, finalRound.Usage, workMessages, state);
                    finalRound.ReleaseBuffers();
                    if (accumulatedUsage != null)
                        yield return new ChatResponse { Usage = accumulatedUsage };
                    yield return new ChatResponse { ToolRun = BuildRunResult(state, accumulatedUsage) };
                    yield break;
                }

                // 估算兜底：本轮没有真实 Usage chunk，补发累计总量，否则上层收不到 Token 统计。
                // 兜底：最终轮无 Usage chunk 但存在历史轮（极少见），补发累计总量
                if ((usageEstimated || round.Usage == null) && accumulatedUsage != null)
                    yield return new ChatResponse { Usage = accumulatedUsage };
                yield return new ChatResponse { ToolRun = BuildRunResult(state, accumulatedUsage) };
                yield break;
            }
            ToolCallIdHelper.Ensure(toolCalls);

            var toolNames = String.Join(",", toolCalls.Where(t => t.Function?.Name != null).Select(t => t.Function!.Name));
            span?.AppendTag($"toolCalls: {toolNames}");

            // 只有客户端调用的轮次直接透传。混合轮次先执行服务端调用，再把客户端调用补发出去；
            // 服务端工具事件仍标记为内部事件，协议层不会把它们当成客户端待执行调用。
            var clientCalls = toolCalls.Where(plan.IsClientToolCall).ToList();
            var serverCalls = toolCalls.Where(tc => !plan.IsClientToolCall(tc)).ToList();
            if (clientCalls.Count > 0 && serverCalls.Count == 0)
            {
                round.ReleaseBuffers();
                state.StopReason = ToolLoopStopReason.Passthrough;
                WriteLog("This turn contains only client-side tool calls; passing through: {0}", toolNames);
                foreach (var tc in toolCalls)
                {
                    if (tc.Function == null) continue;
                    var args = tc.Function.Arguments.IsNullOrEmpty() ? "{}" : tc.Function.Arguments;
                    yield return new ChatResponse { ToolCallEvents = [new ToolCallEventInfo("start", tc.Id, tc.Function.Name, args)] };
                    yield return new ChatResponse { ToolCallEvents = [new ToolCallEventInfo("done", tc.Id, tc.Function.Name, args)] };
                }
                if ((usageEstimated || round.Usage == null) && accumulatedUsage != null)
                    yield return new ChatResponse { Usage = accumulatedUsage };
                yield return new ChatResponse { ToolRun = BuildRunResult(state, accumulatedUsage) };
                yield break;
            }

            // 追加 assistant 消息（含工具调用）
            // 防御：空 arguments 替换为 "{}"，避免 liteLLM/DashScope 因 function.arguments 为空字符串返回 400
            foreach (var tc in toolCalls)
            {
                if (tc.Function != null && tc.Function.Arguments.IsNullOrEmpty())
                    tc.Function.Arguments = "{}";
            }

            var assistantContent = round.TakeContent();
            var assistantReasoning = round.TakeReasoning();

            // 构建本轮聚合响应，供工具上下文访问（流式下每轮由多个 chunk 拼合，工具通过 ToolCallContext.Response 读取本轮模型输出）
            var roundResponse = round.BuildRoundResponse();

            // 追加 assistant 消息（思考签名/redacted_thinking/Gemini 思考签名按白名单回传，ToolCalls 浅拷贝隔离后续修改）
            workMessages.Add(new ChatMessage
            {
                Role = "assistant",
                Content = assistantContent,
                ReasoningContent = assistantReasoning,
                ToolCalls = toolCalls.Select(tc => new ToolCall { Id = tc.Id, Type = tc.Type, Function = tc.Function }).ToList(),
                Items = ToolReplayItems.CopyFrom(round.ReplayItems),
            });

            // 延迟审批只检查服务端调用；客户端调用不由服务端审批。
            if (await CreateDeferredApprovalsAsync(serverCalls, state, request, cancellationToken).ConfigureAwait(false))
            {
                var pendingRun = BuildRunResult(state, accumulatedUsage);
                await ToolLoopEventDispatcher.FireApprovalRequiredAsync(pendingRun, cancellationToken, request, OnApprovalRequired, ToolObservers, WriteLog).ConfigureAwait(false);
                yield return new ChatResponse { ToolRun = pendingRun };
                yield break;
            }

            executedAnyTool = true;

            // 同轮去重：同名同参工具调用只执行第一次（ask_user 豁免）
            var dedupKeys = new HashSet<String>(StringComparer.Ordinal);
            var tasks = new Task<IToolResult>[toolCalls.Count];

            // Step 1: yield start 事件并并行启动工具任务。
            // 始终发送含完整 arguments 的 start 事件（流式阶段的 earlyStart 仅作 UX 预览，此处补充完整参数）。
            // CoreStreamAsync 层会按 toolCallId 去重：已存在则更新 Arguments，不追加重复条目。
            for (var i = 0; i < toolCalls.Count; i++)
            {
                var tc = toolCalls[i];
                if (tc.Function == null) continue;
                if (plan.IsClientToolCall(tc)) continue;

                // 去重/失败拦截命中：返回占位任务且不 yield start（前端不渲染重复卡片）
                var skip = resultPipeline.TrySkipToolCall(tc, dedupKeys, sessionDedupKeys, state);
                if (skip != null)
                {
                    tasks[i] = Task.FromResult(skip);
                    continue;
                }

                // 预算不足：不执行，回一个错误结果保持调用-结果配对，循环在本轮结束后停止
                if (!runGuard.TryReserveToolCall(budget, state))
                {
                    state.RejectedCalls++;
                    tasks[i] = Task.FromResult<IToolResult>(ToolResultHelper.Error("TOOL_BUDGET_EXHAUSTED", L.T("The run budget for tool calls or duration is exhausted; this call was not executed.")));
                    continue;
                }

                // 真实执行：先发含完整 Arguments 的 start 事件再启动任务（固定裁剪仅控制发给 AI 的内容长度，
                // 前端 ToolCallBadge 展示、ask_user 解析问题组都需要完整参数，不截断）
                // 上下文只建一次，先交给回调写会话信息；start 事件仍使用回调之后才产出的完整参数
                var ctx = new ToolCallContext { Request = request, Response = roundResponse, ToolCallId = tc.Id, DefinitionRequests = definitionRequests };
                await ToolLoopEventDispatcher.FireToolStartingAsync(tc.Function.Name, tc.Function.Arguments, ctx, cancellationToken, request, OnToolStarting, ToolObservers, WriteLog).ConfigureAwait(false);
                yield return new ChatResponse
                {
                    ToolCallEvents = [new ToolCallEventInfo("start", tc.Id, tc.Function.Name, tc.Function.Arguments, IsInternal: true)]
                };

                tasks[i] = ExecuteToolAsync(tc.Function.Name, tc.Function.Arguments, toolMap, ctx, span, cancellationToken);
            }

            // Step 2: 按序 await（埋点与异常处理已在 ExecuteToolAsync 内完成，此处无需 try/catch）。
            // 每个工具结果经 CollectToolResult 处理后立即产出事件，保持"每工具完成即时报到"的实时性
            var toolResults = new Dictionary<String, IToolResult>(StringComparer.OrdinalIgnoreCase);
            var roundSummaries = new List<ToolCallSummary>();
            var roundResults = new List<IToolResult>();
            for (var i = 0; i < toolCalls.Count; i++)
            {
                var tc = toolCalls[i];
                if (tasks[i] == null) continue;
                if (tc.Function == null) continue;

                var toolResult = await tasks[i].ConfigureAwait(false);
                roundResults.Add(toolResult);
                await ToolLoopEventDispatcher.FireToolCompletedAsync(tc.Function.Name, tc.Function.Arguments, toolResult, cancellationToken, request, OnToolCompleted, ToolObservers, WriteLog).ConfigureAwait(false);
                var evt = resultPipeline.CollectToolResult(workMessages, dedupCache, tc, toolResult, toolResults, roundSummaries, sessionDedupKeys, iteration + 1, request, state);
                if (evt != null)
                    yield return new ChatResponse { ToolCallEvents = [evt with { IsInternal = true }] };
            }

            // 连续失败检测：整轮所有工具均失败时递增，任一成功则归零。达到升级阈值时注入警告消息
            runGuard.EvaluateFailureAndEscalate(roundSummaries, workMessages, state);

            // 工具结果主动停止（如 ask_user 超时）：结果已完整回传，不再发起下一轮模型调用
            if (ShouldStopAfterTool != null && roundResults.Any(ShouldStopAfterTool))
            {
                state.StopReason = ToolLoopStopReason.Cancelled;
                state.BudgetExhausted = true;
            }

            // 触发循环迭代回调（检查点持久化等），回调异常不中断循环
            ToolLoopEventDispatcher.FireLoopIteration(iteration, accumulatedUsage, state.Steps, cancellationToken, state, request, OnLoopIteration, ToolObservers, WriteLog);

            // 轮次结束回调：允许宿主注入工作便签/完成验证，影响下一次模型请求
            await ToolLoopEventDispatcher.FireTurnEndAsync(new ToolLoopTurnContext
            {
                Iteration = iteration + 1,
                Response = roundResponse,
                ToolCalls = toolCalls,
                ToolResults = roundSummaries,
                Messages = workMessages,
            }, cancellationToken, OnTurnEnd, WriteLog).ConfigureAwait(false);

            // 混合轮：服务端结果已经写回工作消息。把客户端调用作为公开事件交出后结束本次响应，
            // 不继续请求模型，也不把服务端工具帧交给客户端。
            if (clientCalls.Count > 0 && state.StopReason == ToolLoopStopReason.Completed)
            {
                state.StopReason = ToolLoopStopReason.Passthrough;
                round.ReleaseBuffers();
                WriteLog("Mixed tool round: executed {0} server call(s), returning {1} client call(s)", serverCalls.Count, clientCalls.Count);
                foreach (var tc in clientCalls)
                {
                    if (tc.Function == null) continue;
                    var args = tc.Function.Arguments.IsNullOrEmpty() ? "{}" : tc.Function.Arguments;
                    yield return new ChatResponse { ToolCallEvents = [new ToolCallEventInfo("start", tc.Id, tc.Function.Name, args)] };
                    yield return new ChatResponse { ToolCallEvents = [new ToolCallEventInfo("done", tc.Id, tc.Function.Name, args)] };
                }
                if ((usageEstimated || round.Usage == null) && accumulatedUsage != null)
                    yield return new ChatResponse { Usage = accumulatedUsage };
                yield return new ChatResponse { ToolRun = BuildRunResult(state, accumulatedUsage) };
                yield break;
            }

            // 预算或连续错误硬上限已触发：本轮工具结果已完整回传，结束循环
            if (state.BudgetExhausted)
            {
                yield return new ChatResponse { ToolRun = BuildRunResult(state, accumulatedUsage) };
                yield break;
            }

            // 若本轮所有工具结果均无 LLM 受众内容，继续循环无意义，直接退出
            if (toolCalls.All(call => call.Function?.Name is not null && !ToolResultPipeline.HasLlmAudience(toolResults, call.Function.Name)))
            {
                var audienceRoundText = round.TakeContent();
                round.ReleaseBuffers();
                // 与非流式一致：执行过工具但最后没有可交模型的正文时，补一次无工具最终回答。
                if (ShouldForceFinalReply(state.StopReason, executedAnyTool, !audienceRoundText.IsNullOrEmpty())
                    && !cancellationToken.IsCancellationRequested
                    && !runGuard.CheckContextLimit(workMessages, toolsTokens, request, state)
                    && !runGuard.IsModelBudgetExhausted(budget, state))
                {
                    WriteLog("All tool results are user-only; forcing a final answer without tools");
                    PrepareForcedFinalRequest(workMessages);
                    if (span != null) DefaultSpan.Current = span;
                    RepairWorkMessages(workMessages);

                    var finalOptions = CreateForcedFinalOptions(requestComposer, request, state);
                    var finalRound = new ToolStreamRoundAccumulator(MergeChunkUsage);
                    await foreach (var chunk in InnerClient.GetStreamingResponseAsync(
                        ChatRequest.Create(workMessages, finalOptions, stream: true), cancellationToken).ConfigureAwait(false))
                    {
                        emittedAnyChunk = true;
                        finalRound.Observe(chunk);
                        yield return chunk;
                    }

                    finalRound.TryEstimateUsage(workMessages, 0);
                    accumulatedUsage = ToolUsageAccumulator.AccumulateUsage(accumulatedUsage, finalRound.Usage, workMessages, state);
                    finalRound.ReleaseBuffers();
                    if (accumulatedUsage != null)
                        yield return new ChatResponse { Usage = accumulatedUsage };
                    yield return new ChatResponse { ToolRun = BuildRunResult(state, accumulatedUsage) };
                    yield break;
                }
                yield return new ChatResponse { ToolRun = BuildRunResult(state, accumulatedUsage) };
                yield break;
            }
            // 继续下一轮（下一轮流的 chunk 透传给调用方）
        }
        // 超过最大轮次：StopReason 已在循环头置位，退出（调用方已收到全部 chunk）
    }

    #endregion

    #region 辅助

    /// <summary>复制调用方的工具选择集合为本次请求独占的可写快照</summary>
    /// <param name="selected">调用方传入的工具选择集合，可为 null 或只读实现</param>
    /// <returns>可写的集合副本；调用方为 null 时返回 null（全量模式）</returns>
    private static HashSet<String>? SnapshotSelectedTools(ISet<String>? selected)
    {
        if (selected == null) return null;

        // 保留 HashSet 调用方的比较规则；其他集合按工具名惯例使用大小写不敏感副本
        return selected is HashSet<String> set
            ? new HashSet<String>(selected, set.Comparer)
            : new HashSet<String>(selected, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>判断是否需要在工具轮之后做一次无工具最终回答</summary>
    /// <param name="stopReason">当前循环终止原因</param>
    /// <param name="executedAnyTool">本次运行是否执行过工具轮</param>
    /// <param name="hasText">最近一轮模型响应是否已有正文</param>
    /// <returns>预算、上下文与取消守卫之外的条件是否满足</returns>
    private static Boolean ShouldForceFinalReply(ToolLoopStopReason stopReason, Boolean executedAnyTool, Boolean hasText)
    {
        if (!executedAnyTool) return false;

        // 正常终局但正文为空时兜底，追加一次无工具最终回答
        return !hasText && stopReason == ToolLoopStopReason.Completed;
    }

    /// <summary>追加最终回答提示并清理历史内工具声明，供流式与非流式强制回答共用</summary>
    /// <param name="workMessages">待发送的工作消息列表（就地修改）</param>
    private static void PrepareForcedFinalRequest(List<ChatMessage> workMessages)
    {
        workMessages.Add(new ChatMessage
        {
            Role = "user",
            Content = L.T("[System] Based on the tool results above, give the final answer directly. Do not call any more tools.")
        });
        // 最后一轮移除工具声明后，历史内工具声明也必须一并清理，否则模型仍可调用已移除的工具
        ToolHistoryHelper.RemoveToolAdditions(workMessages);
    }

    /// <summary>构建无工具最终回答请求选项并计入一次模型调用</summary>
    /// <param name="requestComposer">当前请求的选项构造器</param>
    /// <param name="request">原始请求，用于复制采样等参数</param>
    /// <param name="state">本次运行状态</param>
    /// <param name="stepIndex">可选步骤编号；未提供时使用已发起的模型调用次数</param>
    /// <returns>不携带工具声明的请求选项</returns>
    private static ChatOptions CreateForcedFinalOptions(ToolRequestComposer requestComposer, IChatRequest request, ToolStepRunState state, Int32? stepIndex = null)
    {
        var finalOptions = requestComposer.CreateOptionsWithoutTools(request);
        finalOptions.Items[ChatContextKeys.StepIndex] = stepIndex ?? state.PriorModelCalls + state.ModelCalls;
        state.ModelCalls++;
        return finalOptions;
    }

    /// <summary>解析本次运行预算。客户端属性优先，其次读取 <see cref="ToolSetting"/> 实现上的预算</summary>
    private RunBudget? ResolveBudget() => Budget ?? (ToolSetting as IToolRunBudgetSetting)?.Budget;

    /// <summary>创建读取当前实例策略与配置的结果处理协作者；不缓存配置值</summary>
    private ToolResultPipeline CreateResultPipeline()
        => new(() => DedupPolicy, () => ToolResultFactory, () => ResultStorage, ResolveBudget, WriteLog, ResolveToolSemantics);

    /// <summary>读取工具声明语义（ReadOnly/Destructive/Idempotent）；提供者未声明时采用默认的可幂等重试语义</summary>
    /// <param name="toolName">工具名称</param>
    /// <returns>工具执行语义</returns>
    private ToolExecutionSemantics ResolveToolSemantics(String toolName)
    {
        foreach (var provider in Providers)
        {
            if (provider is IToolSemanticsProvider resolver && resolver.GetToolSemantics(toolName) is { } semantics)
                return semantics;
        }
        return ToolExecutionSemantics.Default;
    }

    /// <summary>创建读取当前实例策略与配置的运行守卫；不缓存配置值</summary>
    private ToolRunGuard CreateRunGuard()
        => new(() => BudgetPolicy, () => FailurePolicy, () => ContextFoldPolicy, () => EscalationThreshold, ResolveBudget, WriteLog);

    /// <summary>把本次运行状态固化为结果对象，并同步兼容属性</summary>
    private ToolRunResult BuildRunResult(ToolStepRunState state, UsageDetails? usage)
    {
        var result = new ToolRunResult
        {
            StopReason = state.StopReason,
            ModelCalls = state.PriorModelCalls + state.ModelCalls,
            ToolCalls = state.PriorToolCalls + state.ToolCalls,
            RejectedCalls = state.RejectedCalls,
            Usage = usage,
            Elapsed = state.Watch.Elapsed,
            Steps = state.Steps,
            Messages = state.Messages ?? [],
            InitialMessageCount = state.InitialMessageCount,
            PendingApprovals = state.PendingApprovals,
            SelectedTools = state.SelectedTools?.ToList(),
        };

        LastRun = result;
        StopReason = state.StopReason;
        return result;
    }

    /// <summary>把运行结果附加到响应上，供调用方按请求读取</summary>
    private static IChatResponse AttachRunResult(IChatResponse response, ToolRunResult run)
    {
        var cr = response as ChatResponse ?? ChatResponse.From(response);
        cr.ToolRun = run;
        return cr;
    }

    /// <summary>恢复待审批工具调用。按审批响应执行或拒绝，已执行的调用写入 tool 消息；仍有未审批项时返回 true</summary>
    private async Task<Boolean> ResumePendingApprovalsAsync(
        List<ChatMessage> workMessages,
        Dictionary<String, IToolProvider> toolMap,
        ToolDefinitionRequests? definitionRequests,
        IChatRequest request,
        ISpan? span,
        ToolStepRunState state,
        ToolRunGuard runGuard,
        ToolResultPipeline resultPipeline,
        CancellationToken cancellationToken)
    {
        if (PendingApprovals.Count == 0) return false;

        state.PendingApprovals.AddRange(PendingApprovals);
        PendingApprovals = [];

        // 待审批调用必须挂在最后一条 assistant(tool_calls) 消息上
        var assistant = workMessages.LastOrDefault(m => m.Role.EqualIgnoreCase("assistant") && m.ToolCalls is { Count: > 0 });
        if (assistant?.ToolCalls == null)
        {
            state.PendingApprovals.Clear();
            return false;
        }

        // 同一轮里任一待审批调用尚未收到响应时整轮继续等待，避免先执行一部分造成工具结果顺序错乱
        foreach (var pending in state.PendingApprovals)
        {
            var approval = FindApprovalResponse(ApprovalResponses, pending);
            if (approval == null)
            {
                state.StopReason = ToolLoopStopReason.WaitingForApproval;
                state.BudgetExhausted = true;
                return true;
            }
        }

        var toolResults = new Dictionary<String, IToolResult>(StringComparer.OrdinalIgnoreCase);
        var roundSummaries = new List<ToolCallSummary>();
        var dedupCache = new Dictionary<String, IToolResult>(StringComparer.Ordinal);
        var sessionDedupKeys = new HashSet<String>(StringComparer.Ordinal);
        var dedupKeys = new HashSet<String>(StringComparer.Ordinal);
        var usedLegacyPending = new HashSet<ToolApprovalRequest>();

        // 按 assistant.tool_calls 原顺序补齐整轮结果：待审批调用按批复执行，同轮无需审批的调用也要执行并回填
        foreach (var tc in assistant.ToolCalls)
        {
            if (tc.Function == null) continue;

            var name = tc.Function.Name;
            var args = tc.Function.Arguments;
            var resolvedName = ToolNameHelper.Resolve(name ?? "", Providers);
            var pending = state.PendingApprovals.FirstOrDefault(p => p.ToolCallId == tc.Id);
            // 旧检查点可能没有 ToolCallId：只在恰好匹配到一个调用时按名称回找，避免同轮多个同目标调用配错参数
            if (pending == null)
            {
                var matches = state.PendingApprovals.Where(p => p.ToolCallId.IsNullOrEmpty()
                    && !usedLegacyPending.Contains(p)
                    && (p.ToolName == name || p.ToolName == resolvedName
                        || ToolNameHelper.Resolve(p.ToolName, Providers) == resolvedName)).ToList();
                if (matches.Count == 1)
                {
                    pending = matches[0];
                    usedLegacyPending.Add(pending);
                }
            }

            var approval = pending == null ? null : FindApprovalResponse(ApprovalResponses, pending);
            if (pending != null && approval == null)
            {
                state.PendingApprovals.Clear();
                state.PendingApprovals.Add(pending);
                state.StopReason = ToolLoopStopReason.WaitingForApproval;
                state.BudgetExhausted = true;
                return true;
            }

            String? argumentMismatchMessage = null;
            // 审批单必须与实际调用一致：恢复时重新解析调度目标，避免批准的与执行的不是同一个工具
            if (approval is { Approved: true } && pending != null)
            {
                var pendingTarget = ToolNameHelper.Resolve(pending.ToolName, Providers);
                if (!pending.ToolName.IsNullOrEmpty()
                    && !pending.ToolName.EqualIgnoreCase(name!)
                    && !pending.ToolName.EqualIgnoreCase(resolvedName)
                    && !pendingTarget.EqualIgnoreCase(resolvedName))
                    approval = new ToolApprovalResponse { RequestId = approval.RequestId, Approved = false, Reason = "Approval target does not match the tool call" };
                // 审批绑定工具名与参数两者：恢复消息中的参数与审批单记录必须结构等价（忽略 JSON 键序/空白）。
                // 缺少原参数、无法解析或参数被改动时失败关闭，不能让批准“a”的记录执行“b”。
                else if (!ToolApprovalArgumentHelper.AreEquivalent(pending.Arguments, args))
                    argumentMismatchMessage = L.T("The approved tool arguments do not match the resumed tool call; execution was blocked. Request approval again before retrying.");
            }

            // 恢复不是绕过既有治理的旁路：同轮重复/失败拦截、重复调用上限与普通执行路径一致。
            var skip = resultPipeline.TrySkipToolCall(tc, dedupKeys, sessionDedupKeys, state);
            IToolResult result;
            if (skip != null)
            {
                result = skip;
            }
            else if (argumentMismatchMessage != null)
            {
                WriteLog("Approval arguments do not match tool call {0}; execution blocked", tc.Id);
                state.RejectedCalls++;
                result = ToolResultHelper.Error("APPROVAL_MISMATCH", argumentMismatchMessage);
            }
            else if (approval is { Approved: false })
            {
                result = ToolResultHelper.Error("USER_DENIED", L.T("Tool {0} was rejected by the user", pending!.ToolName.IsNullOrEmpty() ? name : pending.ToolName));
            }
            else if (pending != null && approval is { Approved: true } && GetCurrentTier(resolvedName, args) == ToolApprovalTier.Deny)
            {
                // 审批挂起期间策略可能收紧为 Deny；批准只覆盖 Ask 档，不能越过当前的高风险硬阻断。
                result = ToolResultHelper.Error("PERMISSION_DENIED", L.T("Tool {0} is blocked by the code layer (high-risk operation)", resolvedName));
            }
            else if (!runGuard.TryReserveToolCall(ResolveBudget(), state))
            {
                state.RejectedCalls++;
                result = ToolResultHelper.Error("TOOL_BUDGET_EXHAUSTED", L.T("The run budget for tool calls or duration is exhausted; this call was not executed."));
            }
            else
            {
                // 恢复审批也走同一条回调，宿主在恢复路径依然能关联到本次工具调用
                var ctx = new ToolCallContext { Request = request, ToolCallId = tc.Id, DefinitionRequests = definitionRequests };
                await ToolLoopEventDispatcher.FireToolStartingAsync(name, args, ctx, cancellationToken, request, OnToolStarting, ToolObservers, WriteLog).ConfigureAwait(false);
                result = await ExecuteToolAsync(name, args, toolMap, ctx, span, cancellationToken, approved: approval?.Approved == true).ConfigureAwait(false);
            }

            await ToolLoopEventDispatcher.FireToolCompletedAsync(name, args, result, cancellationToken, request, OnToolCompleted, ToolObservers, WriteLog).ConfigureAwait(false);
            resultPipeline.CollectToolResult(workMessages, dedupCache, tc, result, toolResults, roundSummaries, sessionDedupKeys, 1, request, state);
        }

        state.PendingApprovals.Clear();
        return false;
    }

    /// <summary>读取当前审批档位；未配置审批策略/提供者时按 Ask 处理</summary>
    private ToolApprovalTier GetCurrentTier(String toolName, String? argumentsJson)
        => (ApprovalPolicy as IToolArgumentTierProvider)?.GetToolTier(toolName, argumentsJson)
            ?? ApprovalPolicy?.GetToolTier(toolName)
            ?? (ApprovalProvider as IToolArgumentTierProvider)?.GetToolTier(toolName, argumentsJson)
            ?? ApprovalProvider?.GetToolTier(toolName)
            ?? ToolApprovalTier.Ask;

    /// <summary>按审批请求编号精确匹配审批结果。禁止用模型可控的 ToolCallId 代替请求编号，避免跨审批单误配。</summary>
    private static ToolApprovalResponse? FindApprovalResponse(IList<ToolApprovalResponse>? responses, ToolApprovalRequest pending)
    {
        if (responses == null || pending == null || pending.Id.IsNullOrEmpty()) return null;

        ToolApprovalResponse? found = null;
        foreach (var response in responses)
        {
            if (response == null || !String.Equals(response.RequestId, pending.Id, StringComparison.Ordinal)) continue;
            if (found != null) return null;
            found = response;
        }
        return found;
    }

    /// <summary>克隆工作消息，避免工具循环内的硬截断或配对修复改写调用方原始消息对象。</summary>
    private static List<ChatMessage> CloneWorkMessages(IList<ChatMessage>? messages)
    {
        var list = new List<ChatMessage>(messages?.Count ?? 0);
        if (messages == null) return list;

        foreach (var message in messages)
        {
            if (message == null) continue;
            list.Add(new ChatMessage
            {
                Role = message.Role,
                Content = message.Content,
                Name = message.Name,
                ToolCalls = message.ToolCalls?.Select(tc => new ToolCall
                {
                    Index = tc.Index,
                    Id = tc.Id,
                    Type = tc.Type,
                    Function = tc.Function == null ? null : new FunctionCall { Name = tc.Function.Name, Arguments = tc.Function.Arguments },
                }).ToList(),
                ToolCallId = message.ToolCallId,
                ReasoningContent = message.ReasoningContent,
                Refusal = message.Refusal,
                Title = message.Title,
                Annotations = message.Annotations?.ToList(),
                ServerToolCalls = message.ServerToolCalls,
                Items = message.Items == null ? new Dictionary<String, Object?>() : new Dictionary<String, Object?>(message.Items),
                ToolAdditions = message.ToolAdditions?.ToList(),
                Contents = message.Contents?.ToList(),
            });
        }
        return list;
    }

    /// <summary>创建延迟审批单。任一本轮调用需要审批时返回 true，本轮不执行任何工具，等待审批后恢复</summary>
    private async Task<Boolean> CreateDeferredApprovalsAsync(IList<ToolCall> toolCalls, ToolStepRunState state, IChatRequest request, CancellationToken cancellationToken)
    {
        var requests = await ToolApprovalPlanner.CreateDeferredApprovalsAsync(toolCalls, DeferApprovals, ApprovalPolicy, ApprovalProvider, ToolApprovalContext.FromRequest(request), Providers, cancellationToken).ConfigureAwait(false);
        if (requests.Count == 0) return false;

        state.PendingApprovals.AddRange(requests);
        state.StopReason = ToolLoopStopReason.WaitingForApproval;
        state.BudgetExhausted = true;
        return true;
    }

    /// <summary>发送前兜底修复 assistant(tool_calls) 与 tool(result) 配对。宿主压缩/硬截断可能拆散配对，
    /// 产生孤儿 tool 消息导致上游校验失败（腾讯云 MaaS 直接 400）。仅丢弃协议上不合法的片段，合法历史不动</summary>
    /// <param name="workMessages">待发送的工作消息列表（就地修改）</param>
    private void RepairWorkMessages(List<ChatMessage> workMessages)
    {
        var repair = ToolMessageHelper.RepairToolPairs(workMessages);
        if (repair.Changed)
            WriteLog("Repaired invalid tool message pairs before the LLM call: {0}", repair);
    }

    /// <summary>沿委托链查找协议客户端的历史内工具追加能力探测结果；未实现探测接口的客户端一律视为不支持</summary>
    /// <param name="innerClient">工具循环的内层客户端</param>
    /// <param name="model">本次请求的模型编码</param>
    /// <returns>能力探测结果</returns>
    private static ToolHistorySupport ResolveToolHistorySupport(IChatClient innerClient, String? model)
    {
        var capability = innerClient.FindInner<IInlineToolHistorySupport>();
        var support = capability?.GetToolHistorySupport(model);
        return support ?? ToolHistorySupport.Unsupported(ToolHistoryFallbackReasons.NotSupported);
    }

    /// <summary>构造“历史内声明已被破坏，本步回退顶层完整工具表”的投影结果</summary>
    /// <param name="logicalTools">当前逻辑累计工具表</param>
    /// <param name="previousTopLevelTools">回退前的顶层工具基线</param>
    /// <returns>Reset 投影结果</returns>
    private static ToolSetUpdate BuildHistoryFallbackUpdate(IReadOnlyList<ChatTool> logicalTools, IReadOnlyList<ChatTool> previousTopLevelTools)
    {
        var tools = logicalTools.ToList();
        return new ToolSetUpdate
        {
            RequestedMode = ChatToolUpdateMode.InHistory,
            EffectiveMode = ChatToolUpdateMode.FullList,
            Change = ToolSetChange.Reset,
            Tools = tools,
            Added = ToolHistoryHelper.GetAddedTools(previousTopLevelTools, tools),
            FallbackReason = ToolHistoryFallbackReasons.HistoryDeclarationsLost,
        };
    }

    /// <summary>按工具名路由到对应 Provider 执行工具调用。未找到则抛 <see cref="InvalidOperationException"/></summary>
    /// <param name="toolName">工具名称</param>
    /// <param name="argumentsJson">参数 JSON 字符串（模型原文）</param>
    /// <param name="toolMap">工具名到 Provider 的路由字典</param>
    /// <param name="context">工具调用上下文，透传至工具方法</param>
    /// <param name="parentSpan">父级埋点</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <param name="approved">是否已经通过审批</param>
    private Task<IToolResult> ExecuteToolAsync(String toolName, String? argumentsJson, Dictionary<String, IToolProvider> toolMap, ToolCallContext context, ISpan? parentSpan, CancellationToken cancellationToken, Boolean approved = false)
        => (ToolExecutor ?? DefaultToolExecutor).ExecuteAsync(new ToolExecutionRequest
        {
            ToolName = toolName,
            ArgumentsJson = argumentsJson,
            Context = context,
            ToolMap = toolMap,
            Providers = Providers,
            ParentSpan = parentSpan,
            Approved = approved,
            ApprovalPolicy = ApprovalPolicy,
            ApprovalProvider = ApprovalProvider,
            FailureThreshold = FailureThreshold,
            CooldownSeconds = CooldownSeconds,
            OnToolExecuted = OnToolExecuted,
            Tracer = Tracer,
            Log = Log,
        }, cancellationToken);
    #endregion

    #region 日志
    /// <summary>日志</summary>
    public ILog Log { get; set; } = Logger.Null;

    /// <summary>追踪器</summary>
    public ITracer? Tracer { get; set; }

    /// <summary>写日志并同步写入当前埋点标签，便于分析跟踪（同一调用链上标签与日志对应）。
    /// 统一 Info 级输出，级别区分依赖埋点标签与日志详情</summary>
    /// <param name="format">日志格式</param>
    /// <param name="args">格式化参数</param>
    private void WriteLog(String format, params Object[] args)
    {
        var msg = args == null || args.Length == 0 ? format : String.Format(format, args);

        // 日志全文落盘；埋点标签截断防超大文本（异常堆栈等）撑爆标签存储
        DefaultSpan.Current?.AppendTag(msg.Length <= 1000 ? msg : msg[..1000]);
        Log?.Info(msg);
    }
    #endregion
}

/// <summary>工具调用循环终止原因。供上层结构化判断循环结束形态；对标 LangChain AgentFinish/AgentAction 与 OpenAI Agents SDK 的 run 终态</summary>
public enum ToolLoopStopReason
{
    /// <summary>正常完成：模型产出最终回复（无更多工具调用），或未执行任何工具</summary>
    Completed = 0,

    // 数值 1 为已移除的 MaxIterations 保留，避免旧检查点反序列化时错位

    /// <summary>上下文窗口预算超限中断（单请求窗口 Token/字节双守卫）。上层用 <c>StopReason == ToolLoopStopReason.ContextLimit</c> 判断</summary>
    ContextLimit = 2,

    /// <summary>本轮含客户端工具调用，整轮透传给客户端执行</summary>
    Passthrough = 3,

    /// <summary>运行预算用尽（模型调用数、工具调用总数、运行时长或连续错误轮次达到上限）</summary>
    BudgetExhausted = 4,

    /// <summary>连续失败轮次达到硬上限。与 <see cref="BudgetExhausted"/> 区分，便于上层展示“工具连续失败”而非“预算不足”</summary>
    MaxConsecutiveErrors = 5,

    /// <summary>等待人工审批。审批通过后可从检查点恢复</summary>
    WaitingForApproval = 6,

    /// <summary>用户取消</summary>
    Cancelled = 7,

    /// <summary>模型请求调用了未知工具，且配置要求终止循环</summary>
    ToolNotFound = 8,
}

/// <summary>工具轮次结束上下文。供 <see cref="ToolStepLoop.OnTurnEnd"/> 回调使用</summary>
/// <remarks>回调可向 <see cref="Messages"/> 追加 user 消息（如工作便签、完成验证提示），这些消息会进入下一次模型请求。</remarks>
public class ToolLoopTurnContext
{
    /// <summary>当前迭代轮次（从 1 开始）</summary>
    public Int32 Iteration { get; set; }

    /// <summary>本轮 LLM 响应</summary>
    public IChatResponse? Response { get; set; }

    /// <summary>本轮工具调用列表</summary>
    public IList<ToolCall> ToolCalls { get; set; } = [];

    /// <summary>本轮工具调用摘要</summary>
    public IReadOnlyList<ToolCallSummary> ToolResults { get; set; } = [];

    /// <summary>当前工作消息列表。回调可直接追加消息，影响下一次模型请求</summary>
    public IList<ChatMessage> Messages { get; set; } = [];

}

/// <summary>工具循环迭代状态快照。供 <see cref="ToolStepLoop.OnLoopIteration"/> 回调使用</summary>
/// <param name="Iteration">当前迭代轮次（0-based）</param>
/// <param name="AccumulatedTokens">累计 Token 用量（API 返回值优先，回退字符估算）</param>
/// <param name="ToolCallHistory">本轮及之前轮次的工具调用摘要列表</param>
/// <param name="ConsecutiveFailureRounds">当前连续整轮失败轮数；出现成功轮次时归零</param>
public record ToolLoopState(
    Int32 Iteration,
    Int32 AccumulatedTokens,
    IReadOnlyList<ToolCallSummary> ToolCallHistory,
    Int32 ConsecutiveFailureRounds);

/// <summary>单次工具调用摘要，供 <see cref="ToolLoopState"/> 使用</summary>
/// <param name="ToolName">工具名称</param>
/// <param name="IsError">是否失败</param>
/// <param name="DurationMs">执行耗时（毫秒）</param>
public record ToolCallSummary(String ToolName, Boolean IsError, Int64 DurationMs);
