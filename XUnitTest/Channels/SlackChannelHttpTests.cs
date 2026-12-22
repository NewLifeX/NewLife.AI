using System;
using System.ComponentModel;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using NewLife.AI.Channels;
using Xunit;

namespace XUnitTest.Channels;

/// <summary>Slack 渠道 HTTP 响应判定测试</summary>
[DisplayName("Slack 渠道 HTTP 响应测试")]
public class SlackChannelHttpTests
{
    [Theory]
    [InlineData("ok", "ok")]
    [InlineData("invalid_payload", "failed")]
    [DisplayName("SlackChannel—HTTP 200 纯文本 ok 才算成功，错误文本返回 false")]
    public async Task SendMessage_ChecksPlainTextBody(String body, String expected)
    {
        var channel = new SlackChannel();
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var server = Task.Run(async () =>
            {
                using var client = await listener.AcceptTcpClientAsync();
                using var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, leaveOpen: true);
                while (true)
                {
                    var line = await reader.ReadLineAsync();
                    if (String.IsNullOrEmpty(line)) break;
                }

                var bytes = Encoding.ASCII.GetBytes(body);
                var header = Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: text/plain\r\nContent-Length: {bytes.Length}\r\nConnection: close\r\n\r\n");
                await stream.WriteAsync(header);
                await stream.WriteAsync(bytes);
                await stream.FlushAsync();
            });

            var target = $"http://127.0.0.1:{port}/services/T/B/X";
            var result = await channel.SendMessageAsync(target, "**测试**");
            await server.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(expected == "ok", result);
        }
        finally
        {
            listener.Stop();
        }
    }
}
