using NewLife.AI.Models;

namespace NewLife.AI.Clients;

/// <summary>JSON 动态值归一化。把 ASP.NET Core 用 System.Text.Json 反序列化到 Object 时产生的 JsonElement 转为字典、列表与基元</summary>
/// <remarks>
/// 网关入站由 System.Text.Json 反序列化，协议模型的 Object 字段（input/system/args 等）会得到 JsonElement；
/// 后续统一处理逻辑只认识 Dictionary/IList/基元，故在消费前先归一化。
/// 非 JsonElement 值原样返回，便于库内调用方继续传字典或 POCO。
/// </remarks>
internal static class JsonValueHelper
{
    /// <summary>归一化动态 JSON 值</summary>
    /// <param name="value">动态值，可为 JsonElement、字典、列表、字符串、数值、布尔或 null</param>
    /// <returns>字典、列表、字符串、数值、布尔或 null</returns>
    public static Object? Normalize(Object? value)
    {
#if NETCOREAPP
        if (value is System.Text.Json.JsonElement element)
        {
            return element.ValueKind switch
            {
                System.Text.Json.JsonValueKind.Object => element.ToDictionary(),
                System.Text.Json.JsonValueKind.Array => element.ToArray(),
                System.Text.Json.JsonValueKind.String => element.GetString(),
                System.Text.Json.JsonValueKind.Number => element.TryGetInt64(out var number)
                    ? (number is >= Int32.MinValue and <= Int32.MaxValue ? (Object)(Int32)number : number)
                    : element.GetDouble(),
                System.Text.Json.JsonValueKind.True => true,
                System.Text.Json.JsonValueKind.False => false,
                _ => null,
            };
        }
#endif
        return value;
    }

    /// <summary>归一化列表中的每个动态值</summary>
    /// <param name="values">动态值列表</param>
    /// <returns>归一化后的列表；入参为 null 时返回 null</returns>
    public static IList<Object>? NormalizeList(IList<Object>? values)
    {
        if (values == null) return null;

        var list = new List<Object>(values.Count);
        foreach (var item in values)
            list.Add(Normalize(item)!);

        return list;
    }

    /// <summary>归一化工具定义。函数参数与扩展配置可能来自 System.Text.Json 的 JsonElement，需转为字典后才能被上游 FastJson 正确序列化</summary>
    /// <param name="tools">工具列表</param>
    /// <returns>归一化后的工具列表；入参为 null 时返回 null</returns>
    public static IList<ChatTool>? NormalizeTools(IList<ChatTool>? tools)
    {
        if (tools == null) return null;

        var list = new List<ChatTool>(tools.Count);
        foreach (var tool in tools)
        {
            if (tool == null) continue;

            var function = tool.Function;
            if (function?.Parameters != null)
            {
                function = new FunctionDefinition
                {
                    Name = function.Name,
                    Description = function.Description,
                    Parameters = Normalize(function.Parameters),
                };
            }

            list.Add(new ChatTool
            {
                Type = tool.Type,
                Function = function,
                Mcp = tool.Mcp,
                Config = Normalize(tool.Config),
            });
        }

        return list;
    }
}
