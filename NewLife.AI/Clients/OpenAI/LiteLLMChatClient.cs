using NewLife.AI.Models;
using NewLife.Remoting;
using NewLife.Serialization;

namespace NewLife.AI.Clients.OpenAI;

/// <summary>LiteLLM 网关客户端。OpenAI 兼容对话，补充 /rerank 重排序与 /model/info 模型明细</summary>
/// <remarks>
/// <para>LiteLLM 是一个统一大模型网关，对客户端主要暴露 OpenAI Chat Completions、Anthropic Messages、
/// OpenAI Responses 三套协议面；上游厂商协议由 LiteLLM 自己转换。</para>
/// <para>本客户端负责 OpenAI 兼容面；当 <see cref="AiClientOptions.Protocol"/> 为 AnthropicMessages 时，
/// 由注册表中的 LiteLLM 描述符工厂改走 <see cref="Anthropic.AnthropicChatClient"/>。</para>
/// </remarks>
/// <param name="options">连接选项（Endpoint、ApiKey、Model 等）</param>
public class LiteLLMChatClient(AiClientOptions options) : OpenAIChatClient(options), IRerankClient, IModelDetailClient
{
    #region 属性
    /// <inheritdoc/>
    public override String Name { get; set; } = "LiteLLM";
    #endregion

    #region 构造
    /// <summary>以 API 密钥和可选模型快速创建 LiteLLM 客户端</summary>
    /// <param name="apiKey">API 密钥</param>
    /// <param name="model">默认模型编码，为空时由每次请求指定</param>
    /// <param name="endpoint">API 地址覆盖；为空时使用内置默认地址</param>
    public LiteLLMChatClient(String apiKey, String? model = null, String? endpoint = null)
        : this(new AiClientOptions { ApiKey = apiKey, Model = model, Endpoint = endpoint }) { }
    #endregion

    #region 兼容处理
    /// <summary>服务商拒绝 thinking 参数时的兼容补救</summary>
    /// <remarks>
    /// LiteLLM v1.100.0 之前，腾讯云（tencent/TokenHub）适配器把 thinking 作为顶层关键字参数传给 OpenAI SDK，
    /// 直接抛 TypeError 并由网关转成 500；火山云等适配器不受影响。剔除 thinking 后重试一次；
    /// 升级网关后该错误不再出现，此兜底自动失效。
    /// </remarks>
    /// <param name="body">已构建的请求体</param>
    /// <param name="ex">服务商返回的异常</param>
    /// <returns>已剔除 thinking 且可以安全重试时返回 true</returns>
    protected override Boolean TryRecoverRequest(Object body, ApiException ex)
    {
        var message = ex.Message;
        if (message.IndexOf("unexpected keyword argument", StringComparison.OrdinalIgnoreCase) < 0) return false;
        if (message.IndexOf("'thinking'", StringComparison.OrdinalIgnoreCase) < 0 &&
            message.IndexOf("\"thinking\"", StringComparison.OrdinalIgnoreCase) < 0) return false;

        switch (body)
        {
            case IDictionary<String, Object> dic:
                return dic.Remove("thinking");
            case ChatCompletionRequest cr when cr.Thinking != null:
                cr.Thinking = null;
                return true;
        }

        return false;
    }
    #endregion

    #region 模型明细（/model/info）
    /// <summary>获取 LiteLLM 模型明细。优先 /model/info，失败回退 /v1/model/info</summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>模型明细响应，接口不可用时返回 null</returns>
    public virtual async Task<ModelDetailResponse?> ListModelDetailsAsync(CancellationToken cancellationToken = default)
    {
        var json = await TryGetAsync(BuildApiUrl("/model/info"), _options, cancellationToken).ConfigureAwait(false);
        if (json.IsNullOrEmpty())
            json = await TryGetAsync(BuildApiUrl("/v1/model/info"), _options, cancellationToken).ConfigureAwait(false);
        if (json.IsNullOrEmpty()) return null;

        try
        {
            return json.ToJsonEntity<ModelDetailResponse>(JsonOptions);
        }
        catch (Exception ex)
        {
            Log.Debug("[{0}] Failed to parse /model/info: {1}", Name, ex.Message);
            return null;
        }
    }
    #endregion

    #region 重排序（/rerank）
    /// <summary>文档重排序。LiteLLM 原生 /rerank 使用 Cohere 请求/响应形状</summary>
    /// <param name="request">重排序请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>按相关度降序的结果列表</returns>
    public virtual async Task<RerankResponse> RerankAsync(RerankRequest request, CancellationToken cancellationToken = default)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));
        if (request.Query.IsNullOrEmpty()) throw new ArgumentException(L.T("Query cannot be empty"), nameof(request));

        var dic = new Dictionary<String, Object>
        {
            ["model"] = request.Model ?? _options.Model ?? "rerank",
            ["query"] = request.Query,
            ["documents"] = request.Documents,
            ["top_n"] = request.TopN ?? request.Documents.Count,
            ["return_documents"] = request.ReturnDocuments,
        };

        String json;
        try
        {
            json = await PostAsync(BuildApiUrl("/rerank"), dic, null, _options, cancellationToken).ConfigureAwait(false);
        }
        catch (ApiException ex) when (ex.Code is 404 or 405)
        {
            // 部分部署通过 pass-through 暴露为 /v1/rerank
            json = await PostAsync(BuildApiUrl("/v1/rerank"), dic, null, _options, cancellationToken).ConfigureAwait(false);
        }

        return ParseRerankResponse(json);
    }

    /// <summary>解析重排序响应。兼容 Cohere 的 results 与 DashScope 风格 output.results</summary>
    /// <param name="json">响应 JSON</param>
    /// <returns>重排序响应</returns>
    protected virtual RerankResponse ParseRerankResponse(String json)
    {
        var dic = JsonParser.Decode(json);
        var resp = new RerankResponse();
        if (dic == null) return resp;

        resp.RequestId = dic["request_id"] as String ?? dic["id"] as String;

        var results = dic["results"] as IList<Object>;
        if (results == null && dic["output"] is IDictionary<String, Object> output)
            results = output["results"] as IList<Object>;

        if (results != null)
        {
            foreach (var item in results)
            {
                if (item is not IDictionary<String, Object> d) continue;

                var result = new RerankResult
                {
                    Index = d.TryGetValue("index", out var idx) ? idx.ToInt() : 0,
                    RelevanceScore = d.TryGetValue("relevance_score", out var score) ? score.ToDouble() : 0,
                };
                if (d.TryGetValue("document", out var doc))
                {
                    result.Document = doc switch
                    {
                        String s => s,
                        IDictionary<String, Object> dd when dd.TryGetValue("text", out var text) => text as String,
                        _ => null,
                    };
                }
                resp.Results.Add(result);
            }
        }

        if (dic["usage"] is IDictionary<String, Object> usage)
        {
            resp.Usage = new RerankUsage
            {
                TotalTokens = usage.TryGetValue("total_tokens", out var total) ? total.ToInt() : 0,
            };
        }

        return resp;
    }
    #endregion
}
