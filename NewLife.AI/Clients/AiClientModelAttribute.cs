namespace NewLife.AI.Clients;

/// <summary>声明 AI 客户端的默认模型，配合 <see cref="AiClientAttribute"/> 使用</summary>
/// <remarks>
/// 同一类上可标注多个此特性。若类上有多个 <see cref="AiClientAttribute"/>，
/// 须通过 <see cref="Code"/> 属性指明该模型归属哪个服务商。
/// </remarks>
/// <param name="model">模型标识</param>
/// <param name="displayName">显示名称</param>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class AiClientModelAttribute(String model, String displayName) : Attribute
{
    /// <summary>模型标识（API 请求中 model 字段的值）</summary>
    public String Model { get; } = model;

    /// <summary>模型显示名称</summary>
    public String DisplayName { get; } = displayName;

    /// <summary>所属服务商编码。类上仅有单个 AiClientAttribute 时可省略；多个时必须显式指定</summary>
    public String? Code { get; set; }

    /// <summary>是否支持思考/推理模式（如 DeepSeek-R1、Claude Thinking）</summary>
    public Boolean Thinking { get; set; }

    /// <summary>是否支持 Function Calling / Tool Use。默认 true</summary>
    public Boolean FunctionCalling { get; set; } = true;

    /// <summary>是否支持图片输入（视觉多模态）</summary>
    public Boolean Vision { get; set; }

    /// <summary>是否支持语音识别/音频输入（ASR）。如 Whisper、Qwen-Omni 的语音输入</summary>
    public Boolean Audio { get; set; }

    /// <summary>是否支持语音合成/音频输出（TTS）。如 CosyVoice、Qwen-TTS、Qwen-Omni 的语音输出</summary>
    public Boolean Speech { get; set; }

    /// <summary>是否支持文生图</summary>
    public Boolean ImageGeneration { get; set; }

    /// <summary>是否支持文生视频（如 Sora、Wan2）</summary>
    public Boolean VideoGeneration { get; set; }

    /// <summary>是否支持嵌入向量（如 text-embedding-3、text-embedding-v3）</summary>
    public Boolean Embedding { get; set; }

    /// <summary>是否支持重排序（如 Qwen3-Rerank）</summary>
    public Boolean Rerank { get; set; }

    /// <summary>上下文窗口大小（Token 数）。0 表示未知</summary>
    public Int32 ContextLength { get; set; }

    /// <summary>最大输出长度（Token 数）。0 表示未知。
    /// 用于运行时钳制 max_tokens：超过模型上限的请求会被截到该值，避免上游 400。
    /// 按官方规格精确填写，不要按家族规律推断</summary>
    public Int32 MaxOutputTokens { get; set; }

    /// <summary>推理强度选项。逗号分隔的可用值字符串，如 "high,max"（DeepSeek）、"low,medium,high"（OpenAI o3/o4）</summary>
    /// <remarks>
    /// null 或空字符串表示不支持推理强度控制。
    /// 各提供商支持的强度范围不同，前端据此生成推理强度选择器。
    /// </remarks>
    public String? ReasoningEfforts { get; set; }

    /// <summary>输入价格（元/百万Token）。0 表示未设置，由 InferModelCapabilities 或兜底逻辑填充</summary>
    public Double InputPrice { get; set; }

    /// <summary>输出价格（元/百万Token）。0 表示未设置</summary>
    public Double OutputPrice { get; set; }

    /// <summary>缓存命中输入价格（元/百万Token）。0 表示未设置，回退到 InputPrice×0.1</summary>
    public Double CachedInputPrice { get; set; }

    /// <summary>缓存创建输入价格（元/百万Token）。0 表示未设置，回退到 InputPrice</summary>
    public Double CacheCreationPrice { get; set; }
}
