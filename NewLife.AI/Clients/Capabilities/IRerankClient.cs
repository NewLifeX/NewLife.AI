using NewLife.AI.Models;

namespace NewLife.AI.Clients;

/// <summary>文档重排序能力接口。RAG 检索后对候选文档按相关度重排</summary>
/// <remarks>
/// 已实现：DashScope（gte-rerank）、NewLifeAI、TEI（原生 /rerank）；
/// 官方支持但 SDK 未实现：Bedrock（Cohere Rerank）；
/// 不实现：OpenAI、DeepSeek、Anthropic、Gemini、Ollama、Azure。
/// </remarks>
public interface IRerankClient
{
    /// <summary>重排序</summary>
    /// <param name="request">重排请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>按相关度降序的结果列表</returns>
    Task<RerankResponse> RerankAsync(RerankRequest request, CancellationToken cancellationToken = default);
}
