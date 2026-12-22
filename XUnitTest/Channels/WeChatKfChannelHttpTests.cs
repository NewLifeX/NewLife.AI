using System;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NewLife.AI.Channels;
using NewLife.Log;
using Xunit;

namespace XUnitTest.Channels;

/// <summary>微信客服渠道 HTTP 协议测试。使用本地 Kestrel 桩，校验企业微信 token 与 kf/send_msg 报文</summary>
[DisplayName("微信客服渠道 HTTP 协议测试")]
public class WeChatKfChannelHttpTests
{
    private sealed record SendRequest(String Path, String Query, String Body);

    private sealed class CaptureLog : ILog
    {
        public String? Last { get; private set; }
        public String Name { get; set; } = "Capture";
        public Boolean Enable { get; set; } = true;
        public LogLevel Level { get; set; } = LogLevel.Debug;
        public Boolean IsDebugEnabled => true;
        public Boolean IsInfoEnabled => true;
        public Boolean IsWarnEnabled => true;
        public Boolean IsErrorEnabled => true;
        public Boolean IsFatalEnabled => true;
        public void Debug(String format, params Object?[] args) => Last = String.Format(format, args);
        public void Info(String format, params Object?[] args) => Last = String.Format(format, args);
        public void Warn(String format, params Object?[] args) => Last = String.Format(format, args);
        public void Error(String format, params Object?[] args) => Last = String.Format(format, args);
        public void Fatal(String format, params Object?[] args) => Last = String.Format(format, args);
        public void Write(LogLevel level, String format, params Object?[] args) => Last = String.Format(format, args);
    }

    private sealed class StubState
    {
        public String SendResponse { get; set; } = "{\"errcode\":0,\"errmsg\":\"ok\"}";
    }

    private sealed class StubServer : IAsyncDisposable
    {
        public required WebApplication App { get; init; }
        public required String BaseUrl { get; init; }
        public required StubState State { get; init; }
        public required ConcurrentQueue<String> TokenQueries { get; init; }
        public required ConcurrentQueue<SendRequest> Sends { get; init; }

        public async ValueTask DisposeAsync()
        {
            try { await App.StopAsync(); }
            finally { await App.DisposeAsync(); }
        }
    }

    private static async Task<StubServer> StartStubAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var app = builder.Build();
        var state = new StubState();
        var tokenQueries = new ConcurrentQueue<String>();
        var sends = new ConcurrentQueue<SendRequest>();

        app.MapGet("/cgi-bin/gettoken", async context =>
        {
            tokenQueries.Enqueue(context.Request.QueryString.Value ?? "");
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync("{\"errcode\":0,\"errmsg\":\"ok\",\"access_token\":\"token-abc\",\"expires_in\":7200}");
        });
        app.MapPost("/cgi-bin/kf/send_msg", async context =>
        {
            using var reader = new StreamReader(context.Request.Body, Encoding.UTF8);
            var body = await reader.ReadToEndAsync();
            sends.Enqueue(new SendRequest(context.Request.Path.ToString(), context.Request.QueryString.Value ?? "", body));
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(state.SendResponse);
        });

        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        return new StubServer
        {
            App = app,
            BaseUrl = address.TrimEnd('/'),
            State = state,
            TokenQueries = tokenQueries,
            Sends = sends,
        };
    }

    [Fact]
    [DisplayName("WeChatKf—按 corpid/corpsecret 取 token，再以 kf/send_msg 发送 open_kfid/touser/text")]
    public async Task SendMessage_UsesEnterpriseWeChatKfApi()
    {
        await using var stub = await StartStubAsync();
        var corpId = "ww_" + Guid.NewGuid().ToString("N");
        var log = new CaptureLog();
        var channel = new WeChatKfChannel
        {
            AppSecret = "corp-secret",
            OpenKfId = "wk_test",
            ApiBaseUrl = stub.BaseUrl,
            Log = log,
        };

        var ok = await channel.SendMessageAsync($"{corpId}:wm_user", "你好");

        Assert.True(ok, log.Last);
        var tokenQuery = Assert.Single(stub.TokenQueries);
        Assert.Contains("corpid=" + corpId, tokenQuery);
        Assert.Contains("corpsecret=corp-secret", tokenQuery);

        var send = Assert.Single(stub.Sends);
        Assert.Equal("/cgi-bin/kf/send_msg", send.Path);
        Assert.Contains("access_token=token-abc", send.Query);
        using var json = JsonDocument.Parse(send.Body);
        Assert.Equal("wm_user", json.RootElement.GetProperty("touser").GetString());
        Assert.Equal("wk_test", json.RootElement.GetProperty("open_kfid").GetString());
        Assert.Equal("text", json.RootElement.GetProperty("msgtype").GetString());
        Assert.Equal("你好", json.RootElement.GetProperty("text").GetProperty("content").GetString());
    }

    [Fact]
    [DisplayName("WeChatKf—平台 HTTP 200 但 errcode 非 0 时返回 false")]
    public async Task SendMessage_ErrcodeNonZero_ReturnsFalse()
    {
        await using var stub = await StartStubAsync();
        stub.State.SendResponse = "{\"errcode\":95000,\"errmsg\":\"invalid open_kfid\"}";
        var channel = new WeChatKfChannel
        {
            AppSecret = "corp-secret",
            OpenKfId = "wk_bad",
            ApiBaseUrl = stub.BaseUrl,
        };

        var ok = await channel.SendMessageAsync($"ww_{Guid.NewGuid():N}:wm_user", "hello");

        Assert.False(ok);
        Assert.Single(stub.TokenQueries);
        Assert.Single(stub.Sends);
    }

    [Fact]
    [DisplayName("WeChatKf—缺 OpenKfId 时明确失败，不请求网络")]
    public async Task SendMessage_MissingOpenKfId_ReturnsFalseWithoutRequest()
    {
        await using var stub = await StartStubAsync();
        var channel = new WeChatKfChannel
        {
            AppSecret = "corp-secret",
            OpenKfId = "",
            ApiBaseUrl = stub.BaseUrl,
        };

        var ok = await channel.SendMessageAsync($"ww_{Guid.NewGuid():N}:wm_user", "hello");

        Assert.False(ok);
        Assert.Empty(stub.TokenQueries);
        Assert.Empty(stub.Sends);
    }
}
