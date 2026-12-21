using NewLife.AI.Models;

namespace NewLife.AI.Tools;

/// <summary>默认连续失败处理策略。整轮所有工具均失败才计数；达升级阈值注入具名换思路提示，达硬上限返回终止。</summary>
public sealed class StepFailurePolicy : IStepFailurePolicy
{
    /// <inheritdoc/>
    public Boolean Evaluate(IList<ToolCallSummary> roundSummaries, IList<ChatMessage> workMessages, StepFailureState state, Int32 escalationThreshold, RunBudget? budget)
    {
        var allFailed = roundSummaries.Count > 0 && roundSummaries.All(s => s.IsError);
        if (allFailed)
        {
            state.ConsecutiveFailureRounds++;
            state.ConsecutiveErrorRounds++;
        }
        else
        {
            state.ConsecutiveFailureRounds = 0;
            state.ConsecutiveErrorRounds = 0;
        }

        if (escalationThreshold > 0 && state.ConsecutiveFailureRounds >= escalationThreshold)
        {
            // 具名失败工具（对标 Harness 实证：具体错误/指引比泛化提示显著提升模型自修复率 31%→78%）
            var failedNames = String.Join("、", roundSummaries.Where(s => s.IsError).Select(s => s.ToolName).Distinct());
            workMessages.Add(new ChatMessage
            {
                Role = "user",
                Content = failedNames.IsNullOrEmpty()
                    ? L.T("[System] Tools have failed for {0} consecutive rounds. Try a different approach, or call the ask_user tool to ask the user for help.", state.ConsecutiveFailureRounds)
                    : L.T("[System] Tool calls have failed for {0} consecutive rounds (failed tools: {1}). Stop retrying the same tools; change the arguments or switch to another tool or approach, and call the ask_user tool if help is needed.", state.ConsecutiveFailureRounds, failedNames)
            });
            state.ConsecutiveFailureRounds = 0;
        }

        var maxErrors = budget?.MaxConsecutiveErrorRounds ?? 0;
        return maxErrors > 0 && state.ConsecutiveErrorRounds >= maxErrors;
    }
}
