using NewLife.AI.Models;

namespace NewLife.ChatAI.Models;

/// <summary>新建会话请求</summary>
public record CreateConversationRequest(String? Title, Int32 ModelId);

/// <summary>更新会话请求</summary>
/// <remarks>CardStyle 为 null 表示不修改，空字符串表示清除偏好，非空字符串表示设置为指定风格</remarks>
public record UpdateConversationRequest(String? Title, Int32 ModelId, String? CardStyle);

/// <summary>编辑消息请求</summary>
/// <remarks>AttachmentIds 为 null 表示保留原附件；空数组表示移除全部附件；非空数组为编辑后的附件编号列表</remarks>
public record EditMessageRequest(String Content, IReadOnlyList<String>? AttachmentIds = null)
{
    /// <summary>客户端时区。浏览器 IANA 时区（如 Asia/Shanghai），用于计算用户本地日期</summary>
    public String? ClientTimeZone { get; init; }

    /// <summary>客户端位置。用户显式提供的城市，优先于用户设置与 IP 解析</summary>
    public String? ClientLocation { get; init; }
}

/// <summary>反馈请求</summary>
public record FeedbackRequest(FeedbackType Type, String? Reason);

/// <summary>创建分享请求</summary>
public record CreateShareRequest(Int32? ExpireMinutes);

/// <summary>上传附件结果</summary>
public record UploadAttachmentResult(Int64 Id, String FileName, String Url, Int64 Size);

/// <summary>附件元信息</summary>
public record AttachmentInfoResult(Int64 Id, String FileName, Int64 Size, String Url, Boolean IsImage);

/// <summary>附件上传限制配置</summary>
/// <param name="MaxAttachmentSize">单个附件最大大小（MB），来自对话设置</param>
/// <param name="AllowedExtensions">允许的扩展名，逗号分隔</param>
public record AttachmentConfigResult(Int32 MaxAttachmentSize, String AllowedExtensions);
