#if NET8_0_OR_GREATER
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NewLife.AI.Clients.OpenAI;

/// <summary>字符串列表转换器。兼容 OpenAI 协议中 stop 等字段既可为单个字符串、也可为字符串数组的写法</summary>
public class FlexibleStringListConverter : JsonConverter<IList<String>>
{
    /// <inheritdoc/>
    public override IList<String>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null) return null;

        if (reader.TokenType == JsonTokenType.String)
            return [reader.GetString() ?? ""];

        if (reader.TokenType == JsonTokenType.StartArray)
        {
            var list = new List<String>();
            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.EndArray) break;
                if (reader.TokenType == JsonTokenType.String)
                    list.Add(reader.GetString() ?? "");
            }
            return list;
        }

        throw new JsonException("Expected string or array of strings");
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, IList<String> value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var item in value)
            writer.WriteStringValue(item);
        writer.WriteEndArray();
    }
}
#endif
