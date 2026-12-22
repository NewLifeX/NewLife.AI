using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NewLife.AI.Extensions;
using NewLife.AI.ModelContextProtocol;
using NewLife.Serialization;
using Xunit;

namespace XUnitTest.Mcp;

/// <summary>AspNetMcpServer 集成测试。覆盖 MapMcp 注册、Streamable HTTP（JSON/SSE 协商）、认证、legacy SSE、多类型注册（对标官方 ModelContextProtocol.AspNetCore）</summary>
public class AspNetMcpServerTests
{
    /// <summary>测试工具类</summary>
    public class TestTools
    {
        /// <summary>获取当前时间</summary>
        public String GetTime() => "2026-01-01 08:00:00";

        /// <summary>计算两数之和</summary>
        /// <param name="a">第一个数</param>
        /// <param name="b">第二个数</param>
        /// <returns>两数之和</returns>
        public Int32 Add(Int32 a, Int32 b) => a + b;
    }

    /// <summary>第二工具类（多类型注册测试）</summary>
    public class MoreTools
    {
        /// <summary>字符串拼接</summary>
        /// <param name="text1">第一个字符串</param>
        /// <param name="text2">第二个字符串</param>
        /// <returns>拼接结果</returns>
        public String Concat(String text1, String text2 = "World") => $"{text1} {text2}";
    }

    /// <summary>构建并启动测试主机</summary>
    private static async Task<WebApplication> CreateHost(Action<WebApplicationBuilder>? configure = null, Action<AspNetMcpServer>? configureServer = null, params Type[] toolTypes)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddMcp<TestTools>();
        configure?.Invoke(builder);

        var app = builder.Build();
        var types = toolTypes.Length > 0 ? toolTypes : [typeof(TestTools)];
        app.MapMcp("/mcp", configureServer, types);
        await app.StartAsync();
        return app;
    }

    private static async Task<JsonRpcResponse> PostAsync(HttpClient client, String url, JsonRpcRequest request)
    {
        var httpResponse = await client.PostAsync(url, new StringContent(request.ToJson(false, true, true), Encoding.UTF8, "application/json"));
        var body = await httpResponse.Content.ReadAsStringAsync();
        var response = body.ToJsonEntity<JsonRpcResponse>();
        Assert.NotNull(response);
        return response;
    }

    #region Streamable HTTP 主链路
    [Fact]
    [DisplayName("MapMcp—initialize/tools/list/tools/call 全链路（JSON 模式）")]
    public async Task MapMcp_JsonMode_FullFlow()
    {
        using var app = await CreateHost();
        var client = app.GetTestClient();

        // initialize
        var init = await PostAsync(client, "/mcp", new JsonRpcRequest("2.0", "initialize", new InitializeParams("2025-06-18", new ClientInfo("TestClient", "1.0.0")), 1));
        Assert.Equal("2.0", init.JsonRpc);
        Assert.Null(init.Error);
        Assert.NotNull(init.Result);

        // tools/list
        var list = await PostAsync(client, "/mcp", new JsonRpcRequest("2.0", "tools/list", null, 2));
        Assert.Null(list.Error);
        var tools = list.Result?.ToJson().ToJsonEntity<ToolListResult>();
        Assert.NotNull(tools);
        Assert.Contains(tools.Tools, t => t.Name == "get_time");
        Assert.Contains(tools.Tools, t => t.Name == "add");

        // tools/call
        var call = await PostAsync(client, "/mcp", new JsonRpcRequest("2.0", "tools/call", new ToolCallParams("add", new Dictionary<String, Object?> { ["a"] = 5, ["b"] = 7 }, null), 3));
        Assert.Null(call.Error);
        var result = call.Result?.ToJson().ToJsonEntity<ToolCallResult>();
        Assert.NotNull(result);
        Assert.Equal("12", result.Content[0].Text);
    }

    [Fact]
    [DisplayName("MapMcp—tools/call 传空字符串参数绑定正常")]
    public async Task MapMcp_EmptyStringParam_Binds()
    {
        using var app = await CreateHost(configureServer: null, toolTypes: [typeof(TestTools), typeof(MoreTools)]);
        var client = app.GetTestClient();

        // text1 必填传空字符串，text2 用默认值——验证空字符串不被误判为缺参
        var call = await PostAsync(client, "/mcp", new JsonRpcRequest("2.0", "tools/call",
            new ToolCallParams("concat", new Dictionary<String, Object?> { ["text1"] = "" }, null), 3));

        Assert.Null(call.Error);
        var result = call.Result?.ToJson().ToJsonEntity<ToolCallResult>();
        Assert.NotNull(result);
        Assert.Equal(" World", result.Content[0].Text);
    }

    [Fact]
    [DisplayName("MapMcp—JSON 响应 Content-Type 为 application/json")]
    public async Task MapMcp_JsonResponse_ContentType()
    {
        using var app = await CreateHost();
        var client = app.GetTestClient();

        var httpResponse = await client.PostAsync("/mcp", new StringContent(new JsonRpcRequest("2.0", "ping", null, 1).ToJson(false, true, true), Encoding.UTF8, "application/json"));

        Assert.Equal("application/json", httpResponse.Content.Headers.ContentType?.MediaType);
        var body = await httpResponse.Content.ReadAsStringAsync();
        Assert.Contains("\"jsonrpc\":\"2.0\"", body);
    }

    [Fact]
    [DisplayName("MapMcp—Accept 含 text/event-stream 时返回 SSE")]
    public async Task MapMcp_SseResponse_WhenAcceptSse()
    {
        using var app = await CreateHost();
        var client = app.GetTestClient();

        var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent(new JsonRpcRequest("2.0", "ping", null, 1).ToJson(false, true, true), Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation("Accept", "text/event-stream");

        var httpResponse = await client.SendAsync(request);
        var body = await httpResponse.Content.ReadAsStringAsync();

        Assert.Equal("text/event-stream", httpResponse.Content.Headers.ContentType?.MediaType);
        Assert.StartsWith("event: message", body);
        Assert.Contains("\"jsonrpc\":\"2.0\"", body);
    }

    [Fact]
    [DisplayName("MapMcp—多类型注册暴露全部工具")]
    public async Task MapMcp_MultiTypes_ExposesAllTools()
    {
        using var app = await CreateHost(null, null, typeof(TestTools), typeof(MoreTools));
        var client = app.GetTestClient();

        var list = await PostAsync(client, "/mcp", new JsonRpcRequest("2.0", "tools/list", null, 1));
        var tools = list.Result?.ToJson().ToJsonEntity<ToolListResult>();
        Assert.NotNull(tools);
        Assert.Contains(tools.Tools, t => t.Name == "add");
        Assert.Contains(tools.Tools, t => t.Name == "concat");
    }
    #endregion

    #region 认证
    [Fact]
    [DisplayName("认证—配置 AuthToken 后无令牌返回 401")]
    public async Task Auth_WithTokenConfigured_NoToken_Returns401()
    {
        using var app = await CreateHost(null, s => s.AuthToken = "secret-token");
        var client = app.GetTestClient();

        var httpResponse = await client.PostAsync("/mcp", new StringContent(new JsonRpcRequest("2.0", "tools/list", null, 1).ToJson(false, true, true), Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.Unauthorized, httpResponse.StatusCode);
    }

    [Fact]
    [DisplayName("认证—正确 Bearer 令牌放行")]
    public async Task Auth_WithCorrectToken_Passes()
    {
        using var app = await CreateHost(null, s => s.AuthToken = "secret-token");
        var client = app.GetTestClient();

        var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent(new JsonRpcRequest("2.0", "tools/list", null, 1).ToJson(false, true, true), Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer secret-token");

        var httpResponse = await client.SendAsync(request);
        httpResponse.EnsureSuccessStatusCode();
    }

    [Fact]
    [DisplayName("认证—从配置节 Mcp:AuthToken 自动读取")]
    public async Task Auth_FromConfiguration_ReadsToken()
    {
        using var app = await CreateHost(builder =>
        {
            builder.Configuration.AddInMemoryCollection(new Dictionary<String, String?> { ["Mcp:AuthToken"] = "cfg-token" });
        });
        var client = app.GetTestClient();

        var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent(new JsonRpcRequest("2.0", "tools/list", null, 1).ToJson(false, true, true), Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer cfg-token");

        var httpResponse = await client.SendAsync(request);
        httpResponse.EnsureSuccessStatusCode();
    }

    [Fact]
    [DisplayName("认证—自定义校验器接入动态令牌")]
    public async Task Auth_CustomValidator_AcceptsDynamicToken()
    {
        using var app = await CreateHost(null, s => s.TokenValidator = (_, token) => token == "app-key-123");
        var client = app.GetTestClient();

        // 未携带令牌时保持原有开放模式
        var noToken = await client.PostAsync("/mcp", new StringContent(new JsonRpcRequest("2.0", "tools/list", null, 1).ToJson(false, true, true), Encoding.UTF8, "application/json"));
        noToken.EnsureSuccessStatusCode();

        // 校验器命中放行
        var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent(new JsonRpcRequest("2.0", "tools/list", null, 2).ToJson(false, true, true), Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer app-key-123");
        var ok = await client.SendAsync(request);
        ok.EnsureSuccessStatusCode();

        // 未命中拒绝
        var bad = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent(new JsonRpcRequest("2.0", "tools/list", null, 3).ToJson(false, true, true), Encoding.UTF8, "application/json"),
        };
        bad.Headers.TryAddWithoutValidation("Authorization", "Bearer wrong-key");
        var rejected = await client.SendAsync(bad);
        Assert.Equal(HttpStatusCode.Unauthorized, rejected.StatusCode);
    }

    [Fact]
    [DisplayName("认证—仅配置校验器时非 Bearer 授权头返回 401")]
    public async Task Auth_CustomValidator_NonBearerHeader_Returns401()
    {
        using var app = await CreateHost(null, s => s.TokenValidator = (_, token) => token == "app-key-123");
        var client = app.GetTestClient();

        var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent(new JsonRpcRequest("2.0", "tools/list", null, 4).ToJson(false, true, true), Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation("Authorization", "Basic abc");

        var httpResponse = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Unauthorized, httpResponse.StatusCode);
    }

    #endregion

    #region legacy SSE
    [Fact]
    [DisplayName("legacy SSE—GET /sse + POST /message 往返")]
    public async Task LegacySse_EndpointAndMessage_Roundtrip()
    {
        using var app = await CreateHost(null, s => s.EnableLegacySse = true);
        var client = app.GetTestClient();
        var sessionId = "sess-001";

        // 打开 SSE 事件流
        var sseRequest = new HttpRequestMessage(HttpMethod.Get, $"/mcp/sse?sessionId={sessionId}");
        sseRequest.Headers.TryAddWithoutValidation("Accept", "text/event-stream");
        var sseResponse = await client.SendAsync(sseRequest, HttpCompletionOption.ResponseHeadersRead);
        sseResponse.EnsureSuccessStatusCode();
        var stream = await sseResponse.Content.ReadAsStreamAsync();
        using var reader = new StreamReader(stream, Encoding.UTF8);

        // 读取 endpoint 事件
        var endpointEvent = await ReadSseEventAsync(reader, CancellationToken.None);
        Assert.NotNull(endpointEvent);
        Assert.Contains("event: endpoint", endpointEvent);
        var endpointData = endpointEvent.Split('\n')
            .Select(line => line.TrimEnd('\r'))
            .FirstOrDefault(line => line.StartsWith("data:", StringComparison.Ordinal))?[5..].Trim();
        Assert.NotNull(endpointData);
        Assert.Equal($"/mcp/message?sessionId={sessionId}", new Uri(endpointData!).PathAndQuery);
        var endpointPath = new Uri(endpointData!).PathAndQuery;

        // 必须提交到服务端在 endpoint 事件中实际广告的地址，而不是测试硬编码路径
        var msgResponse = await client.PostAsync(endpointPath,
            new StringContent(new JsonRpcRequest("2.0", "tools/list", null, 5).ToJson(false, true, true), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.Accepted, msgResponse.StatusCode);

        // 从事件流读取响应事件
        var msgEvent = await ReadSseEventAsync(reader, CancellationToken.None);
        Assert.NotNull(msgEvent);
        Assert.Contains("event: message", msgEvent);
        Assert.Contains("\"jsonrpc\":\"2.0\"", msgEvent);
        Assert.Contains("get_time", msgEvent);
    }

    [Fact]
    [DisplayName("legacy SSE—未知或缺失会话的 POST 不建队列，直接返回 404")]
    public async Task LegacySse_Message_RequiresActiveSession()
    {
        using var app = await CreateHost(null, s => s.EnableLegacySse = true);
        var client = app.GetTestClient();
        var body = new StringContent(new JsonRpcRequest("2.0", "tools/list", null, 6).ToJson(false, true, true), Encoding.UTF8, "application/json");

        var unknown = await client.PostAsync("/mcp/message?sessionId=never-opened", body);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);

        var missing = await client.PostAsync("/mcp/message", new StringContent(new JsonRpcRequest("2.0", "tools/list", null, 7).ToJson(false, true, true), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    /// <summary>读取一条 SSE 事件（以空行结束）</summary>
    private static async Task<String?> ReadSseEventAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        var sb = new StringBuilder();
        while (!cancellationToken.IsCancellationRequested)
        {
            var line = await reader.ReadLineAsync(cancellationToken);
            if (line == null) return sb.Length > 0 ? sb.ToString() : null;
            if (line.Length == 0) return sb.ToString();
            sb.AppendLine(line);
        }
        return null;
    }
    #endregion

    #region 请求体限制
    [Fact]
    [DisplayName("请求体—超过 1MB 返回 413")]
    public async Task Body_OverLimit_Returns413()
    {
        using var app = await CreateHost();
        var client = app.GetTestClient();

        var big = new String('x', 1024 * 1024 + 10);
        var httpResponse = await client.PostAsync("/mcp", new StringContent(big, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, httpResponse.StatusCode);
    }
    #endregion

    #region 并发与 DI 注入
    /// <summary>计数器（DI 注入依赖）</summary>
    public class TestCounter
    {
        /// <summary>当前值</summary>
        public Int32 Value { get; set; } = 42;
    }

    /// <summary>依赖注入工具类（构造函数注入 TestCounter）</summary>
    public class DiTools(TestCounter counter)
    {
        /// <summary>获取计数值</summary>
        /// <returns>计数值</returns>
        public Int32 GetCount() => counter.Value;
    }

    [Fact]
    [DisplayName("MapMcp—并发 20 个工具调用均正确")]
    public async Task MapMcp_ConcurrentToolCalls()
    {
        using var app = await CreateHost();
        var client = app.GetTestClient();

        var tasks = Enumerable.Range(0, 20).Select(async i =>
        {
            var call = await PostAsync(client, "/mcp", new JsonRpcRequest("2.0", "tools/call",
                new ToolCallParams("add", new Dictionary<String, Object?> { ["a"] = i, ["b"] = 1 }, null), i + 1));
            Assert.Null(call.Error);
            var result = call.Result?.ToJson().ToJsonEntity<ToolCallResult>();
            Assert.NotNull(result);
            Assert.Equal((i + 1).ToString(), result.Content[0].Text);
        });

        await Task.WhenAll(tasks);
    }

    [Fact]
    [DisplayName("MapMcp—DI 注入工具依赖（构造函数解析服务）")]
    public async Task MapMcp_DiInjectedToolDependency()
    {
        using var app = await CreateHost(builder =>
        {
            builder.Services.AddSingleton(new TestCounter());
            builder.Services.AddMcp<DiTools>();
        }, toolTypes: [typeof(DiTools)]);
        var client = app.GetTestClient();

        var list = await PostAsync(client, "/mcp", new JsonRpcRequest("2.0", "tools/list", null, 1));
        Assert.Null(list.Error);
        var tools = list.Result?.ToJson().ToJsonEntity<ToolListResult>();
        Assert.NotNull(tools);
        Assert.Contains(tools.Tools, t => t.Name == "get_count");

        var call = await PostAsync(client, "/mcp", new JsonRpcRequest("2.0", "tools/call",
            new ToolCallParams("get_count", new Dictionary<String, Object?>(), null), 2));
        Assert.Null(call.Error);
        var result = call.Result?.ToJson().ToJsonEntity<ToolCallResult>();
        Assert.NotNull(result);
        Assert.Equal("42", result.Content[0].Text);
    }
    #endregion
}
