using NewLife.AI.Models;

namespace NewLife.AI.Tools;

/// <summary>工具调用编号补齐。工具循环与无循环的直通响应共用，避免缺编号调用在协议输出阶段被当成空键丢弃</summary>
public static class ToolCallIdHelper
{
    /// <summary>为空工具调用编号补齐请求内唯一编号，保证 assistant 声明、结果回填和审批单能稳定配对</summary>
    /// <param name="toolCalls">工具调用列表；已有编号保持不变</param>
    public static void Ensure(IList<ToolCall>? toolCalls)
    {
        if (toolCalls == null || toolCalls.Count == 0) return;

        var used = new HashSet<String>(StringComparer.Ordinal);
        foreach (var tc in toolCalls)
        {
            if (tc != null && !tc.Id.IsNullOrEmpty())
                used.Add(tc.Id);
        }
        foreach (var tc in toolCalls)
        {
            if (tc == null || !tc.Id.IsNullOrEmpty()) continue;

            String id;
            do
            {
                id = "call_" + Guid.NewGuid().ToString("N");
            } while (!used.Add(id));
            tc.Id = id;
        }
    }
}
