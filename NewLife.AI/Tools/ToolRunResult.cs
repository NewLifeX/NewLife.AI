using NewLife.AI.Agents;
using NewLife.AI.Models;

namespace NewLife.AI.Tools;

/// <summary>工具循环运行预算。各上限为 0 或负数时表示不限制该项</summary>
/// <remarks>
/// 预算是“运行级”控制，不是“单轮”控制：模型调用数、工具调用总数、运行时长分别统计。
/// 单次调用的重复上限由 <see cref="MaxRepeatedCalls"/> 控制，达到后只拒绝本次调用，循环继续。
/// </remarks>
public class RunBudget
{
    /// <summary>模型调用次数上限。包含首次调用和最后的强制回答调用</summary>
    public Int32 MaxModelCalls { get; set; }

    /// <summary>工具调用总数上限。一次模型响应里可以有多个工具调用，按实际调用个数统计</summary>
    public Int32 MaxToolCalls { get; set; }

    /// <summary>运行时长上限。超过后不再发起新的模型或工具调用</summary>
    public TimeSpan MaxDuration { get; set; }

    /// <summary>同名同参工具调用的最大次数。默认 2；0 或负数表示不限制</summary>
    public Int32 MaxRepeatedCalls { get; set; } = 2;

    /// <summary>连续失败轮次上限。连续整轮所有工具都失败达到此数后终止；0 或负数表示不限制</summary>
    public Int32 MaxConsecutiveErrorRounds { get; set; } = 6;

    /// <summary>是否没有任何限制</summary>
    public Boolean IsEmpty => MaxModelCalls <= 0 && MaxToolCalls <= 0 && MaxDuration <= TimeSpan.Zero && MaxRepeatedCalls <= 0 && MaxConsecutiveErrorRounds <= 0;
}

/// <summary>一次工具循环的运行结果。随响应返回，避免调用方依赖客户端实例上的可变状态</summary>
public class ToolRunResult
{
    /// <summary>结束原因</summary>
    public ToolLoopStopReason StopReason { get; set; } = ToolLoopStopReason.Completed;

    /// <summary>模型调用次数</summary>
    public Int32 ModelCalls { get; set; }

    /// <summary>实际执行的工具调用次数</summary>
    public Int32 ToolCalls { get; set; }

    /// <summary>被拒绝或跳过的工具调用次数（重复、失败拦截、预算不足等）</summary>
    public Int32 RejectedCalls { get; set; }

    /// <summary>累计 Token 用量</summary>
    public UsageDetails? Usage { get; set; }

    /// <summary>总耗时</summary>
    public TimeSpan Elapsed { get; set; }

    /// <summary>各轮工具调用摘要</summary>
    public IList<ToolCallSummary> Steps { get; set; } = [];

    /// <summary>运行结束时的完整工作消息。用于长任务续跑、完成钩子续接和审批恢复</summary>
    public IList<ChatMessage> Messages { get; set; } = [];

    /// <summary>Messages 中进入工具循环前的消息数量。之后的部分是本次运行新增的工具调用与结果。</summary>
    public Int32 InitialMessageCount { get; set; }

    /// <summary>等待人工审批的工具调用。非空时终止原因为 <see cref="ToolLoopStopReason.WaitingForApproval"/></summary>
    public IList<ToolApprovalRequest> PendingApprovals { get; set; } = [];

    /// <summary>宿主任命的本轮所属任务标识。审批检查点据此只阻塞所属任务，普通对话不占用整个会话的任务闸门</summary>
    public String? TaskId { get; set; }

    /// <summary>是否已由宿主显式采集过 TaskId。新检查点的空值表示“确无归属”；只有 false 才是升级前未采集的旧数据，可从助手行兜底</summary>
    public Boolean OwnerCaptured { get; set; }

    /// <summary>本次运行实际使用的工具选择集合（含按需装载后加入的工具）。null 表示全量模式；宿主恢复审批时应原样带回，避免已装载工具在下一段变成不可用或把全量误收窄为空集合</summary>
    public IList<String>? SelectedTools { get; set; }

    /// <summary>本轮执行身份。宿主保存审批检查点时写入，恢复时复用，保证同一助手消息的审批前后属于同一轨迹 attempt</summary>
    public Int64 TurnId { get; set; }

    /// <summary>本轮执行首次采集时间，与 <see cref="TurnId"/> 配套用于恢复同一轨迹身份</summary>
    public DateTime TurnTime { get; set; }

    /// <summary>本轮思考模式。审批恢复沿用同一轮的生成参数，不在续段退回默认模式</summary>
    public ThinkingMode? ThinkingMode { get; set; }

    /// <summary>本轮推理强度。审批恢复沿用，仍由当前模型支持列表校验</summary>
    public String? ReasoningEffort { get; set; }

    /// <summary>本轮显式联网搜索开关。审批恢复沿用，之后仍服从全局三态配置</summary>
    public Boolean? EnableWebSearch { get; set; }

    /// <summary>本轮请求显式扩展选项的最小快照；审批恢复时回填到流程上下文</summary>
    public IDictionary<String, Object?>? RequestOptions { get; set; }

    /// <summary>宿主附加的恢复上下文。用于保存只属于本轮宿主的投递目标等元数据，审批恢复时原样带回。</summary>
    public IDictionary<String, Object?> HostData { get; set; } = new Dictionary<String, Object?>();

    /// <summary>出错时的错误摘要</summary>
    public String? Error { get; set; }
}
