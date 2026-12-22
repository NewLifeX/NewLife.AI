using System.Runtime.CompilerServices;
using NewLife.AI.Models;
using NewLife.Serialization;

namespace NewLife.AI.Clients.Anthropic;

/// <summary>Anthropic Claude 对话客户端。实现 Anthropic Messages API 原生协议</summary>
/// <remarks>
/// Anthropic API 与 OpenAI 的主要差异：
/// <list type="bullet">
/// <item>认证通过 x-api-key 头传递，需附加 anthropic-version 头</item>
/// <item>system 消息为顶级独立字段，不在 messages 数组中</item>
/// <item>响应中的内容为 content 数组（text_delta / thinking_delta）</item>
/// <item>流式响应使用 event/data 格式而非 OpenAI 的 data-only 格式</item>
/// </list>
/// </remarks>
/// <remarks>用连接选项初始化 Anthropic 客户端</remarks>
[AiClient("Anthropic", "Anthropic", "https://api.anthropic.com", Protocol = "AnthropicMessages", Description = "Anthropic Claude 系列模型")]
// Claude 5.5 系列（2026-11 在售：Opus/Sonnet/Haiku 全系 1M 上下文）
[AiClientModel("claude-opus-5.5", "Claude Opus 5.5", Thinking = true, Vision = true, ContextLength = 1000000, MaxOutputTokens = 128000, ReasoningEfforts = "low,medium,high,xhigh,max", InputPrice = 27.6, OutputPrice = 138, CachedInputPrice = 1.38, CacheCreationPrice = 34.5)]
[AiClientModel("claude-sonnet-5.5", "Claude Sonnet 5.5", Thinking = true, Vision = true, ContextLength = 1000000, MaxOutputTokens = 128000, ReasoningEfforts = "low,medium,high,xhigh,max", InputPrice = 13.8, OutputPrice = 69, CachedInputPrice = 0.69, CacheCreationPrice = 17.25)]
[AiClientModel("claude-haiku-5.5", "Claude Haiku 5.5", Thinking = true, Vision = true, ContextLength = 1000000, MaxOutputTokens = 128000, ReasoningEfforts = "low,medium,high,xhigh,max", InputPrice = 0.69, OutputPrice = 3.45, CachedInputPrice = 0.069, CacheCreationPrice = 0.8625)]
[AiClientModel("claude-fable-5.2", "Claude Fable 5.2", Thinking = true, Vision = true, ContextLength = 1000000, MaxOutputTokens = 128000, ReasoningEfforts = "low,medium,high,xhigh,max", InputPrice = 55.2, OutputPrice = 276, CachedInputPrice = 1.38, CacheCreationPrice = 69)]
[AiClientModel("claude-opus-4-7", "Claude Opus 4.7", Thinking = true, Vision = true, ContextLength = 1000000, MaxOutputTokens = 128000, ReasoningEfforts = "low,medium,high,xhigh,max", InputPrice = 34.5, OutputPrice = 172.5, CachedInputPrice = 3.45, CacheCreationPrice = 43.125)]
[AiClientModel("claude-sonnet-4-6", "Claude Sonnet 4.6", Thinking = true, Vision = true, ContextLength = 1000000, MaxOutputTokens = 128000, ReasoningEfforts = "low,medium,high,max", InputPrice = 20.7, OutputPrice = 103.5, CachedInputPrice = 2.07, CacheCreationPrice = 25.875)]
[AiClientModel("claude-haiku-4-5", "Claude Haiku 4.5", Thinking = true, Vision = true, ContextLength = 200000, MaxOutputTokens = 64000, InputPrice = 6.9, OutputPrice = 34.5, CachedInputPrice = 0.69, CacheCreationPrice = 8.625)]
public class AnthropicChatClient : AiClientBase, IModelListClient, IInlineToolHistorySupport
{
    #region 属性
    /// <inheritdoc/>
    public override String Name { get; set; } = "Anthropic";

    /// <summary>Anthropic API 版本</summary>
    protected virtual String ApiVersion => "2023-06-01";

    /// <summary>历史内工具定义（tool_addition / tool_definition）的 Anthropic beta 标识</summary>
    public const String InlineToolsBeta = "inline-tools-2026-09-15";

    /// <summary>官方支持历史内工具声明的 Claude 模型（按 2026-12-22 Claude API 文档，仅此白名单；未知模型一律回退）</summary>
    private static readonly HashSet<String> _inlineToolHistoryModels = new(StringComparer.OrdinalIgnoreCase)
    {
        "claude-fable-5-2", "claude-fable-5-1", "claude-fable-5",
        "claude-mythos-5-2", "claude-mythos-5-1", "claude-mythos-5",
        "claude-opus-5-6", "claude-opus-5-5", "claude-opus-5", "claude-opus-4-8",
        "claude-sonnet-5-6", "claude-sonnet-5-5",
        "claude-haiku-5-5",
    };

    /// <summary>默认Json序列化选项</summary>
    public static readonly JsonOptions DefaultJsonOptions = new()
    {
        PropertyNaming = PropertyNaming.SnakeCaseLower,
        IgnoreNullValues = true,
    };

    #endregion

    #region 构造
    /// <param name="options">连接选项（Endpoint、ApiKey、Model 等）</param>
    public AnthropicChatClient(AiClientOptions options) : base(options) => JsonOptions = DefaultJsonOptions;

    /// <summary>以 API 密钥和可选模型快速创建 Anthropic 客户端</summary>
    /// <param name="apiKey">API 密钥</param>
    /// <param name="model">默认模型编码，为空时由每次请求指定</param>
    /// <param name="endpoint">API 地址覆盖；为空时使用内置默认地址</param>
    public AnthropicChatClient(String apiKey, String? model = null, String? endpoint = null)
        : this(new AiClientOptions { ApiKey = apiKey, Model = model, Endpoint = endpoint }) { }
    #endregion

    #region 方法
    /// <summary>流式对话</summary>
    protected override async IAsyncEnumerable<IChatResponse> ChatStreamAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var url = BuildUrl(request);
        var body = BuildRequest(request);

        using var httpResponse = await PostStreamAsync(url, body, request, _options, cancellationToken).ConfigureAwait(false);
        using var stream = await httpResponse.Content.ReadAsStreamAsync().ConfigureAwait(false);
        // 每次流式调用独立持有工具块状态，避免共享客户端上的并发流互相清空/覆盖
        var toolBlocks = new Dictionary<Int32, (String Id, String Name)>();

        await foreach (var sse in SseReader.ReadAsync(stream, cancellationToken).ConfigureAwait(false))
        {
            var data = sse.Data.Trim();
            if (data.Length == 0) continue;

            // 流式错误：Anthropic 在 event:error 后返回 {"type":"error","error":{"type":"...","message":"..."}}
            if (sse.Event == "error")
            {
                var errDic = JsonParser.Decode(data);
                var err = errDic?["error"] as IDictionary<String, Object>;
                var message = err?["message"] as String ?? data;
                throw new HttpRequestException(L.T("[{0}] Streaming error {1}", Name, message));
            }

            var chunk = ParseStreamChunk(data, request, sse.Event, toolBlocks);
            if (chunk != null)
                yield return chunk;
        }
    }
    #endregion

    #region 模型列表
    /// <summary>获取 Anthropic 当前可用的模型列表</summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>模型列表，服务不可用时返回 null</returns>
    public virtual Task<ModelListResponse?> ListModelsAsync(CancellationToken cancellationToken = default)
        => ListModelsAsync(null, null, cancellationToken);

    /// <summary>分页获取 Anthropic 模型列表</summary>
    /// <param name="afterId">上一页最后一条模型编号</param>
    /// <param name="limit">每页数量（1~1000）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>模型列表，服务不可用时返回 null</returns>
    public virtual async Task<ModelListResponse?> ListModelsAsync(String? afterId, Int32? limit, CancellationToken cancellationToken = default)
    {
        var url = CombineApiUrl(_options.GetEndpoint(DefaultEndpoint), "/v1/models");
        var query = new List<String>();
        if (limit != null) query.Add($"limit={limit.Value}");
        if (!afterId.IsNullOrEmpty()) query.Add($"after_id={Uri.EscapeDataString(afterId!)}");
        if (query.Count > 0) url += "?" + String.Join("&", query);

        var json = await TryGetAsync(url, _options, cancellationToken).ConfigureAwait(false);
        if (json == null) return null;

        var dic = JsonParser.Decode(json);
        if (dic == null) return null;

        var response = new ModelListResponse
        {
            Object = "list",
            HasMore = dic.TryGetValue("has_more", out var hasMore) && hasMore.ToBoolean(),
            FirstId = dic.TryGetValue("first_id", out var firstId) ? firstId as String : null,
            LastId = dic.TryGetValue("last_id", out var lastId) ? lastId as String : null,
        };

        if (dic["data"] is IList<Object> dataList)
        {
            var items = new List<ModelInfo>(dataList.Count);
            foreach (var item in dataList)
            {
                if (item is not IDictionary<String, Object> d) continue;
                items.Add(new ModelInfo
                {
                    Id = d.TryGetValue("id", out var id) ? id as String : null,
                    Name = d.TryGetValue("display_name", out var name) ? name as String : null,
                    Object = d.TryGetValue("type", out var type) ? type as String : "model",
                    Created = d.TryGetValue("created_at", out var created) ? created.ToDateTime() : default,
                    OwnedBy = "anthropic",
                });
            }
            response.Data = [.. items];
        }

        return response;
    }
    #endregion

    #region 辅助
    /// <summary>判断模型编码是否在官方支持历史内工具声明的 Claude 白名单内</summary>
    /// <param name="model">模型编码（兼容点号/连字符与日期后缀）</param>
    /// <returns>在支持名单内返回 true；未知模型返回 false</returns>
    public static Boolean IsInlineToolHistoryModel(String? model)
    {
        if (model.IsNullOrWhiteSpace()) return false;

        var name = model!.Trim().ToLowerInvariant().Replace('.', '-').Replace('_', '-');
        // 兼容带日期后缀的模型快照编码，如 claude-sonnet-5-5-20260101
        if (name.Length > 9 && name[name.Length - 9] == '-' && IsDigits(name, name.Length - 8, 8))
            name = name.Substring(0, name.Length - 9);

        return _inlineToolHistoryModels.Contains(name);
    }

    /// <summary>探测当前客户端与模型是否支持原生历史内工具追加</summary>
    /// <param name="model">本次请求的模型编码；为空时使用客户端默认模型</param>
    /// <returns>支持时返回启用结果；代理客户端或非白名单模型返回明确降级原因</returns>
    public ToolHistorySupport GetToolHistorySupport(String? model)
    {
        // 只有直接的 Anthropic Messages 客户端才启用。宿主可能为 Anthropic 兼容代理（如 LiteLLM）创建同类型的客户端，
        // 由连接选项的 Code 标记来源；未标记来源的直接实例视为直连 Anthropic。
        if (!_options.Code.IsNullOrEmpty() && !_options.Code.EqualIgnoreCase("Anthropic"))
            return ToolHistorySupport.Unsupported(ToolHistoryFallbackReasons.ProxyNotSupported);

        var modelCode = !model.IsNullOrWhiteSpace() ? model : _options.Model;
        if (!IsInlineToolHistoryModel(modelCode))
            return ToolHistorySupport.Unsupported(ToolHistoryFallbackReasons.ModelNotSupported);

        return ToolHistorySupport.Enabled;
    }

    private static Boolean IsDigits(String text, Int32 start, Int32 count)
    {
        for (var i = start; i < start + count; i++)
        {
            if (text[i] < '0' || text[i] > '9') return false;
        }
        return true;
    }

    /// <summary>构建请求地址。子类可重写此方法根据请求参数动态调整路径（如不同模型使用不同端点）</summary>
    protected override String BuildUrl(IChatRequest request)
        // A-73：CombineApiUrl 自动去重 endpoint 末尾版本段，避免 .../v1/v1/messages
        => CombineApiUrl(_options.GetEndpoint(DefaultEndpoint), "/v1/messages");

    /// <summary>构建 Anthropic 请求体</summary>
    /// <param name="request">请求</param>
    protected override Object BuildRequest(IChatRequest request)
    {
        if (request is AnthropicRequest ar) return ar;
        return AnthropicRequest.FromChatRequest(request);
    }

    /// <summary>解析 Anthropic 非流式响应</summary>
    protected override IChatResponse ParseResponse(String json, IChatRequest request)
    {
        var resp = json.ToJsonEntity<AnthropicResponse>(JsonOptions)!;
        resp.Model ??= request.Model;
        return resp;
    }

    /// <summary>解析 Anthropic 流式 chunk</summary>
    /// <remarks>
    /// 流式工具调用：Anthropic 以 content_block_start(type=tool_use，带 id/name) + content_block_delta(input_json_delta，
    /// 带 partial_json 分片) 下发，跨事件累积后转 OpenAI 兼容 tool_call 增量块（首块带 Id/Name、参数分片随
    /// 增量块追加），供消费端 <c>MergeToolCallDelta</c> 按 Id 合并——否则 Anthropic 流式工具调用整链丢失。
    /// </remarks>
    protected override IChatResponse? ParseChunk(String data, IChatRequest request, String? lastEvent)
        => ParseStreamChunk(data, request, lastEvent, []);

    private IChatResponse? ParseStreamChunk(String data, IChatRequest request, String? lastEvent, Dictionary<Int32, (String Id, String Name)> toolBlocks)
    {
        var ev = data.ToJsonEntity<AnthropicStreamEvent>(JsonOptions);
        if (ev == null) return null;

        var index = ev.Index ?? 0;
        if (ev.Type == "content_block_start" && ev.ContentBlock?.Type == "tool_use")
        {
            // tool_use 块开始：记录 Id/Name，产出带 Id/Name 的首个增量块（参数为空串，后续 delta 追加）
            var id = ev.ContentBlock.Id ?? "";
            var name = ev.ContentBlock.Name ?? "";
            if (name.IsNullOrEmpty()) return null;
            toolBlocks[index] = (id, name);
            return BuildToolCallDelta(request.Model, id, name, "");
        }
        if (ev.Type == "content_block_delta" && ev.Delta?.Type == "input_json_delta")
        {
            // 参数分片增量：只带工具 Id，Name 仅在首个块发送，避免按 Id 合并时名称被重复拼接
            if (toolBlocks.TryGetValue(index, out var tb) && !ev.Delta.PartialJson.IsNullOrEmpty())
                return BuildToolCallDelta(request.Model, tb.Id, null, ev.Delta.PartialJson);
            return null;
        }
        if (ev.Type == "content_block_stop")
            toolBlocks.Remove(index);

        return ev.ToChunkResponse(request.Model);
    }

    /// <summary>构建 OpenAI 兼容的工具调用增量块。Anthropic 流式工具参数分片经各块 Arguments 追加累积为完整 JSON</summary>
    /// <param name="model">模型编码</param>
    /// <param name="id">工具调用编号</param>
    /// <param name="name">工具名称</param>
    /// <param name="arguments">当前参数分片</param>
    /// <returns>工具增量块</returns>
    private static IChatResponse BuildToolCallDelta(String? model, String id, String? name, String arguments)
    {
        var response = new ChatResponse { Model = model, Object = "chat.completion.chunk" };
        response.AddToolCallDelta(id, name ?? "", arguments);
        return response;
    }

    /// <summary>Anthropic 将单次 LLM 调用的 Usage 拆成两个互补 chunk：
    /// message_start 只含 InputTokens，message_delta 只含 OutputTokens。
    /// 使用 <see cref="UsageDetails.Merge"/> 局部填充策略，非零字段覆盖零字段保留。</summary>
    /// <param name="existing">当前已收集到的本轮 Usage</param>
    /// <param name="incoming">当前 chunk 携带的 Usage</param>
    /// <returns>合并后的 Usage</returns>
    public override UsageDetails MergeChunkUsage(UsageDetails? existing, UsageDetails incoming)
        => existing == null ? incoming : existing.Merge(incoming);

    /// <summary>设置 Anthropic 认证请求头</summary>
    protected override void SetHeaders(HttpRequestMessage request, IChatRequest? chatRequest, AiClientOptions options)
    {
        if (!String.IsNullOrEmpty(options.ApiKey))
            request.Headers.Add("x-api-key", options.ApiKey);
        request.Headers.Add("anthropic-version", ApiVersion);

        // 合并已有 beta 并去重；只有本次请求确实携带历史内工具声明时才启用 inline-tools beta，
        // 避免普通请求向旧模型/代理发送无关 beta 头。
        var betas = new List<String>();
        if (!options.Beta.IsNullOrEmpty())
        {
            foreach (var item in options.Beta!.Split(','))
            {
                var beta = item.Trim();
                if (beta.Length > 0 && !betas.Contains(beta, StringComparer.OrdinalIgnoreCase)) betas.Add(beta);
            }
        }
        if (HasToolAdditions(chatRequest) && !betas.Contains(InlineToolsBeta, StringComparer.OrdinalIgnoreCase))
            betas.Add(InlineToolsBeta);
        if (betas.Count > 0)
            request.Headers.Add("anthropic-beta", String.Join(",", betas));
    }

    private static Boolean HasToolAdditions(IChatRequest? chatRequest)
    {
        if (chatRequest == null) return false;
        if (chatRequest is AnthropicRequest native) return HasToolAdditionContent(native);

        var messages = chatRequest.Messages;
        if (messages == null) return false;
        foreach (var message in messages)
        {
            if (message?.ToolAdditions is { Count: > 0 }) return true;
        }
        return false;
    }

    private static Boolean HasToolAdditionContent(AnthropicRequest request)
    {
        if (request.Messages == null) return false;
        foreach (var message in request.Messages)
        {
            if (message?.Content is not IList<Object> blocks) continue;
            foreach (var block in blocks)
            {
                if (block is IDictionary<String, Object?> dic && dic.TryGetValue("type", out var type) && type as String == "tool_addition")
                    return true;
            }
        }
        return false;
    }
    #endregion

    #region 令牌计数
    /// <summary>统计请求输入 Token。POST /v1/messages/count_tokens，只发送模型、消息、系统提示与工具相关字段</summary>
    /// <param name="request">待统计的对话请求</param>
    /// <param name="model">模型编码；为空时依次取请求、客户端默认模型</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>输入 Token 数</returns>
    public virtual async Task<Int32> CountTokensAsync(IChatRequest request, String? model = null, CancellationToken cancellationToken = default)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));

        var native = request as AnthropicRequest ?? AnthropicRequest.FromChatRequest(request);
        var modelId = !model.IsNullOrEmpty() ? model : !native.Model.IsNullOrEmpty() ? native.Model : _options.Model;
        if (modelId.IsNullOrEmpty()) throw new ArgumentException(L.T("Model cannot be empty"), nameof(request));

        var body = new Dictionary<String, Object?>
        {
            ["model"] = modelId,
            ["messages"] = native.Messages,
        };
        if (native.System != null) body["system"] = native.System;
        if (native.Tools is { Count: > 0 }) body["tools"] = native.Tools;
        if (native.ToolChoice != null) body["tool_choice"] = native.ToolChoice;
        if (native.Thinking != null) body["thinking"] = native.Thinking;
        if (native.OutputConfig != null) body["output_config"] = native.OutputConfig;

        var url = CombineApiUrl(_options.GetEndpoint(DefaultEndpoint), "/v1/messages/count_tokens");
        // 传入 native 供 SetHeaders 判断消息中是否包含 tool_addition，需要时带上 inline-tools beta 头
        var json = await PostAsync(url, body, native, _options, cancellationToken).ConfigureAwait(false);
        var dic = JsonParser.Decode(json);
        return dic?["input_tokens"].ToInt() ?? 0;
    }
    #endregion
}
