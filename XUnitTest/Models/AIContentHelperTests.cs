#nullable enable
using System.ComponentModel;
using NewLife.AI.Models;
using Xunit;

namespace XUnitTest.Models;

/// <summary>多模态内容辅助解析测试。</summary>
public class AIContentHelperTests
{
    [Fact]
    [DisplayName("ParseDataUri_带媒体类型与参数_返回MIME和base64")]
    public void ParseDataUri_WithMediaTypeAndParameters_ReturnsBoth()
    {
        var payload = AIContentHelper.ParseDataUri("data:image/png;charset=utf-8;base64,AQID", out var mediaType);

        Assert.Equal("image/png", mediaType);
        Assert.Equal("AQID", payload);
    }

    [Fact]
    [DisplayName("ParseDataUri_未声明媒体类型_返回null MIME")]
    public void ParseDataUri_WithoutMediaType_ReturnsNullMediaType()
    {
        var payload = AIContentHelper.ParseDataUri("data:;base64,AQID", out var mediaType);

        Assert.Null(mediaType);
        Assert.Equal("AQID", payload);
    }
}
