using NewLife.AI.Clients.OpenAI;

namespace NewLife.AI.Clients;

/// <summary>语音合成（TTS）能力接口。文本转语音字节流</summary>
/// <remarks>
/// 已实现：OpenAI（gpt-realtime-2.1-mini Realtime WebSocket；/v1/audio/speech 的 tts-1 等旧模型继续可用）、DashScope（CosyVoice，可选）、NewLifeAI；
/// 不实现：DeepSeek、Anthropic、Bedrock（AWS 音频在 Polly 独立服务）、Ollama、Azure（语音走 Azure Speech 独立服务）。
/// 
/// 流式语音合成：OpenAI Realtime（PCM16 24kHz）与 DashScope CosyVoice/Qwen-TTS-Realtime 已实现，其余服务商暂未实现。
/// </remarks>
public interface ISpeechClient
{
    /// <summary>语音合成。返回完整音频字节流（格式由 request.ResponseFormat 决定，默认 mp3）</summary>
    /// <param name="request">语音合成请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>音频字节流</returns>
    Task<Byte[]> SpeechAsync(SpeechRequest request, CancellationToken cancellationToken = default);

    /// <summary>流式语音合成。以异步枚举方式逐段返回音频字节流，支持边生成边播放</summary>
    /// <remarks>
    /// OpenAI Realtime 模型通过 WebSocket（wss://api.openai.com/v1/realtime）逐帧返回 base64 PCM16 24kHz；
    /// 其余 OpenAI 兼容模型通过 /v1/audio/speech 的 SSE 事件流返回 base64 音频分片；
    /// DashScope CosyVoice 通过 WebSocket（wss://dashscope.aliyuncs.com/api-ws/v1/inference）实现流式合成。
    /// 其余服务商暂未实现，抛出 <see cref="NotSupportedException"/>。
    /// 是否支持可通过客户端的 SupportsSpeechStreaming 判断。
    /// </remarks>
    /// <param name="request">语音合成请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>逐段返回音频字节分片</returns>
    IAsyncEnumerable<Byte[]> SpeechStreamAsync(SpeechRequest request, CancellationToken cancellationToken = default);
}
