using System;
using System.Collections.Generic;
using NewLife.Serialization;

namespace NewLife.AI.Tools;

/// <summary>解析一次工具调用实际需要审批的目标。通用调度器 call_tool 转发时，按目标工具与目标参数评估权限并创建审批单。</summary>
public static class ToolApprovalTargetResolver
{
    /// <summary>通用工具调度器名称</summary>
    public const String DispatcherName = "call_tool";

    /// <summary>解析一次工具调用应审批的真实目标。</summary>
    /// <param name="toolName">模型调用的工具名</param>
    /// <param name="argumentsJson">模型传入的参数 JSON</param>
    /// <returns>目标工具名与目标参数；非调度器调用或无法解析目标时原样返回</returns>
    public static (String ToolName, String? ArgumentsJson) Resolve(String toolName, String? argumentsJson)
    {
        if (!String.Equals(toolName, DispatcherName, StringComparison.OrdinalIgnoreCase) || argumentsJson.IsNullOrWhiteSpace())
            return (toolName, argumentsJson);

        try
        {
            var parsed = JsonParser.Decode(argumentsJson!);
            if (parsed == null) return (toolName, argumentsJson);

            var name = FindValue(parsed, "name")?.ToString()?.Trim();
            if (name.IsNullOrEmpty()) return (toolName, argumentsJson);

            // 嵌套调用自身不是业务目标，保持调度器名字，交由执行阶段拒绝自调用
            if (String.Equals(name, DispatcherName, StringComparison.OrdinalIgnoreCase))
                return (toolName, argumentsJson);

            var value = FindValue(parsed, "arguments");
            var targetArgs = value switch
            {
                null => "{}",
                String text => text.IsNullOrWhiteSpace() ? "{}" : text,
                _ => value.ToJson(),
            };
            return (name!, targetArgs);
        }
        catch
        {
            // 参数无法解析时由目标执行阶段返回参数错误；审批仍按调度器本身处理，避免漏审批
            return (toolName, argumentsJson);
        }
    }

    private static Object? FindValue(IDictionary<String, Object?> parsed, String key)
    {
        if (parsed.TryGetValue(key, out var value)) return value;

        foreach (var item in parsed)
        {
            if (String.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase)) return item.Value;
        }

        return null;
    }
}
