using System.Text.RegularExpressions;
using NewLife.Remoting;
using NewLife.Serialization;

namespace NewLife.AI.Models;

/// <summary>聊天错误信息。由 <see cref="ChatErrorHelper.Classify"/> 生成，包含错误码与面向用户的友好文案</summary>
public class ChatErrorInfo
{
    /// <summary>错误码（如 CONTEXT_TOO_LONG、STREAM_ERROR）</summary>
    public String Code { get; set; } = "STREAM_ERROR";

    /// <summary>面向用户的错误描述。上下文超限时替换为友好文案，其余错误保持原始信息</summary>
    public String Message { get; set; } = String.Empty;

    /// <summary>模型上下文窗口上限（Token 数）。从错误原文解析，解析不到时为 null</summary>
    public Int64? ContextLength { get; set; }
}

/// <summary>服务商错误分类。用于把各服务商差异极大的报错归入统一类别，供上层生成友好提示</summary>
public enum ChatErrorCategory
{
    /// <summary>未识别</summary>
    Unknown,

    /// <summary>鉴权失败。密钥无效/过期/无权限</summary>
    Auth,

    /// <summary>额度不足。余额、配额或计费问题</summary>
    Quota,

    /// <summary>未开通。服务商账号或模型产品未激活</summary>
    NotActivated,

    /// <summary>触发限流</summary>
    RateLimit,

    /// <summary>内容审核拦截</summary>
    ContentPolicy,

    /// <summary>超时或网络异常</summary>
    Timeout,

    /// <summary>服务端错误</summary>
    ServerError,

    /// <summary>请求参数非法</summary>
    InvalidRequest,

    /// <summary>模型不存在或不可用</summary>
    ModelNotFound,

    /// <summary>上下文超限</summary>
    ContextTooLong,
}

/// <summary>服务商错误详情。从原始响应体剥壳后得到的结构化信息</summary>
public class ProviderError
{
    /// <summary>核心错误信息。服务商返回的可读描述，已去掉 JSON 外壳与客户端前缀</summary>
    public String? Message { get; set; }

    /// <summary>错误码。如 invalid_api_key、429、InvalidParameter</summary>
    public String? Code { get; set; }

    /// <summary>错误类型。如 invalid_request_error、error</summary>
    public String? Type { get; set; }

    /// <summary>请求编号。便于服务商侧排查</summary>
    public String? RequestId { get; set; }

    /// <summary>原始错误文本。保留完整报文供排查，未做翻译</summary>
    public String Raw { get; set; } = String.Empty;

    /// <summary>是否成功解析出结构化字段</summary>
    public Boolean Parsed => !Message.IsNullOrEmpty() || !Code.IsNullOrEmpty() || !Type.IsNullOrEmpty();
}

/// <summary>聊天错误识别与友好化帮助类。识别服务商返回的上下文超限错误，转换为用户可理解的提示</summary>
/// <remarks>
/// 主流网关/服务商上下文超限错误文案差异较大，采用多模式匹配：
/// OpenAI/LiteLLM（context_length_exceeded、maximum context length）、Anthropic（prompt is too long）、
/// Ollama（context window）、阿里云 qwen（Range of input length should be [1, N]）以及中文文案。
/// 命中时返回 <c>CONTEXT_TOO_LONG</c> 错误码与操作建议；未命中保持原始信息，不影响既有错误链路。
/// </remarks>
public static class ChatErrorHelper
{
    /// <summary>上下文超限错误码。前端/调用方据此展示友好提示</summary>
    public const String ContextTooLongCode = "CONTEXT_TOO_LONG";

    /// <summary>上下文超限识别模式（不区分大小写）。命中任一即判定为上下文超限</summary>
    private static readonly String[] _patterns =
    [
        // OpenAI / LiteLLM
        "context_length_exceeded",
        "maximum context length",
        "max context length",
        "context window",
        // Anthropic
        "prompt is too long",
        "request too large",
        // 通用
        "too many tokens",
        "token limit",
        "token limit exceeded",
        "exceeds the maximum",
        // 阿里云 qwen / DashScope
        "input length",
        "range of input length",
        // 中文
        "上下文超",
        "超出上下文",
        "上下文窗口",
        "输入长度",
        "内容过长",
        "token数超限",
    ];

    /// <summary>判断错误文本是否属于上下文超限</summary>
    /// <param name="message">错误文本（异常 Message 或服务商返回体）</param>
    /// <returns>命中返回 true</returns>
    public static Boolean IsContextLengthError(String? message)
    {
        if (String.IsNullOrEmpty(message)) return false;

        // net45/netstandard2.0 上 IsNullOrEmpty 无 [NotNullWhen] 注解，需 ! 显式声明守卫后的非空（跨 TFM 编译警告清零）
        foreach (var p in _patterns)
        {
            if (message!.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        }
        return false;
    }

    /// <summary>从错误文本解析模型上下文窗口上限。支持 [1, N]、maximum/max context length is N、context window is N 等格式</summary>
    /// <param name="message">错误文本</param>
    /// <returns>窗口上限（Token 数），解析失败返回 null</returns>
    public static Int64? TryExtractContextLength(String? message)
    {
        if (String.IsNullOrEmpty(message)) return null;

        var m = Regex.Match(message,
            @"\[1,\s*(\d+)\]|maximum context length (?:is|of)\s*(\d+)|max context length (?:is|of)\s*(\d+)|context window (?:is|of)\s*(\d+)|window (?:is|of)\s*(\d+)",
            RegexOptions.IgnoreCase);
        if (m.Success)
        {
            for (var i = 1; i < m.Groups.Count; i++)
            {
                if (m.Groups[i].Success && Int64.TryParse(m.Groups[i].Value, out var v) && v > 0)
                    return v;
            }
        }
        return null;
    }

    /// <summary>生成上下文超限的友好提示文案</summary>
    /// <param name="contextLength">模型上下文窗口上限（Token 数），可解析时带上数值</param>
    /// <returns>面向用户的友好文案</returns>
    public static String BuildContextLimitMessage(Int64? contextLength)
    {
        if (contextLength is > 0)
            return $"对话内容已超出当前模型的上下文窗口限制（{contextLength:N0} tokens）。请尝试：1）开启新会话并重新提问；2）精简输入内容（如删除过长的历史消息或缩减粘贴的文档）；3）若持续出现请联系管理员调整模型上下文配置。";
        return "对话内容已超出当前模型的上下文窗口限制。请尝试：1）开启新会话并重新提问；2）精简输入内容（如删除过长的历史消息或缩减粘贴的文档）；3）若持续出现请联系管理员调整模型上下文配置。";
    }

    /// <summary>识别并友好化错误文本。上下文超限时替换为友好文案，其余错误保持原始信息</summary>
    /// <param name="message">错误文本（异常 Message 或服务商返回体）</param>
    /// <param name="defaultCode">未命中时的错误码，默认 STREAM_ERROR</param>
    /// <returns>错误信息（码 + 文案）</returns>
    public static ChatErrorInfo Classify(String? message, String defaultCode = "STREAM_ERROR")
    {
        if (IsContextLengthError(message))
        {
            var limit = TryExtractContextLength(message);
            return new ChatErrorInfo
            {
                Code = ContextTooLongCode,
                Message = BuildContextLimitMessage(limit),
                ContextLength = limit,
            };
        }

        return new ChatErrorInfo { Code = defaultCode, Message = message ?? String.Empty };
    }

    #region 解析与分类

    /// <summary>原始错误文本最大保留长度。超出部分截断，避免异常报文撑爆日志与消息正文</summary>
    private const Int32 MaxRawLength = 2000;

    /// <summary>客户端异常前缀。如 "[MiMo] 流式错误 "、"[DashScope] Error "</summary>
    private static readonly Regex _clientPrefixRx = new(@"^\s*\[[^\]]{1,60}\]\s*(?:流式错误|Streaming\s+error|Error|错误)?\s*[:：]?\s*", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>SDK 包装前缀。如 "Error code: 400 - "、"AI 服务商[x]返回错误 400: "</summary>
    private static readonly Regex _sdkPrefixRx = new(@"^(?:Error\s+code:\s*\d+\s*-\s*|AI\s*服务商\[[^\]]*\]\s*返回错误\s*\d+\s*[:：]\s*)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>错误分类关键词表。顺序即优先级，先命中先归类</summary>
    private static readonly (ChatErrorCategory Category, String[] Patterns)[] _categoryPatterns =
    [
        // 未开通（先于鉴权判断，"not activated" 常与账号/产品权限混在一起）
        (ChatErrorCategory.NotActivated, [
            "not activated", "not been activated", "activate products", "activate the product",
            "subscription is not active", "service is not enabled",
            "未开通", "未激活", "尚未开通", "产品未激活", "服务未开通", "未订阅",
        ]),
        // 鉴权
        (ChatErrorCategory.Auth, [
            "invalid api key", "invalid_api_key", "invalidapikey", "invalid api-key", "incorrect api key",
            "api key is invalid", "api key not valid", "api-key provided", "invalid key",
            "no api key", "missing api key", "unauthorized", "authentication", "authenticate", "invalid token",
            "token is not valid", "permission denied", "invalid_authentication",
            "鉴权", "认证失败", "密钥无效", "未授权", "无权访问", "token 无效", "令牌无效",
        ]),
        // 额度
        (ChatErrorCategory.Quota, [
            "insufficient balance", "insufficient_quota", "insufficient quota", "quota exceeded",
            "exceeded your current quota", "exceeded your quota", "payment required", "billing",
            "not enough balance", "balance is not enough", "out of credit", "credit exhausted",
            "余额不足", "欠费", "额度不足", "配额不足", "配额已用尽", "请充值",
        ]),
        // 限流
        (ChatErrorCategory.RateLimit, [
            "rate limit", "rate_limit", "too many requests", "requests per minute", "request rate",
            "rpm limit", "tpm limit", "throttl",
            "限流", "请求过于频繁", "频率过高", "超过频率",
        ]),
        // 内容审核
        (ChatErrorCategory.ContentPolicy, [
            "content_policy", "content policy", "content filter", "content_filter", "safety system",
            "safety", "moderation", "inappropriate", "blocked by", "sensitive",
            "敏感", "违规", "内容审核", "安全策略", "内容不合规",
        ]),
        // 模型不存在/不可用
        (ChatErrorCategory.ModelNotFound, [
            "model not found", "model_not_found", "no such model", "unknown model", "invalid model",
            "model does not exist", "model is not available", "does not exist",
            "模型不存在", "模型不可用", "未知模型", "找不到模型",
        ]),
        // 超时/网络
        (ChatErrorCategory.Timeout, [
            "timeout", "timed out", "time out", "connection reset", "connection refused",
            "connection error", "connect timeout", "network error", "network is unreachable", "dns",
            "bad gateway", "gateway timeout", "service unavailable",
            "超时", "网络异常", "网络错误", "连接失败", "连接超时",
        ]),
        // 服务端错误
        (ChatErrorCategory.ServerError, [
            "internal server error", "internal_error", "server error", "server_error",
            "服务异常", "服务器错误", "服务不可用",
        ]),
        // 请求参数非法
        (ChatErrorCategory.InvalidRequest, [
            "invalid_request_error", "invalid request", "invalid parameter", "invalid_parameter",
            "bad request", "missing required", "参数错误", "参数非法", "请求参数",
        ]),
    ];

    /// <summary>从原始错误文本解析服务商错误详情。兼容 OpenAI 兼容协议、Anthropic、Gemini、DashScope、Ollama 等响应体</summary>
    /// <param name="raw">原始错误文本（异常 Message 或服务商返回体）</param>
    /// <returns>结构化错误详情；无法解析时 Message 为清理后的原文</returns>
    public static ProviderError ParseProviderError(String? raw)
    {
        var result = new ProviderError();
        if (raw.IsNullOrEmpty()) return result;

        var text = raw.Trim();
        if (text.Length > MaxRawLength) text = text[..MaxRawLength];
        result.Raw = text;

        var json = ExtractJson(text);
        IDictionary<String, Object?>? dic = null;
        if (json != null)
        {
            try { dic = JsonParser.Decode(json); } catch { }
        }

        if (dic != null)
        {
            // OpenAI 兼容协议 / Anthropic / Gemini：{"error":{"message":...,"code":...,"type":...}}
            if (dic.TryGetValue("error", out var err))
            {
                if (err is IDictionary<String, Object?> errDic)
                {
                    result.Message = FirstString(errDic, "message", "msg", "detail", "error");
                    result.Code = FirstString(errDic, "code", "status", "error_code", "type");
                    result.Type = FirstString(errDic, "type", "status", "error_type");
                }
                else if (err is String errText && !errText.IsNullOrEmpty())
                {
                    result.Message = errText;
                }
            }

            // DashScope / 通用：{"code":"InvalidApiKey","message":"...","request_id":"..."}
            result.Message ??= FirstString(dic, "message", "msg", "detail", "error_description");
            result.Code ??= FirstString(dic, "code", "error_code", "status");
            result.Type ??= FirstString(dic, "type", "error_type", "status");
            result.RequestId = FirstString(dic, "request_id", "requestId", "request-id", "trace_id", "traceId");

            // 部分网关把真实错误藏在 output 或 data 下
            if (result.Message.IsNullOrEmpty())
            {
                foreach (var key in new[] { "output", "data", "response" })
                {
                    if (dic.TryGetValue(key, out var sub) && sub is IDictionary<String, Object?> subDic)
                    {
                        result.Message = FirstString(subDic, "message", "msg", "detail", "error");
                        result.Code ??= FirstString(subDic, "code", "error_code", "status");
                        if (!result.Message.IsNullOrEmpty()) break;
                    }
                }
            }
        }

        // 非 JSON 或未解析出 message：清理客户端/错误码前缀后作为核心信息
        if (result.Message.IsNullOrEmpty())
        {
            result.Message = CleanupText(text);
        }

        return result;
    }

    /// <summary>按关键词对错误文本分类。输入通常为 <see cref="ProviderError.Message"/> 加 code/type</summary>
    /// <param name="message">错误文本</param>
    /// <returns>错误类别，未命中返回 <see cref="ChatErrorCategory.Unknown"/></returns>
    public static ChatErrorCategory ClassifyCategory(String? message)
    {
        if (message.IsNullOrEmpty()) return ChatErrorCategory.Unknown;

        // 上下文超限优先级最高：命中已有模式即可，避免 "input length" 等被其它类别抢占
        if (IsContextLengthError(message)) return ChatErrorCategory.ContextTooLong;

        foreach (var (category, patterns) in _categoryPatterns)
        {
            foreach (var p in patterns)
            {
                if (message!.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0) return category;
            }
        }

        return ChatErrorCategory.Unknown;
    }

    /// <summary>对服务商错误详情分类。分类文本由 Message/Code/Type 共同组成，提高数字错误码（429/401 等）的识别率</summary>
    /// <param name="error">服务商错误详情</param>
    /// <returns>错误类别</returns>
    public static ChatErrorCategory ClassifyCategory(ProviderError? error)
    {
        if (error == null) return ChatErrorCategory.Unknown;

        var text = $"{error.Message} {error.Code} {error.Type}";
        return ClassifyCategory(text);
    }

    /// <summary>提取文本中的第一个 JSON 对象片段。容忍 "[Provider] xxx: {json}" 之类的前缀</summary>
    /// <param name="text">原始文本</param>
    /// <returns>JSON 片段；不含 JSON 时返回 null</returns>
    private static String? ExtractJson(String text)
    {
        var idx = text.IndexOf('{');
        if (idx < 0) return null;

        var end = text.LastIndexOf('}');
        if (end <= idx) return null;

        return text[idx..(end + 1)];
    }

    /// <summary>清理错误文本前缀。去掉客户端名称、流式错误标记与 SDK 错误码包装</summary>
    /// <param name="text">原始文本</param>
    /// <returns>清理后的文本</returns>
    private static String CleanupText(String text)
    {
        text = _sdkPrefixRx.Replace(text, String.Empty);
        text = _clientPrefixRx.Replace(text, String.Empty);

        return text.Trim();
    }

    /// <summary>按顺序取第一个非空字符串字段</summary>
    /// <param name="dic">字典</param>
    /// <param name="keys">候选键</param>
    /// <returns>字段值，均不存在时返回 null</returns>
    private static String? FirstString(IDictionary<String, Object?> dic, params String[] keys)
    {
        foreach (var key in keys)
        {
            if (dic.TryGetValue(key, out var value) && value != null)
            {
                var text = value as String ?? value.ToString();
                if (!text.IsNullOrEmpty()) return text;
            }
        }
        return null;
    }

    #endregion
}
