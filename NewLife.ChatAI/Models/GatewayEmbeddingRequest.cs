using System.Text.Json;

namespace NewLife.ChatAI.Models;

/// <summary>OpenAI 兼容嵌入请求。input 字段按协议允许字符串或字符串数组两种形式</summary>
/// <remarks>
/// 官方 OpenAI Embeddings API 的 input 为 string | string[] | number[] | number[][]，
/// 直接用 IList&lt;String&gt; 绑定会在单字符串请求上抛出 JsonException（400 INVALID_REQUEST）。
/// 这里以 Object 接收后在 <see cref="GetInputs"/> 中归一化，令牌数组形式暂不支持。
/// </remarks>
public class GatewayEmbeddingRequest
{
    /// <summary>输入文本。字符串或字符串数组</summary>
    public Object? Input { get; set; }

    /// <summary>模型编码</summary>
    public String? Model { get; set; }

    /// <summary>向量维度。支持降维的模型可指定</summary>
    public Int32? Dimensions { get; set; }

    /// <summary>编码格式。float（默认）或 base64</summary>
    public String? EncodingFormat { get; set; }

    /// <summary>用户标识。用于追踪和限流</summary>
    public String? User { get; set; }

    /// <summary>将 input 归一化为字符串列表。无法识别时返回 null</summary>
    /// <returns>输入文本列表，格式不支持时返回 null</returns>
    public IList<String>? GetInputs()
    {
        // System.Text.Json 绑定到 Object 时数组为 JsonElement
        if (Input is String str) return [str];
        if (Input is JsonElement el)
        {
            if (el.ValueKind == JsonValueKind.String) return [el.GetString() ?? ""];
            if (el.ValueKind == JsonValueKind.Array)
            {
                var list = new List<String>();
                foreach (var item in el.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.String) return null;
                    list.Add(item.GetString() ?? "");
                }
                return list;
            }
            return null;
        }
        if (Input is IEnumerable<String> strs) return strs.ToList();

        return null;
    }
}
