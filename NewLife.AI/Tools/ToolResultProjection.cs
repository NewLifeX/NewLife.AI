namespace NewLife.AI.Tools;

/// <summary>工具结果展示投影。纯函数，实时流、日志回放和测试共用同一套规则</summary>
public static class ToolResultProjection
{
    /// <summary>投影前端用户内容。优先取 User 受众内容块，没有时返回 null</summary>
    /// <param name="result">工具结果</param>
    /// <returns>用户内容；无用户内容时返回 null</returns>
    public static String? ProjectUser(IToolResult? result)
    {
        if (result == null) return null;

        var parts = result.Contents
            .Where(c => c.Audience.HasFlag(ToolAudience.User))
            .Select(c => c.Data)
            .ToList();
        return parts.Count > 0 ? String.Join("\n", parts) : null;
    }

    /// <summary>投影模型内容。结构化输出优先；否则拼接 Llm 受众内容块，仍为空时返回占位文本</summary>
    /// <param name="result">工具结果</param>
    /// <param name="toolName">工具名称，用于占位文本</param>
    /// <returns>模型内容</returns>
    public static String ProjectLlm(IToolResult? result, String toolName)
    {
        if (result is IStructuredToolResult { Output: { Json.Length: > 0 } output }) return output.Json;

        if (result != null)
        {
            var parts = result.Contents
                .Where(c => c.Audience.HasFlag(ToolAudience.Llm))
                .Select(c => c.Data)
                .ToList();
            if (parts.Count > 0) return String.Join("\n", parts);
        }

        // 无 Llm 内容时写占位（OpenAI 要求每个 tool_call 必须有对应 role=tool 回复）
        return L.T("[Rendered in the client: {0}] The result is already rendered in the user interface; do not insert image links or file paths in your reply", toolName);
    }

    /// <summary>同时投影用户内容与模型内容</summary>
    /// <param name="result">工具结果</param>
    /// <param name="toolName">工具名称</param>
    /// <returns>展示投影</returns>
    public static ToolPresentation Present(IToolResult? result, String toolName)
        => new(ProjectUser(result), ProjectLlm(result, toolName));
}

/// <summary>工具展示投影。用户内容与模型内容分开，避免前端渲染数据进入模型上下文</summary>
/// <param name="UserContent">前端用户内容</param>
/// <param name="LlmContent">模型可见内容</param>
public sealed record ToolPresentation(String? UserContent, String LlmContent);
