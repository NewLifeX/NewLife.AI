#nullable enable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NewLife.AI.Clients;
using NewLife.AI.Clients.OpenAI;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>真实 Kestrel 上的 OpenAI 流式协议到工具循环集成回归。</summary>
[DisplayName("工具循环真实Kestrel集成测试")]
public class ToolLoopKestrelIntegrationTests
{
    private sealed class EchoProvider : IToolProvider
    {
        public Int32 Calls { get; private set; }

        public String? LastName { get; private set; }

        public String? LastArguments { get; private set; }

        public IList<ChatTool> GetTools(ISet<String>? filterNames = null)
            =>
            [
                new ChatTool
                {
                    Function = new FunctionDefinition { Name = "echo_tool", Description = "回显" },
                },
            ];

        public Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
        {
            Calls++;
            LastName = toolName;
            LastArguments = arguments;
            return Task.FromResult<IToolResult>(new ToolResult("tool-ok"));
        }
    }

    [Fact]
    [DisplayName("真实 Kestrel 流式：每个分片重复完整工具名，经 OpenAI 客户端进入工具循环后仍只执行一次")]
    public async Task KestrelStreaming_RepeatedFullToolName_ExecutesTargetOnce()
    {
        var firstSse = String.Join("\n\n",
        [
            """data: {"id":"chatcmpl-1","object":"chat.completion.chunk","created":1700000000,"model":"test-model","choices":[{"index":0,"delta":{"role":"assistant","tool_calls":[{"index":0,"id":"call_1","type":"function","function":{"name":"echo_tool","arguments":"{\"v\":"}}]},"finish_reason":null}]}""",
            """data: {"id":"chatcmpl-1","object":"chat.completion.chunk","created":1700000000,"model":"test-model","choices":[{"index":0,"delta":{"tool_calls":[{"index":0,"id":"call_1","type":"function","function":{"name":"echo_tool","arguments":"1}"}}]},"finish_reason":"tool_calls"}]}""",
            "data: [DONE]",
        ]) + "\n\n";
        var finalSse = String.Join("\n\n",
        [
            """data: {"id":"chatcmpl-2","object":"chat.completion.chunk","created":1700000000,"model":"test-model","choices":[{"index":0,"delta":{"role":"assistant","content":"done"},"finish_reason":null}]}""",
            """data: {"id":"chatcmpl-2","object":"chat.completion.chunk","created":1700000000,"model":"test-model","choices":[{"index":0,"delta":{"content":""},"finish_reason":"stop"}]}""",
            "data: [DONE]",
        ]) + "\n\n";

        var requestBodies = new List<String>();
        var requestCount = 0;
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        RequestDelegate handler = async context =>
        {
            var index = Interlocked.Increment(ref requestCount);
            using var reader = new StreamReader(context.Request.Body, Encoding.UTF8);
            var body = await reader.ReadToEndAsync();
            lock (requestBodies) requestBodies.Add(body);

            context.Response.ContentType = "text/event-stream; charset=utf-8";
            await context.Response.WriteAsync(index == 1 ? firstSse : finalSse, context.RequestAborted);
        };
        app.MapPost("/v1/chat/completions", handler);
        await app.StartAsync();

        try
        {
            var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
            var provider = new EchoProvider();
            using var openai = new OpenAIChatClient(new AiClientOptions
            {
                Endpoint = address,
                ApiKey = "test-key",
                Model = "test-model",
            });
            using var loop = new ToolStepLoop(openai, provider);
            var text = new StringBuilder();
            await foreach (var chunk in loop.GetStreamingResponseAsync(new ChatRequest
            {
                Model = "test-model",
                Messages = [new ChatMessage { Role = "user", Content = "go" }],
            }))
            {
                if (chunk.Text != null) text.Append(chunk.Text);
            }

            Assert.Equal("done", text.ToString());
            Assert.Equal(1, provider.Calls);
            Assert.Equal("echo_tool", provider.LastName);
            Assert.Equal("{\"v\":1}", provider.LastArguments);
            Assert.Equal(2, requestCount);
            lock (requestBodies)
            {
                Assert.Equal(2, requestBodies.Count);
                Assert.Contains("\"role\":\"tool\"", requestBodies[1]);
                Assert.Contains("tool-ok", requestBodies[1]);
            }
        }
        finally
        {
            await app.StopAsync();
        }
    }
}
