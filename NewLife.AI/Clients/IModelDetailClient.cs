using System.Runtime.Serialization;

namespace NewLife.AI.Clients;

/// <summary>模型明细客户端。提供比 /v1/models 更丰富的模型元数据（能力、上下文、价格、计费模式）</summary>
/// <remarks>
/// LiteLLM 的 <c>GET /model/info</c> 返回每个模型的 litellm_params 与 model_info，
/// 可用于自动填充模型能力与价格，避免仅靠模型名推断。实现方在接口不可用时应返回 null。
/// </remarks>
public interface IModelDetailClient
{
    /// <summary>获取模型明细列表</summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>模型明细响应，接口不可用时返回 null</returns>
    Task<ModelDetailResponse?> ListModelDetailsAsync(CancellationToken cancellationToken = default);
}

/// <summary>模型明细响应。<c>GET /model/info</c> 的 <c>{"data":[...]}</c> 结构</summary>
public class ModelDetailResponse
{
    /// <summary>模型明细数组</summary>
    public ModelDetailEntry[]? Data { get; set; }
}

/// <summary>模型明细条目。一个 model_name 可能有多个 deployment，由调用方按 model_name 去重合并</summary>
public class ModelDetailEntry
{
    /// <summary>对外模型名。请求体 model 字段使用的名称</summary>
    public String? ModelName { get; set; }

    /// <summary>团队公开模型名。存在时优先作为显示名称</summary>
    public String? TeamPublicModelName { get; set; }

    /// <summary>LiteLLM 部署参数</summary>
    public ModelDetailParams? LitellmParams { get; set; }

    /// <summary>LiteLLM 模型元数据</summary>
    public ModelDetailInfo? ModelInfo { get; set; }
}

/// <summary>LiteLLM 部署参数</summary>
public class ModelDetailParams
{
    /// <summary>上游模型。带厂商前缀，如 dashscope/qwen3-max、anthropic/claude-sonnet-5</summary>
    public String? Model { get; set; }

    /// <summary>上游 API 地址</summary>
    public String? ApiBase { get; set; }
}

/// <summary>LiteLLM 模型元数据。字段以实际网关版本为准，缺失字段保持 null</summary>
public class ModelDetailInfo
{
    /// <summary>编号</summary>
    public String? Id { get; set; }

    /// <summary>基础模型。用于把别名映射回成本表中的真实模型</summary>
    public String? BaseModel { get; set; }

    /// <summary>计费模式。chat/embedding/image_generation/audio_speech/audio_transcription/rerank 等</summary>
    public String? Mode { get; set; }

    /// <summary>上下文窗口（Token）</summary>
    public Int32? MaxInputTokens { get; set; }

    /// <summary>最大输出（Token）</summary>
    public Int32? MaxOutputTokens { get; set; }

    /// <summary>支持函数调用</summary>
    public Boolean? SupportsFunctionCalling { get; set; }

    /// <summary>支持视觉/图片输入</summary>
    public Boolean? SupportsVision { get; set; }

    /// <summary>支持思考/推理</summary>
    public Boolean? SupportsReasoning { get; set; }

    /// <summary>支持音频输入（ASR）</summary>
    public Boolean? SupportsAudioInput { get; set; }

    /// <summary>支持音频输出（TTS）</summary>
    public Boolean? SupportsAudioOutput { get; set; }

    /// <summary>支持提示缓存</summary>
    public Boolean? SupportsPromptCaching { get; set; }

    /// <summary>支持的端点。如 /v1/chat/completions、/v1/messages、/v1/responses</summary>
    public String[]? SupportedEndpoints { get; set; }

    /// <summary>输入价格。USD/Token</summary>
    public Double? InputCostPerToken { get; set; }

    /// <summary>输出价格。USD/Token</summary>
    public Double? OutputCostPerToken { get; set; }

    /// <summary>缓存命中输入价格。USD/Token</summary>
    public Double? CacheReadInputTokenCost { get; set; }

    /// <summary>缓存创建输入价格。USD/Token</summary>
    public Double? CacheCreationInputTokenCost { get; set; }

    /// <summary>输入价格。USD/字符（TTS）</summary>
    public Double? InputCostPerCharacter { get; set; }

    /// <summary>输入价格。USD/张（图像）</summary>
    public Double? InputCostPerImage { get; set; }

    /// <summary>输出价格。USD/张（图像）</summary>
    public Double? OutputCostPerImage { get; set; }

    /// <summary>输入价格。USD/秒（视频）</summary>
    public Double? InputCostPerSecond { get; set; }

    /// <summary>输出价格。USD/秒（视频）</summary>
    public Double? OutputCostPerSecond { get; set; }

    /// <summary>720P 输出价格。USD/秒</summary>
    [DataMember(Name = "output_cost_per_second_720p")]
    public Double? OutputCostPerSecond720p { get; set; }

    /// <summary>1080P 输出价格。USD/秒</summary>
    [DataMember(Name = "output_cost_per_second_1080p")]
    public Double? OutputCostPerSecond1080p { get; set; }

    /// <summary>4K 输出价格。USD/秒</summary>
    [DataMember(Name = "output_cost_per_second_4k")]
    public Double? OutputCostPerSecond4k { get; set; }
}
