using NewLife.AI.Models;

namespace NewLife.AI.Tools;

/// <summary>默认步骤工具结果构造策略。复用原去重占位、结果复用和重复失败文案。</summary>
public sealed class StepToolResultFactory : IStepToolResultFactory
{
    /// <inheritdoc/>
    public ToolResult BuildDedupResult(String toolName, String llmText)
    {
        var dupInfo = $"{{\"kind\":\"duplicate\",\"for_user\":\"{L.T("Skipped (duplicate call)")}\"}}";
        var result = ToolResult.ForAudiences(dupInfo, L.T("[Duplicate skipped: {0}] {1}", toolName, llmText));
        result["DedupPlaceholder"] = true;
        return result;
    }

    /// <inheritdoc/>
    public ToolResult BuildReuseResult(String toolName, IToolResult cached)
    {
        var userContent = ToolResultProjection.ProjectUser(cached) ?? "";
        return ToolResult.ForAudiences(userContent, L.T("[Reused: {0}] The arguments are identical to an earlier call; the previous result is reused", toolName));
    }

    /// <inheritdoc/>
    public ToolResult BuildRepeatFailureResult(String toolName, String? reason)
    {
        var dupInfo = $"{{\"kind\":\"repeat_failure\",\"for_user\":\"{L.T("Identical call already failed; duplicate execution skipped")}\"}}";
        var why = reason.IsNullOrEmpty() ? L.T("Unknown reason") : reason;
        var llmText = L.T("[Repeated failure: {0}] The same arguments failed earlier: {1}. Do not retry as-is; change the arguments or switch to another tool or approach.", toolName, why);
        var result = ToolResult.ForAudiences(dupInfo, llmText, true);
        result["RepeatFailure"] = true;
        return result;
    }
}
