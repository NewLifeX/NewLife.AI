using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Clients.Anthropic;
using NewLife.AI.Clients.OpenAI;
using NewLife.AI.Models;
using Xunit;

namespace XUnitTest.Clients;

/// <summary>LiteLLM 客户端与描述符工厂测试</summary>
public class LiteLLMClientTests
{
    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) : HttpMessageHandler
    {
        public List<String> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!.ToString());
            return Task.FromResult(handler(request));
        }
    }

    private static HttpResponseMessage Json(String json, HttpStatusCode status = HttpStatusCode.OK)
        => new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static LiteLLMChatClient NewClient(FakeHandler handler)
    {
        var client = new LiteLLMChatClient(new AiClientOptions { ApiKey = "sk-test", Endpoint = "http://litellm.local" });
        client.HttpClient = new HttpClient(handler);
        return client;
    }

    [Fact]
    [DisplayName("LiteLLM描述符_OpenAI协议返回LiteLLM客户端")]
    public void Factory_OpenAI_ReturnsLiteLLMClient()
    {
        var descriptor = AiClientRegistry.Default.GetDescriptor("LiteLLM");
        Assert.NotNull(descriptor);

        using var client = descriptor!.Factory(new AiClientOptions { ApiKey = "sk-test", Endpoint = "http://litellm.local", Protocol = "OpenAI" });
        Assert.IsType<LiteLLMChatClient>(client);
    }

    [Fact]
    [DisplayName("LiteLLM描述符_AnthropicMessages协议返回Anthropic客户端")]
    public void Factory_AnthropicMessages_ReturnsAnthropicClient()
    {
        var descriptor = AiClientRegistry.Default.GetDescriptor("LiteLLM");
        Assert.NotNull(descriptor);

        using var client = descriptor!.Factory(new AiClientOptions { ApiKey = "sk-test", Endpoint = "http://litellm.local", Protocol = "AnthropicMessages" });
        Assert.IsType<AnthropicChatClient>(client);
    }

    [Fact]
    [DisplayName("LiteLLM_解析model_info字段")]
    public async Task ListModelDetails_ParsesSnakeCase()
    {
        const String json = """
            {"data":[{"model_name":"Tx DeepSeek-V4.1 Flash Anthropic","team_public_model_name":"DeepSeek V4.1","litellm_params":{"model":"dashscope/qwen3-max"},"model_info":{"mode":"chat","max_input_tokens":1048576,"max_output_tokens":131072,"supports_function_calling":true,"supports_vision":true,"supports_reasoning":true,"supports_audio_input":false,"supports_audio_output":false,"supports_prompt_caching":true,"supported_endpoints":["/v1/chat/completions","/v1/messages"],"input_cost_per_token":0.000002,"output_cost_per_token":0.000008,"cache_read_input_token_cost":0.0000004,"cache_creation_input_token_cost":0.0000025,"output_cost_per_second_720p":0.1}}]}
            """;
        var handler = new FakeHandler(_ => Json(json));
        using var client = NewClient(handler);

        var details = await client.ListModelDetailsAsync();

        Assert.NotNull(details);
        var entry = Assert.Single(details!.Data!);
        Assert.Equal("Tx DeepSeek-V4.1 Flash Anthropic", entry.ModelName);
        Assert.Equal("DeepSeek V4.1", entry.TeamPublicModelName);
        Assert.Equal("dashscope/qwen3-max", entry.LitellmParams!.Model);
        Assert.Equal(1048576, entry.ModelInfo!.MaxInputTokens);
        Assert.Equal(131072, entry.ModelInfo.MaxOutputTokens);
        Assert.True(entry.ModelInfo.SupportsFunctionCalling);
        Assert.True(entry.ModelInfo.SupportsVision);
        Assert.True(entry.ModelInfo.SupportsReasoning);
        Assert.True(entry.ModelInfo.SupportsPromptCaching);
        Assert.Equal(0.000002, entry.ModelInfo.InputCostPerToken);
        Assert.Equal(0.1, entry.ModelInfo.OutputCostPerSecond720p);
        Assert.Contains("/v1/messages", entry.ModelInfo.SupportedEndpoints!);
        Assert.Single(handler.Requests);
        Assert.EndsWith("/model/info", handler.Requests[0]);
    }

    [Fact]
    [DisplayName("LiteLLM_model_info失败时回退v1_model_info")]
    public async Task ListModelDetails_FallsBackToV1ModelInfo()
    {
        var handler = new FakeHandler(req => req.RequestUri!.AbsolutePath.Contains("/v1/model/info")
            ? Json("""{"data":[{"model_name":"m1","model_info":{"mode":"chat"}}]}""")
            : Json("""{"error":"not found"}""", HttpStatusCode.NotFound));
        using var client = NewClient(handler);

        var details = await client.ListModelDetailsAsync();

        Assert.NotNull(details);
        Assert.Single(details!.Data!);
        Assert.Equal(2, handler.Requests.Count);
        Assert.EndsWith("/v1/model/info", handler.Requests[1]);
    }

    [Fact]
    [DisplayName("LiteLLM_rerank走rerank路径并解析结果")]
    public async Task Rerank_UsesRerankPathAndParses()
    {
        const String json = """{"id":"r1","results":[{"index":1,"relevance_score":0.9,"document":{"text":"b"}}],"usage":{"total_tokens":3}}""";
        var handler = new FakeHandler(_ => Json(json));
        using var client = NewClient(handler);

        var response = await client.RerankAsync(new RerankRequest
        {
            Query = "q",
            Documents = ["a", "b"],
            TopN = 1,
        });

        Assert.EndsWith("/rerank", handler.Requests[0]);
        var result = Assert.Single(response.Results);
        Assert.Equal(1, result.Index);
        Assert.Equal(0.9, result.RelevanceScore);
        Assert.Equal("b", result.Document);
        Assert.Equal(3, response.Usage!.TotalTokens);
    }

    [Fact]
    [DisplayName("LiteLLM_rerank_404时回退v1_rerank")]
    public async Task Rerank_FallsBackToV1RerankOn404()
    {
        var handler = new FakeHandler(req => req.RequestUri!.AbsolutePath.EndsWith("/v1/rerank")
            ? Json("""{"results":[{"index":0,"relevance_score":0.5}]}""")
            : Json("""{"error":"not found"}""", HttpStatusCode.NotFound));
        using var client = NewClient(handler);

        var response = await client.RerankAsync(new RerankRequest { Query = "q", Documents = ["a"] });

        Assert.Equal(2, handler.Requests.Count);
        Assert.EndsWith("/v1/rerank", handler.Requests[1]);
        Assert.Single(response.Results);
    }
}
