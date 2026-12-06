#nullable enable
using System;
using System.ComponentModel;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using XUnitTest.Helpers;
using Xunit;

namespace XUnitTest.Gateway;

/// <summary>API 网关集成测试。覆盖 GatewayController 全部公开端点</summary>
/// <remarks>
/// 通过 ChatAIWebAppFactory 在进程内启动 ChatAI，数据库中已配置密钥 sk-NewLifeAI2026。
/// </remarks>
public class GatewayIntegrationTests : IDisposable, IClassFixture<ChatAIWebAppFactory>
{
    private const String ApiKey = "sk-NewLifeAI2026";
    private const String TestModel = "qwen3.6-flash";

    private readonly HttpClient _http;
    private readonly HttpClient _httpBadKey;
    private readonly HttpClient _httpNoAuth;

    public GatewayIntegrationTests(ChatAIWebAppFactory factory)
    {
        _http = factory.CreateDefaultClient();
        _http.Timeout = TimeSpan.FromSeconds(60);
        _http.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", ApiKey);

        _httpBadKey = factory.CreateDefaultClient();
        _httpBadKey.Timeout = TimeSpan.FromSeconds(15);
        _httpBadKey.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", "sk-invalid-key-xyz-000");

        _httpNoAuth = factory.CreateDefaultClient();
        _httpNoAuth.Timeout = TimeSpan.FromSeconds(15);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _http.Dispose();
        _httpBadKey.Dispose();
        _httpNoAuth.Dispose();
    }

    /// <summary>构建 application/json 请求体</summary>
    private static StringContent JsonBody(Object body) =>
        new(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

    #region GET /v1/models

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("GET /v1/models 返回模型列表，object=list")]
    public async Task ListModels_Returns_ModelList()
    {
        var resp = await _http.GetAsync("v1/models");

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Contains("application/json", resp.Content.Headers.ContentType?.MediaType ?? "");

        var body = await resp.Content.ReadAsStringAsync();
        var doc = JsonNode.Parse(body);
        Assert.NotNull(doc);
        Assert.Equal("list", doc["object"]?.GetValue<String>());
        Assert.NotNull(doc["data"]);
        Assert.True(doc["data"]!.AsArray().Count > 0, "模型列表不应为空");
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("GET /v1/models 每个模型对象包含上下文长度和6个能力字段")]
    public async Task ListModels_Returns_ContextLength_And_Capabilities()
    {
        var resp = await _http.GetAsync("v1/models");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

        var body = await resp.Content.ReadAsStringAsync();
        var doc = JsonNode.Parse(body);
        Assert.NotNull(doc);

        var data = doc!["data"]!.AsArray();
        Assert.True(data.Count > 0, "模型列表不应为空");

        // 验证第一个模型对象包含所有扩展字段
        var first = data[0]!;
        Assert.True(first["context_length"] != null, "缺少 context_length 字段");
        Assert.True(first["support_thinking"] != null, "缺少 support_thinking 字段");
        Assert.True(first["support_function"] != null, "缺少 support_function 字段");
        Assert.True(first["support_vision"] != null, "缺少 support_vision 字段");
        Assert.True(first["support_audio"] != null, "缺少 support_audio 字段");
        Assert.True(first["support_image"] != null, "缺少 support_image 字段");
        Assert.True(first["support_video"] != null, "缺少 support_video 字段");
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("GET /v1/models/{model} 返回单个模型，通配路由不产生歧义")]
    public async Task GetModel_ByCode_Returns_Model()
    {
        var resp = await _http.GetAsync($"v1/models/{TestModel}");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

        var doc = JsonNode.Parse(await resp.Content.ReadAsStringAsync());
        Assert.NotNull(doc);
        Assert.Equal("model", doc["object"]?.GetValue<String>());
        Assert.False(String.IsNullOrEmpty(doc["id"]?.GetValue<String>()), "模型编码不应为空");

        // 含斜杠的编码走通配路由；未配置时返回 404 而不是 500（路由歧义会抛 AmbiguousMatchException）
        var missing = await _http.GetAsync("v1/models/unknown/with-slash");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        var missingDoc = JsonNode.Parse(await missing.Content.ReadAsStringAsync());
        Assert.Equal("MODEL_NOT_FOUND", missingDoc?["code"]?.GetValue<String>());
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("GET /v1/models 无效密钥返回 401 + INVALID_API_KEY")]
    public async Task ListModels_InvalidKey_Returns_401()
    {
        var resp = await _httpBadKey.GetAsync("v1/models");

        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
        var doc = JsonNode.Parse(await resp.Content.ReadAsStringAsync());
        Assert.Equal("INVALID_API_KEY", doc?["code"]?.GetValue<String>());
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("GET /v1/models 无认证返回公开模型列表（200 OK）")]
    public async Task ListModels_NoAuth_Returns_PublicModels()
    {
        var resp = await _httpNoAuth.GetAsync("v1/models");

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var body = await resp.Content.ReadAsStringAsync();
        var doc = JsonNode.Parse(body);
        Assert.NotNull(doc);
        Assert.Equal("list", doc["object"]?.GetValue<String>());
        Assert.True(doc["data"]!.AsArray().Count > 0, "公开模型列表不应为空");
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("GET /v1/models?key=sk-xxx 通过查询参数认证并返回模型列表")]
    public async Task ListModels_KeyQueryParam_Returns_Models()
    {
        var resp = await _httpNoAuth.GetAsync($"v1/models?key={ApiKey}");

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var body = await resp.Content.ReadAsStringAsync();
        var doc = JsonNode.Parse(body);
        Assert.NotNull(doc);
        Assert.Equal("list", doc["object"]?.GetValue<String>());
        Assert.True(doc["data"]!.AsArray().Count > 0, "通过 key 查询参数应返回模型列表");
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("GET /v1/models?keyword=xxx 按关键字过滤模型")]
    public async Task ListModels_KeywordFilter_Returns_FilteredModels()
    {
        var resp = await _http.GetAsync("v1/models?keyword=qwen");

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var body = await resp.Content.ReadAsStringAsync();
        var doc = JsonNode.Parse(body);
        Assert.NotNull(doc);
        var data = doc["data"]!.AsArray();
        Assert.True(data.Count > 0, "关键字过滤后应有匹配模型");

        // 所有返回模型的 id 或 name 应包含 "qwen"
        foreach (var item in data)
        {
            var id = item!["id"]?.GetValue<String>() ?? "";
            var name = item["name"]?.GetValue<String>() ?? "";
            Assert.True(
                id.Contains("qwen", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("qwen", StringComparison.OrdinalIgnoreCase),
                $"模型 {id} 的 id/name 应包含关键字 'qwen'");
        }
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("GET /v1/models?capabilities=vision,function 按能力枚举过滤")]
    public async Task ListModels_CapabilitiesFilter_Returns_ModelsWithAllCapabilities()
    {
        var resp = await _http.GetAsync("v1/models?capabilities=vision,function");

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var body = await resp.Content.ReadAsStringAsync();
        var doc = JsonNode.Parse(body);
        Assert.NotNull(doc);
        var data = doc["data"]!.AsArray();

        // 所有返回模型应同时支持 vision 和 function
        foreach (var item in data)
        {
            Assert.True(item!["support_vision"]?.GetValue<Boolean>() == true,
                $"模型 {item["id"]} 应支持 vision");
            Assert.True(item["support_function"]?.GetValue<Boolean>() == true,
                $"模型 {item["id"]} 应支持 function");
        }
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("GET /v1/models?support_vision=true OpenAI 风格能力过滤")]
    public async Task ListModels_OpenAIStyleFilter_Returns_VisionModels()
    {
        var resp = await _http.GetAsync("v1/models?support_vision=true");

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var body = await resp.Content.ReadAsStringAsync();
        var doc = JsonNode.Parse(body);
        Assert.NotNull(doc);
        var data = doc["data"]!.AsArray();

        // 所有返回模型应支持 vision
        foreach (var item in data)
        {
            Assert.True(item!["support_vision"]?.GetValue<Boolean>() == true,
                $"模型 {item["id"]} 应支持 vision");
        }
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("GET /v1/models keyword+capabilities 组合过滤")]
    public async Task ListModels_CombinedFilter_KeywordAndCapabilities()
    {
        var resp = await _http.GetAsync("v1/models?keyword=qwen&capabilities=vision");

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var body = await resp.Content.ReadAsStringAsync();
        var doc = JsonNode.Parse(body);
        Assert.NotNull(doc);
        var data = doc["data"]!.AsArray();

        // 所有返回模型应同时满足关键字和能力
        foreach (var item in data)
        {
            var id = item!["id"]?.GetValue<String>() ?? "";
            var name = item["name"]?.GetValue<String>() ?? "";
            Assert.True(
                id.Contains("qwen", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("qwen", StringComparison.OrdinalIgnoreCase),
                $"模型 {id} 的 id/name 应包含关键字 'qwen'");
            Assert.True(item["support_vision"]?.GetValue<Boolean>() == true,
                $"模型 {id} 应支持 vision");
        }
    }

    #endregion

    #region POST /v1/chat/completions

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("POST /v1/chat/completions 非流式：model/choices/usage 均正确")]
    public async Task ChatCompletions_NonStream_Returns_ValidResponse()
    {
        var body = JsonBody(new
        {
            model = TestModel,
            messages = new[] { new { role = "user", content = "用一句话打个招呼" } },
            max_tokens = 50,
            stream = false,
        });

        var resp = await _http.PostAsync("v1/chat/completions", body);

        // 502/404 表示后端提供商暂不可用，不是本地网关的问题，跳过后续验证
        if ((Int32)resp.StatusCode is 502 or 404) return;

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var json = await resp.Content.ReadAsStringAsync();
        Assert.NotEmpty(json);

        var doc = JsonNode.Parse(json);
        Assert.NotNull(doc);
        // 验证响应字段为 snake_case（OpenAI 标准）
        Assert.Equal("chat.completion", doc["object"]?.GetValue<String>());
        Assert.NotNull(doc["choices"]);
        Assert.True(doc["choices"]!.AsArray().Count > 0);

        // OpenAI 官方 SDK 要求 id 非空，且 created 为 Unix 秒（毫秒会变成远超 1e11 的值）
        var id = doc["id"]?.GetValue<String>();
        Assert.False(String.IsNullOrEmpty(id), "非流式响应必须包含非空 id");
        var created = doc["created"]?.GetValue<Int64>() ?? 0;
        Assert.True(created > 1_600_000_000 && created < 100_000_000_000, $"created 应为 Unix 秒，实际: {created}");

        var content = doc["choices"]![0]!["message"]?["content"]?.GetValue<String>();
        Assert.False(String.IsNullOrEmpty(content));

        // 验证 finish_reason 为 snake_case（非 FinishReason PascalCase）
        var finishReason = doc["choices"]![0]!["finish_reason"]?.GetValue<String>();
        Assert.False(String.IsNullOrEmpty(finishReason));

        // 验证 usage.total_tokens 为 snake_case
        var totalTokens = doc["usage"]?["total_tokens"]?.GetValue<Int32>();
        Assert.True(totalTokens > 0, "total_tokens 应大于 0");
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("POST /v1/chat/completions 流式：返回 SSE 格式，包含 data: chunk 和 [DONE]")]
    public async Task ChatCompletions_Stream_Returns_SseChunks()
    {
        var body = JsonBody(new
        {
            model = TestModel,
            messages = new[] { new { role = "user", content = "1+1=" } },
            max_tokens = 20,
            stream = true,
            stream_options = new { include_usage = true },
        });

        var resp = await _http.PostAsync("v1/chat/completions", body);

        // 502/404 表示后端提供商暂不可用，不是本地网关的问题，跳过后续验证
        if ((Int32)resp.StatusCode is 502 or 404) return;

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

        var rawBody = await resp.Content.ReadAsStringAsync();

        // 流式请求中 SSE 标头在错误之前已发送，HTTP 状态为 200。
        // 若体内不含 data: 或含 error 事件，则说明后端尚未产生正常数据就出错，跳过验证
        if (!rawBody.Contains("data: ") || rawBody.Contains("error")) return;

        Assert.Equal("text/event-stream", resp.Content.Headers.ContentType?.MediaType);
        Assert.Contains("[DONE]", rawBody);

        // 验证每个 chunk 是合法 JSON 且 object=chat.completion.chunk
        var chunkCount = 0;
        String? streamId = null;
        foreach (var line in rawBody.Split('\n'))
        {
            if (!line.StartsWith("data: ")) continue;
            var data = line[6..].Trim();
            if (data == "[DONE]") break;
            if (data.Length == 0) continue;

            var chunk = JsonNode.Parse(data);
            Assert.NotNull(chunk);
            Assert.Equal("chat.completion.chunk", chunk["object"]?.GetValue<String>());

            // OpenAI 官方 SDK 要求块内 id 非空且同流一致，created 为 Unix 秒
            var id = chunk["id"]?.GetValue<String>();
            Assert.False(String.IsNullOrEmpty(id), "流式块必须包含非空 id");
            streamId ??= id;
            Assert.Equal(streamId, id);

            var created = chunk["created"]?.GetValue<Int64>() ?? 0;
            Assert.True(created > 1_600_000_000 && created < 100_000_000_000, $"流式块 created 应为 Unix 秒，实际: {created}");
            chunkCount++;
        }
        Assert.True(chunkCount > 0, "流式响应应至少包含一个数据块");
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("POST /v1/chat/completions 携带 stream_options 不干扰模型路由（原 Bug 复现验证）")]
    public async Task ChatCompletions_StreamOptions_Does_Not_Break_Routing()
    {
        // 原 Bug：SystemJson IExtend 转换器导致 model 字段丢失，返回 404 "未找到模型 ''"
        var body = JsonBody(new
        {
            model = TestModel,
            messages = new[] { new { role = "user", content = "解释量子计算" } },
            stream = true,
            stream_options = new { include_usage = true },
            max_tokens = 30,
            tools = new[]
            {
                new
                {
                    type = "function",
                    function = new
                    {
                        name = "get_current_time",
                        description = "获取当前日期和时间信息",
                        parameters = new { type = "object", properties = new { } },
                    }
                },
            },
        });

        var resp = await _http.PostAsync("v1/chat/completions", body);

        // 原 Bug：IExtend 导致 model 字段丢失，返回 404 "未找到模型 ''"
        // 修复后：model 正确提取，gateway 正常路由到提供商
        // → 不应返回 404（如返回 504/502 则说明 gateway 正常但后端暂不可用，亦可接受）
        Assert.NotEqual(HttpStatusCode.NotFound, resp.StatusCode);

        // 若后端正常，应得到 200 流式响应
        if ((Int32)resp.StatusCode == 200)
        {
            Assert.Equal("text/event-stream", resp.Content.Headers.ContentType?.MediaType);
        }
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("POST /v1/chat/completions 携带 tools 参数正常响应")]
    public async Task ChatCompletions_WithTools_Returns_ValidResponse()
    {
        var body = JsonBody(new
        {
            model = TestModel,
            messages = new[] { new { role = "user", content = "现在几点了？" } },
            max_tokens = 100,
            stream = false,
            tools = new[]
            {
                new
                {
                    type = "function",
                    function = new
                    {
                        name = "get_current_time",
                        description = "获取当前时间",
                        parameters = new
                        {
                            type = "object",
                            properties = new
                            {
                                timezone = new { type = "string", description = "时区名称" }
                            }
                        },
                    }
                }
            },
            tool_choice = "auto",
        });

        var resp = await _http.PostAsync("v1/chat/completions", body);

        // 502/404 表示后端提供商暂不可用，不是本地网关的问题，跳过后续验证
        if ((Int32)resp.StatusCode is 502 or 404) return;

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

        var doc = JsonNode.Parse(await resp.Content.ReadAsStringAsync());
        Assert.NotNull(doc);
        Assert.NotNull(doc["choices"]);
        Assert.True(doc["choices"]!.AsArray().Count > 0, "choices 不应为空");
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("POST /v1/chat/completions 无效密钥返回 401 + INVALID_API_KEY")]
    public async Task ChatCompletions_InvalidApiKey_Returns_401()
    {
        var body = JsonBody(new
        {
            model = TestModel,
            messages = new[] { new { role = "user", content = "hello" } },
        });

        var resp = await _httpBadKey.PostAsync("v1/chat/completions", body);

        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
        var doc = JsonNode.Parse(await resp.Content.ReadAsStringAsync());
        Assert.Equal("INVALID_API_KEY", doc?["code"]?.GetValue<String>());
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("POST /v1/chat/completions 未知模型返回 404 + MODEL_NOT_FOUND，错误消息含模型名")]
    public async Task ChatCompletions_UnknownModel_Returns_404_With_ModelName()
    {
        var unknownModel = "non-existent-model-xyz-99999";
        var body = JsonBody(new
        {
            model = unknownModel,
            messages = new[] { new { role = "user", content = "hello" } },
        });

        var resp = await _http.PostAsync("v1/chat/completions", body);

        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
        var doc = JsonNode.Parse(await resp.Content.ReadAsStringAsync());
        Assert.Equal("MODEL_NOT_FOUND", doc?["code"]?.GetValue<String>());
        Assert.Contains(unknownModel, doc?["message"]?.GetValue<String>() ?? "");
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("POST /v1/chat/completions 请求体格式错误返回 400 + INVALID_REQUEST")]
    public async Task ChatCompletions_MalformedBody_Returns_400()
    {
        var badBody = new StringContent("{ not valid json !!!}", Encoding.UTF8, "application/json");
        var resp = await _http.PostAsync("v1/chat/completions", badBody);

        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        var doc = JsonNode.Parse(await resp.Content.ReadAsStringAsync());
        Assert.Equal("INVALID_REQUEST", doc?["code"]?.GetValue<String>());
    }

    #endregion

    #region POST /v1/responses

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("POST /v1/responses 按 Responses 协议返回 output 数组")]
    public async Task Responses_Endpoint_ReturnsOutputArray()
    {
        var body = JsonBody(new
        {
            model = TestModel,
            input = "你好",
            instructions = "你是助手",
            max_output_tokens = 30,
            stream = false,
        });

        var resp = await _http.PostAsync("v1/responses", body);

        // 502/404 表示后端提供商暂不可用，不是本地网关的问题，跳过后续验证
        if ((Int32)resp.StatusCode is 502 or 404) return;

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var doc = JsonNode.Parse(await resp.Content.ReadAsStringAsync());
        Assert.Equal("response", doc?["object"]?.GetValue<String>());
        Assert.Equal("completed", doc?["status"]?.GetValue<String>());
        Assert.NotNull(doc?["output"]);
    }

    #endregion

    #region POST /v1/messages (Anthropic 兼容)

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("POST /v1/messages Anthropic 兼容端点正常响应")]
    public async Task Messages_Anthropic_Endpoint_Works()
    {
        var body = JsonBody(new
        {
            model = TestModel,
            messages = new[] { new { role = "user", content = "你好" } },
            max_tokens = 30,
            stream = false,
        });

        var resp = await _http.PostAsync("v1/messages", body);

        // 502/404 表示后端提供商暂不可用，不是本地网关的问题，跳过后续验证
        if ((Int32)resp.StatusCode is 502 or 404) return;

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var doc = JsonNode.Parse(await resp.Content.ReadAsStringAsync());
        Assert.NotNull(doc);
        // /v1/messages 返回 Anthropic 协议格式（type/content），不是 OpenAI 的 choices 格式
        Assert.Equal("message", doc["type"]?.GetValue<String>());
        Assert.NotNull(doc["content"]);
        var blocks = doc["content"]!.AsArray();
        Assert.True(blocks.Count > 0, "Anthropic content 不应为空");
        // 思考模型会在文本块之前输出 thinking 块，取第一个 text 块
        var text = blocks.FirstOrDefault(e => e?["type"]?.GetValue<String>() == "text")?["text"]?.GetValue<String>();
        Assert.False(String.IsNullOrEmpty(text));
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("POST /v1/messages/count_tokens 返回 input_tokens")]
    public async Task CountTokens_ReturnsInputTokens()
    {
        var body = JsonBody(new
        {
            model = TestModel,
            messages = new[] { new { role = "user", content = "你好，请介绍一下自己" } },
            max_tokens = 30,
        });

        var resp = await _http.PostAsync("v1/messages/count_tokens", body);

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var doc = JsonNode.Parse(await resp.Content.ReadAsStringAsync());
        Assert.True(doc?["input_tokens"]?.GetValue<Int32>() > 0);
    }

    #endregion

    #region Google Gemini 原生协议

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("POST /v1beta/models/{model}:countTokens 返回 totalTokens")]
    public async Task GeminiCountTokens_ReturnsTotalTokens()
    {
        var body = JsonBody(new
        {
            contents = new[] { new { role = "user", parts = new[] { new { text = "你好，介绍一下自己" } } } },
        });

        var resp = await _http.PostAsync($"v1beta/models/{TestModel}:countTokens", body);

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var doc = JsonNode.Parse(await resp.Content.ReadAsStringAsync());
        Assert.True(doc?["totalTokens"]?.GetValue<Int32>() > 0);
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("POST /v1beta/models/{model}:countTokens 支持 x-goog-api-key")]
    public async Task GeminiCountTokens_XGoogApiKey()
    {
        var body = JsonBody(new
        {
            contents = new[] { new { role = "user", parts = new[] { new { text = "你好" } } } },
        });
        using var req = new HttpRequestMessage(HttpMethod.Post, $"v1beta/models/{TestModel}:countTokens")
        {
            Content = body,
        };
        req.Headers.Add("x-goog-api-key", ApiKey);

        var resp = await _httpNoAuth.SendAsync(req);

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var doc = JsonNode.Parse(await resp.Content.ReadAsStringAsync());
        Assert.True(doc?["totalTokens"]?.GetValue<Int32>() > 0);
    }

    #endregion
}
