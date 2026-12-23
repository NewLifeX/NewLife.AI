using System.ComponentModel;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using NewLife.Configuration;
using XCode.Configuration;

namespace NewLife.ChatAI;

/// <summary>AI对话系统配置（ChatAI 社区版）。继承 Config 自动加载保存到数据库参数字典表</summary>
[DisplayName("AI对话配置")]
public class ChatSetting : Config<ChatSetting>, IChatSetting, IToolSetting, IToolRunBudgetSetting
{
    #region 静态
    /// <summary>指向数据库参数字典表</summary>
    static ChatSetting() => Provider = new DbConfigProvider { UserId = 0, Category = "Chat" };
    #endregion

    #region 外观与品牌
    /// <summary>应用名称。显示在 /chat 左上角侧边栏顶部</summary>
    [Category("外观与品牌")]
    [Description("应用名称。显示在 /chat 左上角侧边栏顶部")]
    public String Name { get; set; } = "星语";

    /// <summary>站点标题。显示在浏览器标签页和 /chat 页面顶部</summary>
    [Category("外观与品牌")]
    [Description("站点标题。显示在浏览器标签页和 /chat 页面顶部")]
    public String SiteTitle { get; set; } = "智能助手";

    /// <summary>Logo地址。欢迎页自定义Logo图片URL，为空时显示默认图标</summary>
    [Category("外观与品牌")]
    [Description("Logo地址。欢迎页自定义Logo图片URL，为空时显示默认图标")]
    public String LogoUrl { get; set; } = "";

    /// <summary>欢迎语。欢迎页大标题，为空时使用前端默认文案"有什么我能帮你的吗？"</summary>
    [Category("外观与品牌")]
    [Description("欢迎语。欢迎页大标题，为空时使用前端默认文案")]
    public String WelcomeMessage { get; set; } = "";

    /// <summary>欢迎副标题。欢迎页大标题下方的引导文案，为空时使用前端默认文案"选择一个技能开始，或直接输入你的问题"</summary>
    [Category("外观与品牌")]
    [Description("欢迎副标题。欢迎页大标题下方的引导文案，为空时使用前端默认文案")]
    public String WelcomeSubtitle { get; set; } = "";

    /// <summary>客服文本。侧边栏或悬浮球中显示的帮助链接文字，如"联系客服"；为空时不展示</summary>
    [Category("外观与品牌")]
    [Description("客服文本。侧边栏或悬浮球中显示的帮助链接文字，如「联系客服」；为空时不展示")]
    public String SupportText { get; set; } = "";

    /// <summary>客服链接。点击客服文本跳转的 URL，支持 https://、mailto: 等</summary>
    [Category("外观与品牌")]
    [Description("客服链接。点击客服文本跳转的 URL，支持 https://、mailto: 等")]
    public String SupportUrl { get; set; } = "";

    /// <summary>客服入口位置。None=不显示，SidebarBottom=侧边栏底部，BelowNewChat=新对话按钮下方，FloatingButton=右下角悬浮球</summary>
    [Category("外观与品牌")]
    [Description("客服入口位置。不显示/侧边栏底部/新对话按钮下方/右下角悬浮球")]
    public SupportPosition SupportPosition { get; set; } = SupportPosition.None;

    /// <summary>错误引导文案。对话生成出错时在错误信息下方显示的引导内容，为空时不追加</summary>
    [Category("外观与品牌")]
    [Description("错误引导文案。对话生成出错时在错误信息下方显示的引导内容，为空时不追加")]
    public String ErrorGuidance { get; set; } = "";
    #endregion

    #region 对话行为
    /// <summary>全局系统指令。注入每一个用户的每一次对话，置于模型指令之后、优先级最低，仅作兜底行为准则。为空时不注入</summary>
    [Category("对话行为")]
    [Description("全局系统指令。注入每一个用户的每一次对话，置于模型指令之后、优先级最低，仅作兜底行为准则。为空时不注入")]
    public String SystemInstruction { get; set; } = "";

    /// <summary>启用环境锚点。在系统提示词头部注入日期、星期、时区、位置、平台与语言，减少模型查时间/位置的工具调用；关闭时仅保留日期</summary>
    [Category("对话行为")]
    [Description("启用环境锚点。在系统提示词头部注入日期、星期、时区、位置、平台与语言；关闭时仅保留日期锚点")]
    public Boolean EnableEnvironmentAnchor { get; set; } = true;

    /// <summary>自动生成标题。首条消息后是否自动生成会话标题</summary>
    [Category("对话行为")]
    [Description("自动生成标题。首条消息后是否自动生成会话标题")]
    public Boolean AutoGenerateTitle { get; set; } = true;

    /// <summary>启用错误智能分析。规则无法识别服务商报错时，调用轻量模型翻译并给出建议</summary>
    /// <remarks>规则命中的常见错误（鉴权/额度/未开通/限流/审核/超时等）不消耗模型调用；关闭后仅使用内置规则。</remarks>
    [Category("对话行为")]
    [Description("启用错误智能分析。规则无法识别服务商报错时，调用轻量模型翻译成当前界面语言并给出处理建议；关闭后仅使用内置规则文案")]
    public Boolean EnableErrorAnalysis { get; set; } = true;

    /// <summary>默认模型。新用户的默认模型配置Id，0表示自动选择优先级最高的可用文本模型</summary>
    [Category("对话行为")]
    [Description("默认模型。新用户的默认模型配置Id，0表示自动选择优先级最高的可用文本模型")]
    public Int32 DefaultModel { get; set; }

    /// <summary>默认思考模式</summary>
    [Category("对话行为")]
    [Description("默认思考模式。Auto=自动，Think=深度思考，Fast=快速响应")]
    public ThinkingMode DefaultThinkingMode { get; set; } = ThinkingMode.Auto;

    /// <summary>服务端联网搜索模式。自动=按用户输入关键词判断；强制开启=每次请求都声明内置联网工具；不开启=不声明</summary>
    [Category("对话行为")]
    [Description("联网搜索模式。自动=按用户输入关键词判断；强制开启=每次请求都声明服务商内置联网工具；不开启=不声明")]
    public WebSearchMode WebSearchMode { get; set; } = WebSearchMode.Auto;

    /// <summary>轻量模型编码。简单任务（标题/摘要/蒸馏/记忆提取）使用，为空时自动选择</summary>
    /// <remarks>对应 ModelConfig.Code；自动选择策略：优先级最高的 flash/lite/mini/small 轻量文本模型，没有时回退到主模型。</remarks>
    [Category("对话行为")]
    [Description("轻量模型。标题生成、摘要压缩、知识蒸馏等简单任务调用的模型编码（ModelConfig.Code）；为空时自动选择优先级最高的 flash/lite/mini/small 轻量文本模型，没有时回退到主模型")]
    public String LightweightModel { get; set; } = "";

    /// <summary>嵌入模型编码。向量检索/嵌入场景使用，为空时自动选择</summary>
    /// <remarks>对应 ModelConfig.Code；自动选择策略：优先级最高的嵌入模型（SupportEmbedding=true），没有时退化为本地哈希嵌入。</remarks>
    [Category("对话行为")]
    [Description("嵌入模型。向量检索/向量嵌入场景调用的模型编码（ModelConfig.Code）；为空时自动选择优先级最高的嵌入模型（SupportEmbedding=true），没有时退化为本地哈希嵌入")]
    public String EmbedModel { get; set; } = "";

    /// <summary>重排序模型编码。CrossEncoder 二次精排场景使用，为空时跳过重排步骤</summary>
    /// <remarks>对应 ModelConfig.Code，模型必须支持 IRerankClient 接口（如 gte-rerank）。为空时召回结果直接按 BM25+向量融合分使用，不做 CrossEncoder 重排。</remarks>
    [Category("对话行为")]
    [Description("重排序模型。CrossEncoder 二次精排场景调用的模型编码（ModelConfig.Code）；为空时跳过重排序步骤，直接使用 BM25+向量融合分")]
    public String RerankModel { get; set; } = "";

    /// <summary>上下文轮数。每次请求携带的历史对话轮数（滑动窗口），默认40。不限制对话总轮数</summary>
    /// <remarks>窗口过小会让请求前缀每轮从头部变化，导致供应商前缀缓存（如 DeepSeek 上下文缓存）无法命中；
    /// 默认提高到 40 轮，超出窗口的更早历史仍由压缩/TokenBudgetPolicy 兜底。</remarks>
    [Category("对话行为")]
    [Description("上下文轮数。每次请求携带的历史对话轮数（滑动窗口），默认40。不限制对话总轮数，早期历史由滑动窗口自然淡出，成本由 TokenBudgetPolicy 兜底")]
    public Int32 DefaultContextRounds { get; set; } = 40;

    /// <summary>默认最大输出 Token。调用方未指定 max_tokens 时使用，默认 8192；0 表示不主动设置</summary>
    [Category("对话行为")]
    [Description("默认最大输出。普通对话未指定输出上限时发送给模型的 max_tokens，默认 8192。调大=允许更长回复但减少可用输入空间；0=不主动设置")]
    public Int32 DefaultMaxOutputTokens { get; set; } = 8192;

    /// <summary>思考模式默认最大输出 Token。开启思考且调用方未指定时使用，默认 65536；0 表示回退 DefaultMaxOutputTokens</summary>
    [Category("对话行为")]
    [Description("思考模式默认最大输出。开启思考且未指定输出上限时使用，默认 65536。调小可能截断推理链；0=回退普通默认值")]
    public Int32 ThinkingMaxOutputTokens { get; set; } = 65536;

    /// <summary>后台继续生成。浏览器关闭后模型继续生成</summary>
    [Category("对话行为")]
    [Description("后台继续生成。浏览器关闭后模型继续生成")]
    public Boolean BackgroundGeneration { get; set; } = true;

    /// <summary>用户隔离。启用后向LLM服务商透传User字段（Web=用户ID，Gateway/Channel=AppKey.UserId），用于服务商侧KVCache隔离</summary>
    [Category("对话行为")]
    [Description("用户隔离。启用后向LLM服务商透传User字段（Web=用户ID，Gateway/Channel=AppKey.UserId），用于服务商侧KVCache隔离；关闭时不发送User字段，减少对外信息暴露")]
    public Boolean EnableUserIsolation { get; set; } = false;

    /// <summary>聊天消息限流。每用户每分钟最大消息发送次数，0 表示不限制</summary>
    [Category("对话行为")]
    [Description("聊天消息限流。每用户每分钟最大消息发送次数，0 表示不限制")]
    public Int32 MaxMessagesPerMinute { get; set; } = 20;
    #endregion

    #region 附件与分享
    /// <summary>最大附件大小（MB）</summary>
    [Category("附件与分享")]
    [Description("最大附件大小（MB）。默认 100MB；接口硬上限 500MB")]
    public Int32 MaxAttachmentSize { get; set; } = 100;

    /// <summary>允许的文件扩展名</summary>
    [Category("附件与分享")]
    [Description("允许的文件扩展名")]
    public String AllowedExtensions { get; set; } = ".jpg,.jpeg,.png,.gif,.webp,.pdf,.docx,.doc,.xls,.xlsx,.ppt,.pptx,.txt,.md,.csv";

    /// <summary>分享有效期（分钟）。共享链接有效时间，0 表示永不过期，默认 30 分钟</summary>
    [Category("附件与分享")]
    [Description("分享有效期（分钟）。共享链接有效时间，0 表示永不过期，默认 30 分钟")]
    public Int32 ShareExpireMinutes { get; set; } = 30;

    /// <summary>允许匿名访问分享。开启后未登录用户也可查看分享链接；关闭后必须登录才能访问</summary>
    [Category("附件与分享")]
    [Description("允许匿名访问分享。开启后未登录用户也可查看分享链接；关闭后必须登录才能访问")]
    public Boolean AllowAnonymousShare { get; set; } = false;

    /// <summary>图像生成默认尺寸</summary>
    [Category("附件与分享")]
    [Description("图像生成默认尺寸")]
    public String DefaultImageSize { get; set; } = "1024*1024";
    #endregion

    #region API 网关
    /// <summary>启用 API 网关</summary>
    [Category("API 网关")]
    [Description("启用 API 网关")]
    public Boolean EnableGateway { get; set; } = true;

    /// <summary>网关限流。每分钟每用户最大请求次数</summary>
    [Category("API 网关")]
    [Description("网关限流。每分钟每用户最大请求次数")]
    public Int32 GatewayRateLimit { get; set; } = 60;

    /// <summary>网关领域模式。关闭时作为纯净 LLM 网关仅转发流量（鉴权/限流/配额/用量，不记录对话、不注入用户信息）；开启时按密钥能力启用知识/记忆/技能等窄插件并自动记录对话，与 Web 对话能力对齐</summary>
    [Category("API 网关")]
    [Description("网关领域模式。关闭=纯净LLM网关仅转发流量；开启=领域智能体网关（完整处理器链+对话记录），与Web对话能力对齐")]
    public Boolean EnableGatewayDomainMode { get; set; } = false;
    #endregion

    #region 工具与扩展
    /// <summary>启用函数调用</summary>
    [Category("工具与扩展")]
    [Description("启用函数调用")]
    public Boolean EnableFunctionCalling { get; set; } = true;

    /// <summary>启用 MCP 工具调用</summary>
    [Category("工具与扩展")]
    [Description("启用 MCP 工具调用")]
    public Boolean EnableMcp { get; set; } = true;

    /// <summary>工具仓位上限。每次请求注入完整 Schema 的工具数上限，超出的工具降级为纯文本目录；0 表示不限制，默认50</summary>
    [Category("工具与扩展")]
    [Description("工具仓位上限。每次请求注入完整 Schema 的工具数上限；超出的工具降级为纯文本目录；0 表示不限制，默认50")]
    public Int32 ToolSlotLimit { get; set; } = 50;

    /// <summary>工具结果最大字符数。工具返回结果超过此长度时自动截断并追加摘要提示，0表示不限制，默认80000</summary>
    [Category("工具与扩展")]
    [Description("工具结果最大字符数。工具返回结果超过此长度时自动截断并追加摘要提示，0表示不限制，默认80000")]
    public Int32 ToolResultMaxChars { get; set; } = 80000;

    /// <summary>工具调用最大轮次。防止工具调用无限递归，提升此值可让 Agent 完成需要更多步骤的复杂任务，默认10</summary>
    [Category("工具与扩展")]
    [Description("工具调用最大轮次。防止工具调用无限递归，提升此值可让 Agent 完成需要更多步骤的复杂任务，默认10")]
    public Int32 ToolMaxIterations { get; set; } = 10;

    /// <summary>启用工具循环运行预算。开启后可限制模型/工具调用数、运行时长、重复调用和连续错误，默认关闭</summary>
    [Category("工具与扩展")]
    [Description("启用工具循环运行预算。长任务建议开启，防止无限循环和费用失控，默认关闭")]
    public Boolean EnableToolBudget { get; set; }

    /// <summary>模型调用次数上限。0表示不限制</summary>
    [Category("工具与扩展")]
    [Description("模型调用次数上限。0表示不限制")]
    public Int32 ToolBudgetMaxModelCalls { get; set; }

    /// <summary>工具调用总数上限。0表示不限制</summary>
    [Category("工具与扩展")]
    [Description("工具调用总数上限。0表示不限制")]
    public Int32 ToolBudgetMaxToolCalls { get; set; }

    /// <summary>运行时长上限（秒）。0表示不限制</summary>
    [Category("工具与扩展")]
    [Description("运行时长上限（秒）。0表示不限制")]
    public Int32 ToolBudgetMaxDurationSeconds { get; set; }

    /// <summary>同名同参工具最大调用次数。默认2；0表示不限制</summary>
    [Category("工具与扩展")]
    [Description("同名同参工具最大调用次数。默认2；0表示不限制")]
    public Int32 ToolBudgetMaxRepeatedCalls { get; set; } = 2;

    /// <summary>连续整轮工具失败的最大轮数。默认6；0表示不限制</summary>
    [Category("工具与扩展")]
    [Description("连续整轮工具失败的最大轮数。默认6；0表示不限制")]
    public Int32 ToolBudgetMaxConsecutiveErrors { get; set; } = 6;

    /// <summary>工具循环运行预算。未启用时返回 null</summary>
    RunBudget? IToolRunBudgetSetting.Budget => EnableToolBudget
        ? new RunBudget
        {
            MaxModelCalls = ToolBudgetMaxModelCalls,
            MaxToolCalls = ToolBudgetMaxToolCalls,
            MaxDuration = ToolBudgetMaxDurationSeconds > 0 ? TimeSpan.FromSeconds(ToolBudgetMaxDurationSeconds) : TimeSpan.Zero,
            MaxRepeatedCalls = ToolBudgetMaxRepeatedCalls,
            MaxConsecutiveErrorRounds = ToolBudgetMaxConsecutiveErrors,
        }
        : null;

    /// <summary>技能内容最大字符数。技能提示词总长度超过此值时按优先级截断，默认150000</summary>
    [Category("工具与扩展")]
    [Description("技能内容最大字符数。技能提示词总长度超过此值时按优先级截断，默认150000")]
    public Int32 SkillBudgetChars { get; set; } = 150000;

    /// <summary>SQL查询允许的非查询操作。逗号分隔，默认只读；SELECT/WITH 始终允许不受此限制</summary>
    [Category("工具与扩展")]
    [Description("SQL查询允许的非查询操作（逗号分隔）。默认只读，仅 SELECT/WITH 查询始终允许；如需开放 INSERT/UPDATE/DELETE 等写操作需谨慎")]
    public String QuerySqlAllowedOperations { get; set; } = "";
    #endregion

    #region 功能开关
    /// <summary>启用用量统计</summary>
    [Category("功能开关")]
    [Description("启用用量统计")]
    public Boolean EnableUsageStats { get; set; } = true;

    /// <summary>启用可选插件。关闭后只保留 ChatPluginAttribute 标记的必选插件，核心对话仍可完成</summary>
    [Category("功能开关")]
    [Description("启用可选插件。关闭后只保留必选插件（配额、内容安全等）")]
    public Boolean EnableOptionalPlugins { get; set; } = true;

    /// <summary>推荐问题缓存。开启后命中有效的推荐问题缓存时直接回放，不调用模型；关闭后既不读取也不回写缓存</summary>
    [Category("功能开关")]
    [Description("推荐问题缓存。开启=命中有效的推荐问题缓存时直接回放答案，不调用模型；关闭=不读取也不回写缓存，始终调用模型")]
    public Boolean EnableSuggestedQuestionCache { get; set; } = true;

    #endregion

    #region 知识进化
    /// <summary>启用自动学习。对话结束后异步提取用户记忆，构建用户画像</summary>
    [Category("知识进化")]
    [Description("启用自动学习。对话结束后异步提取用户记忆，构建用户画像")]
    public Boolean EnableAutoLearning { get; set; } = true;

    /// <summary>学习最低字数。用户消息总字数低于该值且仅 1 轮时跳过记忆提取</summary>
    [Category("知识进化")]
    [Description("学习最低字数。用户消息总字数低于该值且仅 1 轮时跳过记忆提取")]
    public Int32 MinLearningContentLength { get; set; } = 50;
    #endregion
}
