#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace XUnitTest.Helpers;

/// <summary>本地 WebSocket 服务端，用于无真实网络的 Realtime/WebSocket 协议测试</summary>
/// <remarks>
/// 在随机端口启动 HttpListener，接受一条 WebSocket 连接后交给处理器；
/// 收到的文本帧按序保存到 <see cref="ReceivedMessages"/>，便于断言客户端发送的协议消息。
/// </remarks>
public sealed class LocalWebSocketServer : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _acceptTask;
    private readonly Func<LocalWebSocketServer, WebSocket, CancellationToken, Task>? _handler;
    private WebSocket? _socket;

    /// <summary>服务端前缀，如 http://localhost:12345/</summary>
    public String Prefix { get; }

    /// <summary>可直接赋给 AiClientOptions.Endpoint 的地址</summary>
    public String Endpoint => Prefix.TrimEnd('/');

    /// <summary>客户端请求地址（含查询字符串）</summary>
    public String? RequestUrl { get; private set; }

    /// <summary>按序收到的文本帧</summary>
    public IList<String> ReceivedMessages { get; } = new List<String>();

    /// <summary>连接处理任务。客户端调用结束后 await 本任务以传播处理器异常</summary>
    public Task HandlerTask { get; private set; } = Task.CompletedTask;

    /// <summary>创建并启动本地 WebSocket 服务端</summary>
    /// <param name="handler">连接建立后的处理器，可为空（仅记录客户端消息）</param>
    public LocalWebSocketServer(Func<LocalWebSocketServer, WebSocket, CancellationToken, Task>? handler = null)
    {
        _handler = handler;

        var port = GetFreePort();
        Prefix = $"http://localhost:{port}/";
        _listener.Prefixes.Add(Prefix);
        _listener.Start();
        _acceptTask = Task.Run(AcceptLoopAsync);
    }

    private static Int32 GetFreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }

    private async Task AcceptLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            HttpListenerContext context;
            try { context = await _listener.GetContextAsync().ConfigureAwait(false); }
            catch { return; }

            try
            {
                RequestUrl = context.Request.Url?.ToString();
                var wsContext = await context.AcceptWebSocketAsync(null).ConfigureAwait(false);
                _socket = wsContext.WebSocket;
                if (_handler != null) HandlerTask = _handler(this, wsContext.WebSocket, _cts.Token);
            }
            catch
            {
                return;
            }
        }
    }

    /// <summary>接收一条文本帧并加入 <see cref="ReceivedMessages"/>。连接关闭时返回 null</summary>
    /// <param name="cancellationToken">取消令牌</param>
    public async Task<String?> ReceiveTextAsync(CancellationToken cancellationToken)
    {
        var ws = await WaitConnectedAsync(cancellationToken).ConfigureAwait(false);
        var buffer = new Byte[16 * 1024];
        using var ms = new MemoryStream();
        WebSocketReceiveResult result;
        do
        {
            result = await ws.ReceiveAsync(new ArraySegment<Byte>(buffer), cancellationToken).ConfigureAwait(false);
            if (result.MessageType == WebSocketMessageType.Close) return null;
            ms.Write(buffer, 0, result.Count);
        } while (!result.EndOfMessage);

        var text = Encoding.UTF8.GetString(ms.ToArray());
        ReceivedMessages.Add(text);
        return text;
    }

    /// <summary>发送一条文本帧</summary>
    /// <param name="json">JSON 文本</param>
    /// <param name="cancellationToken">取消令牌</param>
    public async Task SendTextAsync(String json, CancellationToken cancellationToken)
    {
        var ws = await WaitConnectedAsync(cancellationToken).ConfigureAwait(false);
        var bytes = Encoding.UTF8.GetBytes(json);
        await ws.SendAsync(new ArraySegment<Byte>(bytes), WebSocketMessageType.Text, true, cancellationToken).ConfigureAwait(false);
    }

    private async Task<WebSocket> WaitConnectedAsync(CancellationToken cancellationToken)
    {
        for (var i = 0; i < 500 && _socket == null; i++)
            await Task.Delay(10, cancellationToken).ConfigureAwait(false);

        return _socket ?? throw new TimeoutException("WebSocket client did not connect");
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _cts.Cancel();
        try { _socket?.Dispose(); } catch { }
        try { _listener.Stop(); } catch { }
        try { _acceptTask.Wait(1000); } catch { }
        _cts.Dispose();
    }
}
