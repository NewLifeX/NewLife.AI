using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NewLife.AI.ModelContextProtocol;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using NewLife.ChatAI;
using NewLife.ChatAI.Entity;
using NewLife.ChatAI.Tools;
using NewLife.Log;
using NewLife.Serialization;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>McpClientService 的 Streamable HTTP、命名冲突与错误映射测试。使用真实本地 HTTP 桩，不依赖数据库</summary>
[DisplayName("McpClientService 协议与命名测试")]
public class McpClientServiceTests
{
    private sealed record RecordedRequest(String Method, String Accept, String? SessionId, String? ProtocolVersion, String? Server, String? CallName);

    private sealed class StubServer : IAsyncDisposable
    {
        public required WebApplication App { get; init; }
        public required String Endpoint { get; init; }
        public required ConcurrentQueue<RecordedRequest> Requests { get; init; }

        public async ValueTask DisposeAsync()
        {
            try { await App.StopAsync(); }
            finally { await App.DisposeAsync(); }
        }
    }

    private sealed class FakeHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(String name) => new() { Timeout = TimeSpan.FromSeconds(30) };
    }

    private static async Task<StubServer> StartStubAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var app = builder.Build();
        var requests = new ConcurrentQueue<RecordedRequest>();

        app.MapPost("/mcp", async context =>
        {
            using var reader = new StreamReader(context.Request.Body, Encoding.UTF8);
            var body = await reader.ReadToEndAsync();
            var rpc = body.ToJsonEntity<JsonRpcRequest>();
            var accept = context.Request.Headers.Accept.ToString();
            var session = context.Request.Headers["Mcp-Session-Id"].ToString();
            if (String.IsNullOrEmpty(session)) session = null;
            var protocol = context.Request.Headers["MCP-Protocol-Version"].ToString();
            if (String.IsNullOrEmpty(protocol)) protocol = null;
            var server = context.Request.Query["server"].ToString();

            String? callName = null;
            if (rpc?.Method == "tools/call")
            {
                var ps = rpc.Params?.ToJson().ToJsonEntity<ToolCallParams>();
                callName = ps?.Name;
            }
            requests.Enqueue(new RecordedRequest(rpc?.Method ?? "", accept, session, protocol, server, callName));
            if (rpc == null)
            {
                context.Response.StatusCode = 400;
                return;
            }

            if (rpc.Method == "initialize")
            {
                context.Response.Headers["Mcp-Session-Id"] = "session-123";
                context.Response.ContentType = "application/json";
                var result = new InitializeResult("2025-06-18",
                    new ServerCapabilities(new { listChanged = true }, new { }, new { }),
                    new ClientInfo("Stub", "1.0.0"));
                await context.Response.WriteAsync(new JsonRpcResponse("2.0", result, null, rpc.Id).ToJson(false, true, true));
                return;
            }

            if (rpc.Method == "notifications/initialized")
            {
                if (session != "session-123")
                {
                    context.Response.StatusCode = 400;
                    return;
                }
                context.Response.StatusCode = 202;
                return;
            }

            // 后续请求必须带 initialize 返回的会话，否则模拟标准服务端拒绝
            if (session != "session-123")
            {
                context.Response.StatusCode = 400;
                return;
            }

            if (rpc.Method == "tools/list")
            {
                var tools = new List<ToolDefinition>
                {
                    new("echo", "回显", new { type = "object" }),
                    new("search", "搜索", new { type = "object" }),
                    new("fail", "返回错误", new { type = "object" }),
                };
                if (server == "2") tools.Add(new ToolDefinition("unique", "仅服务2", new { type = "object" }));
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsync(new JsonRpcResponse("2.0", new ToolListResult(tools), null, rpc.Id).ToJson(false, true, true));
                return;
            }

            if (rpc.Method == "tools/call")
            {
                var result = callName == "fail"
                    ? new ToolCallResult([new ContentItem("text", "tool failed")], true)
                    : new ToolCallResult([new ContentItem("text", "result:" + callName)]);
                var json = new JsonRpcResponse("2.0", result, null, rpc.Id).ToJson(false, true, true);
                if (context.Request.Query["sse"] == "1")
                {
                    context.Response.ContentType = "text/event-stream";
                    await context.Response.WriteAsync("event: message\ndata: {\"jsonrpc\":\"2.0\",\"method\":\"notifications/progress\",\"params\":{\"progress\":1}}\n\n");
                    await context.Response.WriteAsync($"event: message\ndata: {json}\n\n");
                }
                else
                {
                    context.Response.ContentType = "application/json";
                    await context.Response.WriteAsync(json);
                }
                return;
            }

            context.Response.StatusCode = 404;
        });

        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        return new StubServer { App = app, Endpoint = address.TrimEnd('/') + "/mcp", Requests = requests };
    }

    private static McpClientService CreateService(params McpServerConfig[] configs)
    {
        var service = new McpClientService(Logger.Null, new FakeHttpClientFactory(), new ChatSetting { EnableMcp = true, EnableFunctionCalling = true })
        {
            ConfigFinder = id => configs.FirstOrDefault(c => c.Id == id),
            ConfigsLoader = () => configs.ToList(),
            ConfigSaver = _ => { },
        };
        return service;
    }

    private static McpServerConfig CreateConfig(Int32 id, String endpoint) => new()
    {
        Id = id,
        Name = "McpTest_" + id,
        Endpoint = endpoint,
        TransportType = McpTransportType.Http,
        AuthType = "None",
        Enable = true,
    };

    [Fact]
    [DisplayName("Discover—Accept 协商、initialized 握手、会话头回传与 SSE 工具调用")]
    public async Task Discover_AndCall_StreamableHttp_WithSse()
    {
        await using var stub = await StartStubAsync();
        var config = CreateConfig(101, stub.Endpoint + "?server=1&sse=1");
        var service = CreateService(config);

        var tools = await service.DiscoverToolsAsync(101);
        Assert.Contains(tools, t => t.Name == "echo");
        Assert.Contains(tools, t => t.Name == "search");

        var calls = stub.Requests.ToArray();
        Assert.Equal(["initialize", "notifications/initialized", "tools/list"], calls.Select(r => r.Method).ToArray());
        Assert.All(calls, r =>
        {
            Assert.Contains("application/json", r.Accept);
            Assert.Contains("text/event-stream", r.Accept);
        });
        Assert.Null(calls[0].SessionId);
        Assert.All(calls.Skip(1), r => Assert.Equal("session-123", r.SessionId));
        Assert.All(calls.Skip(1), r => Assert.Equal("2025-06-18", r.ProtocolVersion));

        // 单服务保持原工具名
        var exposed = service.GetAllTools();
        Assert.Contains(exposed, t => t.Name == "echo" && t.OriginalName == "echo");
        var result = await ((IToolProvider)service).CallToolAsync("echo", "{}", null, default);
        Assert.False(result.IsError);
        Assert.Equal("result:echo", result.Contents[0].Data);

        var call = stub.Requests.Last();
        Assert.Equal("tools/call", call.Method);
        Assert.Equal("echo", call.CallName);
        Assert.Equal("session-123", call.SessionId);
        Assert.Equal("2025-06-18", call.ProtocolVersion);
    }

    [Fact]
    [DisplayName("IToolProvider—远端 isError=true 映射为 ToolResult.IsError")]
    public async Task CallTool_PropagatesIsError()
    {
        await using var stub = await StartStubAsync();
        var config = CreateConfig(102, stub.Endpoint + "?server=1");
        var service = CreateService(config);
        await service.DiscoverToolsAsync(102);

        var result = await ((IToolProvider)service).CallToolAsync("fail", "{}", null, default);
        Assert.True(result.IsError);
        Assert.Contains("tool failed", result.Contents[0].Data);
    }

    [Fact]
    [DisplayName("TransportType—Sse/Stdio 未被静默 POST，调用前明确抛错")]
    public async Task UnsupportedTransport_ThrowsBeforeHttp()
    {
        await using var stub = await StartStubAsync();
        var config = CreateConfig(103, stub.Endpoint);
        config.TransportType = McpTransportType.Sse;
        var service = CreateService(config);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => service.DiscoverToolsAsync(103));
        Assert.Contains("not supported", ex.Message);
        Assert.Empty(stub.Requests);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CallToolAsync(103, "echo", new Dictionary<String, Object?>()));
        Assert.Empty(stub.Requests);
    }

    [Fact]
    [DisplayName("多服务同名工具—冲突名加稳定服务前缀，单服务唯一名保持原样并路由到正确服务")]
    public async Task DuplicateToolNames_AreQualifiedAndRouted()
    {
        await using var stub = await StartStubAsync();
        var first = CreateConfig(11, stub.Endpoint + "?server=1");
        var second = CreateConfig(22, stub.Endpoint + "?server=2");
        var service = CreateService(first, second);
        await service.DiscoverToolsAsync(11);
        await service.DiscoverToolsAsync(22);

        var all = service.GetAllTools();
        Assert.Contains(all, t => t.ServerId == 11 && t.Name == "mcp_11__echo" && t.OriginalName == "echo");
        Assert.Contains(all, t => t.ServerId == 22 && t.Name == "mcp_22__search" && t.OriginalName == "search");
        // 两个服务不同名工具不加前缀
        Assert.Contains(all, t => t.ServerId == 22 && t.Name == "unique" && t.OriginalName == "unique");

        var names = service.GetTools().Select(t => t.Function!.Name).ToList();
        Assert.Contains("mcp_11__echo", names);
        Assert.Contains("mcp_22__search", names);
        Assert.Contains("unique", names);
        Assert.DoesNotContain("echo", names);
        Assert.Equal(7, names.Count);

        var matched = service.MatchToolNamesByContent("anything");
        Assert.Contains("mcp_11__echo", matched);
        Assert.Contains("mcp_22__search", matched);
        Assert.DoesNotContain("echo", matched);

        var result = await ((IToolProvider)service).CallToolAsync("mcp_22__search", "{}", null, default);
        Assert.False(result.IsError);
        Assert.Equal("result:search", result.Contents[0].Data);
        var call = stub.Requests.Last();
        // StringValues.ToString() 返回裸值 "2"，不是 "server=2"
        Assert.Equal("2", call.Server);
        Assert.Equal("search", call.CallName);
    }
}
