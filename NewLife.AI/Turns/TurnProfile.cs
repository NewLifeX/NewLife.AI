using NewLife.AI.Tools;
using NewLife.AI.Handlers;

namespace NewLife.AI.Turns;

/// <summary>入口本轮能承接的能力。工具要求只有被入口能力覆盖时才进入模型工具面。</summary>
[Flags]
public enum TurnCapability
{
    /// <summary>没有额外能力。</summary>
    None = 0,

    /// <summary>能向用户发起一次关联的问题并收回答案。</summary>
    UserInteraction = 1,

    /// <summary>能把结构化制品渲染到用户眼前。</summary>
    RichArtifacts = 2,

    /// <summary>能完成等待人工确认并在之后恢复当前轮次。</summary>
    HumanApproval = 4,
}

/// <summary>一轮对话使用的插件组合快照。入口选择或覆盖配置，插件本身不再判断来源。</summary>
/// <remarks>把当前已注册的十个插件位、步骤请求策略与工具开关装进同一对象，并支持打印核对。</remarks>
public sealed class TurnProfile
{
    /// <summary>配置名称，通常取入口类型名</summary>
    public String Name { get; set; } = "default";

    /// <summary>本轮入口来源，供按入口选择插件与策略</summary>
    public ChatFlowSource Source { get; set; } = ChatFlowSource.Web;

    /// <summary>完成阶段是否允许持久化处理器写本轮消息与快照。入口预创建的占位行不由此开关控制</summary>
    public Boolean Persist { get; set; } = true;

    /// <summary>是否启用工具循环</summary>
    public Boolean EnableTools { get; set; }

    /// <summary>入口能与用户完成哪些交互和展示。缺省不声明能力，需要交互或制品的工具不会出现。</summary>
    public TurnCapability Capabilities { get; set; }

    /// <summary>工具需要审批时是否先挂起并在后续请求恢复（延迟审批）</summary>
    public Boolean DeferToolApprovals { get; set; }

    /// <summary>准入与最终门禁</summary>
    public IList<ITurnGate> Gates { get; } = [];

    /// <summary>上下文贡献者</summary>
    public IList<ITurnContributor> Contributors { get; } = [];

    /// <summary>回答来源</summary>
    public IList<IAnswerSource> AnswerSources { get; } = [];

    /// <summary>输出守卫</summary>
    public IList<IOutputGuard> OutputGuards { get; } = [];

    /// <summary>轮次校验器</summary>
    public IList<ITurnValidator> Validators { get; } = [];

    /// <summary>轮次结果改写器</summary>
    public IList<ITurnResultRewriter> ResultRewriters { get; } = [];

    /// <summary>轮次流观察者</summary>
    public IList<ITurnStreamObserver> StreamObservers { get; } = [];

    /// <summary>工具循环观察者</summary>
    public IList<IToolLoopObserver> ToolObservers { get; } = [];

    /// <summary>请求观察者</summary>
    public IList<ITurnRequestObserver> RequestObservers { get; } = [];

    /// <summary>轮次完成处理器</summary>
    public IList<ITurnCompletedHandler> CompletedHandlers { get; } = [];

    /// <summary>步骤请求整形策略。按列表顺序在每次模型调用的发送副本上执行</summary>
    public IList<IStepRequestPolicy> RequestPolicies { get; } = [];

    /// <summary>可选步骤预算策略；为空时使用 <see cref="ToolChatClient"/> 的默认策略</summary>
    public IStepBudgetPolicy? BudgetPolicy { get; set; }

    /// <summary>可选工具去重判定策略；为空时使用默认策略</summary>
    public IStepDeduplicationPolicy? DedupPolicy { get; set; }

    /// <summary>可选去重结果构造策略；为空时使用默认实现</summary>
    public IStepToolResultFactory? ToolResultFactory { get; set; }

    /// <summary>可选上下文折叠策略；为空时使用默认实现</summary>
    public IStepContextFoldPolicy? ContextFoldPolicy { get; set; }

    /// <summary>可选连续失败处理策略；为空时使用默认实现</summary>
    public IStepFailurePolicy? FailurePolicy { get; set; }

    /// <summary>可选工具审批策略；为空时使用原审批提供者路径</summary>
    public IStepToolApprovalPolicy? ApprovalPolicy { get; set; }

    /// <summary>把配置中的步骤策略应用到工具循环客户端；未配置的策略保持客户端默认值</summary>
    /// <param name="client">待配置的工具循环客户端</param>
    public void ApplyTo(ToolChatClient client)
    {
        if (client == null) throw new ArgumentNullException(nameof(client));
        if (BudgetPolicy != null) client.BudgetPolicy = BudgetPolicy;
        if (DedupPolicy != null) client.DedupPolicy = DedupPolicy;
        if (ToolResultFactory != null) client.ToolResultFactory = ToolResultFactory;
        if (ContextFoldPolicy != null) client.ContextFoldPolicy = ContextFoldPolicy;
        if (FailurePolicy != null) client.FailurePolicy = FailurePolicy;
        if (ApprovalPolicy != null) client.ApprovalPolicy = ApprovalPolicy;
        client.DeferApprovals = DeferToolApprovals;
        client.ToolObservers.Clear();
        foreach (var observer in ToolObservers) client.ToolObservers.Add(observer);
    }

    /// <summary>打印配置名称、开关与各插件数量，便于启动或排障时核对</summary>
    /// <returns>可读摘要</returns>
    public override String ToString()
        => $"{Name}(persist={Persist}, tools={EnableTools}, capabilities={Capabilities}, policies={RequestPolicies.Count}, gates={Gates.Count}, contributors={Contributors.Count}, sources={AnswerSources.Count}, guards={OutputGuards.Count}, validators={Validators.Count}, rewriters={ResultRewriters.Count}, observers={StreamObservers.Count}, toolObservers={ToolObservers.Count}, requestObservers={RequestObservers.Count}, completed={CompletedHandlers.Count})";
}
