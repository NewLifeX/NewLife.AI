using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Models;
using NewLife.AI.Services;
using NewLife.AI.Tools;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>ToolChatClient 工具结果外部化测试。验证超长结果写盘后只回喂预览与回读指针，
/// 保存失败或未配置存储时保持原有头尾截断行为。</summary>
[DisplayName("ToolChatClient工具结果外部化测试")]
public class ToolChatClientExternalizationTests
{
    /// <summary>返回指定大小文本的工具提供者</summary>
    private sealed class BigResultToolProvider(Int32 charCount) : IToolProvider
    {
        /// <inheritdoc/>
        public IList<ChatTool> GetTools(ISet<String>? filterNames = null)
            => [new ChatTool { Function = new FunctionDefinition { Name = "big_result", Description = "返回大结果" } }];

        /// <inheritdoc/>
        public Task<IToolResult> CallToolAsync(String toolName, String? arguments, ToolCallContext? context = null, CancellationToken cancellationToken = default)
            => Task.FromResult<IToolResult>(new ToolResult(new String('大', charCount)));
    }

    /// <summary>记录保存参数的假外部化存储</summary>
    private sealed class FakeResultStorage : IToolResultStorage
    {
        /// <summary>保存次数</summary>
        public Int32 SaveCount { get; private set; }

        /// <summary>最近一次会话编号</summary>
        public String? ConversationId { get; private set; }

        /// <summary>最近一次工具调用编号</summary>
        public String? ToolCallId { get; private set; }

        /// <summary>最近一次完整内容</summary>
        public String? Content { get; private set; }

        /// <summary>是否模拟保存失败</summary>
        public Boolean FailSave { get; set; }

        /// <inheritdoc/>
        public ToolResultPointer? Save(String conversationId, String toolCallId, String toolName, String content)
        {
            SaveCount++;
            ConversationId = conversationId;
            ToolCallId = toolCallId;
            Content = content;
            return FailSave
                ? null
                : new ToolResultPointer { ToolCallId = toolCallId, ToolName = toolName, Size = content.Length, Hash = "abc", Location = "x" };
        }

        /// <inheritdoc/>
        public ToolResultReadResult? Read(String conversationId, String toolCallId, Int32 offset, Int32 limit) => null;
    }

    /// <summary>前 toolRounds 轮返回工具调用、之后返回最终回复的假客户端；记录每轮最后一条工具消息</summary>
    private sealed class RecordingClient(Int32 toolRounds) : IChatClient
    {
        private Int32 _callCount;

        /// <summary>每轮收到的最后一条 role=tool 消息内容</summary>
        public List<String?> ToolMsgContents { get; } = [];

        /// <inheritdoc/>
        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken ct = default)
        {
            _callCount++;
            ToolMsgContents.Add(request.Messages.LastOrDefault(m => m?.Role == "tool")?.Content as String);

            if (_callCount <= toolRounds)
            {
                return Task.FromResult<IChatResponse>(new ChatResponse
                {
                    Messages =
                    [
                        new ChatChoice
                        {
                            Message = new ChatMessage
                            {
                                Role = "assistant",
                                Content = null,
                                ToolCalls =
                                [
                                    new ToolCall
                                    {
                                        Id = $"call_{_callCount}",
                                        Type = "function",
                                        Function = new FunctionCall { Name = "big_result", Arguments = "{}" }
                                    }
                                ]
                            }
                        }
                    ]
                });
            }

            return Task.FromResult<IChatResponse>(new ChatResponse
            {
                Messages = [new ChatChoice { Message = new ChatMessage { Role = "assistant", Content = "done" } }]
            });
        }

        /// <inheritdoc/>
        public IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, CancellationToken ct = default)
            => throw new NotImplementedException();

        /// <inheritdoc/>
        public void Dispose() { }
    }

    /// <summary>构造带会话编号的请求</summary>
    private static ChatRequest CreateRequest() => new()
    {
        Model = "test-model",
        ConversationId = "conv-1",
        Messages = [new ChatMessage { Role = "user", Content = "go" }],
    };

    /// <summary>超长结果应保存完整内容，回喂给模型的只是预览与指针</summary>
    [Fact]
    [DisplayName("超长工具结果外部化后回喂指针")]
    public async Task BigResult_IsExternalized_AndPointerSentToLlm()
    {
        var storage = new FakeResultStorage();
        var inner = new RecordingClient(1);
        using var client = new ToolChatClient(inner, new BigResultToolProvider(3000))
        {
            ToolSetting = new ToolSetting { ToolMaxIterations = 3, ToolResultMaxChars = 100 },
            ResultStorage = storage,
        };

        await client.GetResponseAsync(CreateRequest(), default);

        Assert.Equal(1, storage.SaveCount);
        Assert.Equal("conv-1", storage.ConversationId);
        Assert.Equal("call_1", storage.ToolCallId);
        Assert.Equal(3000, storage.Content!.Length);

        var toolMsg = inner.ToolMsgContents[1];
        Assert.Contains("read_tool_result", toolMsg);
        Assert.Contains("toolCallId=call_1", toolMsg);
        Assert.True(toolMsg!.Length < 500, $"回喂内容应只含预览与指针，实际 {toolMsg.Length} 字符");
    }

    /// <summary>结果未超过上限时不应写盘</summary>
    [Fact]
    [DisplayName("结果未超限时不外部化")]
    public async Task SmallResult_IsNotExternalized()
    {
        var storage = new FakeResultStorage();
        var inner = new RecordingClient(1);
        using var client = new ToolChatClient(inner, new BigResultToolProvider(50))
        {
            ToolSetting = new ToolSetting { ToolMaxIterations = 3, ToolResultMaxChars = 100 },
            ResultStorage = storage,
        };

        await client.GetResponseAsync(CreateRequest(), default);

        Assert.Equal(0, storage.SaveCount);
    }

    /// <summary>外部化失败时应保持原有头尾截断，不阻断工具循环</summary>
    [Fact]
    [DisplayName("外部化失败时回退头尾截断")]
    public async Task SaveFailure_FallsBackToTruncation()
    {
        var storage = new FakeResultStorage { FailSave = true };
        var inner = new RecordingClient(1);
        using var client = new ToolChatClient(inner, new BigResultToolProvider(3000))
        {
            ToolSetting = new ToolSetting { ToolMaxIterations = 3, ToolResultMaxChars = 100 },
            ResultStorage = storage,
        };

        await client.GetResponseAsync(CreateRequest(), default);

        Assert.Equal(1, storage.SaveCount);
        var toolMsg = inner.ToolMsgContents[1]!;
        Assert.DoesNotContain("read_tool_result", toolMsg);
        Assert.True(toolMsg.Length < 500, $"保存失败时应回退为截断预览，实际 {toolMsg.Length} 字符");
    }
}
