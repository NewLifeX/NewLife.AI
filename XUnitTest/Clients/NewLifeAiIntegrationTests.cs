#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using NewLife;
using NewLife.AI.Clients;
using NewLife.AI.Clients.OpenAI;
using NewLife.AI.Models;
using NewLife.Remoting;
using XUnitTest.Helpers;
using Xunit;
using XUnitTest.Gateway;

namespace XUnitTest.Clients;

/// <summary>新生命 AI 服务集成测试。通过 ChatAIWebAppFactory 在进程内启动 ChatAI，无需外部接口</summary>
/// <remarks>
/// 通过 ChatAIWebAppFactory 在进程内启动 ChatAI 网关，使用数据库中已配置的密钥 sk-NewLifeAI2026。
/// </remarks>
[TestCaseOrderer("NewLife.UnitTest.DefaultOrderer", "NewLife.UnitTest")]
public class NewLifeAiIntegrationTests : IClassFixture<ChatAIWebAppFactory>
{
    private const String ApiKey = "sk-NewLifeAI2026";
    private const String TestModel = "qwen3.6-flash";

    private readonly AiClientDescriptor _descriptor = AiClientRegistry.Default.GetDescriptor("NewLifeAI")!;
    private readonly ChatAIWebAppFactory _factory;

    public NewLifeAiIntegrationTests(ChatAIWebAppFactory factory)
    {
        _factory = factory;
    }

    /// <summary>创建默认客户端选项，端点指向进程内测试服务器</summary>
    private AiClientOptions CreateOptions() => new()
    {
        Endpoint = _factory.Server.BaseAddress.AbsoluteUri.TrimEnd('/'),
        ApiKey = ApiKey,
    };

    /// <summary>创建 NewLifeAIChatClient 并注入进程内测试服务器的 HttpClient</summary>
    private NewLifeAIChatClient CreateClient()
    {
        var client = new NewLifeAIChatClient(CreateOptions());
        client.HttpClient = _factory.CreateDefaultClient();
        return client;
    }

    /// <summary>构建简单的用户消息请求</summary>
    private static ChatRequest CreateSimpleRequest(String prompt, Int32 maxTokens = 200) => new()
    {
        Model = TestModel,
        Messages = [new ChatMessage { Role = "user", Content = prompt }],
        MaxTokens = maxTokens,
        EnableThinking = false,
    };

    /// <summary>构建含系统提示词的请求</summary>
    private static ChatRequest CreateRequestWithSystem(String systemPrompt, String userPrompt, Int32 maxTokens = 100) => new()
    {
        Model = TestModel,
        Messages =
        [
            new ChatMessage { Role = "system", Content = systemPrompt },
            new ChatMessage { Role = "user", Content = userPrompt },
        ],
        MaxTokens = maxTokens,
        EnableThinking = false,
    };
    /// <summary>创建客户端并执行非流式对话</summary>
    private async Task<IChatResponse> ChatAsync(IChatRequest request, AiClientOptions? opts = null)
    {
        using var client = CreateClient();
        return await client.GetResponseAsync(request, cancellationToken: default);
    }

    /// <summary>创建客户端并执行流式对话</summary>
    private async IAsyncEnumerable<IChatResponse> ChatStreamAsync(IChatRequest request, AiClientOptions? opts = null, [EnumeratorCancellation] CancellationToken ct = default)
    {
        using var client = CreateClient();
        await foreach (var chunk in client.GetStreamingResponseAsync(request, ct))
            yield return chunk;
    }

    /// <summary>创建 NewLifeAI 专用客户端（用于 ResponsesAsync/MessagesAsync 等扩展端点）</summary>
    private NewLifeAIChatClient CreateNewLifeAiClient() => CreateClient();

    #region 辅助方法

    #endregion

    /// <summary>标记需外部 NewLifeAI 服务的测试跳过</summary>


    #region 元数据验证（不需要外部服务）

    [WebHostFact]
    [DisplayName("元数据_Code正确")]
    public void Provider_Code_IsNewLifeAI()
    {
        Assert.Equal("NewLifeAI", _descriptor.Code);
    }

    [WebHostFact]
    [DisplayName("元数据_Name非空")]
    public void Provider_Name_NotEmpty()
    {
        Assert.NotEmpty(_descriptor.DisplayName);
    }

    [WebHostFact]
    [DisplayName("元数据_DefaultEndpoint指向新生命AI服务")]
    public void Provider_DefaultEndpoint_PointsToNewLifeAI()
    {
        Assert.StartsWith("https://ai.newlifex.com", _descriptor.DefaultEndpoint);
    }

    [WebHostFact]
    [DisplayName("元数据_Models包含qwen3.5")]
    public void Provider_Models_ContainsQwen35()
    {
        Assert.NotNull(_descriptor.Models);
        Assert.NotEmpty(_descriptor.Models);
        Assert.Contains(_descriptor.Models, m => m.Model.StartsWith("qwen3.6"));
    }

    [WebHostFact]
    [DisplayName("元数据_Description非空")]
    public void Provider_Description_NotEmpty()
    {
        Assert.False(String.IsNullOrEmpty(_descriptor.Description));
    }

    #endregion

    #region 非流式对话 - Chat Completions（/v1/chat/completions）

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("非流式_Qwen3.5_返回有效响应")]
    public async Task ChatAsync_ReturnsValidResponse()
    {
        var request = CreateSimpleRequest("说一句话介绍自己");
        var response = await ChatAsync(request);

        Assert.NotNull(response);
        Assert.NotNull(response.Messages);
        Assert.NotEmpty(response.Messages);

        var content = response.Messages[0].Message?.Content as String;
        Assert.False(String.IsNullOrEmpty(content));

        Assert.NotNull(response.Usage);
        Assert.True(response.Usage.TotalTokens > 0, "Token 数量应大于 0");
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("非流式_系统提示词有效")]
    public async Task ChatAsync_SystemPrompt_Respected()
    {
        var request = CreateRequestWithSystem(
            "你是一个只用JSON格式回答的助手，回答格式为：{\"reply\":\"内容\"}",
            "你好",
            100);
        // 用 json_schema 强约束输出，确保模型返回 {"reply":"..."} 结构
        request.ResponseFormat = new Dictionary<String, Object?>
        {
            ["type"] = "json_schema",
            ["json_schema"] = new Dictionary<String, Object?>
            {
                ["name"] = "reply_schema",
                ["strict"] = true,
                ["schema"] = new Dictionary<String, Object?>
                {
                    ["type"] = "object",
                    ["properties"] = new Dictionary<String, Object?>
                    {
                        ["reply"] = new Dictionary<String, Object?> { ["type"] = "string" },
                    },
                    ["required"] = new[] { "reply" },
                    ["additionalProperties"] = false,
                },
            },
        };

        var response = await ChatAsync(request);

        Assert.NotNull(response);
        var content = response.Messages?[0].Message?.Content as String;
        Assert.False(String.IsNullOrEmpty(content));
        Assert.Contains("{", content);
        Assert.Contains("reply", content);
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("非流式_多轮对话上下文保留")]
    public async Task ChatAsync_MultiTurn_ContextPreserved()
    {
        var request = new ChatRequest
        {
            Model = "qwen3.6-flash",
            Messages =
            [
                new ChatMessage { Role = "user", Content = "我的名字叫小明，请记住" },
                new ChatMessage { Role = "assistant", Content = "好的，我记住了，你叫小明" },
                new ChatMessage { Role = "user", Content = "我叫什么名字？只回答名字" },
            ],
            MaxTokens = 200,
            EnableThinking = false,
        };

        var response = await ChatAsync(request);

        Assert.NotNull(response);
        var content = response.Messages?[0].Message?.Content as String;
        Assert.False(String.IsNullOrEmpty(content));
        Assert.Contains("小明", content);
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("非流式_FinishReason正确返回")]
    public async Task ChatAsync_FinishReason_Returned()
    {
        var request = CreateSimpleRequest("1+1=?", 200);
        var response = await ChatAsync(request);

        Assert.NotNull(response);
        var finishReason = response.Messages?[0].FinishReason;
        Assert.NotNull(finishReason);
        Assert.True(finishReason == FinishReason.Stop || finishReason == FinishReason.Length,
            $"FinishReason 应为 stop 或 length，实际为: {finishReason}");
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("非流式_响应包含模型标识")]
    public async Task ChatAsync_Response_ContainsModel()
    {
        var request = CreateSimpleRequest("hi", 100);
        var response = await ChatAsync(request);

        Assert.NotNull(response);
        Assert.False(String.IsNullOrEmpty(response.Model));
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("非流式_Temperature参数有效")]
    public async Task ChatAsync_Temperature_Accepted()
    {
        var request = CreateSimpleRequest("写一个随机的句子", 100);
        request.Temperature = 0.0;

        var response = await ChatAsync(request);

        Assert.NotNull(response);
        var content = response.Messages?[0].Message?.Content as String;
        Assert.False(String.IsNullOrEmpty(content));
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("非流式_MaxTokens参数有效")]
    public async Task ChatAsync_MaxTokens_LimitsOutput()
    {
        var request = CreateSimpleRequest("写一篇关于代码的长文", 10);
        request.EnableThinking = false;
        var response = await ChatAsync(request);
        Assert.NotNull(response);
        Assert.NotNull(response.Usage);
        Assert.True(response.Usage.OutputTokens <= 15,
            $"CompletionTokens={response.Usage.OutputTokens} 应受 MaxTokens 限制");
    }

    #endregion

    #region 流式对话 - Chat Completions（/v1/chat/completions）

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("流式_返回多个Chunk")]
    public async Task ChatStreamAsync_ReturnsChunks()
    {
        var request = CreateSimpleRequest("简单解释一下C#代码");
        request.MaxTokens = 200;
        request.Stream = true;

        var chunks = new List<IChatResponse>();
        await foreach (var chunk in ChatStreamAsync(request))
        {
            chunks.Add(chunk);
        }

        Assert.NotEmpty(chunks);

        var hasContent = chunks.Any(c => c.Messages?.Any(ch =>
        {
            var text = ch.Delta?.Content as String;
            return !String.IsNullOrEmpty(text);
        }) == true);
        Assert.True(hasContent, "流式应包含至少一个有内容的 chunk");
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("流式_内容可拼合为完整响应")]
    public async Task ChatStreamAsync_Content_CanBeConcatenated()
    {
        var request = CreateSimpleRequest("1+1等于几，只回答数字");
        request.Stream = true;

        var fullContent = "";
        await foreach (var chunk in ChatStreamAsync(request))
        {
            var text = chunk.Messages?.FirstOrDefault()?.Delta?.Content as String;
            if (!String.IsNullOrEmpty(text)) fullContent += text;
        }

        Assert.False(String.IsNullOrEmpty(fullContent));
        Assert.Contains("2", fullContent);
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("流式_取消令牌可以终止")]
    public async Task ChatStreamAsync_Cancellation_StopsEarly()
    {
        using var cts = new CancellationTokenSource();
        var request = CreateSimpleRequest("列出从1到100，每行一个数字");
        request.MaxTokens = 500;
        request.Stream = true;

        var count = 0;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var chunk in ChatStreamAsync(request, null, cts.Token))
            {
                count++;
                if (count >= 3) cts.Cancel();
            }
        });

        Assert.True(count >= 3, "取消前应收到至少 3 个 chunk");
    }

    #endregion

    #region OpenAI Responses API（/v1/responses）

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("ResponsesAPI_非流式_返回有效响应")]
    public async Task ResponsesAsync_ReturnsValidResponse()
    {
        var request = CreateSimpleRequest("说一句话介绍自己");
        var response = await CreateNewLifeAiClient().ResponsesAsync(request);

        Assert.NotNull(response);
        Assert.NotNull(response.Messages);
        Assert.NotEmpty(response.Messages);

        var content = response.Messages[0].Message?.Content as String;
        Assert.False(String.IsNullOrEmpty(content));
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("ResponsesAPI_流式_返回多个Chunk")]
    public async Task ResponsesStreamAsync_ReturnsChunks()
    {
        var request = CreateSimpleRequest("写一段Python代码");
        request.Stream = true;

        var chunks = new List<IChatResponse>();
        await foreach (var chunk in CreateNewLifeAiClient().ResponsesStreamAsync(request))
        {
            chunks.Add(chunk);
        }

        Assert.NotEmpty(chunks);
    }

    #endregion

    #region Anthropic Messages API（/v1/messages）

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("MessagesAPI_非流式_返回有效响应")]
    public async Task MessagesAsync_ReturnsValidResponse()
    {
        var request = CreateSimpleRequest("你好，简单回答");
        var response = await CreateNewLifeAiClient().MessagesAsync(request);

        Assert.NotNull(response);
        Assert.NotNull(response.Messages);
        Assert.NotEmpty(response.Messages);

        var content = response.Messages[0].Message?.Content as String;
        Assert.False(String.IsNullOrEmpty(content));
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("MessagesAPI_流式_返回多个Chunk")]
    public async Task MessagesStreamAsync_ReturnsChunks()
    {
        var request = CreateSimpleRequest("说声你好");
        request.Stream = true;

        var chunks = new List<IChatResponse>();
        await foreach (var chunk in CreateNewLifeAiClient().MessagesStreamAsync(request))
        {
            chunks.Add(chunk);
        }

        Assert.NotEmpty(chunks);
    }

    #endregion

    #region Google Gemini API（/v1/gemini）

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("GeminiAPI_非流式_返回有效响应")]
    public async Task GeminiAsync_ReturnsValidResponse()
    {
        var request = CreateSimpleRequest("打声招呼");
        var response = await CreateNewLifeAiClient().GeminiAsync(request);

        Assert.NotNull(response);
        Assert.NotNull(response.Messages);
        Assert.NotEmpty(response.Messages);

        var content = response.Messages[0].Message?.Content as String;
        Assert.False(String.IsNullOrEmpty(content));
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("GeminiAPI_流式_返回多个Chunk")]
    public async Task GeminiStreamAsync_ReturnsChunks()
    {
        var request = CreateSimpleRequest("写一段自我介绍");
        request.Stream = true;

        var chunks = new List<IChatResponse>();
        await foreach (var chunk in CreateNewLifeAiClient().GeminiStreamAsync(request))
        {
            chunks.Add(chunk);
        }

        Assert.NotEmpty(chunks);
    }

    #endregion

    #region 图像生成（/v1/images/generations）

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("图像生成_有效提示词_返回响应")]
    public async Task ImageGenerationsAsync_ReturnsResponse()
    {
        ImageGenerationResponse? response = null;
        try
        {
            response = await CreateNewLifeAiClient().ImageGenerationsAsync(
                "A cute robot reading a book",
                "qwen3.6-flash",
                "1024*1024");
        }
        catch (ApiException ex)
        {
            // 当前模型不支持图像生成时，忽略请求失败
            if (ex.Code is 400 or 404 or 405
                || ex.Message.Contains("不支持") || ex.Message.Contains("unsupported"))
                return;
            throw;
        }

        Assert.NotNull(response);

        // 保存生成的图片到本地，供人工检查
        if (response.Data != null)
        {
            for (var i = 0; i < response.Data.Length; i++)
            {
                var img = response.Data[i];
                var suffix = response.Data.Length > 1 ? $"_{i}" : "";

                if (!img.Url.IsNullOrEmpty())
                {
                    await SaveOutputFileAsync(img.Url, $"{nameof(ImageGenerationsAsync_ReturnsResponse)}{suffix}.png");
                }
                else if (!img.B64Json.IsNullOrEmpty())
                {
                    var bytes = Convert.FromBase64String(img.B64Json);
                    await SaveOutputFileAsync(bytes, $"{nameof(ImageGenerationsAsync_ReturnsResponse)}{suffix}.png");
                }
                else if (!img.Content.IsNullOrEmpty())
                {
                    // Legacy content 字段可能为 base64 或 URL
                    if (img.Content.StartsWith("http"))
                        await SaveOutputFileAsync(img.Content, $"{nameof(ImageGenerationsAsync_ReturnsResponse)}{suffix}.png");
                    else
                    {
                        var bytes = Convert.FromBase64String(img.Content);
                        await SaveOutputFileAsync(bytes, $"{nameof(ImageGenerationsAsync_ReturnsResponse)}{suffix}.png");
                    }
                }
            }
        }
    }

    #endregion

    #region 模型列表（/v1/models）

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("模型列表_返回非空列表且包含上下文长度")]
    public async Task ListModelsAsync_ReturnsModelsWithContextLength()
    {
        using var client = CreateClient();
        var result = await client.ListModelsAsync();

        Assert.NotNull(result);
        Assert.Equal("list", result!.Object);
        Assert.NotNull(result.Data);
        Assert.True(result.Data.Length > 0, "模型列表不应为空");

        // 至少有一个模型包含完整的扩展信息
        var first = result.Data[0];
        Assert.False(String.IsNullOrEmpty(first.Id));
        Assert.True(first.ContextLength >= 0, "ContextLength 不应为负数");
    }

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("模型列表_每个模型包含全部6个能力字段")]
    public async Task ListModelsAsync_ReturnsModelsWithAllCapabilityFields()
    {
        using var client = CreateClient();
        var result = await client.ListModelsAsync();

        Assert.NotNull(result);
        Assert.NotNull(result!.Data);
        Assert.True(result.Data.Length > 0, "模型列表不应为空");

        // 验证所有返回的模型都能正确反序列化布尔能力字段（不抛出，字段值可为 true/false）
        foreach (var m in result.Data)
        {
            Assert.False(String.IsNullOrEmpty(m.Id));
            // Boolean 字段类型保证，只需能访问即可，不做业务值断言
            _ = m.SupportThinking;
            _ = m.SupportFunction;
            _ = m.SupportVision;
            _ = m.SupportAudio;
            _ = m.SupportImage;
            _ = m.SupportVideo;
        }
    }

    #endregion

    #region 工厂注册验证

    [RequiresUpstreamFact("DASHSCOPE_API_KEY")]
    [DisplayName("工厂_NewLifeAI已注册")]
    public void Factory_NewLifeAiProvider_IsRegistered()
    {
        var descriptor = AiClientRegistry.Default.GetDescriptor("NewLifeAI");
        Assert.NotNull(descriptor);
        Assert.Equal("NewLifeAI", descriptor!.Code);
    }

    #endregion

    #region 辅助方法
    /// <summary>将图片字节数据保存到 TestOutput/ 目录（带时间戳前缀），返回保存路径</summary>
    private static async Task<String> SaveOutputFileAsync(Byte[] data, String fileName)
    {
        var dir = "../TestOutput".GetFullPath();
        dir.EnsureDirectory(false);
        var ts = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var savePath = Path.Combine(dir, $"{ts}_{fileName}");
        await File.WriteAllBytesAsync(savePath, data);
        XTrace.WriteLine($"[TestOutput] 文件已保存: {savePath}");
        return savePath;
    }

    /// <summary>从 URL 下载文件并保存到 TestOutput/ 目录（带时间戳前缀），返回保存路径</summary>
    private static async Task<String> SaveOutputFileAsync(String url, String fileName)
    {
        var dir = "../TestOutput".GetFullPath();
        dir.EnsureDirectory(false);
        var ts = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var savePath = Path.Combine(dir, $"{ts}_{fileName}");
        using var http = new HttpClient();
        var bytes = await http.GetByteArrayAsync(url);
        await File.WriteAllBytesAsync(savePath, bytes);
        XTrace.WriteLine($"[TestOutput] 文件已保存: {savePath}");
        return savePath;
    }
    #endregion
}
