using NewLife.AI.Models;

namespace NewLife.AI.Tools;

/// <summary>步骤循环的上下文折叠策略。在整包重发前把已消费的早期工具步折叠为摘要，控制上下文体积。</summary>
public interface IStepContextFoldPolicy
{
    /// <summary>折叠早期已消费工具调用步骤，直到累积量降到预算×0.6 之下或仅剩最近一组</summary>
    /// <param name="workMessages">工作消息列表（会被就地折叠）</param>
    /// <param name="maxInput">Token 预算（≤0 不检查）</param>
    /// <param name="toolsTokens">工具 schema Token 估算</param>
    /// <returns>折叠了至少一组返回 true</returns>
    Boolean TryFoldConsumedToolSteps(List<ChatMessage> workMessages, Int32 maxInput, Int32 toolsTokens);
}
