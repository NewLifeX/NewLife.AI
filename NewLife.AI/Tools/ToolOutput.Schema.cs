#if NET8_0_OR_GREATER
using System;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NewLife.AI.Tools;

/// <summary>工具规范输出的 JSON Schema 校验实现（net8.0+）</summary>
public sealed partial class ToolOutput
{
    private Boolean TryValidateSchema(out String? error)
    {
        error = null;

        JsonDocument schema;
        try
        {
            schema = JsonDocument.Parse(Schema!);
        }
        catch (JsonException ex)
        {
            error = $"Invalid schema JSON: {ex.Message}";
            return false;
        }

        using (schema)
        {
            using var value = JsonDocument.Parse(Json);
            try
            {
                error = ValidateElement(value.RootElement, schema.RootElement, "$");
            }
            catch (Exception ex)
            {
                error = $"Schema validation failed: {ex.Message}";
            }
            return error == null;
        }
    }

    private static String? ValidateElement(JsonElement value, JsonElement schema, String path)
    {
        if (schema.ValueKind == JsonValueKind.True) return null;
        if (schema.ValueKind == JsonValueKind.False) return $"{path}: schema rejects all values";
        if (schema.ValueKind != JsonValueKind.Object) return null;

        if (schema.TryGetProperty("allOf", out var allOf) && allOf.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in allOf.EnumerateArray())
            {
                var error = ValidateElement(value, item, path);
                if (error != null) return error;
            }
        }

        if (schema.TryGetProperty("anyOf", out var anyOf) && anyOf.ValueKind == JsonValueKind.Array)
        {
            var matched = false;
            foreach (var item in anyOf.EnumerateArray())
            {
                if (ValidateElement(value, item, path) == null) { matched = true; break; }
            }
            if (!matched) return $"{path}: value does not match anyOf";
        }

        if (schema.TryGetProperty("oneOf", out var oneOf) && oneOf.ValueKind == JsonValueKind.Array)
        {
            var count = 0;
            foreach (var item in oneOf.EnumerateArray())
            {
                if (ValidateElement(value, item, path) == null) count++;
            }
            if (count != 1) return $"{path}: value matches {count} oneOf branches, expected exactly 1";
        }

        if (schema.TryGetProperty("not", out var notSchema) && ValidateElement(value, notSchema, path) == null)
            return $"{path}: value matches the disallowed schema";

        if (schema.TryGetProperty("enum", out var enumValues) && enumValues.ValueKind == JsonValueKind.Array)
        {
            var matched = false;
            foreach (var item in enumValues.EnumerateArray())
            {
                if (item.GetRawText() == value.GetRawText()) { matched = true; break; }
            }
            if (!matched) return $"{path}: value is not one of the allowed enum values";
        }

        if (schema.TryGetProperty("const", out var constValue) && constValue.GetRawText() != value.GetRawText())
            return $"{path}: value does not equal const";

        if (schema.TryGetProperty("type", out var typeElement))
        {
            var typeError = ValidateType(value, typeElement, path);
            if (typeError != null) return typeError;
        }

        if (value.ValueKind == JsonValueKind.Object)
        {
            var propertyError = ValidateObject(value, schema, path);
            if (propertyError != null) return propertyError;
        }
        else if (value.ValueKind == JsonValueKind.Array)
        {
            var arrayError = ValidateArray(value, schema, path);
            if (arrayError != null) return arrayError;
        }
        else if (value.ValueKind == JsonValueKind.String)
        {
            var stringError = ValidateString(value, schema, path);
            if (stringError != null) return stringError;
        }
        else if (value.ValueKind == JsonValueKind.Number)
        {
            var numberError = ValidateNumber(value, schema, path);
            if (numberError != null) return numberError;
        }

        return null;
    }

    private static String? ValidateType(JsonElement value, JsonElement typeElement, String path)
    {
        if (typeElement.ValueKind == JsonValueKind.String)
            return MatchesType(value, typeElement.GetString()) ? null : $"{path}: expected {typeElement.GetString()}, got {GetTypeName(value)}";

        if (typeElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in typeElement.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String && MatchesType(value, item.GetString())) return null;
            }
            return $"{path}: value type {GetTypeName(value)} is not allowed";
        }

        return null;
    }

    private static Boolean MatchesType(JsonElement value, String? type) => type switch
    {
        "object" => value.ValueKind == JsonValueKind.Object,
        "array" => value.ValueKind == JsonValueKind.Array,
        "string" => value.ValueKind == JsonValueKind.String,
        "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "null" => value.ValueKind == JsonValueKind.Null,
        "number" => value.ValueKind == JsonValueKind.Number,
        "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) && Math.Truncate(number) == number,
        _ => true,
    };

    private static String? ValidateObject(JsonElement value, JsonElement schema, String path)
    {
        if (schema.TryGetProperty("required", out var required) && required.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in required.EnumerateArray())
            {
                var name = item.GetString();
                if (!String.IsNullOrEmpty(name) && !value.TryGetProperty(name, out _))
                    return $"{path}: required property '{name}' is missing";
            }
        }

        var hasProperties = schema.TryGetProperty("properties", out var properties) && properties.ValueKind == JsonValueKind.Object;
        if (hasProperties)
        {
            foreach (var property in properties.EnumerateObject())
            {
                if (value.TryGetProperty(property.Name, out var propertyValue))
                {
                    var error = ValidateElement(propertyValue, property.Value, $"{path}.{property.Name}");
                    if (error != null) return error;
                }
            }
        }

        if (schema.TryGetProperty("additionalProperties", out var additional))
        {
            foreach (var property in value.EnumerateObject())
            {
                if (hasProperties && properties.TryGetProperty(property.Name, out _)) continue;

                if (additional.ValueKind == JsonValueKind.False)
                    return $"{path}: additional property '{property.Name}' is not allowed";
                if (additional.ValueKind == JsonValueKind.Object)
                {
                    var error = ValidateElement(property.Value, additional, $"{path}.{property.Name}");
                    if (error != null) return error;
                }
            }
        }

        var propertyCount = value.EnumerateObject().Count();
        if (schema.TryGetProperty("minProperties", out var minProperties) && minProperties.TryGetInt32(out var min) && propertyCount < min)
            return $"{path}: expected at least {min} properties";
        if (schema.TryGetProperty("maxProperties", out var maxProperties) && maxProperties.TryGetInt32(out var max) && propertyCount > max)
            return $"{path}: expected at most {max} properties";

        return null;
    }

    private static String? ValidateArray(JsonElement value, JsonElement schema, String path)
    {
        if (schema.TryGetProperty("items", out var items))
        {
            var index = 0;
            foreach (var item in value.EnumerateArray())
            {
                var error = ValidateElement(item, items, $"{path}[{index}]");
                if (error != null) return error;
                index++;
            }
        }

        var length = value.GetArrayLength();
        if (schema.TryGetProperty("minItems", out var minItems) && minItems.TryGetInt32(out var min) && length < min)
            return $"{path}: expected at least {min} items";
        if (schema.TryGetProperty("maxItems", out var maxItems) && maxItems.TryGetInt32(out var max) && length > max)
            return $"{path}: expected at most {max} items";

        if (schema.TryGetProperty("uniqueItems", out var unique) && unique.ValueKind == JsonValueKind.True)
        {
            var seen = new HashSet<String>(StringComparer.Ordinal);
            foreach (var item in value.EnumerateArray())
            {
                if (!seen.Add(item.GetRawText())) return $"{path}: array items must be unique";
            }
        }

        return null;
    }

    private static String? ValidateString(JsonElement value, JsonElement schema, String path)
    {
        var text = value.GetString() ?? String.Empty;
        if (schema.TryGetProperty("minLength", out var minLength) && minLength.TryGetInt32(out var min) && text.Length < min)
            return $"{path}: expected at least {min} characters";
        if (schema.TryGetProperty("maxLength", out var maxLength) && maxLength.TryGetInt32(out var max) && text.Length > max)
            return $"{path}: expected at most {max} characters";

        if (schema.TryGetProperty("pattern", out var pattern) && pattern.ValueKind == JsonValueKind.String)
        {
            try
            {
                if (!Regex.IsMatch(text, pattern.GetString()!, RegexOptions.None, TimeSpan.FromSeconds(1)))
                    return $"{path}: value does not match pattern";
            }
            catch (ArgumentException)
            {
                return $"{path}: schema contains an invalid pattern";
            }
        }

        return null;
    }

    private static String? ValidateNumber(JsonElement value, JsonElement schema, String path)
    {
        if (!value.TryGetDouble(out var number)) return null;

        if (schema.TryGetProperty("minimum", out var minimum) && minimum.TryGetDouble(out var min) && number < min)
            return $"{path}: value is less than minimum {min}";
        if (schema.TryGetProperty("maximum", out var maximum) && maximum.TryGetDouble(out var max) && number > max)
            return $"{path}: value is greater than maximum {max}";
        if (schema.TryGetProperty("exclusiveMinimum", out var exclusiveMinimum) && exclusiveMinimum.TryGetDouble(out var exclusiveMin) && number <= exclusiveMin)
            return $"{path}: value must be greater than {exclusiveMin}";
        if (schema.TryGetProperty("exclusiveMaximum", out var exclusiveMaximum) && exclusiveMaximum.TryGetDouble(out var exclusiveMax) && number >= exclusiveMax)
            return $"{path}: value must be less than {exclusiveMax}";
        if (schema.TryGetProperty("multipleOf", out var multipleOf) && multipleOf.TryGetDouble(out var factor) && factor > 0)
        {
            var quotient = number / factor;
            if (Math.Abs(quotient - Math.Round(quotient)) > 1e-9)
                return $"{path}: value is not a multiple of {factor}";
        }

        return null;
    }

    private static String GetTypeName(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => "object",
        JsonValueKind.Array => "array",
        JsonValueKind.String => "string",
        JsonValueKind.Number => "number",
        JsonValueKind.True or JsonValueKind.False => "boolean",
        JsonValueKind.Null => "null",
        _ => "unknown",
    };
}
#endif
