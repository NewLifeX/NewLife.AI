#if NET8_0_OR_GREATER
using System.Text.Json;
#endif
using NewLife.Serialization;

namespace NewLife.AI.Tools;

/// <summary>工具规范输出。承载模型可见的 JSON 值及其 JSON Schema，与前端展示内容分离</summary>
/// <remarks>
/// <para>工具可直接返回文本，也可通过 <see cref="ToolResult.WithOutput"/> 提供结构化输出。</para>
/// <para>net8.0+ 内置常用 JSON Schema 关键字校验；较早目标框架只校验 JSON 语法，Schema 交给宿主。</para>
/// </remarks>
public sealed partial class ToolOutput
{
    #region 属性
    /// <summary>规范输出 JSON 文本</summary>
    public String Json { get; }

    /// <summary>输出 JSON Schema。可选，供宿主校验或生成界面</summary>
    public String? Schema { get; }
    #endregion

    #region 构造
    /// <summary>实例化规范输出</summary>
    /// <param name="json">规范输出 JSON 文本</param>
    /// <param name="schema">输出 JSON Schema</param>
    public ToolOutput(String json, String? schema = null)
    {
        if (json == null) throw new ArgumentNullException(nameof(json));

        Json = json;
        Schema = schema;
    }
    #endregion

    #region 方法
    /// <summary>检查规范输出是否为合法 JSON</summary>
    /// <returns>合法返回 true</returns>
    public Boolean IsJsonWellFormed()
    {
#if NET8_0_OR_GREATER
        try
        {
            using var document = JsonDocument.Parse(Json);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
#else
        try
        {
            JsonParser.Decode(Json);
            return true;
        }
        catch
        {
            return false;
        }
#endif
    }

    /// <summary>按 Schema 校验规范输出。未提供 Schema 时只校验 JSON 语法</summary>
    /// <param name="error">校验失败时的错误描述；成功为 null</param>
    /// <returns>通过返回 true</returns>
    public Boolean TryValidate(out String? error)
    {
        if (!IsJsonWellFormed())
        {
            error = "Invalid JSON";
            return false;
        }

        if (String.IsNullOrWhiteSpace(Schema))
        {
            error = null;
            return true;
        }

#if NET8_0_OR_GREATER
        return TryValidateSchema(out error);
#else
        // 旧目标框架不引入 System.Text.Json；Schema 校验由宿主或升级后的运行环境完成
        error = null;
        return true;
#endif
    }
    #endregion
}
