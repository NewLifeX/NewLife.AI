using NewLife.AI.Clients.OpenAI;
using NewLife.AI.Models;
using NewLife.Remoting;
using NewLife.Serialization;

namespace NewLife.AI.Clients.TEI;

/// <summary>HuggingFace Text Embeddings Inference（TEI）客户端。嵌入走 OpenAI 兼容端点，重排走 TEI 原生协议</summary>
/// <remarks>
/// <para>TEI 单进程只加载一个模型，嵌入（bge-m3 等）与重排（bge-reranker 等）通常各起一个实例、端口不同，
/// 在后台分别建两个提供商实例即可。</para>
/// <para>嵌入：POST /v1/embeddings，兼容 OpenAI 协议；重排：POST /rerank，请求体 <c>query/texts</c>，
/// 响应为裸数组 <c>[{index,score}]</c>，与 LiteLLM/Cohere 的 documents/results 形状不同。</para>
/// </remarks>
/// <param name="options">连接选项（Endpoint、Model 等）</param>
[AiClient("TEI", "本地TEI", "http://localhost:8080", Order = 41,
    Description = "HuggingFace Text Embeddings Inference，本地部署 bge 等嵌入与重排模型，支持 /v1/embeddings 与原生 /rerank")]
public class TeiChatClient(AiClientOptions options) : OpenAIChatClient(options), IRerankClient
{
    #region 属性
    /// <inheritdoc/>
    public override String Name { get; set; } = "TEI";
    #endregion

    #region 构造
    /// <summary>以服务地址和可选模型快速创建 TEI 客户端（TEI 通常无需 ApiKey）</summary>
    /// <param name="endpoint">API 地址，如 http://192.168.1.10:1035</param>
    /// <param name="model">默认模型编码，为空时由每次请求指定</param>
    public TeiChatClient(String endpoint, String? model = null)
        : this(new AiClientOptions { Endpoint = endpoint, Model = model }) { }
    #endregion

    #region 模型发现（/info）
    /// <summary>通过 /info 发现当前实例加载的模型。TEI 不提供 /v1/models，单实例只加载一个模型，
    /// 由 model_type 判定嵌入或重排能力</summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>仅含当前实例模型的列表；服务不可用时返回 null</returns>
    public override async Task<ModelListResponse?> ListModelsAsync(CancellationToken cancellationToken = default)
    {
        var json = await TryGetAsync(BuildApiUrl("/info"), _options, cancellationToken).ConfigureAwait(false);
        if (json == null) return null;

        var dic = JsonParser.Decode(json);
        if (dic == null) return null;

        if (!dic.TryGetValue("model_id", out var mid) || mid is not String modelId || modelId.IsNullOrEmpty()) return null;

        // model_id 为服务端本地路径（如 /home/xxx/model/bge-m3），取末段作为模型编码
        var id = modelId.TrimEnd('/', '\\');
        var index = id.LastIndexOfAny(['/', '\\']);
        if (index >= 0) id = id[(index + 1)..];
        if (id.IsNullOrEmpty()) return null;

        var supportEmbedding = false;
        var supportRerank = false;
        if (dic.TryGetValue("model_type", out var mt) && mt is IDictionary<String, Object> types)
        {
            supportEmbedding = types.ContainsKey("embedding");
            supportRerank = types.ContainsKey("reranker");
        }

        return new ModelListResponse
        {
            Object = "list",
            Data =
            [
                new ModelInfo
                {
                    Id = id,
                    Name = id,
                    Object = "model",
                    OwnedBy = Name,
                    ContextLength = dic.TryGetValue("max_input_length", out var mil) ? mil.ToInt() : 0,
                    SupportEmbedding = supportEmbedding,
                    SupportRerank = supportRerank,
                },
            ],
        };
    }

    /// <summary>TEI 单实例只加载一个模型，静态命名仅能识别重排等非对话能力；嵌入等其余能力以 /info 发现结果为准，
    /// 避免把 bge-m3 之类的模型误判为对话模型</summary>
    /// <param name="modelId">模型标识</param>
    /// <returns>可静态识别的非对话能力；无法识别返回 null</returns>
    public override AiProviderCapabilities? InferModelCapabilities(String? modelId) => InferNonChatCapabilities(modelId);
    #endregion

    #region 重排序（/rerank）
    /// <inheritdoc/>
    public virtual async Task<RerankResponse> RerankAsync(RerankRequest request, CancellationToken cancellationToken = default)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));
        if (request.Query.IsNullOrEmpty()) throw new ArgumentException(L.T("Query cannot be empty"), nameof(request));

        var dic = new Dictionary<String, Object>
        {
            ["query"] = request.Query,
            ["texts"] = request.Documents,
            // 关闭原始分数，由 TEI 做 sigmoid 归一化到 0~1，对齐 RelevanceScore 口径
            ["raw_scores"] = false,
        };
        // TEI 默认不返回原文，需要 return_documents 时要求响应携带 text
        if (request.ReturnDocuments) dic["return_text"] = true;

        String json;
        try
        {
            json = await PostAsync(BuildApiUrl("/rerank"), dic, null, _options, cancellationToken).ConfigureAwait(false);
        }
        catch (ApiException ex) when (ex.Code is 404 or 405)
        {
            // 部分反向代理把重排挂在 /v1/rerank 下
            json = await PostAsync(BuildApiUrl("/v1/rerank"), dic, null, _options, cancellationToken).ConfigureAwait(false);
        }

        return ParseRerankResponse(json, request);
    }

    /// <summary>解析 TEI 重排响应。根节点为裸数组 [{index,score}]，score 已归一化到 0~1</summary>
    /// <param name="json">响应 JSON</param>
    /// <param name="request">原请求，用于回填文档文本与 TopN 截断</param>
    /// <returns>按相关度降序的结果列表</returns>
    protected virtual RerankResponse ParseRerankResponse(String json, RerankRequest request)
    {
        var resp = new RerankResponse();

        // JsonParser 以对象为根，裸数组包一层再解，同时兼容 {"results":[...]} 形态
        var text = json.TrimStart();
        if (text.StartsWith("[")) text = "{\"__root\":" + text + "}";

        var dic = JsonParser.Decode(text);
        if (dic == null) return resp;

        var items = dic.TryGetValue("__root", out var root) ? root as IList<Object> : null;
        if (items == null) items = dic.TryGetValue("results", out var results) ? results as IList<Object> : null;
        if (items == null) return resp;

        foreach (var item in items)
        {
            if (item is not IDictionary<String, Object> d) continue;

            var result = new RerankResult
            {
                Index = d.TryGetValue("index", out var idx) ? idx.ToInt() : 0,
                RelevanceScore = d.TryGetValue("score", out var score) ? score.ToDouble() : 0,
            };
            if (d.TryGetValue("text", out var t)) result.Document = t as String;
            resp.Results.Add(result);
        }

        var ranked = resp.Results.OrderByDescending(e => e.RelevanceScore).ToList();
        if (request.ReturnDocuments)
        {
            foreach (var item in ranked)
            {
                if (item.Document == null && item.Index >= 0 && item.Index < request.Documents.Count)
                    item.Document = request.Documents[item.Index];
            }
        }

        if (request.TopN > 0 && request.TopN < ranked.Count)
            ranked = ranked.Take(request.TopN.Value).ToList();

        resp.Results = ranked;
        return resp;
    }
    #endregion
}
