using System;
using System.ComponentModel;
using NewLife.AI.Tools;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>工具规范输出 JSON Schema 校验测试</summary>
[DisplayName("工具规范输出校验测试")]
public class ToolOutputTests
{
    private const String ObjectSchema = """
        {
          "type": "object",
          "required": ["name", "age"],
          "properties": {
            "name": { "type": "string", "minLength": 1 },
            "age": { "type": "integer", "minimum": 0 },
            "tags": { "type": "array", "items": { "type": "string" } }
          },
          "additionalProperties": false
        }
        """;

    [Fact]
    [DisplayName("校验_合法对象通过")]
    public void TryValidate_ValidObject_Passes()
    {
        var output = new ToolOutput("""{"name":"星语","age":3,"tags":["a","b"]}""", ObjectSchema);

        Assert.True(output.TryValidate(out var error), error);
        Assert.Null(error);
    }

    [Fact]
    [DisplayName("校验_缺少必填字段失败")]
    public void TryValidate_MissingRequired_Fails()
    {
        var output = new ToolOutput("""{"name":"星语"}""", ObjectSchema);

        Assert.False(output.TryValidate(out var error));
        Assert.Contains("required property 'age'", error);
    }

    [Fact]
    [DisplayName("校验_字段类型不符失败")]
    public void TryValidate_WrongType_Fails()
    {
        var output = new ToolOutput("""{"name":"星语","age":"3"}""", ObjectSchema);

        Assert.False(output.TryValidate(out var error));
        Assert.Contains("$.age", error);
        Assert.Contains("expected integer", error);
    }

    [Fact]
    [DisplayName("校验_多余字段失败")]
    public void TryValidate_AdditionalProperty_Fails()
    {
        var output = new ToolOutput("""{"name":"星语","age":3,"extra":true}""", ObjectSchema);

        Assert.False(output.TryValidate(out var error));
        Assert.Contains("additional property 'extra'", error);
    }

    [Fact]
    [DisplayName("校验_数组项与枚举约束")]
    public void TryValidate_ArrayItemsAndEnum()
    {
        var schema = """{"type":"array","items":{"enum":["a","b"]},"minItems":1,"maxItems":2}""";

        Assert.True(new ToolOutput("""["a","b"]""", schema).TryValidate(out _));
        Assert.False(new ToolOutput("""["a","c"]""", schema).TryValidate(out var error));
        Assert.Contains("enum", error);
        Assert.False(new ToolOutput("""[]""", schema).TryValidate(out _));
    }

    [Fact]
    [DisplayName("校验_无Schema只校验JSON语法")]
    public void TryValidate_NoSchema_ChecksJsonSyntax()
    {
        Assert.True(new ToolOutput("""{"ok":true}""").TryValidate(out _));
        Assert.False(new ToolOutput("{broken").TryValidate(out var error));
        Assert.Contains("Invalid JSON", error);
    }

    [Fact]
    [DisplayName("校验_Schema自身非法时失败")]
    public void TryValidate_InvalidSchema_Fails()
    {
        var output = new ToolOutput("""{"ok":true}""", "{broken");

        Assert.False(output.TryValidate(out var error));
        Assert.Contains("Invalid schema JSON", error);
    }
}
