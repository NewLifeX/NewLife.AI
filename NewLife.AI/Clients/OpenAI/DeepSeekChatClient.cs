using NewLife.AI.Models;
using NewLife.Serialization;

namespace NewLife.AI.Clients.OpenAI;

/// <summary>DeepSeek（深度求索）对话客户端。兼容 OpenAI Chat Completions 协议，处理 DeepSeek 专属参数差异</summary>
/// <remarks>
/// 与标准 OpenAI 协议的主要差异：
/// <list type="bullet">
/// <item>思考控制：<see cref="IChatRequest.EnableThinking"/> 映射为 <c>thinking: {type: "enabled"|"disabled"}</c>，而非 OpenAI 不支持的 <c>enable_thinking</c></item>
/// <item>deepseek-reasoner 始终输出 <c>reasoning_content</c> 思维链，不支持 temperature/top_p/presence_penalty/frequency_penalty 及部分采样参数</item>
/// <item>reasoning_content 字段由基类 <see cref="OpenAIClientBase.ParseChatMessage"/> 负责解析，无需额外处理</item>
/// <item>V4.1 系列（deepseek-flash/v4-pro）统一上下文 1M、支持工具调用，deepseek-flash 支持图像理解；
/// 旧名 v4-flash/vision-exp 请求由 V4.1 Flash 服务，deepseek-chat/reasoner 作为兼容别名保留</item>
/// <item>模型能力推断（思考/工具/上下文/价格）由 deepseek 模型家族统一接管（见 <see cref="ModelFamilies"/>），
/// 跨平台（DashScope/腾讯/火山等）托管 deepseek 模型时能力一致，服务商价格可精确注册覆盖</item>
/// </list>
/// </remarks>
[AiClient("DeepSeek", "深度求索", "https://api.deepseek.com", Description = "DeepSeek 系列推理和对话模型", Order = 2)]
[AiClientModel("deepseek-flash", "DeepSeek Flash", Code = "DeepSeek", Thinking = true, FunctionCalling = true, Vision = true, ContextLength = 1048576, MaxOutputTokens = 393216, ReasoningEfforts = "low,high,max", InputPrice = 2.07, OutputPrice = 8.28, CachedInputPrice = 0.0414)]
[AiClientModel("deepseek-v4-pro", "DeepSeek V4 Pro", Code = "DeepSeek", Thinking = true, FunctionCalling = true, ContextLength = 1048576, MaxOutputTokens = 393216, ReasoningEfforts = "low,high,max", InputPrice = 9.108, OutputPrice = 27.324, CachedInputPrice = 0.3036)]
[AiClientModel("deepseek-v4-flash", "DeepSeek V4 Flash", Code = "DeepSeek", Thinking = true, FunctionCalling = true, ContextLength = 1048576, MaxOutputTokens = 393216, ReasoningEfforts = "low,high,max", InputPrice = 2.07, OutputPrice = 8.28, CachedInputPrice = 0.0414)]
[AiClientModel("deepseek-v4-flash-vision-exp", "DeepSeek V4 Flash Vision", Code = "DeepSeek", Thinking = true, FunctionCalling = true, Vision = true, ContextLength = 1048576, MaxOutputTokens = 393216, ReasoningEfforts = "low,high,max", InputPrice = 2.07, OutputPrice = 8.28, CachedInputPrice = 0.0414)]
public class DeepSeekChatClient : OpenAIClientBase, IBalanceClient, ISystemHistorySupport
{
    #region 属性
    /// <inheritdoc/>
    public override String Name { get; set; } = "深度求索";
    #endregion

    #region 构造
    /// <summary>用连接选项初始化 DeepSeek 客户端</summary>
    /// <param name="options">连接选项（Endpoint、ApiKey、Model 等）</param>
    public DeepSeekChatClient(AiClientOptions options) : base(options) { }

    /// <summary>以 API 密钥和可选模型快速创建 DeepSeek 客户端</summary>
    /// <param name="apiKey">API 密钥</param>
    /// <param name="model">默认模型编码，为空时由每次请求指定</param>
    /// <param name="endpoint">API 地址覆盖；为空时使用内置默认地址</param>
    public DeepSeekChatClient(String apiKey, String? model = null, String? endpoint = null)
        : this(new AiClientOptions { ApiKey = apiKey, Model = model, Endpoint = endpoint }) { }
    #endregion

    #region 辅助
    /// <summary>探测 DeepSeek Flash 系列的历史内系统更新能力。只有已知支持该语义的模型才确认，其余一律保守回退</summary>
    /// <param name="model">本次请求的模型编码；为空时使用客户端默认模型</param>
    /// <returns>能力探测结果</returns>
    public SystemHistorySupport GetSystemHistorySupport(String? model)
    {
        var code = model.IsNullOrWhiteSpace() ? _options.Model : model;
        return SystemHistoryModels.IsDeepSeekFlash(code)
            ? SystemHistorySupport.Enabled
            : SystemHistorySupport.Unsupported(SystemHistoryFallbackReasons.NotSupported);
    }

    /// <summary>构建 DeepSeek 专属请求体</summary>
    /// <remarks>
    /// 在标准 OpenAI 请求基础上做多项调整：
    /// <list type="number">
    /// <item>将 <c>enable_thinking</c> 替换为 DeepSeek 协议的 <c>thinking: {type: "enabled"|"disabled"}</c></item>
    /// <item>deepseek-reasoner 不支持采样调参与工具调用，相关字段一律移除，避免无谓噪音</item>
    /// <item>官方约束：客户端工具与 <c>deepseek_web_search</c> 同时声明时，必须处于思考模式；快速（非思考）模式不自动联网，显式联网在存在客户端工具时也跳过服务端工具声明，绝不擅自开启思考</item>
    /// </list>
    /// </remarks>
    /// <param name="request">统一请求接口</param>
    /// <returns>可直接序列化为 JSON 的请求字典</returns>
    protected override Object BuildRequest(IChatRequest request)
    {
        // 用 BuildBody 返回字典，便于精细增删字段
        var dic = ChatCompletionRequest.BuildBody(request);

        // DeepSeek 不识别 enable_thinking，替换为 thinking: {type: ...}
        dic.Remove("enable_thinking");
        if (request.EnableThinking != null)
        {
            var thinkingType = request.EnableThinking.Value ? "enabled" : "disabled";
            dic["thinking"] = new Dictionary<String, Object> { ["type"] = thinkingType };
        }

        // deepseek-reasoner 始终推理，temperature/top_p 等传入不报错但无效；
        // tools/tool_choice 不支持且可能导致 API 报错，一并移除
        var model = request.Model ?? _options.Model ?? "";
        if (model.Contains("reasoner", StringComparison.OrdinalIgnoreCase))
        {
            dic.Remove("temperature");
            dic.Remove("top_p");
            dic.Remove("presence_penalty");
            dic.Remove("frequency_penalty");
            dic.Remove("tools");
            dic.Remove("tool_choice");
            dic.Remove("parallel_tool_calls");
        }

        // 该端点只有 Flash 接受随回答顺带生成标题；禁用后上层仍会走独立标题请求。
        if (model.Contains("deepseek", StringComparison.OrdinalIgnoreCase) &&
            model.Contains("flash", StringComparison.OrdinalIgnoreCase) &&
            request[ChatOptions.EnableTitleKey] is Boolean enableTitle && enableTitle)
            dic["title"] = new Dictionary<String, Object> { ["enabled"] = true };

        // 服务端联网工具：仅 deepseek-flash 支持；未显式指定时，仅思考模式按用户提问自动判断
        var enableWebSearch = (request as ChatOptions)?.EnableWebSearch
            ?? (request as ChatCompletionRequest)?.EnableWebSearch
            ?? request["EnableWebSearch"] as Boolean?;
        if (enableWebSearch == null && !IsThinkingDisabled(dic) && HasWebSearchIntent(request))
            enableWebSearch = true;
        if (enableWebSearch == true &&
            model.Contains("deepseek-flash", StringComparison.OrdinalIgnoreCase) &&
            !(request.ToolChoice is String tc && tc.EqualIgnoreCase("none")))
        {
            // DeepSeek 官方约束：客户端函数工具与 deepseek_web_search 同时声明时，必须处于思考模式，否则返回 400。
            // 思考模式由调用方决定，这里不擅自切换；非思考模式已有客户端工具时只能放弃声明联网工具。
            if (IsThinkingDisabled(dic) && HasClientTools(dic))
            {
                Log.Info("[{0}] 非思考模式已声明客户端工具，跳过 DeepSeek 联网工具声明", Name);
            }
            else
            {
                var tools = new List<Object>();
                if (dic.TryGetValue("tools", out var toolsObj) && toolsObj is IList<Object> existing)
                {
                    foreach (var item in existing)
                    {
                        // 避免重复声明；同名服务端工具只能出现一次
                        if (item is IDictionary<String, Object> d &&
                            d.TryGetValue("type", out var type) &&
                            type is String s &&
                            (s.EqualIgnoreCase("deepseek_web_search") || s.EqualIgnoreCase("deepseek_read_url")))
                            continue;
                        tools.Add(item);
                    }
                }
                tools.Insert(0, new Dictionary<String, Object> { ["type"] = "deepseek_web_search", ["name"] = "deepseek_web_search" });
                tools.Insert(1, new Dictionary<String, Object> { ["type"] = "deepseek_read_url", ["name"] = "deepseek_read_url" });
                dic["tools"] = tools;
                // 服务端工具不能被 tool_choice 强制指定，但函数工具需要 auto 才能继续调用
                dic["tool_choice"] = "auto";

                // 声明联网工具后，以下参数由服务端接管，传入会被忽略（官方文档）
                dic.Remove("temperature");
                dic.Remove("top_p");
                dic.Remove("presence_penalty");
                dic.Remove("frequency_penalty");
                dic.Remove("stop");
                dic.Remove("seed");
                dic.Remove("n");
                dic.Remove("parallel_tool_calls");
            }
        }

        // DeepSeek 思考模式且请求带 tools 时，历史 assistant 必须完整回传 reasoning_content。
        // 快速模式产生的历史没有思考内容，缺失时以空串占位，避免切换到思考模式后 400。
        if (!IsThinkingDisabled(dic) && HasTools(dic) &&
            dic.TryGetValue("messages", out var messageValue) && messageValue is IList<Object> messages)
            FillMissingReasoningContent(messages);

        return dic;
    }

    /// <summary>判断请求体是否显式关闭思考模式</summary>
    private static Boolean IsThinkingDisabled(IDictionary<String, Object> body) =>
        body.TryGetValue("thinking", out var thinking) &&
        thinking is IDictionary<String, Object> thinkingDic &&
        thinkingDic.TryGetValue("type", out var type) &&
        type is String text && text.EqualIgnoreCase("disabled");

    /// <summary>判断请求体是否声明了客户端函数工具</summary>
    private static Boolean HasClientTools(IDictionary<String, Object> body)
    {
        if (!body.TryGetValue("tools", out var value) || value is not IList<Object> tools) return false;

        foreach (var item in tools)
        {
            if (item is IDictionary<String, Object> tool &&
                tool.TryGetValue("type", out var type) &&
                type is String text &&
                !text.EqualIgnoreCase("deepseek_web_search") &&
                !text.EqualIgnoreCase("deepseek_read_url"))
                return true;
        }

        return false;
    }

    /// <summary>判断请求体是否声明了工具</summary>
    private static Boolean HasTools(IDictionary<String, Object> body) =>
        body.TryGetValue("tools", out var value) && value is IList<Object> tools && tools.Count > 0;

    /// <summary>为缺失 reasoning_content 的历史 assistant 消息补空串</summary>
    private static void FillMissingReasoningContent(IList<Object> messages)
    {
        foreach (var item in messages)
        {
            if (item is IDictionary<String, Object> message &&
                message.TryGetValue("role", out var role) &&
                role is String text && text.EqualIgnoreCase("assistant") &&
                !message.ContainsKey("reasoning_content"))
                message["reasoning_content"] = "";
        }
    }

    // 搜索意图关键词：与 DashScope 的自动搜索保持同一套判断
    private static readonly String[] _searchKeywords =
    [
        "搜索", "查一下", "查询", "查找", "找一找", "最新", "实时", "当前", "今天", "今日",
        "新闻", "资讯", "股价", "股票", "天气", "汇率", "价格", "排行", "榜单",
        "什么时候", "发布了吗", "有没有", "最近", "目前", "现在",
        "search", "latest", "current", "today", "news", "price",
    ];

    /// <summary>判断最后一条用户消息是否包含联网搜索意图</summary>
    /// <param name="request">统一请求</param>
    /// <returns>包含链接或搜索关键词时返回 true</returns>
    private static Boolean HasWebSearchIntent(IChatRequest request)
    {
        var text = request.Messages?.LastOrDefault(m => m.Role.EqualIgnoreCase("user"))?.Content as String;
        if (text.IsNullOrEmpty()) return false;
        if (text.Contains("http://", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("https://", StringComparison.OrdinalIgnoreCase))
            return true;

        foreach (var keyword in _searchKeywords)
        {
            if (text.Contains(keyword, StringComparison.OrdinalIgnoreCase)) return true;
        }

        return false;
    }
    #endregion

    #region 余额查询
    /// <summary>查询 DeepSeek 账号余额。调用 GET https://api.deepseek.com/user/balance</summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>余额信息，查询失败时返回 null</returns>
    public async Task<BalanceResponse?> GetBalanceAsync(CancellationToken cancellationToken = default)
    {
        var url = BuildApiUrl("/user/balance");
        var json = await TryGetAsync(url, _options, cancellationToken).ConfigureAwait(false);
        if (json == null) return null;

        var dic = JsonParser.Decode(json);
        if (dic == null) return null;

        var response = new BalanceResponse
        {
            IsAvailable = dic.TryGetValue("is_available", out var ia) && ia.ToBoolean(),
        };

        if (dic["balance_infos"] is IList<Object> list)
        {
            var infos = new List<BalanceInfo>(list.Count);
            foreach (var item in list)
            {
                if (item is not IDictionary<String, Object> d) continue;
                infos.Add(new BalanceInfo
                {
                    Currency = d.TryGetValue("currency", out var c) ? c as String : null,
                    TotalBalance = d.TryGetValue("total_balance", out var tb) ? tb.ToDecimal() : null,
                    GrantedBalance = d.TryGetValue("granted_balance", out var gb) ? gb.ToDecimal() : null,
                    ToppedUpBalance = d.TryGetValue("topped_up_balance", out var tub) ? tub.ToDecimal() : null,
                });
            }
            response.BalanceInfos = [.. infos];
        }

        return response;
    }
    #endregion
}
