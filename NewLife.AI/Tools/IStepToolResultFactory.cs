using NewLife.AI.Models;

namespace NewLife.AI.Tools;

/// <summary>步骤循环中工具去重结果的构造策略。负责生成占位、复用和重复失败三种结果文本。</summary>
public interface IStepToolResultFactory
{
    /// <summary>构建去重占位结果，带 <c>DedupPlaceholder</c> 标记供后续替换为复用结果</summary>
    /// <param name="toolName">工具名称</param>
    /// <param name="llmText">LLM 受众去重说明</param>
    /// <returns>去重占位结果</returns>
    ToolResult BuildDedupResult(String toolName, String llmText);

    /// <summary>构建去重复用结果：用户受众复用首次结果内容，LLM 受众使用简短说明</summary>
    /// <param name="toolName">工具名称</param>
    /// <param name="cached">首次执行结果</param>
    /// <returns>复用结果</returns>
    ToolResult BuildReuseResult(String toolName, IToolResult cached);

    /// <summary>构建跨轮重复失败占位结果</summary>
    /// <param name="toolName">工具名称</param>
    /// <param name="reason">此前失败原因摘要</param>
    /// <returns>带错误标记的占位结果</returns>
    ToolResult BuildRepeatFailureResult(String toolName, String? reason);
}
