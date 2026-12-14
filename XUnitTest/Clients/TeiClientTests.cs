using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Clients.TEI;
using NewLife.AI.Embedding;
using NewLife.AI.Models;
using Xunit;

namespace XUnitTest.Clients;

/// <summary>TEI 客户端测试。嵌入走 OpenAI 兼容 /v1/embeddings，重排走原生 /rerank 裸数组协议</summary>
public class TeiClientTests
{
    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) : HttpMessageHandler
    {
        public List<String> Requests { get; } = [];
        public List<String> Bodies { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!.ToString());
            Bodies.Add(request.Content?.ReadAsStringAsync().GetAwaiter().GetResult() ?? "");
            return Task.FromResult(handler(request));
        }
    }

    private static HttpResponseMessage Json(String json, HttpStatusCode status = HttpStatusCode.OK)
        => new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static TeiChatClient NewClient(FakeHandler handler)
    {
        var client = new TeiChatClient(new AiClientOptions { Endpoint = "http://tei.local" });
        client.HttpClient = new HttpClient(handler);
        return client;
    }

    [Fact]
    [DisplayName("TEI描述符_注册表可创建TEI客户端")]
    public void Factory_ReturnsTeiClient()
    {
        var descriptor = AiClientRegistry.Default.GetDescriptor("TEI");
        Assert.NotNull(descriptor);

        using var client = descriptor!.Factory(new AiClientOptions { Endpoint = "http://tei.local" });
        Assert.IsType<TeiChatClient>(client);
    }

    [Fact]
    [DisplayName("TEI嵌入_走v1_embeddings并解析向量")]
    public async Task Embedding_UsesV1PathAndParses()
    {
        const String json = """{"model":"bge-m3","data":[{"index":0,"embedding":[0.1,0.2]}],"usage":{"prompt_tokens":2,"total_tokens":2}}""";
        var handler = new FakeHandler(_ => Json(json));
        using var client = NewClient(handler);

        IEmbeddingClient embedding = client;
        var response = await embedding.GenerateAsync(new EmbeddingRequest { Input = ["你好"], Model = "bge-m3" });

        Assert.EndsWith("/v1/embeddings", handler.Requests[0]);
        Assert.Contains("bge-m3", handler.Bodies[0]);
        var item = Assert.Single(response.Data);
        Assert.Equal(0, item.Index);
        Assert.Equal(2, item.Embedding!.Length);
        Assert.Equal(0.1f, item.Embedding[0]);
    }

    [Fact]
    [DisplayName("TEI重排_解析裸数组并按分数降序")]
    public async Task Rerank_ParsesBareArrayAndSorts()
    {
        const String json = """[{"index":1,"score":0.2},{"index":0,"score":0.99}]""";
        var handler = new FakeHandler(_ => Json(json));
        using var client = NewClient(handler);

        var response = await client.RerankAsync(new RerankRequest
        {
            Query = "什么是BGE",
            Documents = ["BGE是向量模型", "今天天气不错"],
        });

        Assert.EndsWith("/rerank", handler.Requests[0]);
        Assert.Contains("\"texts\"", handler.Bodies[0]);
        Assert.Contains("\"return_text\"", handler.Bodies[0]);

        Assert.Equal(2, response.Results.Count);
        Assert.Equal(0, response.Results[0].Index);
        Assert.Equal(0.99, response.Results[0].RelevanceScore);
        Assert.Equal("BGE是向量模型", response.Results[0].Document);
        Assert.Equal(1, response.Results[1].Index);
        Assert.Equal("今天天气不错", response.Results[1].Document);
    }

    [Fact]
    [DisplayName("TEI重排_响应带text时优先使用原文")]
    public async Task Rerank_UsesTextFromResponse()
    {
        const String json = """[{"index":0,"text":"服务端返回原文","score":0.9}]""";
        var handler = new FakeHandler(_ => Json(json));
        using var client = NewClient(handler);

        var response = await client.RerankAsync(new RerankRequest { Query = "q", Documents = ["本地原文"] });

        var result = Assert.Single(response.Results);
        Assert.Equal("服务端返回原文", result.Document);
    }

    [Fact]
    [DisplayName("TEI重排_TopN截断")]
    public async Task Rerank_AppliesTopN()
    {
        const String json = """[{"index":0,"score":0.1},{"index":1,"score":0.8},{"index":2,"score":0.5}]""";
        var handler = new FakeHandler(_ => Json(json));
        using var client = NewClient(handler);

        var response = await client.RerankAsync(new RerankRequest
        {
            Query = "q",
            Documents = ["a", "b", "c"],
            TopN = 1,
        });

        var result = Assert.Single(response.Results);
        Assert.Equal(1, result.Index);
        Assert.Equal(0.8, result.RelevanceScore);
    }

    [Fact]
    [DisplayName("TEI重排_404时回退v1_rerank")]
    public async Task Rerank_FallsBackToV1RerankOn404()
    {
        var handler = new FakeHandler(req => req.RequestUri!.AbsolutePath.EndsWith("/v1/rerank")
            ? Json("""[{"index":0,"score":0.5}]""")
            : Json("""{"error":"not found"}""", HttpStatusCode.NotFound));
        using var client = NewClient(handler);

        var response = await client.RerankAsync(new RerankRequest { Query = "q", Documents = ["a"] });

        Assert.Equal(2, handler.Requests.Count);
        Assert.EndsWith("/v1/rerank", handler.Requests[1]);
        Assert.Single(response.Results);
    }

    [Fact]
    [DisplayName("TEI发现_嵌入实例通过info返回嵌入模型")]
    public async Task Discovery_EmbeddingInstanceReturnsEmbeddingModel()
    {
        const String json = """
            {"model_id":"/home/HwHiAiUser/model/bge-m3","model_type":{"embedding":{"pooling":"cls"}},"max_input_length":8192}
            """;
        var handler = new FakeHandler(_ => Json(json));
        using var client = NewClient(handler);

        var list = await client.ListModelsAsync();

        Assert.EndsWith("/info", handler.Requests[0]);
        var model = Assert.Single(list!.Data!);
        Assert.Equal("bge-m3", model.Id);
        Assert.Equal(8192, model.ContextLength);
        Assert.True(model.SupportEmbedding);
        Assert.False(model.SupportRerank);
    }

    [Fact]
    [DisplayName("TEI发现_重排实例通过info返回重排模型")]
    public async Task Discovery_RerankInstanceReturnsRerankModel()
    {
        const String json = """
            {"model_id":"/home/HwHiAiUser/model/bge-reranker-v2-m3/","model_type":{"reranker":{}},"max_input_length":8192}
            """;
        var handler = new FakeHandler(_ => Json(json));
        using var client = NewClient(handler);

        var list = await client.ListModelsAsync();

        var model = Assert.Single(list!.Data!);
        Assert.Equal("bge-reranker-v2-m3", model.Id);
        Assert.True(model.SupportRerank);
        Assert.False(model.SupportEmbedding);
    }

    [Fact]
    [DisplayName("TEI发现_info不可达时返回null")]
    public async Task Discovery_ReturnsNullWhenInfoUnavailable()
    {
        var handler = new FakeHandler(_ => Json("""{"error":"not found"}""", HttpStatusCode.NotFound));
        using var client = NewClient(handler);

        var list = await client.ListModelsAsync();

        Assert.Null(list);
    }
}
