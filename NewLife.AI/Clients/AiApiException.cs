using NewLife.Remoting;

namespace NewLife.AI.Clients;

/// <summary>AI 上游 HTTP 调用异常。在 <see cref="ApiException"/> 基础上保留 Retry-After 等结构化响应信息。</summary>
public class AiApiException : ApiException
{
    /// <summary>服务商要求等待的重试秒数，来自 Retry-After 响应头；未返回或无法解析时为 null</summary>
    public Int32? RetryAfterSeconds { get; }

    /// <summary>重试等待时长。未返回 Retry-After 时为 null</summary>
    public TimeSpan? RetryAfter => RetryAfterSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : null;

    /// <summary>使用 HTTP 状态码、错误响应体与可选 Retry-After 秒数初始化</summary>
    /// <param name="code">HTTP 状态码</param>
    /// <param name="message">服务商错误响应体</param>
    /// <param name="retryAfterSeconds">Retry-After 秒数；无则 null</param>
    public AiApiException(Int32 code, String message, Int32? retryAfterSeconds = null) : base(code, message)
    {
        RetryAfterSeconds = retryAfterSeconds;
    }
}
