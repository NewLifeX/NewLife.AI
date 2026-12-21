using NewLife.AI.Models;

namespace NewLife.AI.Tools;

/// <summary>步骤循环的连续失败处理策略。负责更新连续失败计数、按阈值注入换思路提示，并判断是否达到最大连续错误预算。</summary>
public interface IStepFailurePolicy
{
    /// <summary>评估一轮工具结果</summary>
    /// <param name="roundSummaries">本轮工具调用摘要</param>
    /// <param name="workMessages">工作消息列表；达到升级阈值时可能追加一条用户角色提示</param>
    /// <param name="state">连续失败计数状态，会被就地更新</param>
    /// <param name="escalationThreshold">注入换思路提示的连续失败轮数阈值；≤0 表示不提示</param>
    /// <param name="budget">运行预算；用于读取最大连续错误轮数</param>
    /// <returns>达到最大连续错误预算时返回 true，调用方应终止循环</returns>
    Boolean Evaluate(IList<ToolCallSummary> roundSummaries, IList<ChatMessage> workMessages, StepFailureState state, Int32 escalationThreshold, RunBudget? budget);
}
