using NewLife.AI.Models;

namespace NewLife.AI.Tools;

/// <summary>历史内工具声明的构造、清理与发送前完整性校验</summary>
/// <remarks>
/// 原生 Anthropic Messages 的 tool_addition 消息必须紧跟 user/tool_result 轮次，并位于下一次 assistant 调用之前。
/// 上下文折叠、压缩、硬截断和配对修复都可能丢失或挪动这些内部声明，发送前必须校验；
/// 校验失败时由调用方回退顶层完整工具表并清理声明，避免历史中保留了工具调用却没有对应工具定义。
/// </remarks>
internal static class ToolHistoryHelper
{
    /// <summary>构造内部工具声明消息。只在原生历史内追加模式下进入历史，不作为普通 system 合并到顶部</summary>
    /// <param name="tools">本次追加的工具定义</param>
    /// <returns>带内部标记的 system 消息</returns>
    public static ChatMessage BuildAdditionMessage(IReadOnlyList<ChatTool> tools)
    {
        var list = new List<ChatTool>(tools.Count);
        foreach (var tool in tools)
            list.Add(tool);
        return new ChatMessage { Role = "system", ToolAdditions = list };
    }

    /// <summary>移除消息列表中全部内部工具声明消息</summary>
    /// <param name="messages">消息列表（就地修改）</param>
    public static void RemoveToolAdditions(IList<ChatMessage> messages)
    {
        if (messages == null) return;

        for (var i = messages.Count - 1; i >= 0; i--)
        {
            if (messages[i]?.ToolAdditions is { Count: > 0 })
                messages.RemoveAt(i);
        }
    }

    /// <summary>判断消息列表是否包含内部工具声明</summary>
    /// <param name="messages">消息列表</param>
    /// <returns>存在声明返回 true</returns>
    public static Boolean HasToolAdditions(IList<ChatMessage>? messages)
    {
        if (messages == null) return false;

        foreach (var message in messages)
        {
            if (message?.ToolAdditions is { Count: > 0 }) return true;
        }
        return false;
    }

    /// <summary>判断在消息列表末尾追加一条工具声明后，声明组是否仍满足 Anthropic 的放置规则</summary>
    /// <param name="messages">当前消息列表</param>
    /// <returns>末尾声明组之前最近的非 system 消息是 user/tool 时返回 true</returns>
    public static Boolean CanAppendToolAddition(IList<ChatMessage>? messages)
    {
        if (messages == null) return false;

        for (var i = messages.Count - 1; i >= 0; i--)
        {
            var message = messages[i];
            if (message == null) return false;
            if (IsSystem(message)) continue;

            return message.Role.EqualIgnoreCase("user") || message.Role.EqualIgnoreCase("tool");
        }
        return false;
    }

    /// <summary>合并顶层工具与历史内声明的逻辑累计工具表。顶层工具优先，声明按消息顺序追加，同名去重</summary>
    /// <param name="topLevelTools">顶层 tools 基线</param>
    /// <param name="messages">当前消息列表</param>
    /// <returns>逻辑累计工具表</returns>
    public static List<ChatTool> CollectLogicalTools(IEnumerable<ChatTool>? topLevelTools, IList<ChatMessage>? messages)
    {
        var tools = new List<ChatTool>();
        var names = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        if (topLevelTools != null)
        {
            foreach (var tool in topLevelTools)
                Add(tools, names, tool);
        }
        if (messages != null)
        {
            foreach (var message in messages)
            {
                var additions = message?.ToolAdditions;
                if (additions == null) continue;

                foreach (var tool in additions)
                    Add(tools, names, tool);
            }
        }
        return tools;
    }

    /// <summary>取逻辑累计工具表中不在顶层基线的追加工具定义</summary>
    /// <param name="topLevelTools">顶层 tools 基线</param>
    /// <param name="logicalTools">逻辑累计工具表</param>
    /// <returns>追加工具列表</returns>
    public static List<ChatTool> GetAddedTools(IEnumerable<ChatTool>? topLevelTools, IEnumerable<ChatTool>? logicalTools)
    {
        var topNames = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        if (topLevelTools != null)
        {
            foreach (var tool in topLevelTools)
            {
                var name = tool?.Function?.Name;
                if (!name.IsNullOrEmpty()) topNames.Add(name!);
            }
        }

        var added = new List<ChatTool>();
        if (logicalTools != null)
        {
            foreach (var tool in logicalTools)
            {
                var name = tool?.Function?.Name;
                if (!name.IsNullOrEmpty() && !topNames.Contains(name!)) added.Add(tool!);
            }
        }
        return added;
    }

    /// <summary>校验历史内工具声明是否完整且位置合法</summary>
    /// <param name="messages">待发送消息列表</param>
    /// <param name="topLevelTools">当前顶层 tools 基线</param>
    /// <param name="logicalTools">应可用的逻辑累计工具表</param>
    /// <returns>声明完整合法返回 true；否则调用方必须回退顶层完整工具表</returns>
    public static Boolean IsValid(IList<ChatMessage>? messages, IList<ChatTool>? topLevelTools, IList<ChatTool>? logicalTools)
    {
        var topNames = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        if (topLevelTools != null)
        {
            foreach (var tool in topLevelTools)
            {
                var name = tool?.Function?.Name;
                if (!name.IsNullOrEmpty()) topNames.Add(name!);
            }
        }

        var list = messages ?? [];
        var declaredNames = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        foreach (var message in list)
        {
            var additions = message?.ToolAdditions;
            if (additions == null) continue;

            foreach (var tool in additions)
            {
                var name = tool?.Function?.Name;
                if (!name.IsNullOrEmpty()) declaredNames.Add(name!);
            }
        }

        // 逻辑累计表中已追加但不在顶层基线中的工具必须都能在历史声明中找到，防止声明被压缩/截断移除
        if (logicalTools != null)
        {
            foreach (var tool in logicalTools)
            {
                var name = tool?.Function?.Name;
                if (name.IsNullOrEmpty() || topNames.Contains(name!)) continue;
                if (!declaredNames.Contains(name!)) return false;
            }
        }

        // Anthropic 位置规则：带 tool_addition 的 system 消息组必须紧跟 user（含 tool_result）或 tool 消息，
        // 且其后只能是 assistant 或消息列表末尾；连续 system 作为一个整体判断。
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i]?.ToolAdditions is not { Count: > 0 }) continue;

            var start = i;
            while (start > 0 && IsSystem(list[start - 1])) start--;
            var end = i;
            while (end + 1 < list.Count && IsSystem(list[end + 1])) end++;

            if (start == 0) return false;
            var previous = list[start - 1];
            if (previous == null || !(previous.Role.EqualIgnoreCase("user") || previous.Role.EqualIgnoreCase("tool"))) return false;
            if (end + 1 < list.Count && !IsAssistant(list[end + 1])) return false;

            i = end;
        }

        return true;
    }

    private static void Add(List<ChatTool> tools, HashSet<String> names, ChatTool? tool)
    {
        var name = tool?.Function?.Name;
        if (tool == null || name.IsNullOrEmpty() || !names.Add(name!)) return;

        tools.Add(tool);
    }

    private static Boolean IsSystem(ChatMessage? message)
        => message != null && message.Role != null && message.Role.EqualIgnoreCase("system");

    private static Boolean IsAssistant(ChatMessage? message)
        => message != null && message.Role != null && message.Role.EqualIgnoreCase("assistant");
}
