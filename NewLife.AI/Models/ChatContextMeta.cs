namespace NewLife.AI.Models;

/// <summary>请求上下文元数据。随用户消息落库，记录一轮请求装配时的事实，用于重建五大盒子</summary>
/// <remarks>
/// <para>数据来源：<c>ContextSnapshotObserver</c> 在最终请求上采集，<c>PersistMessageHandler</c> 写入 <c>ChatMessage.ContextMeta</c>。</para>
/// <para>只放代码、名称、哈希、编号与标记，不放提示词正文；正文分别落在 SystemHead/SystemMiddle/SystemTail/Tools。</para>
/// </remarks>
public class ChatContextMeta
{
    /// <summary>格式版本。1=首次落库；后续如启用哈希继承等格式变化时递增</summary>
    public Int32 Version { get; set; } = 1;

    /// <summary>头部 system 哈希。SHA256 前 16 位，用于判断头部是否变化</summary>
    public String? HeadHash { get; set; }

    /// <summary>中段 system 哈希</summary>
    public String? MiddleHash { get; set; }

    /// <summary>尾部 system 哈希</summary>
    public String? TailHash { get; set; }

    /// <summary>工具定义哈希</summary>
    public String? ToolsHash { get; set; }

    /// <summary>本轮请求实际带上的数据库消息编号（不含当前用户消息）。按最终请求采集，压缩/裁剪后的消息不会出现</summary>
    public Int64[] HistoryIds { get; set; } = [];

    /// <summary>是否发生上下文压缩。工具循环内折叠过早期已消费的工具步</summary>
    public Boolean Compacted { get; set; }

    /// <summary>是否提前中断。工具循环因预算无法再降级而中断</summary>
    public Boolean EarlyTruncated { get; set; }

    /// <summary>是否发生内容硬截断。工具循环为压回预算截断过工具结果，循环继续</summary>
    public Boolean HardTruncated { get; set; }

    /// <summary>模型编码</summary>
    public String? Model { get; set; }

    /// <summary>本次请求的输出上限</summary>
    public Int32 MaxOutputTokens { get; set; }

    /// <summary>采样温度</summary>
    public Double? Temperature { get; set; }

    /// <summary>思考模式</summary>
    public Int32 ThinkingMode { get; set; }

    /// <summary>输入预算（Token）</summary>
    public Int32 InputBudget { get; set; }

    /// <summary>知识证据集编号。空表示本轮没有证据集</summary>
    public String? EvidenceSetId { get; set; }

    /// <summary>轮次校验告警。由 ITurnValidator 写入，只记录，不修改回复正文</summary>
    public IList<String> ValidationWarnings { get; set; } = [];

    /// <summary>轮次校验元数据。由 ITurnValidator 写入，键与结构由校验器约定</summary>
    public IDictionary<String, Object?> ValidationItems { get; set; } = new Dictionary<String, Object?>(StringComparer.OrdinalIgnoreCase);

    /// <summary>本轮使用的插件配置名。来自 TurnProfile.Name</summary>
    public String? TurnProfileName { get; set; }

    /// <summary>本轮插件配置摘要。记录各插件位数量，便于排障核对</summary>
    public String? TurnProfileSummary { get; set; }

    /// <summary>是否为历史旧数据。true 表示没有新字段，SystemHead 由旧的 ThinkingContent 回退而来</summary>
    public Boolean Legacy { get; set; }

    /// <summary>是否为降级重建。true 表示部分内容无法从数据库还原，已回退当前设置</summary>
    public Boolean Degraded { get; set; }

    /// <summary>分段来源清单。记录谁进了提示词、进头还是进尾、为什么没进、占多少字符</summary>
    public IList<PromptSegment> Segments { get; set; } = [];
}

/// <summary>提示词分段来源。描述某一个注入片段在本轮请求中的去向与取舍</summary>
public class PromptSegment
{
    /// <summary>片段类别。skill/memory/knowledge/style/artifact/task/pain/tool/sandwich/clarify 等</summary>
    public String Kind { get; set; } = "";

    /// <summary>来源标识。技能名、记忆作用域、检索标识、风格 Key 等</summary>
    public String Source { get; set; } = "";

    /// <summary>位置。head=头部 system；middle=中间 system；tail=尾部 system</summary>
    public String Placement { get; set; } = "";

    /// <summary>是否入选</summary>
    public Boolean Selected { get; set; }

    /// <summary>入选或落选的判定原因，如 injected/no_match/over_budget</summary>
    public String? Reason { get; set; }

    /// <summary>占用字符数。未入选为 0</summary>
    public Int32 Chars { get; set; }
}

/// <summary>请求上下文采集键。管道各层通过共享 Items 字典传递装配事实</summary>
public static class ChatContextKeys
{
    /// <summary>采集标记。MessageFlow 初始化时写入，确保 ChatRequest/Options 共享同一个 Items 字典</summary>
    public const String Capture = "ChatContext.Capture";

    /// <summary>当前用户消息编号。采集历史消息编号时排除它</summary>
    public const String CurrentUserMessageId = "ChatContext.CurrentUserMessageId";

    /// <summary>消息的数据库来源编号。挂在每条装配后的 <c>ChatMessage.Items</c> 上</summary>
    public const String DbMessageId = "ChatContext.DbMessageId";

    /// <summary>头部 system 标记。FlushSystemSegments 打在首条 system 上，避免多条前置 system 时误判</summary>
    public const String IsHead = "ChatContext.IsHead";

    /// <summary>头部 system 全文</summary>
    public const String SystemHead = "ChatContext.SystemHead";

    /// <summary>中间 system 全文（压缩摘要 + durable context）</summary>
    public const String SystemMiddle = "ChatContext.SystemMiddle";

    /// <summary>尾部 system 全文。hoisted 协议用它兜底</summary>
    public const String SystemTail = "ChatContext.SystemTail";

    /// <summary>工具定义 JSON</summary>
    public const String Tools = "ChatContext.Tools";

    /// <summary>本轮请求带上的历史消息编号数组</summary>
    public const String HistoryIds = "ChatContext.HistoryIds";

    /// <summary>是否发生历史压缩</summary>
    public const String Compacted = "ChatContext.Compacted";

    /// <summary>是否提前中断。预算无法再降级时结束工具循环</summary>
    public const String EarlyTruncated = "ChatContext.EarlyTruncated";

    /// <summary>是否发生内容硬截断。截断工具结果以压回预算</summary>
    public const String HardTruncated = "ChatContext.HardTruncated";

    /// <summary>分段来源清单</summary>
    public const String Segments = "ChatContext.Segments";

    /// <summary>知识证据集编号</summary>
    public const String EvidenceSetId = "ChatContext.EvidenceSetId";

    /// <summary>本轮输入预算（Token）</summary>
    public const String InputBudget = "ChatContext.InputBudget";

    /// <summary>本轮实际注入的工具 schema 估算 Token。供发送前预算整形计入工具占用</summary>
    public const String SendToolsTokens = "ChatContext.SendToolsTokens";

    /// <summary>已采集标记。过滤器每轮只记首轮，避免工具循环覆盖</summary>
    public const String Captured = "ChatContext.Captured";

    /// <summary>当前步骤序号。步骤循环在每次模型调用前写入，供步骤请求策略判断首轮或后续工具轮次</summary>
    public const String StepIndex = "ChatContext.StepIndex";

    /// <summary>步骤循环本步的工具集投影结果（<see cref="NewLife.AI.Tools.ToolSetUpdate"/>）。工具集发生变化时写入，供请求观察者记录 toolset.change</summary>
    public const String ToolSetUpdate = "ChatContext.ToolSetUpdate";

    /// <summary>本轮系统增量投递的能力契约与实际结果（<see cref="SystemSetUpdate"/>）。由核心在合并系统段时写入，供请求观察者记录 requested/effective/fallbackReason</summary>
    public const String SystemSetUpdate = "ChatContext.SystemSetUpdate";

    /// <summary>显式全量工具模式。审批恢复保存的 SelectedTools 为 null 时用于恢复“不筛选”的原始语义，不能与空集合混淆</summary>
    public const String FullToolSet = "ChatContext.FullToolSet";

    /// <summary>渠道发言人映射到的用户编号。仅用于公开称呼解析，不作为本轮个人上下文的用户编号</summary>
    public const String ChannelActorUserId = "ChannelActorUserId";

    /// <summary>渠道发言人的安全公开显示名。只保存公开称呼，不保存个人档案</summary>
    public const String ChannelActorDisplayName = "ChannelActorDisplayName";

    /// <summary>系统增量能力的最终结果副本。请求观察者会清空待记录的 SystemSetUpdate，应用结果必须从这个稳定键读取</summary>
    public const String SystemSetUpdateResult = "ChatContext.SystemSetUpdateResult";

    /// <summary>本轮隐藏的工具名称集合。用于入口在工具目录与选择阶段排除不适合当前场景的工具</summary>
    public const String HiddenToolNames = "ChatContext.HiddenToolNames";

    /// <summary>本轮不自动装载、只能经显式引用或检索装载的工具名称集合。用于避免低频工具随全量补位进入请求</summary>
    public const String OnDemandToolNames = "ChatContext.OnDemandToolNames";

    /// <summary>本轮思考总耗时（毫秒）。由流式 thinking_done 采集，或回答来源回放元数据写入</summary>
    public const String ThinkingTime = "ChatContext.ThinkingTime";

    /// <summary>本轮思考分段列表（<see cref="ThinkingSegmentDto"/>）。仅包含用户可见的推理文本与耗时</summary>
    public const String ThinkingSegments = "ChatContext.ThinkingSegments";

    /// <summary>审批恢复续段开始前同一逻辑轮次已累计的用量；消息展示字段按前段加续段合并</summary>
    public const String PriorUsage = "ChatContext.PriorUsage";

    /// <summary>本轮用量的记录来源。普通对话为 Chat；审批恢复续段使用独立唯一来源，避免同一消息的续段被幂等去重丢弃</summary>
    public const String UsageSource = "ChatContext.UsageSource";

    /// <summary>同一消息重新生成时要求写入新的上下文快照代次；普通重复完成通知不设置，仍按代次和内容幂等去重</summary>
    public const String FreshSnapshot = "ChatContext.FreshSnapshot";

    /// <summary>本轮系统提示词命名段列表（<see cref="NewLife.AI.Turns.SystemPromptSection"/>）。稳定名称供跨轮比较增量</summary>
    public const String SystemSections = "ChatContext.SystemSections";

    /// <summary>本轮提交到助手消息的系统段完整状态 JSON；下一轮据此计算新增、替换和退役</summary>
    public const String SystemSectionsState = "ChatContext.SystemSectionsState";

    /// <summary>历史内回放或本轮新增的 system 更新消息标记。协议不支持时据此回退移除</summary>
    public const String SystemUpdate = "ChatContext.SystemUpdate";

    /// <summary>启用追加式上下文提醒。服务器补充内容作为带来源标记的 user 消息追加，不再改写首条 system 或历史 user。</summary>
    public const String AppendOnlyPrompt = "ChatContext.AppendOnlyPrompt";

    /// <summary>本轮受控系统指令区的行为指令列表。由贡献者写入草稿后提交，只进入首条 system 的受控区，不进入稳定上下文快照或被裁剪的历史。</summary>
    public const String SystemInstructions = "ChatContext.SystemInstructions";
}
