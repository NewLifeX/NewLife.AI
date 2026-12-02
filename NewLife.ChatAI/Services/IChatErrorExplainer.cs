using NewLife.AI.Interfaces;

namespace NewLife.ChatAI.Services;

/// <summary>聊天错误解释器接口。把服务商原始报错转换为面向用户的原因与建议</summary>
/// <remarks>
/// 规则优先：已知类别（鉴权/额度/未开通/限流/审核/超时/服务端/参数/模型不存在/上下文超限）直接返回本地化文案；
/// 未识别时才调用轻量模型翻译并给出建议，结果按错误指纹缓存，避免重复调用。
/// </remarks>
public interface IChatErrorExplainer
{
    /// <summary>解释服务商错误</summary>
    /// <param name="rawError">原始错误文本（异常消息或服务商响应体）</param>
    /// <param name="defaultCode">未识别时的默认错误码</param>
    /// <param name="conversation">会话。用于记录轻量模型用量，可为 null</param>
    /// <param name="fallbackModelId">兜底模型编号。轻量模型未配置时回退，0 表示自动选择</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>错误解释，包含类别、原因、建议与原始详情</returns>
    Task<ChatErrorExplanation> ExplainAsync(String? rawError, String defaultCode, IConversation? conversation, Int32 fallbackModelId, CancellationToken cancellationToken = default);
}

/// <summary>聊天错误解释结果</summary>
public class ChatErrorExplanation
{
    /// <summary>错误码。前端/调用方据此区分错误类型</summary>
    public String Code { get; set; } = "STREAM_ERROR";

    /// <summary>错误类别</summary>
    public ChatErrorCategory Category { get; set; }

    /// <summary>原因。面向用户的一句话说明，已按当前界面语言本地化</summary>
    public String Cause { get; set; } = String.Empty;

    /// <summary>建议。面向用户的可操作指引，已按当前界面语言本地化</summary>
    public String Advice { get; set; } = String.Empty;

    /// <summary>原始错误详情。保留服务商原文，供排查使用；不直接作为主提示</summary>
    public String? Detail { get; set; }

    /// <summary>服务商请求编号</summary>
    public String? RequestId { get; set; }

    /// <summary>原因是否来自轻量模型分析。false 表示来自内置规则</summary>
    public Boolean FromModel { get; set; }

    /// <summary>是否值得重试。true 表示稍后重试或重发可能成功（限流、超时、服务端异常、未识别错误）；
    /// false 表示重试无法解决，需要更换密钥/模型、调整输入或补充额度（鉴权、额度、未开通、参数非法、模型不存在、上下文超限、内容审核）</summary>
    public Boolean Retryable { get; set; }
}
