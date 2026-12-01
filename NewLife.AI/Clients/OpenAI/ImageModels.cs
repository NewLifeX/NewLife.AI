using System.Runtime.Serialization;

namespace NewLife.AI.Clients.OpenAI;

/// <summary>图像生成请求。兼容 OpenAI /v1/images/generations（DALL·E 3）接口格式</summary>
/// <remarks>
/// 阿里百炼 Wanx 系列模型（wanx3.0-t2i-turbo 等）通过 compatible-mode 端点支持此格式。
/// 官方参考：https://help.aliyun.com/zh/model-studio/getting-started/models
/// </remarks>
public class ImageGenerationRequest
{
    /// <summary>模型编码。如 wanx3.0-t2i-turbo、wanx3.0-t2i-plus、dall-e-3</summary>
    public String? Model { get; set; }

    /// <summary>图像提示词（正向描述）</summary>
    public String Prompt { get; set; } = null!;

    /// <summary>负向提示词。描述不希望出现的内容。部分服务商专有（如 Wanx）</summary>
    public String? NegativePrompt { get; set; }

    /// <summary>生成图像数量。1~10，默认 1</summary>
    public Int32? N { get; set; }

    /// <summary>图像尺寸。如 1024*1024、1024x1792、1792x1024</summary>
    public String? Size { get; set; }

    /// <summary>图像质量。standard（默认）或 hd（高清，DALL·E 3 专有）</summary>
    public String? Quality { get; set; }

    /// <summary>画面风格。vivid（鲜明，DALL·E 3）/ realistic（写实）/ anime（动漫）。依服务商而异</summary>
    public String? Style { get; set; }

    /// <summary>响应格式。url（默认，返回图片链接）或 b64_json（返回 Base64）</summary>
    public String? ResponseFormat { get; set; }

    /// <summary>用户标识。用于追踪和限流</summary>
    public String? User { get; set; }

    /// <summary>背景。opaque/transparent/auto，gpt-image-1 等模型支持</summary>
    public String? Background { get; set; }

    /// <summary>内容审核级别。auto/low，gpt-image 系列支持</summary>
    public String? Moderation { get; set; }

    /// <summary>输出格式。png/jpeg/webp，gpt-image 系列支持</summary>
    public String? OutputFormat { get; set; }

    /// <summary>输出压缩质量。0~100</summary>
    public Int32? OutputCompression { get; set; }

    /// <summary>流式返回的中间图数量。gpt-image 系列支持</summary>
    public Int32? PartialImages { get; set; }

    /// <summary>是否流式返回</summary>
    public Boolean? Stream { get; set; }

    /// <summary>安全过滤级别。Imagen 等模型支持</summary>
    public String? SafetyFilterLevel { get; set; }

    /// <summary>人物生成策略。Imagen 支持 allow_adult/dont_allow</summary>
    public String? PersonGeneration { get; set; }

    /// <summary>随机种子</summary>
    public Int32? Seed { get; set; }
}

/// <summary>语音合成请求。兼容 OpenAI /v1/audio/speech 接口格式</summary>
public class SpeechRequest
{
    /// <summary>TTS 模型编码。如 gpt-realtime-2.1-mini、cosyvoice-v3.5-flash、tts-1。为空时由客户端按自身默认模型补齐</summary>
    public String? Model { get; set; }

    /// <summary>要合成的文本内容</summary>
    public String Input { get; set; } = null!;

    /// <summary>音色名称。如 longxiaochun、alloy</summary>
    public String Voice { get; set; } = null!;

    /// <summary>音频格式。mp3（默认）/ wav / opus / flac / pcm</summary>
    public String? ResponseFormat { get; set; }

    /// <summary>语速倍率。0.25~4.0，默认 1.0</summary>
    public Double? Speed { get; set; }

    /// <summary>音色风格指令。gpt-4o-mini-tts 等模型支持用自然语言描述语气、情绪与节奏</summary>
    public String? Instructions { get; set; }

    /// <summary>流式返回格式。sse=按事件流返回音频分片，audio=直接返回二进制流。仅 /v1/audio/speech 支持</summary>
    public String? StreamFormat { get; set; }

    /// <summary>采样率。如 24000、16000、8000，默认 24000</summary>
    public Int32? SampleRate { get; set; }

    /// <summary>音量。0~100，默认 50</summary>
    public Int32? Volume { get; set; }

    /// <summary>音调倍率。0.5~2.0，默认 1.0</summary>
    public Double? Pitch { get; set; }

    /// <summary>关联消息编号。传入后优先从数据库加载消息文本，无需传 Input</summary>
    public Int64? MessageId { get; set; }

    /// <summary>本次合成消耗的字符数。由 SpeechAsync 回填，供上层用量追踪</summary>
    public Int32 CharactersUsed { get; set; }

    /// <summary>扩展属性字典。用于传递服务商特有参数，如 DashScope 的 language_type / instructions / mode</summary>
    public IDictionary<String, Object?>? Items { get; set; }

    /// <summary>按键获取或设置扩展属性</summary>
    /// <param name="key">属性键名</param>
    public Object? this[String key]
    {
        get => Items?.TryGetValue(key, out var v) == true ? v : null;
        set
        {
            Items ??= new Dictionary<String, Object?>();
            Items[key] = value;
        }
    }
}

/// <summary>图像编辑请求。对应 OpenAI /v1/images/edits（multipart/form-data）接口参数，以及 DashScope 原生多模态图像编辑接口参数</summary>
/// <remarks>
/// 图像来源二选一：<see cref="ImageUrl"/>（URL 传图，DashScope 原生路径优先）或 <see cref="ImageStream"/>（流传图）。<br/>
/// DashScope 原生路径（qwen-image-2.0* / qwen-image-edit*）走 JSON 格式；其余走 multipart/form-data。
/// </remarks>
public class ImageEditsRequest
{
    /// <summary>原始图像 URL。与 <see cref="ImageStream"/> 二选一；DashScope 原生路径时优先使用此字段</summary>
    public String? ImageUrl { get; set; }

    /// <summary>原始图像流（PNG 格式）。与 <see cref="ImageUrl"/> 二选一；未提供 ImageUrl 时使用此字段</summary>
    public Stream? ImageStream { get; set; }

    /// <summary>图像文件名。默认 image.png</summary>
    public String ImageFileName { get; set; } = "image.png";

    /// <summary>编辑提示词</summary>
    public String Prompt { get; set; } = null!;

    /// <summary>模型名称，为 null 时使用默认</summary>
    public String? Model { get; set; }

    /// <summary>输出尺寸，为 null 时使用服务端默认。如 1024*1024 或 1024*1024（两种分隔符均支持）</summary>
    public String? Size { get; set; }

    /// <summary>生成图像数量。1~6，为 null 时使用服务端默认（通常为 1）。仅 DashScope 原生路径有效</summary>
    public Int32? N { get; set; }

    /// <summary>负向提示词。描述不希望出现的内容。仅 DashScope 原生路径有效</summary>
    public String? NegativePrompt { get; set; }

    /// <summary>蒙版图像流（可选，PNG 格式，透明区域为编辑区域）。仅 OpenAI 兼容路径（multipart/form-data）有效</summary>
    public Stream? MaskStream { get; set; }

    /// <summary>蒙版文件名。默认 mask.png</summary>
    public String? MaskFileName { get; set; }
}

/// <summary>图像生成响应。兼容 OpenAI /v1/images/generations 与 /v1/images/edits 返回格式</summary>
public class ImageGenerationResponse
{
    /// <summary>生成时间戳（Unix 秒）</summary>
    public DateTime Created { get; set; }

    /// <summary>图像数据列表</summary>
    public ImageData[]? Data { get; set; }
}

/// <summary>单张图像数据</summary>
public class ImageData
{
    /// <summary>修正后的提示词（部分服务商在安全过滤后会返回修改版）</summary>
    public String? RevisedPrompt { get; set; }

    /// <summary>图像 URL（url 响应格式）</summary>
    public String? Url { get; set; }

    /// <summary>图像 Base64 内容（b64_json 响应格式）</summary>
    public String? B64Json { get; set; }

    /// <summary>图像内容（旧版 content 字段，StarChat 网关兼容）</summary>
    public String? Content { get; set; }

    /// <summary>安全过滤原因。Imagen 等模型被拦截时返回</summary>
    public String? RaiFilteredReason { get; set; }
}
