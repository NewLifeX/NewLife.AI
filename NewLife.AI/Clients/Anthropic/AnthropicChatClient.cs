using System.Runtime.CompilerServices;
using System.Text;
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
public class AnthropicChatClient : AiClientBase
{
    #region 属性
    /// <inheritdoc/>
    public override String Name { get; set; } = "Anthropic";

    /// <summary>Anthropic API 版本</summary>
    protected virtual String ApiVersion => "2023-06-01";

    /// <summary>默认Json序列化选项</summary>
    public static readonly JsonOptions DefaultJsonOptions = new()
    {
        PropertyNaming = PropertyNaming.SnakeCaseLower,
        IgnoreNullValues = true,
    };

    /// <summary>流式工具调用块累积状态。key=内容块索引（Anthropic content_block index），值=工具 Id 与名称；
    /// 供 content_block_start(tool_use) → input_json_delta 跨事件产出 OpenAI 兼容 tool_call 增量块</summary>
    private readonly Dictionary<Int32, (String Id, String Name)> _toolBlocks = [];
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
        // 每次流式调用独立：清理上一轮的流式工具块累积状态（同客户端多次流式调用复用）
        _toolBlocks.Clear();

        var url = BuildUrl(request);
        var body = BuildRequest(request);

        using var httpResponse = await PostStreamAsync(url, body, request, _options, cancellationToken).ConfigureAwait(false);
        using var stream = await httpResponse.Content.ReadAsStreamAsync().ConfigureAwait(false);
        using var reader = new StreamReader(stream, Encoding.UTF8);

        var lastEvent = "";
        while (!reader.EndOfStream)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var line = await reader.ReadLineAsync().ConfigureAwait(false);
            if (line == null) break;

            if (line.StartsWith("event:"))
            {
                lastEvent = line.Substring(6).Trim();
                continue;
            }

            if (!line.StartsWith("data:")) continue;

            var data = line.Substring(5).Trim();
            if (data.Length == 0) continue;

            // 流式错误：Anthropic 在 event:error 后返回 {"type":"error","error":{"type":"...","message":"..."}}
            if (lastEvent == "error")
            {
                var errDic = JsonParser.Decode(data);
                var err = errDic?["error"] as IDictionary<String, Object>;
                var message = err?["message"] as String ?? data;
                throw new HttpRequestException(L.T("[{0}] Streaming error {1}", Name, message));
            }

            var chunk = ParseChunk(data, request, lastEvent);
            if (chunk != null)
                yield return chunk;
        }
    }
    #endregion

    #region 辅助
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
            _toolBlocks[index] = (id, name);
            return BuildToolCallDelta(request.Model, id, name, "");
        }
        if (ev.Type == "content_block_delta" && ev.Delta?.Type == "input_json_delta")
        {
            // 参数分片增量：带 Id/Name 产出，消费端按 Id 合并追加
            if (_toolBlocks.TryGetValue(index, out var tb) && !ev.Delta.PartialJson.IsNullOrEmpty())
                return BuildToolCallDelta(request.Model, tb.Id, tb.Name, ev.Delta.PartialJson);
            return null;
        }
        if (ev.Type == "content_block_stop")
            _toolBlocks.Remove(index);

        return ev.ToChunkResponse(request.Model);
    }

    /// <summary>构建 OpenAI 兼容的工具调用增量块。Anthropic 流式工具参数分片经各块 Arguments 追加累积为完整 JSON</summary>
    /// <param name="model">模型编码</param>
    /// <param name="id">工具调用编号</param>
    /// <param name="name">工具名称</param>
    /// <param name="arguments">当前参数分片</param>
    /// <returns>工具增量块</returns>
    private static IChatResponse BuildToolCallDelta(String? model, String id, String name, String arguments)
    {
        var response = new ChatResponse { Model = model, Object = "chat.completion.chunk" };
        response.AddToolCallDelta(id, name, arguments);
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
    }
    #endregion
}
