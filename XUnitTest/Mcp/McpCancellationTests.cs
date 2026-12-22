using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.IO.Pipelines;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NewLife.AI.Extensions;
using NewLife.AI.ModelContextProtocol;
using NewLife.Serialization;
using Xunit;

namespace XUnitTest.Mcp;

/// <summary>MCP 取消契约测试：notifications/cancelled、HTTP RequestAborted 与 stdio 并发分派</summary>
[DisplayName("MCP 取消契约测试")]
public class McpCancellationTests
{
    /// <summary>带开始/取消信号的等待工具</summary>
    public class WaitTools
    {
        /// <summary>工具已开始执行</summary>
        public static TaskCompletionSource<Boolean>? Started;

        /// <summary>工具观察到取消</summary>
        public static TaskCompletionSource<Boolean>? Cancelled;

        /// <summary>重置信号</summary>
        public static void Reset()
        {
            Started = new TaskCompletionSource<Boolean>(TaskCreationOptions.RunContinuationsAsynchronously);
            Cancelled = new TaskCompletionSource<Boolean>(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        /// <summary>等待直到取消令牌触发</summary>
        /// <param name="cancellationToken">框架注入的取消令牌</param>
        /// <returns>取消时抛 OperationCanceledException</returns>
        public async Task<String> Wait(CancellationToken cancellationToken)
        {
            Started?.TrySetResult(true);
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                Cancelled?.TrySetResult(true);
                throw;
            }
            return "completed";
        }
    }

    private static McpContext CreateContext(McpServer server, CancellationToken cancellationToken = default) => new()
    {
        Services = server,
        GetRequest = key => key == "Mcp-Session-Id" ? "test-session" : null,
        SetResponse = (_, _) => { },
        CancellationToken = cancellationToken,
    };

    private static JsonRpcRequest CallRequest(Int32 id)
        => new("2.0", "tools/call", new ToolCallParams("wait", new Dictionary<String, Object?>(), null), id);

    private static JsonRpcRequest CancelRequest(Int32 id)
        => new JsonRpcRequest("2.0", "notifications/cancelled", new CancelledParams(id, "test"), null)
            .ToJson(false, true, true)
            .ToJsonEntity<JsonRpcRequest>()!;

    [Fact]
    [DisplayName("McpServer—notifications/cancelled 取消正在执行的工具且不回送原请求结果")]
    public async Task Server_CancelNotification_CancelsTool()
    {
        WaitTools.Reset();
        var server = new McpServer();
        server.AddTool<WaitTools>(server);

        var task = Task.Run(() => server.Process(CallRequest(77), CreateContext(server)));
        await WaitTools.Started!.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Null(server.Process(CancelRequest(77), CreateContext(server)));
        await WaitTools.Cancelled!.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Null(await task.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    [DisplayName("AspNetMcpServer—RequestAborted 取消正在执行的工具")]
    public async Task Http_RequestAborted_CancelsTool()
    {
        WaitTools.Reset();
        var services = new ServiceCollection();
        services.AddMcp<WaitTools>();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var server = new AspNetMcpServer();
        server.Manager.Register<WaitTools>();
        using var cts = new CancellationTokenSource();
        var http = new DefaultHttpContext();
        http.Request.Method = "POST";
        http.Request.ContentType = "application/json";
        http.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(CallRequest(88).ToJson(false, true, true)));
        http.Response.Body = new MemoryStream();
        http.RequestAborted = cts.Token;

        // ProcessAsync 在同步工具上可能同步阻塞，放后台任务后再发取消
        var task = Task.Run(() => server.ProcessAsync(http, scope.ServiceProvider));
        await WaitTools.Started!.Task.WaitAsync(TimeSpan.FromSeconds(5));

        cts.Cancel();
        await WaitTools.Cancelled!.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    [DisplayName("AspNetMcpServer—POST 取消通知能取消另一请求")]
    public async Task Http_CancelNotification_CancelsOtherRequest()
    {
        WaitTools.Reset();
        var services = new ServiceCollection();
        services.AddMcp<WaitTools>();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var server = new AspNetMcpServer();
        server.Manager.Register<WaitTools>();
        var callHttp = new DefaultHttpContext();
        callHttp.Request.Method = "POST";
        callHttp.Request.ContentType = "application/json";
        callHttp.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(CallRequest(99).ToJson(false, true, true)));
        callHttp.Response.Body = new MemoryStream();

        var task = Task.Run(() => server.ProcessAsync(callHttp, scope.ServiceProvider));
        await WaitTools.Started!.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var cancelHttp = new DefaultHttpContext();
        cancelHttp.Request.Method = "POST";
        cancelHttp.Request.ContentType = "application/json";
        cancelHttp.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(CancelRequest(99).ToJson(false, true, true)));
        cancelHttp.Response.Body = new MemoryStream();
        await server.ProcessAsync(cancelHttp, scope.ServiceProvider);

        await WaitTools.Cancelled!.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    [DisplayName("StdioMcpServer—工具阻塞时仍能读取并处理取消通知")]
    public async Task Stdio_CancelNotification_CancelsRunningTool()
    {
        WaitTools.Reset();
        var input = new Pipe();
        using var output = new MemoryStream();
        var server = new StdioMcpServer { Input = input.Reader.AsStream(), Output = output };
        server.AddTool<WaitTools>(server);

        var run = Task.Run(() => server.Run());
        await input.Writer.WriteAsync(Encoding.UTF8.GetBytes(CallRequest(66).ToJson(false, true, true) + "\n"));
        await WaitTools.Started!.Task.WaitAsync(TimeSpan.FromSeconds(5));

        await input.Writer.WriteAsync(Encoding.UTF8.GetBytes(CancelRequest(66).ToJson(false, true, true) + "\n"));
        await WaitTools.Cancelled!.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await input.Writer.CompleteAsync();
        await run.WaitAsync(TimeSpan.FromSeconds(5));

        var text = Encoding.UTF8.GetString(output.ToArray());
        Assert.DoesNotContain("\"id\":66", text);
    }
}
