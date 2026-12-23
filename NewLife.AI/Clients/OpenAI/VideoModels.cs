using System.Globalization;

namespace NewLife.AI.Clients.OpenAI;

/// <summary>视频生成请求。兼容 OpenAI Sora 和阿里百炼 Wan2 系列接口</summary>
/// <remarks>
/// 视频生成为异步任务模式：提交请求获取任务 ID，轮询查询直到完成。
/// OpenAI Sora：POST /v1/video/generations
/// DashScope Wan2：POST /api/v1/services/aigc/video-generation/video-synthesis
/// </remarks>
public class VideoGenerationRequest
{
    /// <summary>模型编码。如 sora、wan2.7-t2v、wan2.7-i2v</summary>
    public String? Model { get; set; }

    /// <summary>视频描述提示词</summary>
    public String Prompt { get; set; } = null!;

    /// <summary>视频尺寸。如 1280*720、1920*1080。不同模型支持范围不同</summary>
    public String? Size { get; set; }

    /// <summary>视频时长（秒）。如 5、10。部分服务商需要此参数</summary>
    public Int32? Duration { get; set; }

    /// <summary>参考图像 URL（图生视频场景）。为空时为纯文生视频</summary>
    public String? ImageUrl { get; set; }

    /// <summary>帧率。如 24 fps</summary>
    public Int32? Fps { get; set; }

    /// <summary>负向提示词。描述不希望出现的内容</summary>
    public String? NegativePrompt { get; set; }

    /// <summary>随机种子。用于结果复现</summary>
    public Int64? Seed { get; set; }
}

/// <summary>视频生成任务提交响应</summary>
public class VideoTaskSubmitResponse
{
    /// <summary>任务编号。后续轮询时使用</summary>
    public String? TaskId { get; set; }

    /// <summary>请求编号。部分服务商返回，用于问题排查</summary>
    public String? RequestId { get; set; }

    /// <summary>任务状态。PENDING / RUNNING / SUCCEEDED / FAILED</summary>
    public String? Status { get; set; }

    /// <summary>上游返回的实际视频时长（秒），可能为小数；未返回为 null</summary>
    public Double? DurationSeconds { get; set; }

    /// <summary>上游返回的实际分辨率/尺寸，如 1280*720 或 720P；未返回为 null</summary>
    public String? Resolution { get; set; }

    /// <summary>上游返回的视频数量；未返回为 null</summary>
    public Int32? VideoCount { get; set; }

    /// <summary>上游返回的完成时间；未返回为 null</summary>
    public DateTime? CompletedTime { get; set; }

    /// <summary>上游返回的总 Token 用量（若有）；未返回为 null</summary>
    public Int32? TotalTokens { get; set; }
}

/// <summary>视频生成任务查询响应</summary>
public class VideoTaskStatusResponse
{
    /// <summary>任务编号</summary>
    public String? TaskId { get; set; }

    /// <summary>请求编号</summary>
    public String? RequestId { get; set; }

    /// <summary>任务状态。PENDING / RUNNING / SUCCEEDED / FAILED</summary>
    public String? Status { get; set; }

    /// <summary>视频结果 URL 列表。任务完成后可用</summary>
    public String[]? VideoUrls { get; set; }

    /// <summary>错误码。任务失败时返回</summary>
    public String? ErrorCode { get; set; }

    /// <summary>错误信息。任务失败时返回</summary>
    public String? ErrorMessage { get; set; }

    /// <summary>上游返回的实际视频时长（秒），可能为小数；未返回为 null</summary>
    public Double? DurationSeconds { get; set; }

    /// <summary>上游返回的实际分辨率/尺寸，如 1280*720 或 720P；未返回为 null</summary>
    public String? Resolution { get; set; }

    /// <summary>上游返回的视频数量；未返回为 null</summary>
    public Int32? VideoCount { get; set; }

    /// <summary>上游返回的完成时间；未返回为 null</summary>
    public DateTime? CompletedTime { get; set; }

    /// <summary>上游返回的总 Token 用量（若有）；未返回为 null</summary>
    public Int32? TotalTokens { get; set; }
}

/// <summary>视频任务响应的通用实际用量/分辨率/完成时间解析。旧响应缺少这些字段时保持 null</summary>
internal static class VideoResponseMetadata
{
    public static void Apply(IDictionary<String, Object>? root, VideoTaskSubmitResponse response)
    {
        var m = Read(root);
        response.DurationSeconds = m.DurationSeconds;
        response.Resolution = m.Resolution;
        response.VideoCount = m.VideoCount;
        response.CompletedTime = m.CompletedTime;
        response.TotalTokens = m.TotalTokens;
    }

    public static void Apply(IDictionary<String, Object>? root, VideoTaskStatusResponse response)
    {
        var m = Read(root);
        response.DurationSeconds = m.DurationSeconds;
        response.Resolution = m.Resolution;
        response.VideoCount = m.VideoCount;
        response.CompletedTime = m.CompletedTime;
        response.TotalTokens = m.TotalTokens;
    }

    private static (Double? DurationSeconds, String? Resolution, Int32? VideoCount, DateTime? CompletedTime, Int32? TotalTokens) Read(IDictionary<String, Object>? root)
    {
        if (root == null) return (null, null, null, null, null);

        var usage = Child(root, "usage");
        var output = Child(root, "output");
        var generation = Child(root, "generation");

        return (
            ReadDuration(usage, output, root, generation),
            ReadResolution(usage, output, root, generation),
            ReadVideoCount(usage, output, root),
            ReadCompletedTime(root, output, usage),
            ReadTotalTokens(usage, root));
    }

    private static Double? ReadDuration(IDictionary<String, Object>? usage, IDictionary<String, Object>? output, IDictionary<String, Object>? root, IDictionary<String, Object>? generation)
    {
        var candidates = new[]
        {
            (usage, "video_duration"), (usage, "videoDuration"), (usage, "duration"), (usage, "seconds"),
            (output, "video_duration"), (output, "videoDuration"), (output, "duration"), (output, "seconds"),
            (root, "video_duration"), (root, "videoDuration"), (root, "duration"), (root, "seconds"),
            (generation, "video_duration"), (generation, "videoDuration"), (generation, "duration"), (generation, "seconds"),
        };
        foreach (var (dict, key) in candidates)
        {
            var value = ToDouble(Value(dict, key));
            if (value is > 0) return value;
        }
        return null;
    }

    private static String? ReadResolution(IDictionary<String, Object>? usage, IDictionary<String, Object>? output, IDictionary<String, Object>? root, IDictionary<String, Object>? generation)
    {
        var candidates = new[]
        {
            (usage, "resolution"), (output, "resolution"), (root, "resolution"), (root, "video_resolution"), (root, "video_size"),
            (output, "size"), (output, "video_size"), (usage, "size"),
            (root, "size"), (generation, "resolution"), (generation, "size"),
        };
        foreach (var (dict, key) in candidates)
        {
            if (Value(dict, key) is String text && !String.IsNullOrWhiteSpace(text)) return text.Trim();
        }
        return null;
    }

    private static Int32? ReadVideoCount(IDictionary<String, Object>? usage, IDictionary<String, Object>? output, IDictionary<String, Object>? root)
    {
        var candidates = new[]
        {
            (usage, "video_count"), (usage, "videoCount"), (output, "video_count"), (output, "videoCount"),
            (root, "video_count"), (root, "videoCount"),
        };
        foreach (var (dict, key) in candidates)
        {
            var value = ToInt(Value(dict, key));
            if (value != null) return value;
        }
        if (Value(output, "results") is IList<Object> results) return results.Count;
        return null;
    }

    private static DateTime? ReadCompletedTime(IDictionary<String, Object>? root, IDictionary<String, Object>? output, IDictionary<String, Object>? usage)
    {
        var candidates = new[]
        {
            (root, "completed_at"), (root, "completedAt"), (root, "finish_time"), (root, "finished_at"), (root, "end_time"),
            (output, "completed_at"), (output, "completedAt"), (output, "finish_time"), (output, "finished_at"), (output, "end_time"),
            (usage, "completed_at"), (usage, "finish_time"), (usage, "end_time"),
        };
        foreach (var (dict, key) in candidates)
        {
            var value = ToDateTime(Value(dict, key));
            if (value != null) return value;
        }
        return null;
    }

    private static Int32? ReadTotalTokens(IDictionary<String, Object>? usage, IDictionary<String, Object>? root)
    {
        foreach (var (dict, key) in new[] { (usage, "total_tokens"), (usage, "totalTokens"), (root, "total_tokens"), (root, "totalTokens") })
        {
            var value = ToInt(Value(dict, key));
            if (value != null) return value;
        }

        var input = ToInt(Value(usage, "prompt_tokens")) ?? ToInt(Value(usage, "input_tokens"));
        var output = ToInt(Value(usage, "completion_tokens")) ?? ToInt(Value(usage, "output_tokens"));
        if (input != null || output != null) return (input ?? 0) + (output ?? 0);
        return null;
    }

    private static IDictionary<String, Object>? Child(IDictionary<String, Object>? root, String key)
        => Value(root, key) as IDictionary<String, Object>;

    private static Object? Value(IDictionary<String, Object>? dict, String key)
        => dict != null && dict.TryGetValue(key, out var value) ? value : null;

    private static Double? ToDouble(Object? value)
    {
        if (value == null) return null;
        if (value is String text)
        {
            text = text.Trim().TrimEnd('s', 'S');
            return Double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
        }
        try
        {
            return Convert.ToDouble(value, CultureInfo.InvariantCulture);
        }
        catch
        {
            return null;
        }
    }

    private static Int32? ToInt(Object? value)
    {
        var d = ToDouble(value);
        if (d == null || d < 0 || d > Int32.MaxValue) return null;
        return (Int32)Math.Round(d.Value, MidpointRounding.AwayFromZero);
    }

    private static DateTime? ToDateTime(Object? value)
    {
        if (value == null) return null;
        if (value is DateTime dateTime) return dateTime;
        if (value is DateTimeOffset dateTimeOffset) return dateTimeOffset.LocalDateTime;

        if (value is String text)
        {
            text = text.Trim();
            if (text.Length == 0) return null;
            if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var parsed)
                || DateTime.TryParse(text, CultureInfo.CurrentCulture, DateTimeStyles.AssumeLocal, out parsed))
                return parsed;
            value = text;
        }

        var numeric = ToDouble(value);
        // 兼容 net45/netstandard：不用 .NET Core 才提供的 DateTimeOffset.FromUnixTime* 静态方法
        var epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        if (numeric is > 1_000_000_000_000) return epoch.AddMilliseconds((Int64)numeric.Value).ToLocalTime();
        if (numeric is > 1_000_000_000) return epoch.AddSeconds((Int64)numeric.Value).ToLocalTime();

        return null;
    }
}
