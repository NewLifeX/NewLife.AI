using System;
using System.Collections.Generic;
using System.ComponentModel;
using NewLife.AI.Models;
using NewLife.ChatAI.Helpers;
using NewLife.Imaging;
using NewLife.Imaging.Codecs;
using Xunit;

namespace XUnitTest.ChatAI;

/// <summary>附件内容构建器单元测试。覆盖附件 ID 解析与文本/内联图片的消息组装</summary>
/// <remarks>Build 的附件读取路径依赖数据库与文件存储，由 Web 端到端测试覆盖；此处验证纯内存逻辑</remarks>
public class AttachmentContentBuilderTests
{
    #region 附件 ID 解析
    [Fact]
    [DisplayName("解析附件编号—整数数组")]
    public void ParseAttachmentIds_IntArray()
    {
        var ids = AttachmentContentBuilder.ParseAttachmentIds("[123,456]");

        Assert.NotNull(ids);
        Assert.Equal(new Int64[] { 123, 456 }, ids!);
    }

    [Fact]
    [DisplayName("解析附件编号—字符串数组（前端 map(String) 产物）")]
    public void ParseAttachmentIds_StringArray()
    {
        var ids = AttachmentContentBuilder.ParseAttachmentIds("""["123","456"]""");

        Assert.NotNull(ids);
        Assert.Equal(new Int64[] { 123, 456 }, ids!);
    }

    [Fact]
    [DisplayName("解析附件编号—空数组返回 null")]
    public void ParseAttachmentIds_EmptyArray_ReturnsNull()
        => Assert.Null(AttachmentContentBuilder.ParseAttachmentIds("[]"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("not-a-json")]
    [DisplayName("解析附件编号—空值或非法 JSON 返回 null")]
    public void ParseAttachmentIds_Invalid_ReturnsNull(String? json)
        => Assert.Null(AttachmentContentBuilder.ParseAttachmentIds(json!));

    [Fact]
    [DisplayName("解析附件编号—字符串数组中的非数字项被过滤")]
    public void ParseAttachmentIds_MixedStrings_FiltersInvalid()
    {
        var ids = AttachmentContentBuilder.ParseAttachmentIds("""["123","abc","456"]""");

        Assert.NotNull(ids);
        Assert.Equal(new Int64[] { 123, 456 }, ids!);
    }
    #endregion

    #region 视觉图片格式
    private static Byte[] CreateImage(String format)
    {
        var frame = ImageFrame.Create(2, 2, PixelFormat.Rgba32);
        return format switch
        {
            "PNG" => new PngCodec().Encode(frame),
            "JPEG" => new JpegCodec().Encode(frame),
            "WEBP" => new WebPCodec().Encode(frame),
            "BMP" => new BmpCodec().Encode(frame),
            "GIF" => new GifCodec().Encode(frame),
            _ => throw new ArgumentOutOfRangeException(nameof(format)),
        };
    }

    [Theory]
    [InlineData("PNG", "image/png")]
    [InlineData("JPEG", "image/jpeg")]
    [InlineData("WEBP", "image/webp")]
    [InlineData("BMP", "image/bmp")]
    [DisplayName("视觉图片—按实际字节识别 Imaging 支持的格式并原样发送")]
    public void VisionImage_PassthroughSupportedFormats(String format, String expectedMedia)
    {
        var data = CreateImage(format);

        var image = Assert.IsType<ImageContent>(AttachmentContentBuilder.BuildVisionImage(data));
        Assert.Equal(expectedMedia, image.MediaType);
        Assert.Same(data, image.Data);
    }

    [Fact]
    [DisplayName("视觉图片—按实际字节识别 PNG")]
    public void VisionImage_SniffPng()
    {
        // IHDR：宽高为 1，仅提供签名和尺寸，不解码像素。
        Byte[] data = [137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13, 73, 72, 68, 82, 0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0, 0, 0, 0, 0, 0];
        var image = Assert.IsType<ImageContent>(AttachmentContentBuilder.BuildVisionImage(data));
        Assert.Equal("image/png", image.MediaType);
        Assert.Same(data, image.Data);
    }

    [Fact]
    [DisplayName("视觉图片—单帧 GIF 转为 PNG 发送")]
    public void VisionImage_SingleFrameGif_ConvertedToPng()
    {
        var gif = CreateImage("GIF");

        var image = Assert.IsType<ImageContent>(AttachmentContentBuilder.BuildVisionImage(gif));
        Assert.Equal("image/png", image.MediaType);
        Assert.NotSame(gif, image.Data);
        Assert.Equal("89504E470D0A1A0A", Convert.ToHexString(image.Data!.AsSpan(0, 8)));
    }

    [Fact]
    [DisplayName("视觉图片—动图 GIF 不发送给视觉模型")]
    public void VisionImage_AnimatedGif_Rejected()
    {
        var frames = new[]
        {
            ImageFrame.Create(2, 2, PixelFormat.Rgba32),
            ImageFrame.Create(2, 2, PixelFormat.Rgba32),
        };
        var gif = ImageCodecs.Encode(frames, "gif");

        Assert.Null(AttachmentContentBuilder.BuildVisionImage(gif));
    }

    [Fact]
    [DisplayName("视觉图片—Imaging 可识别但不在视觉白名单内的格式不发送")]
    public void VisionImage_UnsupportedImageFormat_Rejected()
    {
        var tiff = new TiffCodec().Encode(ImageFrame.Create(2, 2, PixelFormat.Rgba32));

        Assert.NotEqual("Unknown", ImageCodecs.DetectFormat(tiff));
        Assert.Null(AttachmentContentBuilder.BuildVisionImage(tiff));
    }

    [Fact]
    [DisplayName("视觉图片—PNG 签名但缺少有效尺寸不发送给模型")]
    public void VisionImage_IncompletePng_Rejected()
    {
        Byte[] data = [137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 0];
        Assert.Null(AttachmentContentBuilder.BuildVisionImage(data));
    }

    [Fact]
    [DisplayName("视觉图片—IHDR 块长度错误不发送给模型")]
    public void VisionImage_InvalidIhdrLength_Rejected()
    {
        // IHDR 长度必须是 13 字节；这里声明为 12，即使宽高字节有效也应拒绝。
        Byte[] data = [137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 12, 73, 72, 68, 82, 0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0, 0, 0, 0, 0, 0];
        Assert.Null(AttachmentContentBuilder.BuildVisionImage(data));
    }

    [Theory]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>")]
    [InlineData("GIF89a000000000000")]
    [InlineData("<p>document not an image</p>")]
    [DisplayName("视觉图片—SVG、损坏的图片及不全的 GIF 不发送给视觉模型")]
    public void VisionImage_Unsupported_Rejected(String text)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(text);
        Assert.Null(AttachmentContentBuilder.BuildVisionImage(bytes));
    }
    #endregion

    #region 消息组装
    [Fact]
    [DisplayName("组装消息—纯文本无附件退化为文本消息")]
    public void Build_TextOnly_ReturnsPlainMessage()
    {
        var msg = AttachmentContentBuilder.Build(null, "你好");

        Assert.Equal("user", msg.Role);
        Assert.Equal("你好", msg.Content);
        Assert.Null(msg.Contents);
    }

    [Fact]
    [DisplayName("组装消息—空附件与空文本不产生内容")]
    public void Build_EmptyEverything_ReturnsEmptyMessage()
    {
        var msg = AttachmentContentBuilder.Build("[]", null);

        Assert.Equal("user", msg.Role);
        Assert.Null(msg.Content);
        Assert.Null(msg.Contents);
    }

    [Fact]
    [DisplayName("组装消息—仅内联图片时只含图片内容")]
    public void Build_InlineImageOnly_ReturnsImageContent()
    {
        var image = new ImageContent { Data = [1, 2, 3], MediaType = "image/png" };

        var msg = AttachmentContentBuilder.Build(null, null, [image]);

        Assert.NotNull(msg.Contents);
        Assert.Single(msg.Contents!);
        Assert.Same(image, msg.Contents![0]);
    }

    [Fact]
    [DisplayName("组装消息—文本加内联图片保持图片在前文本在后")]
    public void Build_TextAndImage_KeepsOrder()
    {
        var image = new ImageContent { Uri = "https://example.com/a.png" };

        var msg = AttachmentContentBuilder.Build(null, "这是什么", [image]);

        Assert.NotNull(msg.Contents);
        Assert.Equal(2, msg.Contents!.Count);
        Assert.IsType<ImageContent>(msg.Contents[0]);
        var text = Assert.IsType<TextContent>(msg.Contents[1]);
        Assert.Equal("这是什么", text.Text);
    }

    [Fact]
    [DisplayName("组装消息—多张内联图片全部保留")]
    public void Build_MultipleImages_AllKept()
    {
        var a = new ImageContent { Uri = "https://example.com/a.png" };
        var b = new ImageContent { Uri = "https://example.com/b.png" };

        var msg = AttachmentContentBuilder.Build(null, "对比两张图", [a, b]);

        Assert.NotNull(msg.Contents);
        Assert.Equal(3, msg.Contents!.Count);
        Assert.Equal(2, CountImages(msg.Contents));
    }
    #endregion

    private static Int32 CountImages(IList<AIContent> contents)
    {
        var count = 0;
        foreach (var item in contents)
        {
            if (item is ImageContent) count++;
        }
        return count;
    }
}
