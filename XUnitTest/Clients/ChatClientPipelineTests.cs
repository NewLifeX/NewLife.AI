using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Filters;
using NewLife.AI.Models;
using NewLife.AI.Services;
using NewLife.AI.Tools;
using Xunit;

namespace XUnitTest.Clients;

/// <summary>客户端管道工厂测试。验证过滤器顺序、字节统计开关与零插件可用性。</summary>
[DisplayName("ChatClientPipeline 客户端管道装配测试")]
public class ChatClientPipelineTests
{
    [Fact]
    [DisplayName("过滤器按注册顺序执行，后置逻辑逆序返回")]
    public async Task Create_AppliesFiltersInRegistrationOrder()
    {
        var calls = new List<String>();
        var client = ChatClientPipeline.Create(new FakeChatClient(), new ChatClientPipelineOptions
        {
            Filters =
            [
                new RecordingFilter("first", calls),
                new RecordingFilter("second", calls),
            ],
            EnableTools = false,
            EnableUsageByte = false,
        });

        var response = await client.GetResponseAsync(CreateRequest());

        Assert.Equal(new[] { "first-before", "second-before", "second-after", "first-after" }, calls);
        Assert.Equal("ok", ((ChatResponse)response).Text);
    }

    [Fact]
    [DisplayName("默认装配字节统计，关闭后不再写入")]
    public async Task Create_ControlsUsageByte()
    {
        var raw = new FakeChatClient();
        var enabled = ChatClientPipeline.Create(raw, new ChatClientPipelineOptions { EnableTools = false });
        var enabledResponse = (ChatResponse)await enabled.GetResponseAsync(CreateRequest());

        Assert.True(enabledResponse.Usage!.InputBytes > 0);
        Assert.True(enabledResponse.Usage.OutputBytes > 0);

        var disabled = ChatClientPipeline.Create(raw, new ChatClientPipelineOptions { EnableTools = false, EnableUsageByte = false });
        var disabledResponse = (ChatResponse)await disabled.GetResponseAsync(CreateRequest());

        Assert.Equal(0, disabledResponse.Usage!.InputBytes);
        Assert.Equal(0, disabledResponse.Usage.OutputBytes);
    }

    [Fact]
    [DisplayName("零插件默认装配仍能完成一次对话")]
    public async Task Create_NoPlugins_StillWorks()
    {
        var client = ChatClientPipeline.Create(new FakeChatClient());

        var response = (ChatResponse)await client.GetResponseAsync(CreateRequest());

        Assert.Equal("ok", response.Text);
    }

    [Fact]
    [DisplayName("工具装配回调拿到实际 ToolChatClient 实例")]
    public void Create_ConfiguresToolClientBeforeUsageByte()
    {
        ToolChatClient? seen = null;
        var client = ChatClientPipeline.Create(new FakeChatClient(), new ChatClientPipelineOptions
        {
            ToolProviders = [new StubToolProvider()],
            ToolSetting = new StubToolSetting(),
            ConfigureToolClient = tcc => seen = tcc,
        });

        Assert.NotNull(seen);
        Assert.Same(seen, client);
    }

    #region 辅助

    private static ChatRequest CreateRequest() => new()
    {
        Messages = [new AiChatMessage { Role = "user", Content = "hello" }],
    };

    private sealed class FakeChatClient : IChatClient
    {
        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        {
            var response = new ChatResponse { Usage = new UsageDetails { InputTokens = 1, OutputTokens = 1, TotalTokens = 2 } };
            response.Add("ok", finishReason: FinishReason.Stop);
            return Task.FromResult<IChatResponse>(response);
        }

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var response = new ChatResponse { Usage = new UsageDetails { TotalTokens = 2 } };
            response.AddDelta("ok", finishReason: FinishReason.Stop);
            yield return response;
            await Task.CompletedTask;
        }

        public void Dispose() { }
    }

    private sealed class StubToolProvider : IToolProvider
    {
        public IList<ChatTool> GetTools(ISet<String>? filterNames = null) => [];

        public Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
            => throw new KeyNotFoundException(toolName);
    }

    private sealed class StubToolSetting : IToolSetting
    {
        public Int32 ToolMaxIterations => 10;
        public Int32 ToolResultMaxChars => 0;
    }

    private sealed class RecordingFilter(String name, IList<String> calls) : IChatFilter
    {
        public async Task OnChatAsync(ChatFilterContext context, Func<ChatFilterContext, CancellationToken, Task> next, CancellationToken cancellationToken = default)
        {
            calls.Add($"{name}-before");
            await next(context, cancellationToken).ConfigureAwait(false);
            calls.Add($"{name}-after");
        }

        public Task OnStreamCompletedAsync(ChatFilterContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    #endregion
}
