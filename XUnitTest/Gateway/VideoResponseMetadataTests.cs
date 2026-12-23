using System;
using System.Collections.Generic;
using System.ComponentModel;
using NewLife.AI.Clients.OpenAI;
using NewLife.Serialization;
using Xunit;

namespace XUnitTest.Gateway;

/// <summary>视频任务响应实际用量/分辨率/完成时间解析及旧 JSON 兼容测试</summary>
public class VideoResponseMetadataTests
{
    [Fact]
    [DisplayName("旧视频状态 JSON 缺少新字段时保持 null 且旧字段仍可解析")]
    public void OpenAiParse_OldStatusJson_Compatible()
    {
        var client = new OpenAiProbe();
        var resp = client.ParseStatus("""{"id":"video_old","status":"completed","video_url":"https://example.com/a.mp4"}""");

        Assert.Equal("video_old", resp.TaskId);
        Assert.Equal("completed", resp.Status);
        Assert.Equal(["https://example.com/a.mp4"], resp.VideoUrls);
        Assert.Null(resp.DurationSeconds);
        Assert.Null(resp.Resolution);
        // 旧响应没有 usage.video_count，但有一个 video_url，数量回退为 1。
        Assert.Equal(1, resp.VideoCount);
        Assert.Null(resp.CompletedTime);
        Assert.Null(resp.TotalTokens);
    }

    [Fact]
    [DisplayName("OpenAI 风格视频状态 JSON：解析实际时长、分辨率、数量、完成时间和 Token")]
    public void OpenAiParse_StatusWithActualMetadata()
    {
        var client = new OpenAiProbe();
        var resp = client.ParseStatus("""
            {"id":"video_1","status":"completed","seconds":"8","size":"1280x720","completed_at":1713832865,
             "usage":{"video_count":1,"total_tokens":123},"video_urls":["https://example.com/a.mp4"]}
            """);

        Assert.Equal(8d, resp.DurationSeconds);
        Assert.Equal("1280x720", resp.Resolution);
        Assert.Equal(1, resp.VideoCount);
        Assert.Equal(123, resp.TotalTokens);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1713832865).LocalDateTime, resp.CompletedTime);
        Assert.Equal(8d, resp.DurationSeconds);
    }

    [Fact]
    [DisplayName("DashScope 风格视频状态 JSON：解析 usage.video_duration 与 end_time")]
    public void DashScopeShape_StatusWithUsageDuration()
    {
        var root = JsonParser.Decode("""
            {"request_id":"req_1","output":{"task_id":"task_dash","task_status":"SUCCEEDED","end_time":"2025-01-02 03:04:05","video_url":"https://example.com/d.mp4"},
             "usage":{"video_count":1,"video_duration":10}}
            """);
        var resp = new VideoTaskStatusResponse { TaskId = "task_dash", RequestId = "req_1", Status = "SUCCEEDED" };
        VideoResponseMetadata.Apply(root, resp);

        Assert.Equal(10d, resp.DurationSeconds);
        Assert.Equal(1, resp.VideoCount);
        Assert.Null(resp.Resolution);
        Assert.NotNull(resp.CompletedTime);
        Assert.Equal(new DateTime(2025, 1, 2, 3, 4, 5), resp.CompletedTime.Value);
    }

    [Fact]
    [DisplayName("视频提交响应也可解析实际字段；大量旧字段不影响解析")]
    public void OpenAiParse_SubmitWithMetadata()
    {
        var client = new OpenAiProbe();
        var resp = client.ParseSubmit("""{"id":"video_submit","status":"queued","seconds":5,"resolution":"1920*1080","usage":{"video_count":2,"video_duration":5}}""");

        Assert.Equal("video_submit", resp.TaskId);
        Assert.Equal(5d, resp.DurationSeconds);
        Assert.Equal("1920*1080", resp.Resolution);
        Assert.Equal(2, resp.VideoCount);
    }

    [Fact]
    [DisplayName("视频状态无 usage 时从视频 URL 数量回填 VideoCount，实际时长仍为空")]
    public void OpenAiParse_VideoUrlsFallback_NoDuration()
    {
        var client = new OpenAiProbe();
        var resp = client.ParseStatus("""{"id":"video_urls","status":"completed","video_urls":["https://example.com/1.mp4","https://example.com/2.mp4"]}""");

        Assert.Equal(2, resp.VideoCount);
        Assert.Null(resp.DurationSeconds);
        Assert.Null(resp.Resolution);
    }

    private sealed class OpenAiProbe() : OpenAIChatClient("test-key", "test-model")
    {
        public VideoTaskStatusResponse ParseStatus(String json) => ParseVideoTaskStatusResponse(json);

        public VideoTaskSubmitResponse ParseSubmit(String json) => ParseVideoTaskSubmitResponse(json);
    }
}
