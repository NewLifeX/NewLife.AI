using System;
using System.ComponentModel;
using NewLife.AI.Clients;
using NewLife.AI.Clients.Anthropic;
using NewLife.AI.Clients.DashScope;
using NewLife.AI.Clients.Gemini;
using NewLife.AI.Clients.OpenAI;
using Xunit;

namespace XUnitTest.Providers;

/// <summary>模型家族规则引擎单元测试。验证版本通配兼容与跨平台能力共享</summary>
/// <remarks>
/// 家族档案（ModelFamilies）将 qwen/deepseek 等命名规律抽为通配规则，供所有服务商共享：
/// <list type="bullet">
/// <item>版本通配：qwen3.8/3.9 等新版本无需改代码自动获得正确能力</item>
/// <item>跨平台共享：deepseek 在 DashScope/腾讯/火山等任何 OpenAI 兼容平台能力一致</item>
/// </list>
/// </remarks>
public class ModelFamilyTests
{
    #region glob 匹配
    [Theory]
    [DisplayName("GlobMatch_通配符_正确匹配")]
    [InlineData("qwen3*", "qwen3-max", true)]
    [InlineData("qwen3*", "qwen3.6-plus", true)]
    [InlineData("qwen3*", "qwen3-coder-plus", true)]
    [InlineData("qwen3*", "qwen2.5-72b", false)]
    [InlineData("qwen3.*-plus", "qwen3.6-plus", true)]
    // 全锚定：不带 * 后缀时不匹配带日期后缀的变体（家族规则用 * 后缀容忍）
    [InlineData("qwen3.*-plus", "qwen3.6-plus-2026-04-02", false)]
    [InlineData("qwen3.*-plus*", "qwen3.6-plus-2026-04-02", true)]
    // 点号要求：避免把 qwen3-coder-plus 误判为多模态
    [InlineData("qwen3.*-plus", "qwen3-coder-plus", false)]
    [InlineData("qwen3.*-plus", "qwen-plus", false)]
    // 稳定版别名含日期变体
    [InlineData("qwen-max*", "qwen-max-2026-01-23", true)]
    [InlineData("qwen-max*", "qwen-vl-max", false)]
    // | 多备选
    [InlineData("qwen-tts*|qwen3-tts*", "qwen3-tts-flash", true)]
    [InlineData("qwen-tts*|qwen3-tts*", "qwen-image-plus", false)]
    [InlineData("deepseek-v4-*", "deepseek-v4-pro", true)]
    [InlineData("deepseek-v4-*", "deepseek-r1", false)]
    // # 匹配一段数字：hy#* 覆盖 hy4/hy5，不误伤 hy-mt2
    [InlineData("hy#*", "hy4", true)]
    [InlineData("hy#*", "hy4-flash", true)]
    [InlineData("hy#*", "hy-mt2", false)]
    public void GlobMatch_Wildcard_Matches(String pattern, String modelId, Boolean expected)
    {
        Assert.Equal(expected, ModelFamily.GlobMatch(pattern, modelId));
    }
    #endregion

    #region 版本通配（新版本自动覆盖）
    [Theory]
    [DisplayName("Qwen3新版本_通配自动覆盖_能力正确")]
    [InlineData("qwen3.8-max", true, true)]
    [InlineData("qwen3.8-plus", true, true)]
    [InlineData("qwen3.8-flash", true, true)]
    [InlineData("qwen3.8-turbo", true, true)]
    [InlineData("qwen3.9-max", true, false)]
    [InlineData("qwen3.9-plus", true, true)]
    [InlineData("qwen3.5-max", true, false)]
    [InlineData("qwen3.5-plus", true, true)]
    [InlineData("qwen3.7-max", true, false)]
    [InlineData("qwen3.7-plus", true, true)]
    [InlineData("qwen4-max", true, true)]
    public void Qwen3NewVersion_AutoCovered(String modelId, Boolean expectThinking, Boolean expectVision)
    {
        var caps = ModelFamilyRegistry.Match(modelId);
        Assert.NotNull(caps);
        Assert.Equal(expectThinking, caps!.SupportThinking);
        Assert.Equal(expectVision, caps.SupportVision);
        Assert.True(caps.SupportFunction);
    }

    [Fact]
    [DisplayName("Qwen3新版本_上下文自动覆盖_家族不含价格")]
    public void Qwen3NewVersion_ContextOnly()
    {
        // qwen3.8 系列为 1M 上下文（官方 2026-Q3），自动按 qwen3.8* 规则推断
        var caps = ModelFamilyRegistry.Match("qwen3.8-plus");
        Assert.NotNull(caps);
        Assert.Equal(1_048_576, caps!.ContextLength);
        // 家族只承载特性，不含价格（价格由服务商层与模型元数据表提供）
        Assert.Null(caps.Pricing);

        var max = ModelFamilyRegistry.Match("qwen3.8-max");
        Assert.NotNull(max);
        Assert.Equal(1_048_576, max!.ContextLength);
        Assert.Null(max.Pricing);

        // qwen4-max 新一代旗舰：1M 上下文、思考 + 工具 + 视觉、reasoning_effort low/high/xhigh
        var qwen4 = ModelFamilyRegistry.Match("qwen4-max");
        Assert.NotNull(qwen4);
        Assert.Equal(1_048_576, qwen4!.ContextLength);
        Assert.True(qwen4.SupportThinking);
        Assert.True(qwen4.SupportVision);
        Assert.True(qwen4.SupportFunction);
        Assert.Equal("low,high,xhigh", qwen4.ReasoningEfforts);
    }

    [Fact]
    [DisplayName("Qwen3.7系列_上下文1M_家族规则覆盖")]
    public void Qwen37_ContextLength_1M()
    {
        // qwen3.8/3.7-max/plus/flash 均命中对应规则 → 上下文 1M（与官方 1M 上下文一致）
        foreach (var modelId in new[] { "qwen3.8-max", "qwen3.8-plus", "qwen3.7-max", "qwen3.7-plus", "qwen3.7-flash" })
        {
            var caps = ModelFamilyRegistry.Match(modelId);
            Assert.NotNull(caps);
            Assert.Equal(1_048_576, caps!.ContextLength);
        }

        // 分档验证：qwen3.6-max-preview 命中更具体规则 → 262K（后规则覆盖先规则）
        var preview = ModelFamilyRegistry.Match("qwen3.6-max-preview");
        Assert.NotNull(preview);
        Assert.Equal(262_144, preview!.ContextLength);
    }
    #endregion

    #region 跨平台 deepseek（腾讯/火山等通用 OpenAI 兼容平台）
    [Theory]
    [DisplayName("跨平台DeepSeek_通用基类推断_能力一致")]
    [InlineData("deepseek-v4-pro", true, true, 1_048_576)]
    [InlineData("deepseek-v4-flash", true, true, 1_048_576)]
    [InlineData("deepseek-v4-flash-vision-exp", true, true, 1_048_576)]
    [InlineData("deepseek-v4-flash-2026-06-01", true, true, 1_048_576)]
    [InlineData("deepseek-reasoner", true, false, 1_048_576)]
    // deepseek-chat 为兼容别名，思考默认关闭但可显式开启，能力位应为 true
    [InlineData("deepseek-chat", true, true, 1_048_576)]
    // 修复：deepseek-r1 旧代码推断为不思考，家族规则修正为始终思考
    [InlineData("deepseek-r1", true, false, 65_536)]
    public void CrossPlatformDeepSeek_BaseInference(String modelId, Boolean expectThinking, Boolean expectFunction, Int32 expectContext)
    {
        // 用基类模拟腾讯/火山等未定制推断逻辑的 OpenAI 兼容平台
        var client = new OpenAIClientBase(new AiClientOptions { Endpoint = "https://example.com/v1" });
        var caps = client.InferModelCapabilities(modelId);
        Assert.NotNull(caps);
        Assert.Equal(expectThinking, caps!.SupportThinking);
        Assert.Equal(expectFunction, caps.SupportFunction);
        Assert.Equal(expectContext, caps.ContextLength);
    }

    [Fact]
    [DisplayName("跨平台DeepSeek_官方客户端_家族推断")]
    public void CrossPlatformDeepSeek_OfficialClient()
    {
        // 官方 DeepSeek 客户端删除自实现推断后，由基类家族规则接管
        var client = new DeepSeekChatClient(new AiClientOptions { Endpoint = "https://api.deepseek.com" });
        var caps = client.InferModelCapabilities("deepseek-v4-pro");
        Assert.NotNull(caps);
        Assert.True(caps!.SupportThinking);
        Assert.Equal(1_048_576, caps.ContextLength);
        Assert.Equal("low,high,max", caps.ReasoningEfforts);
    }

    [Fact]
    [DisplayName("DeepSeek官方客户端_[AiClientModel]注册_思考能力")]
    public void DeepSeekOfficial_RegisteredModel_Thinking()
    {
        // 官方 [AiClientModel] 精确注册（描述符列表）是 StarChat 模型配置表 SupportThinking 的来源；
        // v4-pro 曾漏标 Thinking=true 导致模型被识别为不支持思考（v4-flash 有标，家族/推断层均正常）
        var descriptor = AiClientRegistry.Default.GetDescriptor("DeepSeek");
        Assert.NotNull(descriptor);
        var info = descriptor!.FindModelInfo("deepseek-v4-pro");
        Assert.NotNull(info);
        Assert.True(info!.Capabilities.SupportThinking);
        Assert.True(info.Capabilities.SupportFunction);
        Assert.Equal("low,high,max", info.Capabilities.ReasoningEfforts);

        // 官方价格页 2026-12-31 恢复人民币标价：v4-pro 9/27/0.3，flash 2/8/0.04
        Assert.Equal(9m, info.Pricing!.InputPrice);
        Assert.Equal(27m, info.Pricing.OutputPrice);
        Assert.Equal(0.3m, info.Pricing.CachedInputPrice);
        var flash = descriptor.FindModelInfo("deepseek-flash");
        Assert.NotNull(flash);
        Assert.Equal(2m, flash!.Pricing!.InputPrice);
        Assert.Equal(8m, flash.Pricing.OutputPrice);
        Assert.Equal(0.04m, flash.Pricing.CachedInputPrice);
    }

    [Fact]
    [DisplayName("DeepSeek视觉模型_家族推断视觉能力")]
    public void DeepSeekVision_InfersVision()
    {
        // deepseek-v4-flash-vision-exp 应被家族规则推断为：思考 + 工具 + 视觉输入，且非文生图
        var caps = ModelFamilyRegistry.Match("deepseek-v4-flash-vision-exp");
        Assert.NotNull(caps);
        Assert.True(caps!.SupportVision);
        Assert.False(caps.SupportImage);
        Assert.True(caps.SupportThinking);
        Assert.True(caps.SupportFunction);
        Assert.Equal(1_048_576, caps.ContextLength);
    }
    #endregion

    #region V4.1 与百炼新模型（2026-09）
    [Theory]
    [DisplayName("V4.1新模型_家族推断_思考工具1M与视觉")]
    [InlineData("deepseek-flash", true)]                // 官方 V4.1 Flash：支持图像理解
    [InlineData("deepseek-v4.1-flash", false)]          // 百炼托管 v4.1：仅文本输入
    [InlineData("deepseek-flash-2026-09-01", true)]     // 日期后缀变体
    public void DeepSeekV41_InferCapabilities(String modelId, Boolean expectVision)
    {
        var client = new OpenAIClientBase(new AiClientOptions { Endpoint = "https://example.com/v1" });
        var caps = client.InferModelCapabilities(modelId);
        Assert.NotNull(caps);
        Assert.True(caps!.SupportThinking);
        Assert.True(caps.SupportFunction);
        Assert.Equal(expectVision, caps.SupportVision);
        Assert.Equal(1_048_576, caps.ContextLength);
        Assert.Equal("low,high,max", caps.ReasoningEfforts);
        // 探测价：V4.1 Flash 高峰 2/8、缓存命中 0.04（空闲时段半价由部署侧时段档位处理）
        Assert.NotNull(caps.Pricing);
        Assert.Equal(2m, caps.Pricing!.InputPrice);
        Assert.Equal(8m, caps.Pricing.OutputPrice);
        Assert.Equal(0.04m, caps.Pricing.CachedInputPrice);
    }

    [Fact]
    [DisplayName("V4.1旧名_按新Flash价计费_探测2_8")]
    public void DeepSeekLegacyAliases_NewPricing()
    {
        // 旧名 v4-flash / vision-exp 对应模型已下线，请求由 V4.1 Flash 服务，探测价同步为 2/8
        var client = new OpenAIClientBase(new AiClientOptions { Endpoint = "https://example.com/v1" });
        foreach (var id in new[] { "deepseek-v4-flash", "deepseek-v4-flash-vision-exp" })
        {
            var caps = client.InferModelCapabilities(id);
            Assert.NotNull(caps);
            Assert.Equal(2m, caps!.Pricing!.InputPrice);
            Assert.Equal(8m, caps.Pricing.OutputPrice);
        }
    }

    [Fact]
    [DisplayName("qwen实时翻译_推断_不思考_音频图片输入")]
    public void QwenLivetranslate_InferCapabilities()
    {
        var client = new DashScopeChatClient(new AiClientOptions { Endpoint = "https://dashscope.aliyuncs.com" });
        var caps = client.InferModelCapabilities("qwen3.8-livetranslate-flash-realtime");
        Assert.NotNull(caps);
        Assert.False(caps!.SupportThinking);
        Assert.False(caps.SupportFunction);
        Assert.True(caps.SupportAudio);
        Assert.True(caps.SupportVision);
        Assert.Equal(1_048_576, caps.ContextLength);
    }

    [Fact]
    [DisplayName("百炼斜杠ID_家族推断_kimi与zhipu")]
    public void SlashIdFamilies_KimiAndGlm()
    {
        // kimi/kimi-k2.8-preview：K2 系列斜杠 ID → 思考 + 视觉 + 256K
        var kimi = ModelFamilyRegistry.Match("kimi/kimi-k2.8-preview");
        Assert.NotNull(kimi);
        Assert.True(kimi!.SupportThinking);
        Assert.True(kimi.SupportVision);
        Assert.Equal(262_144, kimi.ContextLength);

        // ZHIPU/GLM-5.3：智谱直供斜杠 ID → 思考 + 工具 + 视觉 + 1M
        var glm = ModelFamilyRegistry.Match("ZHIPU/GLM-5.3");
        Assert.NotNull(glm);
        Assert.True(glm!.SupportThinking);
        Assert.True(glm.SupportFunction);
        Assert.True(glm.SupportVision);
        Assert.Equal(1_048_576, glm.ContextLength);
    }

    [Fact]
    [DisplayName("家族系列简介_命中提供_未命中为空")]
    public void Family_ProvidesSeriesDescription()
    {
        Assert.Equal("DeepSeek 深度求索系列", ModelFamilyRegistry.MatchFamily("deepseek-flash")!.Description);
        Assert.Equal("Qwen 通义千问系列", ModelFamilyRegistry.MatchFamily("qwen3.8-max")!.Description);
        Assert.Equal("月之暗面 Kimi 系列", ModelFamilyRegistry.MatchFamily("kimi/kimi-k2.8-preview")!.Description);
        Assert.Equal("智谱 GLM 系列", ModelFamilyRegistry.MatchFamily("ZHIPU/GLM-5.3")!.Description);
        Assert.Null(ModelFamilyRegistry.MatchFamily("unknown-model-xyz"));
    }
    #endregion

    #region DashScope 委托基类
    [Theory]
    [DisplayName("DashScope_委托基类_家族模型能力正确")]
    [InlineData("qwen3.8-max", true, true, true)]
    [InlineData("qwen3.8-plus", true, true, true)]
    [InlineData("deepseek-v4-pro", true, false, true)]
    [InlineData("qwen-omni-turbo", false, true, false)]
    public void DashScope_DelegatesToFamily(String modelId, Boolean expectThinking, Boolean expectVision, Boolean expectFunction)
    {
        var client = new DashScopeChatClient(new AiClientOptions { Endpoint = "https://dashscope.aliyuncs.com" });
        var caps = client.InferModelCapabilities(modelId);
        Assert.NotNull(caps);
        Assert.Equal(expectThinking, caps!.SupportThinking);
        Assert.Equal(expectVision, caps.SupportVision);
        Assert.Equal(expectFunction, caps.SupportFunction);
    }

    [Fact]
    [DisplayName("DashScope_媒体家族_语音合成")]
    public void DashScope_MediaFamily_Speech()
    {
        var client = new DashScopeChatClient(new AiClientOptions { Endpoint = "https://dashscope.aliyuncs.com" });
        var caps = client.InferModelCapabilities("qwen3-tts-flash");
        Assert.NotNull(caps);
        Assert.True(caps!.SupportSpeech);
        Assert.False(caps.SupportThinking);
    }
    #endregion

    #region 规则覆盖语义
    [Theory]
    [DisplayName("规则覆盖_后规则覆盖先规则")]
    [InlineData("qwen3-coder-plus", false, false)]      // qwen3* 思考被 coder 排除，且点号规则避免误判视觉
    [InlineData("qwen3-235b-a22b-instruct-2507", false, false)]
    [InlineData("qwen3-235b-a22b-thinking-2507", true, false)]
    [InlineData("qwen2.5-72b-instruct", false, false)]
    [InlineData("qwen-long", false, false)]
    [InlineData("qwen-vl-max", false, true)]            // vl 视觉不受 qwen3.*-max 规则影响
    public void RuleOverride_LaterWins(String modelId, Boolean expectThinking, Boolean expectVision)
    {
        var caps = ModelFamilyRegistry.Match(modelId);
        Assert.NotNull(caps);
        Assert.Equal(expectThinking, caps!.SupportThinking);
        Assert.Equal(expectVision, caps.SupportVision);
    }

    [Fact]
    [DisplayName("未知模型_家族未命中_返回null")]
    public void UnknownModel_ReturnsNull()
    {
        Assert.Null(ModelFamilyRegistry.Match("totally-unknown-model-xyz"));
        Assert.Null(ModelFamilyRegistry.Match(null));
    }
    #endregion

    #region 注册表
    [Fact]
    [DisplayName("注册表_内置家族已注册")]
    public void Registry_HasBuiltinFamilies()
    {
        Assert.NotNull(ModelFamilyRegistry.Find("qwen"));
        Assert.NotNull(ModelFamilyRegistry.Find("deepseek"));
        Assert.NotNull(ModelFamilyRegistry.Find("qwen-media"));
        Assert.NotNull(ModelFamilyRegistry.Find("qwq"));
        Assert.NotNull(ModelFamilyRegistry.Find("qvq"));
        Assert.Null(ModelFamilyRegistry.Find("nope"));
    }

    [Fact]
    [DisplayName("注册表_同名家族后注册原位替换")]
    public void Registry_ReRegister_OverridesInPlace()
    {
        var original = ModelFamilyRegistry.Find("deepseek");
        Assert.NotNull(original);

        var family = new ModelFamily("deepseek", "deepseek*")
        {
            Rules = [new ModelCapabilityRule { Pattern = "deepseek*", Thinking = false }],
        };
        ModelFamilyRegistry.Register(family);

        // 同名家族替换后按新规则推断
        var caps = ModelFamilyRegistry.Match("deepseek-v4-pro");
        Assert.NotNull(caps);
        Assert.False(caps!.SupportThinking);

        // 恢复内置家族原实例，避免影响其他测试
        ModelFamilyRegistry.Register(original!);
    }
    #endregion

    #region 新增 12 家族（hunyuan/glm/gpt/doubao/minimax/kimi/ernie/spark/grok/mistral/llama/gemma）
    [Fact]
    [DisplayName("注册表_新增12家族已注册")]
    public void Registry_HasNewFamilies()
    {
        foreach (var name in new[] { "hunyuan", "glm", "gpt", "doubao", "minimax", "kimi", "ernie", "spark", "grok", "step", "mimo", "mistral", "llama", "gemma" })
            Assert.NotNull(ModelFamilyRegistry.Find(name));
    }

    [Theory]
    [DisplayName("Hunyuan家族_能力推断")]
    [InlineData("hy3", true, true, false, 262_144)]
    [InlineData("hy4", true, true, true, 1_048_576)]
    [InlineData("hy4-flash", true, true, true, 1_048_576)]
    [InlineData("hunyuan-t1", true, true, true, 262_144)]
    [InlineData("hunyuan-turbo", true, true, true, 131_072)]
    [InlineData("hunyuan-pro", false, true, true, 131_072)]
    [InlineData("hunyuan-lite", false, false, false, 32_768)]
    public void Hunyuan_InferCapabilities(String modelId, Boolean expectThink, Boolean expectFunc, Boolean expectVision, Int32 expectContext)
    {
        var caps = ModelFamilyRegistry.Match(modelId);
        Assert.NotNull(caps);
        Assert.Equal(expectThink, caps!.SupportThinking);
        Assert.Equal(expectFunc, caps.SupportFunction);
        Assert.Equal(expectVision, caps.SupportVision);
        Assert.Equal(expectContext, caps.ContextLength);
    }

    [Fact]
    [DisplayName("Hunyuan_hy3_思考多档_家族不含价格")]
    public void Hunyuan_Hy3_EffortsOnly()
    {
        var caps = ModelFamilyRegistry.Match("hy3");
        Assert.NotNull(caps);
        Assert.Equal("no_think,low,high", caps!.ReasoningEfforts);
        Assert.Null(caps.Pricing);
    }

    [Theory]
    [DisplayName("GLM家族_能力推断")]
    [InlineData("glm-5.2", true, true, true, 1_048_576)]     // 5.x 主档 1M（2026-Q3 官方）
    [InlineData("glm-5.3-flash", true, true, true, 1_048_576)]   // 5.3 Flash 原生多模态且始终思考
    [InlineData("glm-5.3-flashx", true, true, true, 1_048_576)]
    [InlineData("glm-4.7", true, true, true, 262_144)]
    [InlineData("glm-4.7-flash", false, true, false, 200_704)]   // flash 快速档 200K 不思考
    [InlineData("glm-4.6", true, true, true, 131_072)]
    [InlineData("glm-4.6v", false, true, true, 131_072)]     // v 视觉版不思考
    [InlineData("glm-4.5v", false, true, true, 65_536)]      // 4.5v 视觉 64K 不思考
    [InlineData("glm-4", true, true, true, 131_072)]
    [InlineData("glm-4v-plus", false, true, true, 8_192)]
    [InlineData("glm-4-flash", false, false, false, 131_072)]
    [InlineData("glm-4-alltools", false, true, false, 131_072)]
    public void Glm_InferCapabilities(String modelId, Boolean expectThink, Boolean expectFunc, Boolean expectVision, Int32 expectContext)
    {
        var caps = ModelFamilyRegistry.Match(modelId);
        Assert.NotNull(caps);
        Assert.Equal(expectThink, caps!.SupportThinking);
        Assert.Equal(expectFunc, caps.SupportFunction);
        Assert.Equal(expectVision, caps.SupportVision);
        Assert.Equal(expectContext, caps.ContextLength);
    }

    [Fact]
    [DisplayName("GLM_cogview图像_家族不含价格_平台价走注册")]
    public void Glm_CogViewImage_NoFamilyPricing()
    {
        // cogview 文生图：不支持工具
        var cog = ModelFamilyRegistry.Match("cogview-3");
        Assert.NotNull(cog);
        Assert.True(cog!.SupportImage);
        Assert.False(cog.SupportFunction);
        // glm-5.x 家族只提供特性（思考+视觉），不含价格
        var g5 = ModelFamilyRegistry.Match("glm-5.3");
        Assert.NotNull(g5);
        Assert.True(g5!.SupportThinking);
        Assert.True(g5.SupportVision);
        Assert.Null(g5.Pricing);
        // DashScope 托管价 8/28 由 [AiClientModel] 精确注册承载（描述符层）
        var info = AiClientRegistry.Default.GetDescriptor("DashScope")!.FindModelInfo("glm-5.3");
        Assert.NotNull(info);
        Assert.Equal(8m, info!.Pricing!.InputPrice);
    }

    [Theory]
    [DisplayName("GPT家族_对话模型能力推断")]
    [InlineData("gpt-5.6", true, true, true, 1_050_000)]
    [InlineData("gpt-6-astra", true, true, true, 1_050_000)]
    [InlineData("gpt-6.1-sol", true, true, true, 1_050_000)]
    [InlineData("gpt-5.4-mini", true, true, true, 400_000)]
    [InlineData("gpt-5-mini", true, true, true, 400_000)]
    [InlineData("gpt-4.1", false, true, true, 1_048_576)]
    [InlineData("gpt-4o", false, true, true, 131_072)]
    [InlineData("gpt-4o-mini", false, true, true, 131_072)]
    [InlineData("gpt-4-turbo", false, true, false, 128_000)]
    [InlineData("gpt-4", false, true, false, 8_192)]
    [InlineData("gpt-3.5-turbo", false, true, false, 16_385)]
    [InlineData("o4-mini", true, true, true, 200_000)]
    [InlineData("o3-mini", true, true, false, 200_000)]
    [InlineData("gpt-oss-120b", false, true, false, 131_072)]   // 版本阈值规则不得误判开源模型
    public void Gpt_ChatCapabilities(String modelId, Boolean expectThink, Boolean expectFunc, Boolean expectVision, Int32 expectContext)
    {
        var caps = ModelFamilyRegistry.Match(modelId);
        Assert.NotNull(caps);
        Assert.Equal(expectThink, caps!.SupportThinking);
        Assert.Equal(expectFunc, caps.SupportFunction);
        Assert.Equal(expectVision, caps.SupportVision);
        Assert.Equal(expectContext, caps.ContextLength);
    }

    [Theory]
    [DisplayName("GPT家族_gpt-5.6/5.4推理强度包含none")]
    [InlineData("gpt-5.6")]
    [InlineData("gpt-5.4-mini")]
    [InlineData("gpt-5.5")]
    public void Gpt_Efforts_IncludeNone(String modelId)
    {
        var caps = ModelFamilyRegistry.Match(modelId);
        Assert.NotNull(caps);
        Assert.Contains("none", caps!.ReasoningEfforts!.Split(','));
    }

    [Theory]
    [DisplayName("GPT家族_媒体子模型能力不丢失")]
    [InlineData("gpt-4o-audio", false, false, false, true, true)]        // 实时音频：输入+输出
    [InlineData("gpt-audio-1.5", false, false, false, true, true)]       // gpt-audio 替代型号
    [InlineData("gpt-realtime-2.1-mini", false, false, false, true, true)] // Realtime：语音输出（tts-1 的官方替代）
    [InlineData("gpt-4o-mini-tts", false, false, false, false, true)]    // 语音合成
    [InlineData("gpt-transcribe", false, false, false, true, false)]     // 语音识别（whisper-1 的官方替代）
    [InlineData("gpt-live-transcribe", false, false, false, true, false)] // 实时语音识别
    [InlineData("gpt-4o-transcribe", false, false, false, true, false)]  // 语音识别
    [InlineData("gpt-image-1", false, false, false, false, false)]       // 文生图（SupportImage 单独断言）
    public void Gpt_MediaModels_Capabilities(String modelId, Boolean expectThink, Boolean expectFunc, Boolean expectVision, Boolean expectAudio, Boolean expectSpeech)
    {
        var caps = ModelFamilyRegistry.Match(modelId);
        Assert.NotNull(caps);
        Assert.Equal(expectThink, caps!.SupportThinking);
        Assert.Equal(expectFunc, caps.SupportFunction);
        Assert.Equal(expectVision, caps.SupportVision);
        Assert.Equal(expectAudio, caps.SupportAudio);
        Assert.Equal(expectSpeech, caps.SupportSpeech);
        // 文生图：仅 gpt-image* 为 true
        Assert.Equal(modelId.StartsWith("gpt-image", StringComparison.OrdinalIgnoreCase), caps.SupportImage);
    }

    [Fact]
    [DisplayName("GPT家族_推理强度_价格走服务商层探测")]
    public void Gpt_ReasoningEffortsAndPricing()
    {
        // 家族只提供特性（含推理强度），不含价格
        var g56 = ModelFamilyRegistry.Match("gpt-5.6");
        Assert.NotNull(g56);
        Assert.Equal("none,low,medium,high,xhigh,max", g56!.ReasoningEfforts);
        Assert.Null(g56.Pricing);

        // 服务商层（OpenAI 兼容基类）在家族特性上补充通用价格探测
        var client = new OpenAIClientBase(new AiClientOptions { Endpoint = "https://example.com/v1" });
        // GPT-5.6 Sol 促销于 2026-11-30 结束，恢复 5/0.5/30 标准价（×6.9）
        var g56Price = client.InferModelCapabilities("gpt-5.6");
        Assert.NotNull(g56Price);
        Assert.Equal(34.5m, g56Price!.Pricing!.InputPrice);
        Assert.Equal(207m, g56Price.Pricing.OutputPrice);
        Assert.Equal(3.45m, g56Price.Pricing.CachedInputPrice);
        // GPT-5.5/5.4 系列：官方未提供缓存写价格，CacheCreation 为 0
        var g55 = client.InferModelCapabilities("gpt-5.5");
        Assert.NotNull(g55);
        Assert.Equal(34.5m, g55!.Pricing!.InputPrice);
        Assert.Equal(207m, g55.Pricing.OutputPrice);
        Assert.Equal(0m, g55.Pricing.CacheCreationPrice);
        var g54mini = client.InferModelCapabilities("gpt-5.4-mini");
        Assert.NotNull(g54mini);
        Assert.Equal(5.175m, g54mini!.Pricing!.InputPrice);
        Assert.Equal(31.05m, g54mini.Pricing.OutputPrice);
        // Gemini 4 Carbon/Argon 自 2026-12-01 起为 4/0.2/20 标准价（×6.9）
        var gemini4 = client.InferModelCapabilities("gemini-4-carbon");
        Assert.NotNull(gemini4);
        Assert.Equal(27.6m, gemini4!.Pricing!.InputPrice);
        Assert.Equal(138m, gemini4.Pricing.OutputPrice);
        // Step 5 缓存命中价自 2026-10-14 起为 0.70
        var step5 = client.InferModelCapabilities("step-5");
        Assert.NotNull(step5);
        Assert.Equal(0.7m, step5!.Pricing!.CachedInputPrice);
        var o3 = client.InferModelCapabilities("o3-mini");
        Assert.NotNull(o3);
        Assert.True(o3!.SupportThinking);
        Assert.False(o3.SupportVision);
        Assert.Equal(200_000, o3.ContextLength);
        Assert.Equal("low,medium,high", o3.ReasoningEfforts);
        Assert.Equal(7.59m, o3.Pricing!.InputPrice);
        Assert.Equal(30.36m, o3.Pricing!.OutputPrice);
        Assert.Equal(3.795m, o3.Pricing!.CachedInputPrice);
        // gpt-4o-audio 音频能力不因家族化而丢失，价格由服务商层探测（gpt-4o 档）
        var audio = client.InferModelCapabilities("gpt-4o-audio");
        Assert.NotNull(audio);
        Assert.True(audio!.SupportAudio);
        Assert.True(audio.SupportSpeech);
        Assert.False(audio.SupportFunction);
        Assert.Equal(17.25m, audio.Pricing!.InputPrice);
        // 非 gpt 前缀媒体模型仍走基类通用兜底（无探测价则为 null）
        var sora = client.InferModelCapabilities("sora-2");
        Assert.NotNull(sora);
        Assert.True(sora!.SupportVideo);
        Assert.False(sora.SupportFunction);
        Assert.Null(sora.Pricing);

        // 2026-11 新旗舰：GPT-6.1 Sol / Claude Opus 5.5 / Grok 4.7 的家族能力与服务商探测价
        var gpt6 = client.InferModelCapabilities("gpt-6.1-sol");
        Assert.NotNull(gpt6);
        Assert.True(gpt6!.SupportThinking);
        Assert.True(gpt6.SupportVision);
        Assert.Equal(1_050_000, gpt6.ContextLength);
        Assert.Equal("low,medium,high,xhigh,max", gpt6.ReasoningEfforts);
        Assert.Equal(13.8m, gpt6.Pricing!.InputPrice);
        Assert.Equal(69m, gpt6.Pricing.OutputPrice);

        var claude55 = client.InferModelCapabilities("claude-opus-5.5");
        Assert.NotNull(claude55);
        Assert.Equal(1_000_000, claude55!.ContextLength);
        Assert.Equal("low,medium,high,xhigh,max", claude55.ReasoningEfforts);
        Assert.Equal(27.6m, claude55.Pricing!.InputPrice);
        Assert.Equal(138m, claude55.Pricing.OutputPrice);

        var grok47 = client.InferModelCapabilities("grok-4.7");
        Assert.NotNull(grok47);
        Assert.Equal(500_000, grok47!.ContextLength);
        Assert.Equal("low,medium,high,xhigh", grok47.ReasoningEfforts);
        Assert.Equal(13.8m, grok47.Pricing!.InputPrice);
        Assert.Equal(41.4m, grok47.Pricing.OutputPrice);
    }

    [Fact]
    [DisplayName("内置兼容服务商_旗舰模型注册与探测价格")]
    public void BuiltinProvider_FlagshipPricing()
    {
        var client = new OpenAIClientBase(new AiClientOptions { Endpoint = "https://example.com/v1" });

        var doubao = client.InferModelCapabilities("doubao-seed-2.1-pro");
        Assert.NotNull(doubao);
        Assert.Equal(6m, doubao!.Pricing!.InputPrice);
        Assert.Equal(30m, doubao.Pricing.OutputPrice);
        Assert.Equal(1.2m, doubao.Pricing.CachedInputPrice);

        var spark = client.InferModelCapabilities("spark-x2.6");
        Assert.NotNull(spark);
        Assert.Equal(0.9m, spark!.Pricing!.InputPrice);
        Assert.Equal(3.6m, spark.Pricing.OutputPrice);
        Assert.Equal(0.08m, spark.Pricing.CachedInputPrice);

        var mini = client.InferModelCapabilities("minimax-m3.1-flash");
        Assert.NotNull(mini);
        Assert.Equal(1m, mini!.Pricing!.InputPrice);
        Assert.Equal(4m, mini.Pricing.OutputPrice);

        var evolving = client.InferModelCapabilities("doubao-seed-evolving");
        Assert.NotNull(evolving);
        Assert.Equal(3m, evolving!.Pricing!.InputPrice);
        Assert.Equal(15m, evolving.Pricing.OutputPrice);
        Assert.Equal(0.15m, evolving.Pricing.CachedInputPrice);

        var ernieFlash = client.InferModelCapabilities("ernie-5.5-flash-preview");
        Assert.NotNull(ernieFlash);
        Assert.Equal(0.8m, ernieFlash!.Pricing!.InputPrice);
        Assert.Equal(3.2m, ernieFlash.Pricing.OutputPrice);
        Assert.Equal(0.08m, ernieFlash.Pricing.CachedInputPrice);

        var ernieLight = client.InferModelCapabilities("ernie-light-dt-1.0");
        Assert.NotNull(ernieLight);
        Assert.Equal(8m, ernieLight!.Pricing!.InputPrice);
        Assert.Equal(28m, ernieLight.Pricing.OutputPrice);
        Assert.Equal(0.8m, ernieLight.Pricing.CachedInputPrice);

        // [AiClientModel] 精确注册：显示名、最大输出与四档价格
        var volc = AiClientRegistry.Default.GetDescriptor("VolcEngine");
        Assert.NotNull(volc);
        var info = volc!.FindModelInfo("doubao-seed-2-1-pro-260915");
        Assert.NotNull(info);
        Assert.Equal(6m, info!.Pricing!.InputPrice);
        Assert.Equal(30m, info.Pricing.OutputPrice);
        Assert.Equal(262144, info.MaxOutputTokens);
    }

    [Fact]
    [DisplayName("2026-12新模型与GPT缓存写价格_官方对齐")]
    public void December2026_NewModels_And_CacheWritePricing()
    {
        var client = new OpenAIClientBase(new AiClientOptions { Endpoint = "https://example.com/v1" });

        // GPT-6.3 Astra 短上下文标准价 8/0.4/10/40 USD（×6.9）；30 分钟缓存写 10 USD
        var gpt63 = client.InferModelCapabilities("gpt-6.3-astra");
        Assert.NotNull(gpt63);
        Assert.True(gpt63!.SupportThinking);
        Assert.True(gpt63.SupportVision);
        Assert.Equal(1_050_000, gpt63.ContextLength);
        Assert.Equal(55.2m, gpt63.Pricing!.InputPrice);
        Assert.Equal(276m, gpt63.Pricing.OutputPrice);
        Assert.Equal(2.76m, gpt63.Pricing.CachedInputPrice);
        Assert.Equal(69m, gpt63.Pricing.CacheCreationPrice);
        var openai = AiClientRegistry.Default.GetDescriptor("OpenAI");
        Assert.NotNull(openai);
        var gpt63Info = openai!.FindModelInfo("gpt-6.3-astra");
        Assert.NotNull(gpt63Info);
        Assert.Equal(69m, gpt63Info!.Pricing!.CacheCreationPrice);

        // GPT-6 家族补齐 30 分钟缓存写价格（输入价的 1.25 倍）
        Assert.Equal(86.25m, client.InferModelCapabilities("gpt-6-astra")!.Pricing!.CacheCreationPrice);
        Assert.Equal(17.25m, client.InferModelCapabilities("gpt-6.1-sol")!.Pricing!.CacheCreationPrice);
        Assert.Equal(8.625m, client.InferModelCapabilities("gpt-6.1-terra")!.Pricing!.CacheCreationPrice);
        Assert.Equal(0.8625m, client.InferModelCapabilities("gpt-6-luna")!.Pricing!.CacheCreationPrice);
        // Grok 4.5 的缓存命中价为 0.30 USD（4.6/4.7 为 0.50）
        Assert.Equal(2.07m, client.InferModelCapabilities("grok-4.5")!.Pricing!.CachedInputPrice);
        // o3 已降至 2/0.5/8 USD；o1 缓存命中 7.5 USD（×6.9）
        Assert.Equal(13.8m, client.InferModelCapabilities("o3")!.Pricing!.InputPrice);
        Assert.Equal(51.75m, client.InferModelCapabilities("o1")!.Pricing!.CachedInputPrice);

        // GLM-5.4：与 GLM-5.3 同价 8/28、缓存 2
        var glm54 = client.InferModelCapabilities("glm-5.4");
        Assert.NotNull(glm54);
        Assert.Equal(8m, glm54!.Pricing!.InputPrice);
        Assert.Equal(28m, glm54.Pricing.OutputPrice);
        Assert.Equal(2m, glm54.Pricing.CachedInputPrice);
        var zhipu = AiClientRegistry.Default.GetDescriptor("Zhipu");
        Assert.NotNull(zhipu);
        var glm54Info = zhipu!.FindModelInfo("glm-5.4");
        Assert.NotNull(glm54Info);
        Assert.Equal(8m, glm54Info!.Pricing!.InputPrice);

        // MiniMax M4 / M4 Highspeed：5/20/0.3、10/40/0.6
        var m4 = client.InferModelCapabilities("MiniMax-M4");
        Assert.NotNull(m4);
        Assert.Equal(5m, m4!.Pricing!.InputPrice);
        Assert.Equal(20m, m4.Pricing.OutputPrice);
        Assert.Equal(0.3m, m4.Pricing.CachedInputPrice);
        var m4Highspeed = client.InferModelCapabilities("MiniMax-M4-Highspeed");
        Assert.NotNull(m4Highspeed);
        Assert.Equal(10m, m4Highspeed!.Pricing!.InputPrice);
        Assert.Equal(40m, m4Highspeed.Pricing.OutputPrice);
        Assert.Equal(0.6m, m4Highspeed.Pricing.CachedInputPrice);

        // 混元 Hy4：限时五折延至 2027-03-31，当前 3/9/0.15；Hy4.1 flash（hy4-flash）0.5/2/0.02
        var hy4 = client.InferModelCapabilities("hy4");
        Assert.NotNull(hy4);
        Assert.Equal(3m, hy4!.Pricing!.InputPrice);
        Assert.Equal(9m, hy4.Pricing.OutputPrice);
        Assert.Equal(0.15m, hy4.Pricing.CachedInputPrice);
        var hy4Flash = client.InferModelCapabilities("hy4-flash");
        Assert.NotNull(hy4Flash);
        Assert.Equal(0.5m, hy4Flash!.Pricing!.InputPrice);
        Assert.Equal(0.02m, hy4Flash.Pricing.CachedInputPrice);

        // Kimi K3.2 Flash：2/8/0.04，5 分钟缓存写 2
        var kimiFlash = client.InferModelCapabilities("kimi-k3.2-flash");
        Assert.NotNull(kimiFlash);
        Assert.Equal(2m, kimiFlash!.Pricing!.InputPrice);
        Assert.Equal(8m, kimiFlash.Pricing.OutputPrice);
        Assert.Equal(0.04m, kimiFlash.Pricing.CachedInputPrice);
        Assert.Equal(2m, kimiFlash.Pricing.CacheCreationPrice);
        var moonshot = AiClientRegistry.Default.GetDescriptor("Moonshot");
        Assert.NotNull(moonshot);
        var kimiFlashInfo = moonshot!.FindModelInfo("kimi-k3.2-flash");
        Assert.NotNull(kimiFlashInfo);
        Assert.Equal(2m, kimiFlashInfo!.Pricing!.InputPrice);

        // 豆包 Seed 2.2 Turbo：3/15/0.15
        var seed22 = client.InferModelCapabilities("doubao-seed-2-2-turbo-261215");
        Assert.NotNull(seed22);
        Assert.Equal(3m, seed22!.Pricing!.InputPrice);
        Assert.Equal(15m, seed22.Pricing.OutputPrice);
        Assert.Equal(0.15m, seed22.Pricing.CachedInputPrice);

        // Gemini 4 Neon：3/15/0.15 USD（×6.9）
        var gemini = AiClientRegistry.Default.GetDescriptor("Gemini");
        Assert.NotNull(gemini);
        var neon = gemini!.FindModelInfo("gemini-4-neon");
        Assert.NotNull(neon);
        Assert.Equal(20.7m, neon!.Pricing!.InputPrice);
        Assert.Equal(103.5m, neon.Pricing.OutputPrice);
        Assert.Equal(1.035m, neon.Pricing.CachedInputPrice);
        Assert.Equal(20.7m, client.InferModelCapabilities("gemini-4-neon")!.Pricing!.InputPrice);

        // Gemini Helium：Hydrogen 后继，同价 1.5/7.5/0.075 USD（×6.9）；临时别名 gemini-4-helium 同样探测
        var helium = gemini.FindModelInfo("gemini-helium");
        Assert.NotNull(helium);
        Assert.Equal(10.35m, helium!.Pricing!.InputPrice);
        Assert.Equal(51.75m, helium.Pricing.OutputPrice);
        Assert.Equal(0.5175m, helium.Pricing.CachedInputPrice);
        Assert.Equal(10.35m, client.InferModelCapabilities("gemini-4-helium")!.Pricing!.InputPrice);

        // Step 5 正式版：与预览版同价 7/20/0.7
        var stepfun = AiClientRegistry.Default.GetDescriptor("Stepfun");
        Assert.NotNull(stepfun);
        var step5 = stepfun!.FindModelInfo("step-5");
        Assert.NotNull(step5);
        Assert.Equal(7m, step5!.Pricing!.InputPrice);
        Assert.Equal(20m, step5.Pricing.OutputPrice);
        Assert.Equal(0.7m, step5.Pricing.CachedInputPrice);
        Assert.Equal(64000, step5.MaxOutputTokens);
    }

    [Fact]
    [DisplayName("DashScope_2026-12价格核对_缓存多模态与检索模型")]
    public void DashScope_December2026_Pricing()
    {
        var descriptor = AiClientRegistry.Default.GetDescriptor("DashScope");
        Assert.NotNull(descriptor);
        var d = descriptor!;

        var flash = d.FindModelInfo("qwen3.8-flash");
        Assert.NotNull(flash);
        Assert.Equal(0.1m, flash!.Pricing!.CachedInputPrice);
        Assert.Equal(1.25m, flash.Pricing.CacheCreationPrice);

        var qwen435 = d.FindModelInfo("qwen4-35b-a3b");
        Assert.NotNull(qwen435);
        Assert.Equal(0.4m, qwen435!.Pricing!.InputPrice);
        Assert.Equal(2.4m, qwen435.Pricing.OutputPrice);
        Assert.Equal(0.02m, qwen435.Pricing.CachedInputPrice);
        Assert.Equal(0.5m, qwen435.Pricing.CacheCreationPrice);

        var omni = d.FindModelInfo("qwen3.8-omni-flash");
        Assert.NotNull(omni);
        Assert.Equal(0.1m, omni!.Pricing!.CachedInputPrice);

        // qwen3.5-omni 的通用输出价取文本输出；音频输入/输出为分项价，且不支持缓存
        var omniPlus = d.FindModelInfo("qwen3.5-omni-plus");
        Assert.NotNull(omniPlus);
        Assert.Equal(40m, omniPlus!.Pricing!.OutputPrice);
        Assert.Equal(0m, omniPlus.Pricing.CachedInputPrice);
        var omniFlash = d.FindModelInfo("qwen3.5-omni-flash");
        Assert.NotNull(omniFlash);
        Assert.Equal(13.3m, omniFlash!.Pricing!.OutputPrice);
        Assert.Equal(0m, omniFlash.Pricing.CachedInputPrice);

        // 百炼平台价：GLM-5.3 Prime 为 16/56/4（与 Zhipu 国际站 USD×6.9 不同）
        var prime = d.FindModelInfo("glm-5.3-prime");
        Assert.NotNull(prime);
        Assert.Equal(16m, prime!.Pricing!.InputPrice);
        Assert.Equal(56m, prime.Pricing.OutputPrice);
        Assert.Equal(4m, prime.Pricing.CachedInputPrice);

        var dsFlash = d.FindModelInfo("deepseek-v4.1-flash");
        Assert.NotNull(dsFlash);
        Assert.Equal(0.04m, dsFlash!.Pricing!.CachedInputPrice);

        var mimo = d.FindModelInfo("xiaomi/mimo-v2.6-pro-ultraspeed");
        Assert.NotNull(mimo);
        Assert.Equal(30m, mimo!.Pricing!.InputPrice);
        Assert.Equal(60m, mimo.Pricing.OutputPrice);
        Assert.Equal(0.25m, mimo.Pricing.CachedInputPrice);

        var step = d.FindModelInfo("stepfun/step-5-preview");
        Assert.NotNull(step);
        Assert.Equal(0.35m, step!.Pricing!.CachedInputPrice);

        var glm54 = d.FindModelInfo("glm-5.4");
        Assert.NotNull(glm54);
        Assert.Equal(8m, glm54!.Pricing!.InputPrice);
        var hostedGlm54 = d.FindModelInfo("ZHIPU/GLM-5.4");
        Assert.NotNull(hostedGlm54);
        Assert.Equal(8m, hostedGlm54!.Pricing!.InputPrice);
        var m4 = d.FindModelInfo("MiniMax/MiniMax-M4");
        Assert.NotNull(m4);
        Assert.Equal(5m, m4!.Pricing!.InputPrice);
        Assert.Equal(0.3m, m4.Pricing.CachedInputPrice);
        var step5 = d.FindModelInfo("stepfun/step-5");
        Assert.NotNull(step5);
        Assert.Equal(0.7m, step5!.Pricing!.CachedInputPrice);

        // TTS 按千字符：0.8 元/万字符 = 0.08 元/千字符
        var tts = d.FindModelInfo("qwen3-tts-flash");
        Assert.NotNull(tts);
        Assert.Equal(0.08m, tts!.Pricing!.InputPrice);

        // 嵌入/重排序官方价
        var vlEmbed = d.FindModelInfo("qwen3-vl-embedding");
        Assert.NotNull(vlEmbed);
        Assert.Equal(0.7m, vlEmbed!.Pricing!.InputPrice);
        foreach (var id in new[] { "qwen3-rerank", "qwen3.7-text-rerank", "qwen3-vl-rerank" })
        {
            var rerank = d.FindModelInfo(id);
            Assert.NotNull(rerank);
            Assert.Equal(0.5m, rerank!.Pricing!.InputPrice);
        }
    }

    [Theory]
    [DisplayName("Doubao家族_能力推断")]
    [InlineData("doubao-seed-1.6", true, true, true, 262_144)]
    [InlineData("doubao-seed-1.6-thinking", true, true, true, 262_144)]
    [InlineData("doubao-seed-evolving", true, true, true, 1_048_576)]
    [InlineData("doubao-seed-2.1-pro", true, true, true, 1_048_576)]
    [InlineData("doubao-seed-2.1-turbo", true, true, true, 262_144)]
    [InlineData("doubao-1.5-pro-32k", true, true, true, 32_768)]
    [InlineData("doubao-1.5-vision-pro-32k", true, true, true, 32_768)]
    [InlineData("doubao-1.5-lite-32k", false, false, false, 32_768)]
    public void Doubao_InferCapabilities(String modelId, Boolean expectThink, Boolean expectFunc, Boolean expectVision, Int32 expectContext)
    {
        var caps = ModelFamilyRegistry.Match(modelId);
        Assert.NotNull(caps);
        Assert.Equal(expectThink, caps!.SupportThinking);
        Assert.Equal(expectFunc, caps.SupportFunction);
        Assert.Equal(expectVision, caps.SupportVision);
        Assert.Equal(expectContext, caps.ContextLength);
    }

    [Theory]
    [DisplayName("MiniMax家族_能力推断_含斜杠ID")]
    [InlineData("MiniMax-M2.5", true, true, false, 196_608)]
    [InlineData("MiniMax-M3", true, true, true, 1_048_576)]         // M3 1M（2026 旗舰）
    [InlineData("MiniMax-M3.1-Flash", true, true, true, 1_048_576)]
    [InlineData("MiniMax/MiniMax-M3.1-Flash", true, true, true, 1_048_576)]
    [InlineData("MiniMax/MiniMax-M3", true, true, true, 1_048_576)] // DashScope 托管斜杠前缀
    [InlineData("MiniMax-Text-01", false, true, false, 1_048_576)]
    [InlineData("abab6.5s-chat", false, true, false, 32_768)]
    public void MiniMax_InferCapabilities(String modelId, Boolean expectThink, Boolean expectFunc, Boolean expectVision, Int32 expectContext)
    {
        var caps = ModelFamilyRegistry.Match(modelId);
        Assert.NotNull(caps);
        Assert.Equal(expectThink, caps!.SupportThinking);
        Assert.Equal(expectFunc, caps.SupportFunction);
        Assert.Equal(expectVision, caps.SupportVision);
        Assert.Equal(expectContext, caps.ContextLength);
    }

    [Fact]
    [DisplayName("MiniMax_斜杠ID_glob多备选匹配")]
    public void MiniMax_SlashId_GlobMatch()
    {
        Assert.True(ModelFamily.GlobMatch("minimax*/minimax-m3*", "MiniMax/MiniMax-M3"));
        Assert.False(ModelFamily.GlobMatch("minimax-m3*", "MiniMax/MiniMax-M3"));
    }

    [Theory]
    [DisplayName("Kimi家族_能力推断")]
    [InlineData("kimi-k3", true, true, true, 1_048_576)]   // K3 1M（2026 旗舰）
    [InlineData("kimi-k3.1-pro", true, true, true, 1_048_576)]
    [InlineData("kimi-k2.6", true, true, true, 262_144)]   // K2.x 多数支持视觉
    [InlineData("kimi-k2.7-code", true, true, true, 262_144)]
    [InlineData("kimi-k2-0905", true, true, false, 262_144)]  // 历史纯文本版特例
    [InlineData("kimi-k1.5", true, true, false, 131_072)]
    [InlineData("moonshot-v1-8k", false, true, false, 8_192)]
    [InlineData("moonshot-v1-32k", false, true, false, 32_768)]
    [InlineData("moonshot-v1-128k", false, true, false, 131_072)]
    public void Kimi_InferCapabilities(String modelId, Boolean expectThink, Boolean expectFunc, Boolean expectVision, Int32 expectContext)
    {
        var caps = ModelFamilyRegistry.Match(modelId);
        Assert.NotNull(caps);
        Assert.Equal(expectThink, caps!.SupportThinking);
        Assert.Equal(expectFunc, caps.SupportFunction);
        Assert.Equal(expectVision, caps.SupportVision);
        Assert.Equal(expectContext, caps.ContextLength);
    }

    [Theory]
    [DisplayName("文心/星火/Grok家族_能力推断")]
    [InlineData("ernie-5.1", true, true, false, 131_072)]      // 5.x 主档无视觉 128K
    [InlineData("ernie-5.5-flash-preview", true, true, false, 1_024_000)]
    [InlineData("ernie-4.5-turbo", true, true, true, 131_072)]
    [InlineData("ernie-4.5-turbo-vl", false, true, true, 32_768)] // -vl 视觉版不思考
    [InlineData("ernie-speed", false, false, false, 32_768)]
    [InlineData("spark-4.0-ultra", true, true, false, 131_072)]
    [InlineData("spark-x2.6", true, true, false, 1_048_576)]
    [InlineData("spark-3.5-max", false, false, false, 131_072)]
    [InlineData("grok-3", true, true, true, 131_072)]
    [InlineData("grok-3-mini", true, true, false, 131_072)]
    [InlineData("grok-4.7", true, true, true, 500_000)]
    [InlineData("grok-4.3", true, true, true, 1_048_576)]
    [InlineData("grok-2-vision", false, true, true, 32_768)]
    public void ErnieSparkGrok_InferCapabilities(String modelId, Boolean expectThink, Boolean expectFunc, Boolean expectVision, Int32 expectContext)
    {
        var caps = ModelFamilyRegistry.Match(modelId);
        Assert.NotNull(caps);
        Assert.Equal(expectThink, caps!.SupportThinking);
        Assert.Equal(expectFunc, caps.SupportFunction);
        Assert.Equal(expectVision, caps.SupportVision);
        Assert.Equal(expectContext, caps.ContextLength);
    }

    [Theory]
    [DisplayName("Step与MiMo新家族_能力推断")]
    [InlineData("step-5-preview", true, true, 1_000_000)]
    [InlineData("stepfun/step-5-preview", true, true, 1_000_000)]
    [InlineData("mimo-v2.6-pro", true, true, 1_048_576)]
    [InlineData("mimo-v2.6-pro-ultraspeed", true, true, 1_048_576)]
    [InlineData("xiaomi/mimo-v2.6-pro-ultraspeed", true, true, 1_048_576)]
    public void StepAndMiMo_InferCapabilities(String modelId, Boolean expectThink, Boolean expectVision, Int32 expectContext)
    {
        var caps = ModelFamilyRegistry.Match(modelId);
        Assert.NotNull(caps);
        Assert.Equal(expectThink, caps!.SupportThinking);
        Assert.True(caps.SupportFunction);
        Assert.Equal(expectVision, caps.SupportVision);
        Assert.Equal(expectContext, caps.ContextLength);
    }

    [Fact]
    [DisplayName("版本阈值规则_新主版本自动覆盖_旧版本不误伤")]
    public void VersionThresholdRules_CoverNewMajorVersions()
    {
        // 版本提取：首个数字串（含小数）
        Assert.Equal(3.8, ModelFamily.GetVersion("qwen3.8-max"));
        Assert.Equal(6.0, ModelFamily.GetVersion("gpt-6-astra"));
        Assert.Equal(0, ModelFamily.GetVersion("gpt-oss-120b")); // 120b 是参数量，不是版本
        Assert.Equal(5.5, ModelFamily.GetVersion("claude-opus-5.5"));
        Assert.Equal(4.0, ModelFamily.GetVersion("hy4"));
        Assert.Equal(0, ModelFamily.GetVersion("no-version-here"));
        Assert.Equal(0, ModelFamily.GetVersion("qwen-plus-2025-12-01")); // 日期后缀不参与版本阈值
        Assert.Equal(0, ModelFamily.GetVersion("qwen-72b-chat"));        // 参数量后缀不参与版本阈值
        Assert.Equal(3, ModelFamily.GetVersion("qwen3-235b-a22b"));      // 家族版本 3，参数量 235b/22b 被跳过

        // 未来主版本按阈值规则自动获得新能力：qwen5 → 1M/思考/视觉；gpt-7 → 1.05M/思考/视觉
        var qwen5 = ModelFamilyRegistry.Match("qwen5-max");
        Assert.NotNull(qwen5);
        Assert.Equal(1_048_576, qwen5!.ContextLength);
        Assert.True(qwen5.SupportThinking);
        Assert.True(qwen5.SupportVision);

        var gpt7 = ModelFamilyRegistry.Match("gpt-7-astra");
        Assert.NotNull(gpt7);
        Assert.Equal(1_050_000, gpt7!.ContextLength);
        Assert.True(gpt7.SupportThinking);
        Assert.True(gpt7.SupportVision);

        // 旧模型不误伤：qwen-plus 无版本号，仍走稳定版规则（1M 但思考）
        var qwenPlus = ModelFamilyRegistry.Match("qwen-plus");
        Assert.NotNull(qwenPlus);
        Assert.True(qwenPlus!.SupportThinking);
    }

    [Fact]
    [DisplayName("精简家族_默认能力_不误伤")]
    public void LeanFamilies_DefaultCapabilities()
    {
        // llama/gemma/mistral 默认支持工具、不思考
        foreach (var model in new[] { "llama-3.3-70b-versatile", "gemma2-9b-it", "mistral-large-latest" })
        {
            var caps = ModelFamilyRegistry.Match(model);
            Assert.NotNull(caps);
            Assert.False(caps!.SupportThinking);
            Assert.True(caps.SupportFunction);
        }
        Assert.Equal(131_072, ModelFamilyRegistry.Match("mistral-large-latest")!.ContextLength);
        Assert.Equal(131_072, ModelFamilyRegistry.Match("llama-3.3-70b-versatile")!.ContextLength);
        // mistral-embed 嵌入模型：不支持工具
        var embed = ModelFamilyRegistry.Match("mistral-embed");
        Assert.NotNull(embed);
        Assert.True(embed!.SupportEmbedding);
        Assert.False(embed.SupportFunction);
        // 锚定：非家族前缀不误伤
        Assert.Null(ModelFamilyRegistry.Match("text-embedding-3-large"));
        // claude/gemini 家族（Anthropic/Gemini 协议客户端）：全系思考 + 工具 + 视觉
        var claude = ModelFamilyRegistry.Match("claude-sonnet-4-6");
        Assert.NotNull(claude);
        Assert.True(claude!.SupportThinking);
        Assert.True(claude.SupportFunction);
        Assert.True(claude.SupportVision);
        Assert.Equal(1_000_000, claude.ContextLength);
        // opus-4-7 旗舰 1M
        Assert.Equal(1_000_000, ModelFamilyRegistry.Match("claude-opus-4-7")!.ContextLength);
        // opus-4-6 / sonnet-4-6 已升级到 1M
        Assert.Equal(1_000_000, ModelFamilyRegistry.Match("claude-opus-4-6")!.ContextLength);
        // Claude 5.x 全系 1M（Opus/Sonnet/Haiku 5.5、Fable 5.2）
        foreach (var id in new[] { "claude-opus-5.5", "claude-sonnet-5.5", "claude-haiku-5.5", "claude-fable-5.2" })
            Assert.Equal(1_000_000, ModelFamilyRegistry.Match(id)!.ContextLength);
        // gemini 全系 1M
        var gemini = ModelFamilyRegistry.Match("gemini-2.5-pro");
        Assert.NotNull(gemini);
        Assert.True(gemini!.SupportThinking);
        Assert.True(gemini.SupportFunction);
        Assert.True(gemini.SupportVision);
        Assert.Equal(1_048_576, gemini.ContextLength);
        Assert.Equal(1_048_576, ModelFamilyRegistry.Match("gemini-3.1-pro-preview")!.ContextLength);
    }
    #endregion

    #region 价格分层与跨平台（家族特性 / 服务商探测 / 平台注册）
    [Fact]
    [DisplayName("价格分层_家族无价_服务商探测与平台注册")]
    public void PricingLayering_FamilyNoPricing_ProbeVsProvider()
    {
        // 家族：只提供特性，不含价格
        var family = ModelFamilyRegistry.Match("deepseek-v4-pro");
        Assert.NotNull(family);
        Assert.True(family!.SupportThinking);
        Assert.Null(family.Pricing);

        // 服务商层通用探测：OpenAI 兼容基类按命名规律给 DeepSeek V4 Pro 官方基准价 9/27
        var client = new OpenAIClientBase(new AiClientOptions { Endpoint = "https://example.com/v1" });
        var probe = client.InferModelCapabilities("deepseek-v4-pro");
        Assert.NotNull(probe);
        Assert.Equal(9m, probe!.Pricing!.InputPrice);

        // 平台专属注册：DashScope [AiClientModel] 精确价 12/24（优先于服务商探测）
        var dashScope = AiClientRegistry.Default.GetDescriptor("DashScope");
        Assert.NotNull(dashScope);
        var info = dashScope!.FindModelInfo("deepseek-v4-pro");
        Assert.NotNull(info);
        Assert.Equal(12m, info!.Pricing!.InputPrice);
    }

    [Fact]
    [DisplayName("DashScope_第三方家族模型_预检删除后家族接管")]
    public void DashScope_ThirdPartyFamilies_DelegatedToFamily()
    {
        var client = new DashScopeChatClient(new AiClientOptions { Endpoint = "https://dashscope.aliyuncs.com" });
        // glm-5.3 未在 [AiClientModel]，由 glm 家族推断
        var glm = client.InferModelCapabilities("glm-5.3");
        Assert.NotNull(glm);
        Assert.True(glm!.SupportThinking);
        Assert.True(glm.SupportVision);
        Assert.Equal(1_048_576, glm.ContextLength);
        // kimi-k2.6 由 kimi 家族推断
        var kimi = client.InferModelCapabilities("kimi-k2.6");
        Assert.NotNull(kimi);
        Assert.True(kimi!.SupportThinking);
        Assert.Equal(262_144, kimi.ContextLength);
        // MiniMax/MiniMax-M3（斜杠 ID）由 minimax 家族推断
        var mini = client.InferModelCapabilities("MiniMax/MiniMax-M3");
        Assert.NotNull(mini);
        Assert.True(mini!.SupportThinking);
        Assert.True(mini.SupportVision);
        Assert.Equal(1_048_576, mini.ContextLength);
        // hunyuan/doubao 等经 OpenAI 兼容平台基类推断
        var hy = new OpenAIClientBase(new AiClientOptions { Endpoint = "https://example.com/v1" }).InferModelCapabilities("hunyuan-t1");
        Assert.NotNull(hy);
        Assert.True(hy!.SupportThinking);
        Assert.True(hy.SupportVision);
        var db = ModelFamilyRegistry.Match("doubao-seed-1.6");
        Assert.NotNull(db);
        Assert.True(db!.SupportThinking);
    }

    [Fact]
    [DisplayName("非OpenAI协议客户端_继承基类推断_家族生效")]
    public void NonOpenAI_Clients_InheritFamilyInference()
    {
        // Anthropic/Gemini/Bedrock 直接继承 AiClientBase，经基类默认 InferModelCapabilities 走全局家族规则（B-08）
        var anthropic = new AnthropicChatClient(new AiClientOptions { Endpoint = "https://api.anthropic.com" });
        var claude = anthropic.InferModelCapabilities("claude-sonnet-4-6");
        Assert.NotNull(claude);
        Assert.True(claude!.SupportThinking);
        Assert.True(claude.SupportFunction);
        Assert.True(claude.SupportVision);
        Assert.Equal(1_000_000, claude.ContextLength);
        // opus-4-7 旗舰 1M
        Assert.Equal(1_000_000, anthropic.InferModelCapabilities("claude-opus-4-7")!.ContextLength);

        var gemini = new GeminiChatClient(new AiClientOptions { Endpoint = "https://generativelanguage.googleapis.com" });
        var g = gemini.InferModelCapabilities("gemini-3-flash-preview");
        Assert.NotNull(g);
        Assert.True(g!.SupportThinking);
        Assert.True(g.SupportVision);
        Assert.Equal(1_048_576, g.ContextLength);
        // 未知模型落入基类通用启发式兜底，返回非空而非 null
        Assert.NotNull(anthropic.InferModelCapabilities("unknown-model-xyz"));
    }
    #endregion

    #region 分词词形匹配（非对话模型能力识别）
    [Theory]
    [DisplayName("分词词形_非对话模型_能力与价正确")]
    // 嵌入（词形 embed/embedding/embeddings，大小写不敏感）
    [InlineData("text-embedding-3-large", 1, 0.5)]
    [InlineData("text-embedding-v4", 1, 0.5)]
    [InlineData("embedding-v3", 1, 0.5)]
    [InlineData("mistral-embed", 1, 0.5)]
    [InlineData("TEXT-EMBEDDING-3", 1, 0.5)]
    // 重排序（词形 rerank/reranker/reranking）
    [InlineData("bge-reranker-v2", 2, 1)]
    [InlineData("qwen3-rerank", 2, 1)]
    // 语音合成（词形 tts，任意位置而非仅前缀）
    [InlineData("qwen3-tts-flash", 3, 0.2)]
    [InlineData("qwen-tts", 3, 0.2)]
    // 语音识别（词形 whisper）
    [InlineData("whisper-1", 4, 0.2)]
    public void OpenAI_NonChatWordInference(String modelId, Int32 kind, Double price)
    {
        var client = new OpenAIClientBase(new AiClientOptions { Endpoint = "https://example.com/v1" });
        var caps = client.InferModelCapabilities(modelId);
        Assert.NotNull(caps);
        Assert.False(caps!.SupportFunction);
        switch (kind)
        {
            case 1: Assert.True(caps.SupportEmbedding); break;
            case 2: Assert.True(caps.SupportRerank); break;
            case 3: Assert.True(caps.SupportSpeech); break;
            case 4: Assert.True(caps.SupportAudio); break;
        }
        Assert.Equal(price, (Double)caps.Pricing!.InputPrice);
    }

    [Theory]
    [DisplayName("分词词形_对话模型_不误判专用非对话能力")]
    [InlineData("MiniMax/MiniMax-M3")]   // 斜杠+点号分隔的托管 ID
    [InlineData("qwen3.5-omni-plus")]    // omni 语音能力由家族授予，非专用识别误判
    [InlineData("deepseek-v4-pro")]
    [InlineData("claude-sonnet-4-6")]
    public void OpenAI_NonChatWord_NoFalsePositive(String modelId)
    {
        var client = new OpenAIClientBase(new AiClientOptions { Endpoint = "https://example.com/v1" });
        var caps = client.InferModelCapabilities(modelId);
        Assert.NotNull(caps);
        // 专用非对话能力（嵌入/重排）不得误判——一旦误判将关闭函数调用
        Assert.False(caps!.SupportEmbedding);
        Assert.False(caps.SupportRerank);
    }

    [Fact]
    [DisplayName("分词词形_基类不带价_家族与兜底生效")]
    public void Base_NonChatWord_NoPricing()
    {
        // Anthropic 直接继承 AiClientBase，embed 命中但价格由上层兜底（null）
        var anthropic = new AnthropicChatClient(new AiClientOptions { Endpoint = "https://api.anthropic.com" });
        var embed = anthropic.InferModelCapabilities("text-embedding-3-large");
        Assert.NotNull(embed);
        Assert.True(embed!.SupportEmbedding);
        Assert.False(embed.SupportFunction);
        Assert.Null(embed.Pricing);

        // DashScope 复用基类分词识别并带百炼价
        var dashScope = new DashScopeChatClient(new AiClientOptions { Endpoint = "https://dashscope.aliyuncs.com" });
        var rerank = dashScope.InferModelCapabilities("qwen3-rerank");
        Assert.NotNull(rerank);
        Assert.True(rerank!.SupportRerank);
        Assert.Equal(0.5m, rerank.Pricing!.InputPrice);
    }
    #endregion
}
