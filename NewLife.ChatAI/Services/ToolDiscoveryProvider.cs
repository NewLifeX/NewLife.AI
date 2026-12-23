using System;
using System.Collections.Generic;
using System.Linq;
using NewLife.AI.Tools;
using NewLife.Collections;
using NewLife.Serialization;

namespace NewLife.ChatAI.Services;

/// <summary>工具上下文目录构建器。生成可供 <see cref="Handlers.ToolContextHandler"/> 注入到 system 消息的工具摘要文本</summary>
public class ToolDiscoveryProvider
{
    #region 方法
    /// <summary>判断是否应启用渐进式发现模式</summary>
    /// <param name="allProviders">所有工具提供者</param>
    /// <param name="threshold">工具数量阈值；小于等于 0 时始终禁用</param>
    /// <returns>工具总数超过阈值时返回 true</returns>
    public static Boolean ShouldAdvertise(IEnumerable<IToolProvider> allProviders, Int32 threshold)
    {
        if (threshold <= 0) return false;

        var count = 0;
        foreach (var p in allProviders)
        {
            count += p.GetTools().Count;
            if (count > threshold) return true;
        }

        return false;
    }

    /// <summary>构建工具目录提示词。列出所有（或排除已选中）工具的名称和描述摘要</summary>
    /// <param name="allProviders">所有工具提供者</param>
    /// <param name="excludeTools">要排除的工具名称（已选中工具）；为 null 时列出全部</param>
    /// <returns>工具目录文本，可注入系统提示词；没有可列工具时返回空字符串</returns>
    public static String BuildToolCatalog(IEnumerable<IToolProvider> allProviders, ISet<String>? excludeTools = null)
        => BuildToolCatalog(allProviders, excludeTools, null, null);

    /// <summary>构建工具目录提示词。列出所有（或排除已选中）工具的名称和描述摘要，可指定装载说明</summary>
    /// <param name="allProviders">所有工具提供者</param>
    /// <param name="excludeTools">要排除的工具名称（已选中工具）；为 null 时列出全部</param>
    /// <param name="header">首段说明；为空时使用默认的 @ 引用激活说明</param>
    /// <param name="footer">目录末尾的装载说明；为空时不追加</param>
    /// <returns>工具目录文本，可注入系统提示词；没有可列工具时返回空字符串</returns>
    public static String BuildToolCatalog(IEnumerable<IToolProvider> allProviders, ISet<String>? excludeTools, String? header, String? footer)
    {
        var sb = Pool.StringBuilder.Get();
        sb.AppendLine(header.IsNullOrEmpty()
            ? Localization.Translate("You can use the following tools. Reference a tool by @tool-name in your reply to activate it when needed:")
            : header);
        //sb.AppendLine();

        var hasAny = false;
        foreach (var p in allProviders)
        {
            foreach (var tool in p.GetTools())
            {
                var func = tool.Function;
                if (func == null) continue;
                var name = func.Name;
                if (name.IsNullOrEmpty()) continue;

                if (excludeTools != null && excludeTools.Contains(name)) continue;

                var desc = ToolSchemaLocalizer.TranslateText(func.Description);
                if (desc.IsNullOrEmpty()) desc = "No description";

                // 截断过长描述
                if (desc.Length > 80) desc = desc[..80] + "...";

                // 只输出参数名（必填保持原名，可选带 ?），不输出类型和完整 Schema。
                // 参数名能帮助模型识别“这个工具要填什么”，完整定义由 @ 直接激活，或由工具发现入口按需装载后直接调用。
                var parameters = GetParameterNames(func.Parameters);
                var paramText = parameters.Count > 0 ? $"（参数：{String.Join(", ", parameters)}）" : "";
                sb.AppendLine($"- @{name}：{desc}{paramText}");
                hasAny = true;
            }
        }

        if (!hasAny)
        {
            sb.Return();
            return String.Empty;
        }

        if (!footer.IsNullOrEmpty()) sb.AppendLine(footer);

        return sb.Return(true);
    }

    /// <summary>从参数 Schema 中提取参数名，必填保持原名，可选加 ?；解析失败时返回空列表</summary>
    /// <param name="parameters">参数 Schema 对象或 JSON 字符串</param>
    /// <returns>参数名列表，最多 12 个</returns>
    private static IList<String> GetParameterNames(Object? parameters)
    {
        var result = new List<String>();
        if (parameters == null) return result;

        try
        {
            var json = parameters is String text ? text : parameters.ToJson();
            if (json.IsNullOrEmpty()) return result;

            var dic = JsonParser.Decode(json);
            if (dic == null || !dic.TryGetValue("properties", out var value)) return result;

            var props = value as IDictionary<String, Object?>;
            if (props == null) return result;

            var required = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
            if (dic.TryGetValue("required", out var req) && req is IEnumerable<Object> requiredItems)
            {
                foreach (var item in requiredItems)
                {
                    var name = item?.ToString();
                    if (!name.IsNullOrEmpty()) required.Add(name);
                }
            }

            foreach (var name in props.Keys.Take(12))
            {
                if (name.IsNullOrEmpty()) continue;
                result.Add(required.Contains(name) ? name : name + "?");
            }
        }
        catch
        {
            // 参数 Schema 解析失败时只显示工具名和描述，不影响目录生成
        }

        return result;
    }

    /// <summary>从工具目录中提取被引用的工具名称。解析消息文本中的 @ToolName 模式</summary>
    /// <param name="content">消息内容</param>
    /// <param name="availableTools">所有可用工具名称集合</param>
    /// <returns>被引用的工具名称集合</returns>
    public static ISet<String> ExtractReferencedTools(String? content, IEnumerable<String> availableTools)
    {
        var result = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        if (content.IsNullOrEmpty()) return result;

        foreach (var toolName in availableTools)
        {
            if (content.Contains($"@{toolName}", StringComparison.OrdinalIgnoreCase))
                result.Add(toolName);
        }

        return result;
    }

    #endregion
}
