using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Clients;
using NewLife.AI.Clients.DashScope;
using NewLife.AI.Clients.OpenAI;
using NewLife.AI.Models;
using Xunit;

namespace XUnitTest.Providers;

/// <summary>AI 客户端注册表单元测试</summary>
public class AiProviderTests
{
    #region 注册表基础功能

    [Fact]
    public void Default_RegistersExpectedCount()
    {
        // 47 个扫描注册的内置服务商 + 1 个手工注册的 LiteLLM（工厂按协议分支，无法用单类型特性表达）
        // 不含 OllamaCloud，OllamaCloud 是 InitData 动态生成的
        Assert.Equal(48, AiClientRegistry.Default.Descriptors.Count);
    }

    [Fact]
    public void Descriptors_ContainsExpectedCodes()
    {
        var descriptors = AiClientRegistry.Default.Descriptors;

        Assert.True(descriptors.ContainsKey("OpenAI"));
        Assert.True(descriptors.ContainsKey("Anthropic"));
        Assert.True(descriptors.ContainsKey("Gemini"));
        Assert.True(descriptors.ContainsKey("DeepSeek"));
        Assert.True(descriptors.ContainsKey("Ollama"));
    }

    [Fact]
    public void GetDescriptor_ByCode_IsCaseInsensitive()
    {
        var registry = AiClientRegistry.Default;

        Assert.Equal("OpenAI", registry.GetDescriptor("OpenAI")?.Code);
        Assert.Equal("OpenAI", registry.GetDescriptor("openai")?.Code);
        Assert.Equal("OpenAI", registry.GetDescriptor("OPENAI")?.Code);
    }

    [Fact]
    public void GetDescriptor_ByCode_ReturnsCorrectCode()
    {
        var registry = AiClientRegistry.Default;
        Assert.Equal("DeepSeek", registry.GetDescriptor("DeepSeek")?.Code);
    }

    [Fact]
    public void GetDescriptor_ReturnsNull_WhenCodeNotFound()
    {
        Assert.Null(AiClientRegistry.Default.GetDescriptor("Unknown.Provider.Type"));
    }

    [Fact]
    public void GetDescriptor_ReturnsNull_WhenCodeNullOrEmpty()
    {
        var registry = AiClientRegistry.Default;
        Assert.Null(registry.GetDescriptor((String)null!));
        Assert.Null(registry.GetDescriptor(""));
        Assert.Null(registry.GetDescriptor("   "));
    }

    [Fact]
    public void GetDescriptor_ReturnsNull_WhenEmptyRegistry()
    {
        Assert.Null(new AiClientRegistry().GetDescriptor("OpenAI"));
    }

    [Fact]
    [DisplayName("GetDescriptor 按显示名称回退查找")]
    public void GetDescriptor_ByDisplayName_ReturnDescriptor()
    {
        var registry = new AiClientRegistry();
        registry.Register(new AiClientDescriptor
        {
            Code = "TestCode",
            DisplayName = "中文显示名称",
            DefaultEndpoint = "https://test.api.com",
            Protocol = "OpenAI",
            Factory = opts => new OpenAIChatClient(opts),
        });

        var descriptor = registry.GetDescriptor("中文显示名称");
        Assert.NotNull(descriptor);
        Assert.Equal("TestCode", descriptor!.Code);
    }

    [Fact]
    [DisplayName("GetDescriptor 显示名称查找大小写不敏感")]
    public void GetDescriptor_ByDisplayName_IsCaseInsensitive()
    {
        var registry = new AiClientRegistry();
        registry.Register(new AiClientDescriptor
        {
            Code = "TestCode2",
            DisplayName = "TestDisplay",
            DefaultEndpoint = "https://test2.api.com",
            Protocol = "OpenAI",
            Factory = opts => new OpenAIChatClient(opts),
        });

        Assert.Equal("TestCode2", registry.GetDescriptor("testdisplay")?.Code);
    }

    #endregion

    #region 描述符注册

    [Fact]
    public void Register_Descriptor_CanFindByCode()
    {
        var registry = new AiClientRegistry();
        registry.Register(new AiClientDescriptor
        {
            Code = "TestProvider",
            DisplayName = "测试服务商",
            DefaultEndpoint = "https://test.api.com",
            Protocol = "OpenAI",
            Factory = opts => new OpenAIChatClient(opts),
        });

        Assert.True(registry.Descriptors.ContainsKey("TestProvider"));
        Assert.Equal("TestProvider", registry.GetDescriptor("TestProvider")?.Code);
    }

    [Fact]
    public void Register_ThrowsForNull()
    {
        Assert.Throws<ArgumentNullException>(() => new AiClientRegistry().Register((AiClientDescriptor)null!));
    }

    [Fact]
    [DisplayName("Register 返回当前实例支持链式调用")]
    public void Register_ReturnsThis_ForChaining()
    {
        var registry = new AiClientRegistry();
        var result = registry.Register(new AiClientDescriptor
        {
            Code = "Chain",
            DisplayName = "链式",
            DefaultEndpoint = "https://chain.api.com",
            Protocol = "OpenAI",
            Factory = opts => new OpenAIChatClient(opts),
        });

        Assert.Same(registry, result);
    }

    [Fact]
    public void Register_Overwrites_ExistingRegistration()
    {
        var registry = new AiClientRegistry();
        registry.Register(new AiClientDescriptor { Code = "Test", DisplayName = "v1", DefaultEndpoint = "https://a.com", Protocol = "OpenAI", Factory = opts => new OpenAIChatClient(opts) });
        registry.Register(new AiClientDescriptor { Code = "Test", DisplayName = "v2", DefaultEndpoint = "https://b.com", Protocol = "OpenAI", Factory = opts => new OpenAIChatClient(opts) });

        Assert.Equal("v2", registry.Descriptors["Test"].DisplayName);
    }

    [Fact]
    [DisplayName("Register 重注册改名_不误删其他服务商共用的显示名")]
    public void Register_OverwriteDisplayName_DoesNotRemoveOtherProviderAlias()
    {
        var registry = new AiClientRegistry();
        registry.Register(new AiClientDescriptor { Code = "A", DisplayName = "共用名", DefaultEndpoint = "https://a.com", Protocol = "OpenAI", Factory = opts => new OpenAIChatClient(opts) });
        registry.Register(new AiClientDescriptor { Code = "B", DisplayName = "共用名", DefaultEndpoint = "https://b.com", Protocol = "OpenAI", Factory = opts => new OpenAIChatClient(opts) });
        registry.Register(new AiClientDescriptor { Code = "A", DisplayName = "A新名", DefaultEndpoint = "https://a.com", Protocol = "OpenAI", Factory = opts => new OpenAIChatClient(opts) });

        Assert.Equal("B", registry.GetDescriptor("共用名")?.Code);
        Assert.Equal("A", registry.GetDescriptor("A新名")?.Code);
        Assert.Equal("A新名", registry.GetDescriptor("A")?.DisplayName);
    }

    [Fact]
    [DisplayName("Register(委托工厂)—AOT 首选入口，元数据取自特性且实例由工厂创建")]
    public void Register_Factory_RegistersInheritedAttributes()
    {
        var registry = new AiClientRegistry();

        var result = registry.Register<OpenAIChatClient>(opts => new OpenAIChatClient(opts));

        Assert.Same(registry, result);
        var descriptor = registry.GetDescriptor("OpenAI");
        Assert.NotNull(descriptor);
        Assert.Equal("OpenAI", descriptor!.Code);
        Assert.True(descriptor.Models.Length > 0);

        using var client = descriptor.Factory(new AiClientOptions { ApiKey = "sk-test" });
        Assert.IsType<OpenAIChatClient>(client);
    }

    [Fact]
    [DisplayName("Register(委托工厂)—工厂为 null 抛出 ArgumentNullException")]
    public void Register_Factory_Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new AiClientRegistry().Register<OpenAIChatClient>(null!));
    }

    [Fact]
    [DisplayName("Register(实例)—客户端上无 AiClient 特性时抛出 ArgumentException")]
    public void Register_Instance_WithoutAttribute_Throws()
    {
        Assert.Throws<ArgumentException>(() => new AiClientRegistry().Register(new NoAttributeChatClient()));
    }

    [Fact]
    [DisplayName("Register(实例)—工厂始终返回同一实例")]
    public void Register_Instance_FactoryReturnsSameInstance()
    {
        var registry = new AiClientRegistry();
        var client = new OpenAIChatClient(new AiClientOptions { ApiKey = "sk-test" });

        registry.Register(client);

        var descriptor = registry.GetDescriptor("OpenAI");
        Assert.NotNull(descriptor);
        using var created = descriptor!.Factory(new AiClientOptions());
        Assert.Same(client, created);
    }

    /// <summary>无 AiClient 特性的最小客户端，用于验证实例注册的前置校验</summary>
    private sealed class NoAttributeChatClient : IChatClient
    {
        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult<IChatResponse>(new ChatResponse());

        public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            yield break;
        }

        public void Dispose() { }
    }

    #endregion

    #region GetDescriptor 代码查找

    [Fact]
    public void GetDescriptor_SameInstance_MultipleCallsSameCode()
    {
        var registry = AiClientRegistry.Default;
        var d1 = registry.GetDescriptor("OpenAI");
        var d2 = registry.GetDescriptor("OpenAI");

        Assert.NotNull(d1);
        Assert.Same(d1, d2);
    }

    [Fact]
    public void GetDescriptor_ReturnsNull_UnknownCode()
    {
        Assert.Null(new AiClientRegistry().GetDescriptor("Unknown"));
    }

    #endregion

    #region 服务商属性验证

    [Theory]
    [InlineData("OpenAI", "https://api.openai.com", "OpenAI")]
    [InlineData("AzureAI", "https://{resource}.openai.azure.com", "OpenAI")]
    [InlineData("DashScope", "https://dashscope.aliyuncs.com/api/v1", "DashScope")]
    [InlineData("DeepSeek", "https://api.deepseek.com", "OpenAI")]
    [InlineData("VolcEngine", "https://ark.cn-beijing.volces.com/api/v3", "OpenAI")]
    [InlineData("Zhipu", "https://open.bigmodel.cn/api/paas/v4", "OpenAI")]
    [InlineData("Moonshot", "https://api.moonshot.cn", "OpenAI")]
    [InlineData("Hunyuan", "https://api.hunyuan.cloud.tencent.com", "OpenAI")]
    [InlineData("Qianfan", "https://qianfan.baidubce.com/v2", "OpenAI")]
    [InlineData("Spark", "https://spark-api-open.xf-yun.com", "OpenAI")]
    [InlineData("Yi", "https://api.lingyiwanwu.com", "OpenAI")]
    [InlineData("MiniMax", "https://api.minimax.chat", "OpenAI")]
    [InlineData("SiliconFlow", "https://api.siliconflow.cn", "OpenAI")]
    [InlineData("XAI", "https://api.x.ai", "OpenAI")]
    [InlineData("GitHubModels", "https://models.github.ai/inference", "OpenAI")]
    [InlineData("OpenRouter", "https://openrouter.ai/api", "OpenAI")]
    [InlineData("Ollama", "http://localhost:11434", "Ollama")]
    [InlineData("MiMo", "https://api.xiaomimimo.com", "OpenAI")]
    [InlineData("TogetherAI", "https://api.together.xyz", "OpenAI")]
    [InlineData("Groq", "https://api.groq.com/openai", "OpenAI")]
    [InlineData("Mistral", "https://api.mistral.ai", "OpenAI")]
    [InlineData("Cohere", "https://api.cohere.com/compatibility", "OpenAI")]
    [InlineData("Perplexity", "https://api.perplexity.ai", "OpenAI")]
    [InlineData("Infini", "https://cloud.infini-ai.com/maas", "OpenAI")]
    [InlineData("Cerebras", "https://api.cerebras.ai", "OpenAI")]
    [InlineData("Fireworks", "https://api.fireworks.ai/inference", "OpenAI")]
    [InlineData("SambaNova", "https://api.sambanova.ai", "OpenAI")]
    [InlineData("XiaomaPower", "https://openapi.xmpower.cn", "OpenAI")]
    [InlineData("LMStudio", "http://localhost:1234", "OpenAI")]
    [InlineData("vLLM", "http://localhost:8000", "OpenAI")]
    [InlineData("OneAPI", "http://localhost:3000", "OpenAI")]
    public void Descriptor_HasCorrectEndpointAndProtocol(String code, String expectedEndpoint, String expectedProtocol)
    {
        var descriptor = AiClientRegistry.Default.GetDescriptor(code);

        Assert.NotNull(descriptor);
        Assert.Equal(code, descriptor!.Code);
        Assert.Equal(expectedEndpoint, descriptor.DefaultEndpoint);
        Assert.Equal(expectedProtocol, descriptor.Protocol);
    }

    [Fact]
    public void AnthropicDescriptor_HasCorrectProperties()
    {
        var descriptor = AiClientRegistry.Default.GetDescriptor("Anthropic");

        Assert.NotNull(descriptor);
        Assert.Equal("Anthropic", descriptor!.Code);
        Assert.Equal("https://api.anthropic.com", descriptor.DefaultEndpoint);
        Assert.Equal("AnthropicMessages", descriptor.Protocol);
    }

    [Fact]
    public void GeminiDescriptor_HasCorrectProperties()
    {
        var descriptor = AiClientRegistry.Default.GetDescriptor("Gemini");

        Assert.NotNull(descriptor);
        Assert.Equal("Gemini", descriptor!.Code);
        Assert.Equal("https://generativelanguage.googleapis.com", descriptor.DefaultEndpoint);
        Assert.Equal("Gemini", descriptor.Protocol);
    }

    #endregion

    #region 所有服务商通用校验

    [Fact]
    public void AllDescriptors_HaveNonEmptyDisplayName()
    {
        Assert.All(AiClientRegistry.Default.Descriptors.Values,
            d => Assert.NotEmpty(d.DisplayName));
    }

    [Fact]
    public void AllDescriptors_HaveNonEmptyEndpoint()
    {
        Assert.All(AiClientRegistry.Default.Descriptors.Values,
            d => Assert.NotEmpty(d.DefaultEndpoint));
    }

    [Fact]
    public void AllDescriptors_HaveValidProtocol()
    {
        var validProtocols = new HashSet<String> { "OpenAI", "AnthropicMessages", "Gemini", "DashScope", "Ollama", "Bedrock" };
        Assert.All(AiClientRegistry.Default.Descriptors.Values,
            d => Assert.Contains(d.Protocol, validProtocols));
    }

    [Fact]
    public void AllDescriptors_CodesAreUnique()
    {
        var codes = AiClientRegistry.Default.Descriptors.Values.Select(d => d.Code).ToList();
        Assert.Equal(codes.Count, codes.Select(c => c.ToLowerInvariant()).Distinct().Count());
    }

    [Fact]
    public void AllDescriptors_EndpointsAreValidAbsoluteUris()
    {
        foreach (var d in AiClientRegistry.Default.Descriptors.Values)
        {
            // 跳过含模板占位符的 URL（如 AzureAI 的 https://{resource}.openai.azure.com）
            if (d.DefaultEndpoint.Contains('{')) continue;

            Assert.True(
                Uri.TryCreate(d.DefaultEndpoint, UriKind.Absolute, out var uri),
                $"服务商 {d.Code} 的 DefaultEndpoint 不是有效 URI: {d.DefaultEndpoint}");
            Assert.True(
                uri!.Scheme == "http" || uri.Scheme == "https",
                $"服务商 {d.Code} 的协议不是 http/https: {d.DefaultEndpoint}");
        }
    }

    [Fact]
    public void CloudDescriptors_UseHttps()
    {
        var localCodes = new HashSet<String>(StringComparer.OrdinalIgnoreCase)
            { "Ollama", "LMStudio", "vLLM", "OneAPI", "LiteLLM", "TEI" };

        foreach (var d in AiClientRegistry.Default.Descriptors.Values)
        {
            if (localCodes.Contains(d.Code)) continue;
            Assert.StartsWith("https://", d.DefaultEndpoint, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void LocalDescriptors_UseHttp()
    {
        var localCodes = new[] { "Ollama", "LMStudio", "vLLM", "OneAPI" };
        var registry = AiClientRegistry.Default;

        foreach (var code in localCodes)
        {
            var d = registry.GetDescriptor(code);
            Assert.NotNull(d);
            Assert.StartsWith("http://", d!.DefaultEndpoint, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Default_ContainsAllCoreProviders()
    {
        var codes = AiClientRegistry.Default.Descriptors.Keys
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var expectedCodes = new[]
        {
            "OpenAI", "DashScope", "DeepSeek", "VolcEngine", "Zhipu",
            "Moonshot", "Gemini", "Anthropic", "Ollama", "LMStudio",
        };
        Assert.All(expectedCodes, code => Assert.Contains(code, codes));
    }

    #endregion

    #region AiClientOptions 测试

    [Fact]
    public void AiClientOptions_GetEndpoint_ReturnsCustom_WhenSet()
    {
        var options = new AiClientOptions { Endpoint = "https://custom.api.com" };
        Assert.Equal("https://custom.api.com", options.GetEndpoint("https://default.api.com"));
    }

    [Fact]
    public void AiClientOptions_GetEndpoint_ReturnsDefault_WhenEmpty()
    {
        var options = new AiClientOptions();
        Assert.Equal("https://default.api.com", options.GetEndpoint("https://default.api.com"));
    }

    [Fact]
    public void AiClientOptions_GetEndpoint_ReturnsDefault_WhenWhitespace()
    {
        var options = new AiClientOptions { Endpoint = "   " };
        Assert.Equal("https://default.api.com", options.GetEndpoint("https://default.api.com"));
    }

    #endregion

    #region 服务商接口调用验证

    [Fact]
    [DisplayName("DashScope服务商_模型列表_包含qwen3.6-plus")]
    public void DashScope_HasCorrectModels()
    {
        var descriptor = AiClientRegistry.Default.GetDescriptor("DashScope");

        Assert.NotNull(descriptor);
        Assert.Equal("DashScope", descriptor!.Code);
        Assert.Equal("阿里百炼", descriptor.DisplayName);

        var models = descriptor.Models;
        Assert.NotNull(models);
        Assert.NotEmpty(models);
        // 精简后仅注册代表性模型（最新旗舰 + 无新版替代档位），历史型号由模型元数据表承载
        var qwenMax = models.FirstOrDefault(m => m.Model == "qwen3.8-max");
        Assert.NotNull(qwenMax);
        Assert.Equal("Qwen3.8 Max", qwenMax!.DisplayName);
    }

    [Fact]
    [DisplayName("所有OpenAI兼容服务商_协议标记为OpenAI")]
    public void AllOpenAiCompatibleDescriptors_HaveCorrectProtocol()
    {
        var openAiDescriptors = AiClientRegistry.Default.Descriptors.Values
            .Where(d => d.Protocol == "OpenAI")
            .ToList();

        Assert.True(openAiDescriptors.Count >= 20, "应有至少 20 个 OpenAI 兼容服务商");
        foreach (var d in openAiDescriptors)
            Assert.NotNull(d.Factory);
    }

    [Fact]
    [DisplayName("DashScope_TTS模型_注册了Qwen3-TTS主力")]
    public void DashScope_HasTtsModels()
    {
        var descriptor = AiClientRegistry.Default.GetDescriptor("DashScope")!;
        // 精简后仅保留 TTS 主力 qwen3-tts-flash；cosyvoice 等历史型号不直接注册，走前缀推断
        var flash = descriptor.Models!.FirstOrDefault(m => m.Model == "qwen3-tts-flash");
        Assert.NotNull(flash);
        Assert.Equal("千问3 TTS Flash", flash!.DisplayName);
        Assert.True(flash.Capabilities!.SupportSpeech);
        Assert.False(flash.Capabilities!.SupportAudio);

        // cosyvoice 系列不直接注册 [AiClientModel]，通过 InferModelCapabilities 前缀匹配 cosyvoice-* 推断
        var cosyFlash = descriptor.Models!.FirstOrDefault(m => m.Model == "cosyvoice-v3-flash");
        Assert.Null(cosyFlash);
    }

    [Fact]
    [DisplayName("DashScope_Qwen3.7Plus模型_能力标记正确")]
    public void DashScope_QwenPlus_CapabilitiesCorrect()
    {
        var descriptor = AiClientRegistry.Default.GetDescriptor("DashScope")!;
        var qwenPlus = descriptor.Models!.First(m => m.Model == "qwen3.7-plus");

        // qwen3.7-plus 支持思考模式、视觉，不支持文生图，支持函数调用
        Assert.True(qwenPlus.Capabilities!.SupportThinking);
        Assert.True(qwenPlus.Capabilities.SupportVision);
        Assert.False(qwenPlus.Capabilities.SupportImage);
        Assert.True(qwenPlus.Capabilities.SupportFunction);
    }

    [Fact]
    [DisplayName("DashScope_Qwen3.6Plus_推断能力与3.5Plus一致")]
    public void DashScope_Qwen36Plus_InferredCapabilities()
    {
        var client = new DashScopeChatClient(new AiClientOptions { Endpoint = "https://dashscope.aliyuncs.com" });

        // qwen3.6-plus 未在已知模型列表中，应通过 InferModelCapabilities 推断
        var caps = client.InferModelCapabilities("qwen3.6-plus");
        Assert.NotNull(caps);
        Assert.True(caps!.SupportThinking);
        Assert.True(caps.SupportFunction);
        Assert.True(caps.SupportVision);
        Assert.False(caps.SupportImage);
    }

    [Theory]
    [DisplayName("DashScope_InferCapabilities_各模型家族正确推断")]
    // qwen3-max：纯文本，支持思考
    [InlineData("qwen3-max", true, true, false, false, false, false)]
    [InlineData("qwen3-max-2026-01-23", true, true, false, false, false, false)]
    // qwen3.6 Plus：多模态 + 思考
    [InlineData("qwen3.6-plus", true, true, true, false, false, false)]
    [InlineData("qwen3.6-plus-2026-04-02", true, true, true, false, false, false)]
    // qwen3.6-flash：纯文本 Flash 系列，支持思考但不是多模态
    [InlineData("qwen3.6-flash", true, true, true, false, false, false)]
    // 稳定版别名：思考但不确定多模态（保守推断）
    [InlineData("qwen-max", true, true, false, false, false, false)]
    [InlineData("qwen-plus", true, true, false, false, false, false)]
    [InlineData("qwen-flash", true, true, false, false, false, false)]
    [InlineData("qwen-turbo", true, true, false, false, false, false)]
    [InlineData("qwen-plus-2025-12-01", true, true, false, false, false, false)]
    // 专用推理模型
    [InlineData("qwq-plus", true, true, false, false, false, false)]
    [InlineData("qwq-32b", true, true, false, false, false, false)]
    [InlineData("qvq-max", true, true, true, false, false, false)]
    [InlineData("qvq-plus", true, true, true, false, false, false)]
    // 不支持思考的旧模型
    [InlineData("qwen2.5-72b-instruct", false, true, false, false, false, false)]
    [InlineData("qwen1.5-72b-chat", false, true, false, false, false, false)]
    [InlineData("qwen-long", false, true, false, false, false, false)]
    // coder 不支持思考（instruct-only）
    [InlineData("qwen3-coder-plus", false, true, false, false, false, false)]
    [InlineData("qwen3-coder-flash", false, true, false, false, false, false)]
    // -instruct 后缀表示非思考版本
    [InlineData("qwen3-235b-a22b-instruct-2507", false, true, false, false, false, false)]
    [InlineData("qwen3-235b-a22b-thinking-2507", true, true, false, false, false, false)]
    // VL 视觉模型
    [InlineData("qwen3-vl-plus", true, true, true, false, false, false)]
    [InlineData("qwen3-vl-32b-instruct", false, true, true, false, false, false)]
    // 文生图
    [InlineData("wanx-v1", false, false, false, false, true, false)]
    [InlineData("wan2.6-t2i", false, false, false, false, true, false)]
    [InlineData("qwen-image-plus", false, false, false, false, true, false)]
    [InlineData("qwen-image", false, false, false, false, true, false)]
    [InlineData("qwen-image-max", false, false, false, false, true, false)]
    [InlineData("qwen-image-2.0", false, false, false, false, true, false)]
    [InlineData("qwen-image-2.0-pro", false, false, false, false, true, false)]
    [InlineData("qwen-image-2.0-pro-2026-03-03", false, false, false, false, true, false)]
    [InlineData("z-image-turbo", false, false, false, false, true, false)]
    // 文生视频 / 图生视频
    [InlineData("wan2.7-t2v", false, false, false, false, false, true)]
    [InlineData("wan2.1-t2v-plus", false, false, false, false, false, true)]
    [InlineData("wan2.7-i2v", false, false, false, false, false, true)]
    [InlineData("wan2.1-i2v-plus", false, false, false, false, false, true)]
    // 非对话模型
    [InlineData("text-embedding-v4", false, false, false, false, false, false)]
    // TTS 语音合成模型（SupportSpeech=true，不是 SupportAudio）
    [InlineData("cosyvoice-v3-plus", false, false, false, false, false, false)]
    [InlineData("cosyvoice-v3-flash", false, false, false, false, false, false)]
    // 语音识别 ASR
    [InlineData("fun-asr-realtime", false, false, false, true, false, false)]
    // omni 全模态
    [InlineData("qwen-omni-turbo", false, false, true, true, false, false)]
    [InlineData("qwen3.5-omni-plus", false, false, true, true, false, false)]
    [InlineData("qwen3.5-omni-flash", false, false, true, true, false, false)]
    // 专用模型不支持函数调用
    [InlineData("farui-plus", false, false, false, false, false, false)]
    [InlineData("qwen-mt-plus", false, false, false, false, false, false)]
    public void DashScope_InferCapabilities_ByModelFamily(
        String modelId, Boolean expectThinking, Boolean expectFuncCall,
        Boolean expectVision, Boolean expectAudio, Boolean expectImageGen, Boolean expectVideoGen)
    {
        var client = new DashScopeChatClient(new AiClientOptions { Endpoint = "https://dashscope.aliyuncs.com" });
        var caps = client.InferModelCapabilities(modelId);
        Assert.NotNull(caps);
        Assert.Equal(expectThinking, caps!.SupportThinking);
        Assert.Equal(expectFuncCall, caps.SupportFunction);
        Assert.Equal(expectVision, caps.SupportVision);
        Assert.Equal(expectAudio, caps.SupportAudio);
        Assert.Equal(expectImageGen, caps.SupportImage);
        Assert.Equal(expectVideoGen, caps.SupportVideo);
    }

    [Theory]
    [InlineData("text-embedding-v4", true, false)]
    [InlineData("qwen3.7-text-embedding", true, false)]
    [InlineData("qwen3-vl-embedding", true, false)]
    [InlineData("qwen3.7-text-rerank", false, true)]
    [InlineData("qwen3-rerank", false, true)]
    [InlineData("qwen3-vl-rerank", false, true)]
    [DisplayName("DashScope 嵌入/重排模型推断出对应能力位")]
    public void DashScope_InferCapabilities_EmbeddingAndRerank(String modelId, Boolean expectEmbedding, Boolean expectRerank)
    {
        var client = new DashScopeChatClient(new AiClientOptions { Endpoint = "https://dashscope.aliyuncs.com" });
        var caps = client.InferModelCapabilities(modelId);

        Assert.NotNull(caps);
        Assert.Equal(expectEmbedding, caps!.SupportEmbedding);
        Assert.Equal(expectRerank, caps.SupportRerank);
        Assert.False(caps.SupportFunction);
    }

    #endregion

    #region ChatCompletionResponse 模型测试

    [Fact]
    [DisplayName("ChatCompletionResponse.Text 返回第一个 Choice 的 Content")]
    public void ChatCompletionResponse_Text_ReturnsFirstChoiceContent()
    {
        var response = new ChatResponse
        {
            Messages =
            [
                new ChatChoice { Message = new ChatMessage { Role = "assistant", Content = "你好！" } }
            ]
        };

        Assert.Equal("你好！", response.Text);
    }

    [Fact]
    [DisplayName("ChatCompletionResponse.Text 无内容时返回 null")]
    public void ChatCompletionResponse_Text_ReturnsNullWhenEmpty()
    {
        var empty = new ChatResponse();

        Assert.Null(empty.Text);
    }

    #endregion

    #region ChatAsync 扩展方法测试

    [Fact]
    [DisplayName("ChatAsync 字符串重载直接返回模型回复文本")]
    public async Task AskAsync_ReturnsTextFromResponse()
    {
        const String expected = "我是 AI 助手！";
        var fakeClient = new FixedReplyChatClient(expected);

        var result = await fakeClient.ChatAsync("你是谁？");

        Assert.Equal(expected, result);
    }

    [Fact]
    [DisplayName("ChatAsync 消息列表重载直接返回模型回复文本")]
    public async Task AskAsync_WithMessages_ReturnsTextFromResponse()
    {
        const String expected = "收到！";
        var fakeClient = new FixedReplyChatClient(expected);

        var result = await fakeClient.ChatAsync([
                ("system", "你是一名专业的 C# 开发助手"),
                ("user", "请解释什么是依赖注入"),
            ]);

        Assert.Equal(expected, result);
    }

    #endregion

    #region 注册表 CreateClient 测试

    [Fact]
    [DisplayName("AiClientRegistry.CreateClient 按 code 创建客户端实例")]
    public void AiClientRegistry_CreateClient_ByCode_ReturnsClient()
    {
        var client = AiClientRegistry.Default.CreateClient("OpenAI", new AiClientOptions { ApiKey = "sk-test-key" });

        Assert.NotNull(client);
    }

    [Fact]
    [DisplayName("AiClientRegistry.CreateClient 传入未注册 code 抛出 ArgumentException")]
    public void AiClientRegistry_CreateClient_UnknownCode_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() =>
            AiClientRegistry.Default.CreateClient("NotExistProvider999", new AiClientOptions { ApiKey = "key" }));
    }

    #endregion

    #region Register（程序集重载）

    [Fact]
    [DisplayName("Register(Assembly) 空程序集参数抛 ArgumentNullException")]
    public void Register_Assembly_ThrowsForNull()
    {
        Assert.Throws<ArgumentNullException>(() => new AiClientRegistry().Register((Assembly)null!));
    }

    [Fact]
    [DisplayName("Register(Assembly) 返回当前实例支持链式调用")]
    public void Register_Assembly_ReturnsThis_ForChaining()
    {
        var registry = new AiClientRegistry();
        var result = registry.Register(typeof(AiClientRegistry).Assembly);

        Assert.Same(registry, result);
    }

    [Fact]
    [DisplayName("Register(Assembly) 扫描主程序集覆盖除手工 LiteLLM 外的全部内置服务商")]
    public void Register_Assembly_MainAssembly_MatchesDefaultCount()
    {
        var registry = new AiClientRegistry();
        registry.Register(typeof(AiClientRegistry).Assembly);

        // LiteLLM 工厂按协议分支，无法用单类型特性表达，由 CreateDefault 手工注册
        Assert.Equal(AiClientRegistry.Default.Descriptors.Count - 1, registry.Descriptors.Count);
        Assert.DoesNotContain("LiteLLM", registry.Descriptors.Keys);
        Assert.Contains("LiteLLM", AiClientRegistry.Default.Descriptors.Keys);
    }

    [Fact]
    [DisplayName("Register(Assembly) 扫描外部程序集中标注的服务商 Code")]
    public void Register_Assembly_WithTestAssembly_RegistersAnnotatedClient()
    {
        var registry = new AiClientRegistry();
        registry.Register(typeof(AiProviderTests).Assembly);

        var descriptor = registry.GetDescriptor("TestExternal");
        Assert.NotNull(descriptor);
        Assert.Equal("外部测试服务商", descriptor!.DisplayName);
        Assert.Equal("https://test-external.api.com", descriptor.DefaultEndpoint);
    }

    [Fact]
    [DisplayName("Register(Assembly) 扫描外部程序集中标注的服务商模型列表")]
    public void Register_Assembly_WithTestAssembly_RegistersAnnotatedModels()
    {
        var registry = new AiClientRegistry();
        registry.Register(typeof(AiProviderTests).Assembly);

        var descriptor = registry.GetDescriptor("TestExternal");
        Assert.NotNull(descriptor);
        Assert.NotEmpty(descriptor!.Models);
        Assert.Equal("test-model-v1", descriptor.Models[0].Model);
        Assert.Equal("测试模型 v1", descriptor.Models[0].DisplayName);
    }

    [Fact]
    [DisplayName("Register(Assembly) 支持多次调用合并多个程序集")]
    public void Register_Assembly_MultipleAssemblies_MergesAll()
    {
        var registry = new AiClientRegistry();
        registry.Register(typeof(AiClientRegistry).Assembly)
                .Register(typeof(AiProviderTests).Assembly);

        Assert.True(registry.Descriptors.ContainsKey("OpenAI"));
        Assert.True(registry.Descriptors.ContainsKey("TestExternal"));
    }

    [Fact]
    [DisplayName("Register(Assembly) 不含标注类的程序集注册数量为零")]
    public void Register_Assembly_NoAnnotatedClients_RegistersNothing()
    {
        // System.Runtime 程序集不含任何 [AiClient] 标注的 IChatClient 实现
        var registry = new AiClientRegistry();
        registry.Register(typeof(Object).Assembly);

        Assert.Empty(registry.Descriptors);
    }

    [Fact]
    [DisplayName("Register(Assembly) 后注册同 Code 覆盖先注册")]
    public void Register_Assembly_OverwritesExistingCode()
    {
        var registry = new AiClientRegistry();
        // 先手工注册一个同 Code 的占位描述符
        registry.Register(new AiClientDescriptor
        {
            Code = "TestExternal",
            DisplayName = "占位",
            DefaultEndpoint = "https://placeholder.com",
            Protocol = "OpenAI",
            Factory = opts => new OpenAIChatClient(opts),
        });

        // 再从测试程序集注册（应覆盖上面的占位）
        registry.Register(typeof(AiProviderTests).Assembly);

        Assert.Equal("外部测试服务商", registry.GetDescriptor("TestExternal")?.DisplayName);
    }

    [Fact]
    [DisplayName("Register(Assembly) 注册的服务商 Factory 可正常创建实例")]
    public void Register_Assembly_Factory_CreatesClientInstance()
    {
        var registry = new AiClientRegistry();
        registry.Register(typeof(AiProviderTests).Assembly);

        using var client = registry.CreateClient("TestExternal", new AiClientOptions { ApiKey = "test-key" });
        Assert.NotNull(client);
        Assert.IsType<ExternalFakeChatClient>(client);
    }

    #endregion

    #region Register（类型重载）

    [Fact]
    [DisplayName("Register(Type) 空类型参数抛 ArgumentNullException")]
    public void Register_Type_ThrowsForNull()
    {
        Assert.Throws<ArgumentNullException>(() => new AiClientRegistry().Register((Type)null!));
    }

    [Fact]
    [DisplayName("Register(Type) 抽象类型抛 ArgumentException")]
    public void Register_Type_ThrowsForAbstractType()
    {
        Assert.Throws<ArgumentException>(() => new AiClientRegistry().Register(typeof(AiClientBase)));
    }

    [Fact]
    [DisplayName("Register(Type) 未实现 IChatClient 的类型抛 ArgumentException")]
    public void Register_Type_ThrowsForNonIChatClient()
    {
        Assert.Throws<ArgumentException>(() => new AiClientRegistry().Register(typeof(String)));
    }

    [Fact]
    [DisplayName("Register(Type) 返回当前实例支持链式调用")]
    public void Register_Type_ReturnsThis_ForChaining()
    {
        var registry = new AiClientRegistry();
        var result = registry.Register(typeof(ExternalFakeChatClient));

        Assert.Same(registry, result);
    }

    [Fact]
    [DisplayName("Register(Type) 注册标注了 AiClient 的具体类型")]
    public void Register_Type_RegistersAnnotatedClient()
    {
        var registry = new AiClientRegistry();
        registry.Register(typeof(ExternalFakeChatClient));

        var descriptor = registry.GetDescriptor("TestExternal");
        Assert.NotNull(descriptor);
        Assert.Equal("外部测试服务商", descriptor!.DisplayName);
        Assert.Equal("https://test-external.api.com", descriptor.DefaultEndpoint);
    }

    [Fact]
    [DisplayName("Register(Type) 注册的描述符包含模型列表")]
    public void Register_Type_RegistersAnnotatedModels()
    {
        var registry = new AiClientRegistry();
        registry.Register(typeof(ExternalFakeChatClient));

        var descriptor = registry.GetDescriptor("TestExternal");
        Assert.NotNull(descriptor);
        Assert.NotEmpty(descriptor!.Models);
        Assert.Equal("test-model-v1", descriptor.Models[0].Model);
        Assert.Equal("测试模型 v1", descriptor.Models[0].DisplayName);
    }

    [Fact]
    [DisplayName("Register(Type) 无 AiClientAttribute 标注时静默跳过")]
    public void Register_Type_SkipsTypeWithNoAttributes()
    {
        var registry = new AiClientRegistry();
        registry.Register(typeof(FixedReplyChatClient));

        Assert.Empty(registry.Descriptors);
    }

    [Fact]
    [DisplayName("Register(Type) 注册的服务商 Factory 可正常创建实例")]
    public void Register_Type_Factory_CreatesClientInstance()
    {
        var registry = new AiClientRegistry();
        registry.Register(typeof(ExternalFakeChatClient));

        using var client = registry.CreateClient("TestExternal", new AiClientOptions { ApiKey = "test-key" });
        Assert.NotNull(client);
        Assert.IsType<ExternalFakeChatClient>(client);
    }

    [Fact]
    [DisplayName("Register(Type) 与 Register(Assembly) 注册结果等价")]
    public void Register_Type_EquivalentToAssemblyResult()
    {
        var byType = new AiClientRegistry();
        byType.Register(typeof(ExternalFakeChatClient));

        var byAssembly = new AiClientRegistry();
        byAssembly.Register(typeof(ExternalFakeChatClient).Assembly);

        var d1 = byType.GetDescriptor("TestExternal")!;
        var d2 = byAssembly.GetDescriptor("TestExternal")!;
        Assert.Equal(d1.Code, d2.Code);
        Assert.Equal(d1.DisplayName, d2.DisplayName);
        Assert.Equal(d1.DefaultEndpoint, d2.DefaultEndpoint);
        Assert.Equal(d1.Models.Length, d2.Models.Length);
    }

    #endregion

    // 测试专用：返回固定文本的假客户端
    private sealed class FixedReplyChatClient : IChatClient
    {
        private readonly String _text;

        public FixedReplyChatClient(String text) => _text = text;

        public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult<IChatResponse>(new ChatResponse
            {
                Messages = [new ChatChoice { Message = new ChatMessage { Role = "assistant", Content = _text } }]
            });

        public IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public void Dispose() { }
    }

    #region 模型最大输出

    [Fact]
    [DisplayName("AiClientModel 最大输出注册到描述符模型信息")]
    public void Descriptor_ModelInfo_CarriesMaxOutputTokens()
    {
        var info = AiClientRegistry.Default.GetDescriptor("OpenAI")!.FindModelInfo("gpt-6.2-astra");
        Assert.NotNull(info);
        Assert.Equal(128_000, info!.MaxOutputTokens);
    }

    [Fact]
    [DisplayName("描述符解析器把最大输出合成到元数据块")]
    public void DescriptorResolver_MapsMaxOutputTokens()
    {
        var md = new DescriptorModelMetadataResolver().Resolve(null, "OpenAI", "gpt-6.2-astra");
        Assert.NotNull(md);
        Assert.Equal(128_000, md!.MaxOutputTokens);
    }

    #endregion
}

// 测试专用：模拟外部程序集中标注了 [AiClient] 的服务商实现
[AiClient("TestExternal", "外部测试服务商", "https://test-external.api.com")]
[AiClientModel("test-model-v1", "测试模型 v1")]
internal sealed class ExternalFakeChatClient : IChatClient
{
    public ExternalFakeChatClient(AiClientOptions options) { }

    public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        => throw new NotImplementedException();

    public IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
        => throw new NotImplementedException();

    public void Dispose() { }
}
