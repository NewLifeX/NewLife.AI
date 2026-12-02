using System.Globalization;
using System.Text.RegularExpressions;
using NewLife.AI.Interfaces;
using NewLife.Caching;
using NewLife.Collections;
using NewLife.Log;

namespace NewLife.ChatAI.Services;

/// <summary>聊天错误解释服务。规则优先 + 轻量模型兜底，把服务商原始报错转换为面向用户的原因与建议</summary>
/// <remarks>
/// <para>规则命中（鉴权/额度/未开通/限流/审核/超时/服务端/参数/模型不存在/上下文超限）时直接返回本地化文案，零额外调用。</para>
/// <para>未识别时调用轻量模型翻译并给出建议，超时 <see cref="AnalysisTimeoutSeconds"/> 秒、结果缓存 24 小时，失败降级为通用文案。</para>
/// </remarks>
/// <param name="modelService">模型服务。用于解析轻量模型并调用；为 null 时只走规则</param>
/// <param name="cacheProvider">缓存提供者。为 null 时使用 <see cref="MemoryCache.Instance"/></param>
/// <param name="log">日志</param>
public class ChatErrorExplainService(ModelService? modelService, ICacheProvider? cacheProvider, ILog? log) : IChatErrorExplainer
{
    #region 常量
    /// <summary>轻量模型分析超时秒数。超时后降级为规则文案，避免阻塞错误提示</summary>
    public const Int32 AnalysisTimeoutSeconds = 6;

    /// <summary>模型分析结果缓存时长</summary>
    public static readonly TimeSpan CacheExpire = TimeSpan.FromHours(24);

    /// <summary>模型输出最大采用长度。超出视为无效输出，回退规则文案</summary>
    private const Int32 MaxModelOutputLength = 600;

    /// <summary>原始错误详情最大保留长度</summary>
    private const Int32 MaxDetailLength = 1500;

    /// <summary>缓存键前缀</summary>
    private const String CachePrefix = "ai:err-explain:";
    #endregion

    #region 属性
    /// <summary>是否启用轻量模型分析。关闭后仅使用内置规则；为 null 时视为启用</summary>
    public Func<Boolean>? Enabled { get; set; }

    private readonly ICache _cache = cacheProvider?.Cache ?? MemoryCache.Instance;
    #endregion

    #region 解释
    /// <inheritdoc/>
    public async Task<ChatErrorExplanation> ExplainAsync(String? rawError, String defaultCode, IConversation? conversation, Int32 fallbackModelId, CancellationToken cancellationToken = default)
    {
        var error = ChatErrorHelper.ParseProviderError(rawError);
        var category = ChatErrorHelper.ClassifyCategory(error);

        // 规则命中：上下文超限等已知类别直接给出本地化原因与建议
        if (category != ChatErrorCategory.Unknown) return BuildRuleExplanation(category, error, defaultCode);

        // 无有效错误信息时给出通用提示
        if (error.Message.IsNullOrEmpty()) return BuildRuleExplanation(ChatErrorCategory.Unknown, error, defaultCode);

        // 开关关闭或无可用的轻量模型时，降级为规则文案
        if (Enabled?.Invoke() == false) return BuildRuleExplanation(ChatErrorCategory.Unknown, error, defaultCode);

        var model = ResolveModel(fallbackModelId);
        if (model == null) return BuildRuleExplanation(ChatErrorCategory.Unknown, error, defaultCode);

        // 按“语言 + 错误指纹”缓存，同一错误重复出现不再调模型
        var language = CultureInfo.CurrentUICulture;
        var cacheKey = $"{CachePrefix}{language.Name}:{StableHash(error.Message!):x8}";
        var cached = _cache.Get<String>(cacheKey);
        if (!cached.IsNullOrEmpty())
        {
            var cachedResult = ParseModelOutput(cached!, error, defaultCode);
            if (cachedResult != null) return cachedResult;
        }

        var output = await AnalyzeAsync(model, error.Message!, language, conversation, cancellationToken).ConfigureAwait(false);
        if (output.IsNullOrEmpty()) return BuildRuleExplanation(ChatErrorCategory.Unknown, error, defaultCode);

        _cache.Set(cacheKey, output!, CacheExpire);

        return ParseModelOutput(output!, error, defaultCode) ?? BuildRuleExplanation(ChatErrorCategory.Unknown, error, defaultCode);
    }

    /// <summary>解析轻量模型。派生类可覆盖以便单元测试</summary>
    /// <param name="fallbackModelId">兜底模型编号</param>
    /// <returns>轻量模型配置</returns>
    protected virtual ModelConfig? ResolveModel(Int32 fallbackModelId) => modelService?.ResolveLightweightModel(fallbackModelId);

    /// <summary>调用轻量模型分析错误。派生类可覆盖以便单元测试</summary>
    /// <param name="model">轻量模型配置</param>
    /// <param name="detail">清理后的错误详情</param>
    /// <param name="language">目标语言</param>
    /// <param name="conversation">会话，用于记录用量</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>模型输出；不可用或超时返回 null</returns>
    protected virtual async Task<String?> AnalyzeAsync(ModelConfig model, String detail, CultureInfo language, IConversation? conversation, CancellationToken cancellationToken)
    {
        if (modelService == null) return null;

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(AnalysisTimeoutSeconds));

            var prompt = BuildPrompt(detail, language);
            var options = new ChatOptions { MaxTokens = 220, Temperature = 0.2, EnableThinking = false };
            var text = await modelService.CallAsync(model, conversation, prompt, null, options, "ErrorExplain", cts.Token).ConfigureAwait(false);

            if (text.IsNullOrEmpty()) return null;
            text = text!.Trim();
            if (text.Length > MaxModelOutputLength) return null;

            return text;
        }
        catch (OperationCanceledException)
        {
            log?.Warn("Error analysis timed out after {0}s; falling back to rule text", AnalysisTimeoutSeconds);
            return null;
        }
        catch (Exception ex)
        {
            log?.Warn("Error analysis failed; falling back to rule text: {0}", ex.Message);
            return null;
        }
    }

    /// <summary>构建模型提示词。要求固定两段格式，便于稳定解析</summary>
    /// <param name="detail">清理后的错误详情</param>
    /// <param name="language">目标语言</param>
    /// <returns>提示词</returns>
    protected virtual String BuildPrompt(String detail, CultureInfo language)
    {
        var name = language.EnglishName.IsNullOrEmpty() ? language.Name : language.EnglishName;

        return $"""
            You are a support assistant that explains AI service errors to end users.
            An AI provider returned the error below while generating a chat reply.
            Reply in {name}, in at most 2 short sentences for the cause and at most 3 numbered actions for the advice.
            Use exactly this format and keep the two English labels:
            CAUSE: <one short sentence>
            ADVICE: <one line with up to 3 numbered actions>
            Do not output the raw JSON, request ids, HTTP status codes, or markdown headings.

            Error: {detail}
            """;
    }

    /// <summary>解析模型输出。要求 CAUSE/ADVICE 两段，缺失时把整体作为原因</summary>
    /// <param name="output">模型输出</param>
    /// <param name="error">服务商错误详情</param>
    /// <param name="defaultCode">未识别时的默认错误码</param>
    /// <returns>解释结果；输出无效时返回 null</returns>
    protected virtual ChatErrorExplanation? ParseModelOutput(String output, ProviderError error, String defaultCode)
    {
        if (output.IsNullOrEmpty()) return null;

        var cause = ExtractSection(output, "CAUSE");
        var advice = ExtractSection(output, "ADVICE");

        if (cause.IsNullOrEmpty() && advice.IsNullOrEmpty())
        {
            // 未按格式输出时整体作为原因，避免丢弃模型结果
            cause = output.Trim();
            advice = L.T(DefaultAdvice);
        }

        return new ChatErrorExplanation
        {
            Code = defaultCode.IsNullOrEmpty() ? "STREAM_ERROR" : defaultCode,
            Category = ChatErrorHelper.ClassifyCategory(error),
            Cause = cause.IsNullOrEmpty() ? L.T(UnknownCause) : cause,
            Advice = advice.IsNullOrEmpty() ? L.T(DefaultAdvice) : advice,
            Detail = TruncateDetail(error.Raw),
            RequestId = error.RequestId,
            FromModel = true,
            Retryable = IsRetryable(ChatErrorHelper.ClassifyCategory(error)),
        };
    }

    #endregion

    #region 规则文案
    /// <summary>规则文案：原因</summary>
    public const String UnknownCause = "The AI provider returned an error.";

    /// <summary>规则文案：通用建议</summary>
    public const String DefaultAdvice = "Retry later; if the problem persists, send the raw error details below to the administrator.";

    /// <summary>判断错误类别是否值得重试。限流、超时、服务端异常与未识别错误可重试；
    /// 鉴权、额度、未开通、参数非法、模型不存在、上下文超限与内容审核需要改变配置或输入，重试无法解决</summary>
    /// <param name="category">错误类别</param>
    /// <returns>值得重试返回 true</returns>
    public static Boolean IsRetryable(ChatErrorCategory category) => category switch
    {
        ChatErrorCategory.RateLimit => true,
        ChatErrorCategory.Timeout => true,
        ChatErrorCategory.ServerError => true,
        ChatErrorCategory.Unknown => true,
        _ => false,
    };

    /// <summary>按类别生成规则解释（不调用模型）。供解释器缺席时兜底使用</summary>
    /// <param name="category">错误类别</param>
    /// <param name="error">服务商错误详情，可为 null</param>
    /// <param name="defaultCode">默认错误码</param>
    /// <returns>解释结果</returns>
    public static ChatErrorExplanation BuildRuleExplanation(ChatErrorCategory category, ProviderError? error, String defaultCode)
    {
        var (code, cause, advice) = category switch
        {
            ChatErrorCategory.Auth => ("PROVIDER_AUTH_FAILED",
                L.T("The API key is invalid, expired, or lacks permission for this model."),
                L.T("Check the API key in the admin console: 1) confirm the key is complete and not expired; 2) confirm it is allowed to use this model; 3) or switch to another model/provider.")),
            ChatErrorCategory.Quota => ("PROVIDER_QUOTA_EXCEEDED",
                L.T("The provider account has insufficient balance or has reached its quota limit."),
                L.T("Recharge the provider account or raise the quota, or switch to another model/provider.")),
            ChatErrorCategory.NotActivated => ("PROVIDER_NOT_ACTIVATED",
                L.T("The provider account or model is not activated."),
                L.T("Activate the product or model in the provider console, or switch to another model/provider.")),
            ChatErrorCategory.RateLimit => ("PROVIDER_RATE_LIMITED",
                L.T("Too many requests were sent to the provider in a short period."),
                L.T("Wait a few seconds and retry; if it keeps happening, reduce the request frequency or switch to another model.")),
            ChatErrorCategory.ContentPolicy => ("PROVIDER_CONTENT_BLOCKED",
                L.T("The request was rejected by the provider's content safety policy."),
                L.T("Remove sensitive or restricted content and retry.")),
            ChatErrorCategory.Timeout => ("PROVIDER_TIMEOUT",
                L.T("The provider did not respond in time, or the network connection failed."),
                L.T("Retry later; check the network or proxy settings; contact the administrator if the problem persists.")),
            ChatErrorCategory.ServerError => ("PROVIDER_SERVER_ERROR",
                L.T("The provider service is temporarily unavailable."),
                L.T("Retry later; contact the administrator if the problem persists.")),
            ChatErrorCategory.InvalidRequest => ("PROVIDER_INVALID_REQUEST",
                L.T("The provider rejected the request parameters."),
                L.T("Check the model parameters or settings, shorten the input, and retry.")),
            ChatErrorCategory.ModelNotFound => ("MODEL_UNAVAILABLE",
                L.T("The requested model does not exist or is not available on this account."),
                L.T("Choose another model, or ask the administrator to enable this model.")),
            ChatErrorCategory.ContextTooLong => ("CONTEXT_TOO_LONG",
                BuildContextCause(error?.Message),
                L.T("Start a new conversation, shorten the input (remove long history or pasted documents), or ask the administrator to raise the context limit.")),
            _ => (defaultCode.IsNullOrEmpty() ? "STREAM_ERROR" : defaultCode,
                L.T(UnknownCause),
                L.T(DefaultAdvice)),
        };

        return new ChatErrorExplanation
        {
            Code = code,
            Category = category,
            Cause = cause,
            Advice = advice,
            Detail = TruncateDetail(error?.Raw),
            RequestId = error?.RequestId,
            FromModel = false,
            Retryable = IsRetryable(category),
        };
    }

    /// <summary>上下文超限原因。解析出窗口上限时附带数值</summary>
    /// <param name="message">错误原文</param>
    /// <returns>本地化原因</returns>
    private static String BuildContextCause(String? message)
    {
        var limit = ChatErrorHelper.TryExtractContextLength(message);
        return limit is > 0
            ? L.T("The conversation exceeds the model's context window limit ({0:N0} tokens).", limit.Value)
            : L.T("The conversation exceeds the model's context window limit.");
    }

    /// <summary>截断原始错误详情，避免超大报文进入消息正文</summary>
    /// <param name="raw">原始错误文本</param>
    /// <returns>截断后的文本，空输入返回 null</returns>
    public static String? TruncateDetail(String? raw)
    {
        if (raw.IsNullOrEmpty()) return null;

        return raw!.Length > MaxDetailLength ? raw[..MaxDetailLength] + "..." : raw;
    }

    #endregion

    #region 格式化
    /// <summary>拼装 Web 端错误块（Markdown）。含原因、建议与折叠的原始错误详情</summary>
    /// <param name="explanation">错误解释</param>
    /// <returns>Markdown 文本</returns>
    public static String BuildMarkdown(ChatErrorExplanation explanation)
    {
        var sb = Pool.StringBuilder.Get();
        sb.Append("⚠️ ");
        sb.Append(L.T("Generation interrupted: {0}", explanation.Cause));

        var advice = explanation.Advice;
        if (!advice.IsNullOrEmpty())
        {
            sb.AppendLine().AppendLine();
            sb.Append(L.T("Advice: {0}", advice));
        }

        if (!explanation.Detail.IsNullOrEmpty())
        {
            sb.AppendLine().AppendLine();
            sb.AppendLine("<details>");
            sb.Append("<summary>");
            sb.Append(L.T("Raw error details (for troubleshooting)"));
            sb.AppendLine("</summary>");
            sb.AppendLine();
            sb.AppendLine("```text");
            // 防止详情中的三反引号提前闭合代码块
            sb.AppendLine(explanation.Detail!.Replace("```", "'''"));
            sb.AppendLine("```");
            sb.AppendLine();
            sb.Append("</details>");
        }

        return sb.Return(true)!;
    }

    /// <summary>拼装渠道端错误块（纯文本）。不含 HTML 折叠块，适配 IM 消息</summary>
    /// <param name="explanation">错误解释</param>
    /// <returns>纯文本</returns>
    public static String BuildPlainText(ChatErrorExplanation explanation)
    {
        var sb = Pool.StringBuilder.Get();
        sb.Append(L.T("[Generation interrupted] {0}", explanation.Cause));

        var advice = explanation.Advice;
        if (!advice.IsNullOrEmpty())
        {
            sb.AppendLine().Append(L.T("Advice: {0}", advice));
        }

        return sb.Return(true)!;
    }

    /// <summary>在正文末尾追加错误块。使用隐藏标记分隔，便于构建对话上下文时剥离</summary>
    /// <param name="content">已有正文，可为 null</param>
    /// <param name="block">错误块（Markdown 或纯文本）</param>
    /// <returns>追加后的正文；已包含错误块时原样返回</returns>
    public static String AppendErrorBlock(String? content, String? block)
    {
        if (block.IsNullOrEmpty()) return content ?? String.Empty;

        if (!content.IsNullOrEmpty())
        {
            if (content!.Contains(ErrorBlockMarker, StringComparison.Ordinal)) return content;

            return content.TrimEnd() + "\n\n" + ErrorBlockMarker + "\n" + block;
        }

        return ErrorBlockMarker + "\n" + block;
    }

    /// <summary>错误块隐藏标记。刷新/续传时据此去重，构建历史上下文时据此剥离</summary>
    public const String ErrorBlockMarker = "<!--ai-error-->";

    /// <summary>剥离正文中的错误块，返回纯正文。用于构建对话历史</summary>
    /// <param name="content">消息正文</param>
    /// <returns>剥离后的正文；无标记时原样返回</returns>
    public static String? StripErrorBlock(String? content)
    {
        if (content.IsNullOrEmpty()) return content;

        var idx = content!.IndexOf(ErrorBlockMarker, StringComparison.Ordinal);
        if (idx < 0) return content;

        var text = content[..idx].TrimEnd();
        return text.Length > 0 ? text : null;
    }

    /// <summary>去掉错误块前的隐藏标记，保留错误块本身。用于下发 DTO，避免前端复制/导出带上不可见注释</summary>
    /// <param name="content">消息正文</param>
    /// <returns>不含隐藏标记的正文</returns>
    public static String CleanErrorMarker(String? content)
    {
        if (content.IsNullOrEmpty()) return content ?? String.Empty;
        if (!content!.Contains(ErrorBlockMarker, StringComparison.Ordinal)) return content;

        return content.Replace(ErrorBlockMarker + "\n", String.Empty, StringComparison.Ordinal).Replace(ErrorBlockMarker, String.Empty, StringComparison.Ordinal).Trim();
    }

    #endregion

    #region 辅助
    /// <summary>提取模型输出中的指定段落。支持 "CAUSE:" 与 "**CAUSE**：" 等写法</summary>
    /// <param name="text">模型输出</param>
    /// <param name="label">段落标签（CAUSE/ADVICE）</param>
    /// <returns>段落文本，未找到返回 null</returns>
    private static String? ExtractSection(String text, String label)
    {
        var m = Regex.Match(text, $@"(?:^|\n)\s*\**\s*{label}\s*\**\s*[:：]\s*(.+?)(?=\n\s*\**\s*(?:CAUSE|ADVICE)\s*\**\s*[:：]|$)", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        if (!m.Success) return null;

        var value = m.Groups[1].Value.Trim().Trim('*').Trim();
        return value.Length > 0 ? value : null;
    }

    /// <summary>稳定哈希（FNV-1a）。跨进程一致，用于缓存键</summary>
    /// <param name="text">文本</param>
    /// <returns>32 位哈希</returns>
    private static Int32 StableHash(String text)
    {
        unchecked
        {
            var hash = (Int32)2166136261;
            foreach (var ch in text)
            {
                hash ^= ch;
                hash *= 16777619;
            }
            return hash;
        }
    }
    #endregion
}
