namespace NewLife.AI.Tools;

/// <summary>步骤循环的工具调用去重判定策略。决定一个调用是同轮重复、跨轮重复还是应正常执行。</summary>
public interface IStepDeduplicationPolicy
{
    /// <summary>检查并登记本轮调用</summary>
    /// <param name="toolName">工具名称</param>
    /// <param name="arguments">参数 JSON 字符串（模型原文）</param>
    /// <param name="roundKeys">同轮去重集合；未命中重复时会登记当前调用</param>
    /// <param name="sessionKeys">请求级跨轮去重集合；只由调用方在首次成功执行后登记</param>
    /// <returns>去重类型；<see cref="StepDuplicateKind.None"/> 表示允许执行</returns>
    StepDuplicateKind CheckDuplicate(String toolName, String? arguments, ISet<String> roundKeys, ISet<String> sessionKeys);
}
