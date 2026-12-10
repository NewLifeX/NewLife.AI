using System;
using System.ComponentModel;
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

/// <summary>网关多模态端点测试。覆盖语音/视频/嵌入/重排序的认证、请求校验与能力守卫分支</summary>
/// <remarks>失败路径在模型调用前返回，不依赖真实服务商网络。</remarks>
public class GatewayMediaEndpointTests : IDisposable, IClassFixture<ChatAIWebAppFactory>
{
    private const String ApiKey = "sk-NewLifeAI2026";
    private const String TextModel = "qwen3.6-flash";

    private readonly HttpClient _http;
    private readonly HttpClient _httpBadKey;

    public GatewayMediaEndpointTests(ChatAIWebAppFactory factory)
    {
        _http = factory.CreateDefaultClient();
        _http.Timeout = TimeSpan.FromSeconds(30);
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ApiKey);

        _httpBadKey = factory.CreateDefaultClient();
        _httpBadKey.Timeout = TimeSpan.FromSeconds(15);
        _httpBadKey.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "sk-invalid-key-xyz-000");
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _http.Dispose();
        _httpBadKey.Dispose();
    }

    #region 语音合成

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("POST /v1/audio/speech 未知模型返回 404 + MODEL_NOT_FOUND")]
    public async Task Speech_UnknownModel_Returns404()
    {
        var resp = await _http.PostAsync("v1/audio/speech", JsonBody(new { model = "no-such-tts", input = "你好", voice = "alloy" }));

        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
        Assert.Contains("MODEL_NOT_FOUND", await resp.Content.ReadAsStringAsync());
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("POST /v1/audio/speech 空 input 返回 400")]
    public async Task Speech_EmptyInput_Returns400()
    {
        var resp = await _http.PostAsync("v1/audio/speech", JsonBody(new { model = TextModel, input = "" }));

        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        Assert.Contains("INVALID_REQUEST", await resp.Content.ReadAsStringAsync());
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("POST /v1/audio/speech 文本模型返回 400 + MODEL_UNSUPPORTED")]
    public async Task Speech_TextModel_ReturnsUnsupported()
    {
        var resp = await _http.PostAsync("v1/audio/speech", JsonBody(new { model = TextModel, input = "你好", voice = "alloy" }));

        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        Assert.Contains("MODEL_UNSUPPORTED", await resp.Content.ReadAsStringAsync());
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("POST /v1/audio/speech 无效密钥返回 401")]
    public async Task Speech_InvalidKey_Returns401()
    {
        var resp = await _httpBadKey.PostAsync("v1/audio/speech", JsonBody(new { model = TextModel, input = "你好", voice = "alloy" }));

        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
    }

    #endregion

    #region 语音识别

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("POST /v1/audio/transcriptions 缺少文件返回 400")]
    public async Task Transcription_MissingFile_Returns400()
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(TextModel), "model");

        var resp = await _http.PostAsync("v1/audio/transcriptions", form);

        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        Assert.Contains("INVALID_REQUEST", await resp.Content.ReadAsStringAsync());
    }

    #endregion

    #region 视频生成

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("POST /v1/video/generations 未知模型返回 404")]
    public async Task Video_UnknownModel_Returns404()
    {
        var resp = await _http.PostAsync("v1/video/generations", JsonBody(new { model = "no-such-video", prompt = "海边日落" }));

        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
        Assert.Contains("MODEL_NOT_FOUND", await resp.Content.ReadAsStringAsync());
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("POST /v1/video/generations 空 prompt 返回 400")]
    public async Task Video_EmptyPrompt_Returns400()
    {
        var resp = await _http.PostAsync("v1/video/generations", JsonBody(new { model = TextModel, prompt = "" }));

        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        Assert.Contains("INVALID_REQUEST", await resp.Content.ReadAsStringAsync());
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("GET /v1/video/generations/{taskId} 未知模型返回 404")]
    public async Task VideoTask_UnknownModel_Returns404()
    {
        var resp = await _http.GetAsync("v1/video/generations/task-1?model=no-such-video");

        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
        Assert.Contains("MODEL_NOT_FOUND", await resp.Content.ReadAsStringAsync());
    }

    #endregion

    #region 嵌入与重排序

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("POST /v1/embeddings 未知模型返回 404")]
    public async Task Embeddings_UnknownModel_Returns404()
    {
        var resp = await _http.PostAsync("v1/embeddings", JsonBody(new { model = "no-such-embed", input = new[] { "hello" } }));

        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
        Assert.Contains("MODEL_NOT_FOUND", await resp.Content.ReadAsStringAsync());
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("POST /v1/embeddings 文本对话模型返回 400 + MODEL_UNSUPPORTED")]
    public async Task Embeddings_ChatModel_ReturnsUnsupported()
    {
        var resp = await _http.PostAsync("v1/embeddings", JsonBody(new { model = TextModel, input = new[] { "hello" } }));

        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        Assert.Contains("MODEL_UNSUPPORTED", await resp.Content.ReadAsStringAsync());
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("POST /v1/reranks 空 query 返回 400")]
    public async Task Rerank_EmptyQuery_Returns400()
    {
        var resp = await _http.PostAsync("v1/reranks", JsonBody(new { model = TextModel, query = "" }));

        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        Assert.Contains("INVALID_REQUEST", await resp.Content.ReadAsStringAsync());
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("POST /v1/reranks 未知模型返回 404")]
    public async Task Rerank_UnknownModel_Returns404()
    {
        var resp = await _http.PostAsync("v1/reranks", JsonBody(new { model = "no-such-rerank", query = "q", documents = new[] { "a", "b" } }));

        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
        Assert.Contains("MODEL_NOT_FOUND", await resp.Content.ReadAsStringAsync());
    }

    #endregion

    /// <summary>构建 application/json 请求体</summary>
    private static StringContent JsonBody(Object body) =>
        new(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
}
