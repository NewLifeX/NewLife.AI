using System.Text;
using NewLife.AI.Interfaces;
using NewLife.AI.Turns;

namespace NewLife.ChatAI.Services;

/// <summary>消息流处理上下文。在 Validate → Prepare → Execute → Persist → PostProcess 五段式模板间流转，
/// 统一承载 DB 实体、执行过程中的收集结果、以及跨阶段的扩展数据</summary>
/// <remarks>
/// 各 <see cref="IChatHandler"/> 通过本上下文读取/修改状态，
/// 无需互相感知。四大入口通过 <see cref="Kind"/> 区分。
/// </remarks>
public class MessageFlowContext : IChatContext
{
    #region 入口信息

    /// <summary>入口类型。区分 Stream/Regenerate/RegenerateStream/EditAndResendStream/ResumeBackground</summary>
    public FlowKind Kind { get; set; }

    /// <summary>本轮插件配置快照</summary>
    public TurnProfile? Profile { get; set; }

    /// <summary>当前用户编号</summary>
    public Int32 UserId { get; set; }

    /// <summary>技能编号（0 表示无技能）</summary>
    public Int32 SkillId { get; set; }

    /// <summary>本轮已激活的技能列表。由 SkillActivationHandler 填充，按 Sort 降序。不含系统技能</summary>
    public List<ISkill> ActivatedSkills { get; } = [];

    #endregion

    #region 实体引用

    /// <summary>会话实体</summary>
    public Conversation Conversation { get; set; } = null!;

    /// <summary>模型配置</summary>
    public ModelConfig ModelConfig { get; set; } = null!;

    /// <summary>用户消息（StreamMessage/EditResend 场景有值；Regenerate 场景可能为 null）</summary>
    public DbChatMessage? UserMessage { get; set; }

    /// <summary>AI 回复消息（新建或复用原消息）</summary>
    public DbChatMessage AssistantMessage { get; set; } = null!;

    /// <summary>对话上下文消息列表。按时间升序排列</summary>
    public IList<DbChatMessage> HistoryMessages { get; set; } = [];

    #endregion

    #region 执行产物

    /// <summary>对话上下文消息列表。<b>Prepare</b> 阶段由 <c>BuildContextAsync</c> 填充，
    /// <see cref="IChatHandler"/> 可在此基础上追加/修改/截断，管道执行时据此发起模型调用</summary>
    public IList<AiChatMessage> ContextMessages { get; set; } = [];

    /// <summary>原始正文文本。缓存回放或非流式路径可直接指定，随后内容增量仍写入 <see cref="ContentBuilder"/></summary>
    public String? Content { get; set; }

    /// <summary>正文内容收集器</summary>
    public StringBuilder ContentBuilder { get; } = new();

    /// <summary>原始思考文本。缓存回放或非流式路径可直接指定，随后推理增量仍写入 <see cref="ThinkingBuilder"/></summary>
    public String? ThinkingContent { get; set; }

    /// <summary>思考内容收集器</summary>
    public StringBuilder ThinkingBuilder { get; } = new();

    /// <summary>工具调用收集器</summary>
    public List<ToolCallDto> ToolCalls { get; } = [];

    /// <summary>用量统计</summary>
    public UsageDetails? Usage { get; set; }

    ///// <summary>子流程用量集合（Before 阶段顺序执行，无竞态）</summary>
    //public IDictionary<String, UsageDetails> SubFlowUsages { get; } = new Dictionary<String, UsageDetails>(StringComparer.OrdinalIgnoreCase);

    #endregion

    #region 错误与控制

    /// <summary>是否出现可恢复错误。Persist 阶段会据此调整落库策略</summary>
    public Boolean HasError { get; set; }

    /// <summary>流控信号。OnBefore 阶段任一处理器设置，调度器据此决定后续执行策略</summary>
    public ChatFlowControl FlowControl { get; set; }

    /// <summary>取消代码</summary>
    public String? CancelCode { get; set; }

    /// <summary>取消消息</summary>
    public String? CancelMessage { get; set; }

    /// <summary>延迟错误事件。SSE 推送后在 Persist 阶段落库用</summary>
    public ChatStreamEvent? DeferredError { get; set; }

    /// <summary>初始化异常。CreateFlowContext 校验失败时设置，主流程检测到则直接终止</summary>
    public ChatException? Error { get; set; }

    #endregion

    #region 扩展数据

    /// <summary>跨阶段扩展数据。供自定义 <see cref="IChatHandler"/> 在阶段间传递状态，避免继承 MessageFlowContext</summary>
    public IDictionary<String, Object?> Items { get; } = new Dictionary<String, Object?>(StringComparer.OrdinalIgnoreCase);

    /// <summary>获取或设置扩展数据项</summary>
    /// <param name="key">数据键</param>
    /// <returns>数据值，不存在时返回 null</returns>
    public Object? this[String key]
    {
        get => Items.TryGetValue(key, out var v) ? v : null;
        set => Items[key] = value;
    }

    #endregion

    #region IChatContext 新增字段（向新中间件抽象过渡，独立存储）

    /// <summary>本轮对话环境。日期/星期/时区/位置/平台/语言，用于系统提示词头部</summary>
    public ChatEnvironment Environment { get; set; } = new();

    /// <summary>思考模式（IChatContext 新增）</summary>
    public ThinkingMode ThinkingMode { get; set; }

    /// <summary>待注入 system 消息的有序文本片段列表（中段）。各处理器在 OnBefore 阶段追加，MessageFlow 在所有 OnBefore 完成后统一 flush</summary>
    public IList<String> SystemSegments { get; } = [];

    /// <summary>注入 system 消息末段的有序文本片段列表（末段）。在 <see cref="SystemSegments"/> 之后追加，
    /// 紧贴 user 消息，供本轮 RAG 结果和痛觉信号使用</summary>
    public IList<String> TailSegments { get; } = [];

    /// <summary>消息中 @ToolName 显式引用的工具名称集合</summary>
    public ISet<String> SelectedTools { get; } = new HashSet<String>(StringComparer.OrdinalIgnoreCase);

    /// <summary>本轮实际注入给模型的工具名称集合</summary>
    public ISet<String> AvailableToolNames { get; } = new HashSet<String>(StringComparer.OrdinalIgnoreCase);

    /// <summary>模型调用选项。由入口方法初始化并填充全部字段，各 Handler 可在 OnBefore 阶段读取或修改</summary>
    public ChatOptions Options { get; set; } = new();

    /// <summary>完成原因</summary>
    public String? FinishReason { get; set; }

    #endregion

    #region IChatContext 显式接口实现

    /// <inheritdoc />
    IConversation IChatContext.Conversation { get => Conversation; set => Conversation = (Conversation)value; }

    /// <inheritdoc />
    IModelConfig IChatContext.ModelConfig { get => ModelConfig; set => ModelConfig = (ModelConfig)value; }

    /// <inheritdoc />
    IChatMessage? IChatContext.UserMessage { get => UserMessage; set => UserMessage = (DbChatMessage?)value; }

    /// <inheritdoc />
    IChatMessage IChatContext.AssistantMessage { get => AssistantMessage; set => AssistantMessage = (DbChatMessage)value; }

    /// <inheritdoc />
    IList<ISkill> IChatContext.ActivatedSkills => ActivatedSkills;

    ///// <inheritdoc />
    //IList<AiChatMessage> IChatContext.ContextMessages { get => ContextMessages; set => ContextMessages = value; }

    #endregion

    #region 来源与持久化

    /// <summary>消息流来源。由各 MessageFlow 子类在构建上下文时设置，默认 Web</summary>
    public ChatFlowSource Source { get; set; } = ChatFlowSource.Web;

    #endregion
}
