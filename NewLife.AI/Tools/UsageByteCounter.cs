using System.Text;
using NewLife.AI.Models;
using NewLife.Serialization;

namespace NewLife.AI.Tools;

/// <summary>用量字节计数器。统计请求与响应文本的 UTF-8 字节数，用于校准 Token 估算</summary>
/// <remarks>
/// <para>只统计文本类内容：消息正文、思考内容、工具名称与参数、工具 schema。
/// 图片/音频等二进制内容不计入字节数，其 Token 消耗由独立分项（InputAudioTokens/ImageCount 等）表达。</para>
/// <para>字节数与 Token 数并非固定比例：中文约 3 字节/字、英文约 1 字节/字，代码与 JSON 又不同。
/// 因此字节数只作为粗校准信号，不替代真实 Token 计数。</para>
/// </remarks>
public static class UsageByteCounter
{
    /// <summary>统计输入消息与工具定义的 UTF-8 字节数</summary>
    /// <param name="messages">消息列表</param>
    /// <param name="tools">工具定义列表，可为 null</param>
    /// <returns>UTF-8 字节数</returns>
    public static Int64 CountInput(IList<ChatMessage>? messages, IList<ChatTool>? tools)
    {
        var total = 0L;

        if (messages != null)
        {
            foreach (var message in messages)
            {
                total += CountMessage(message);
            }
        }

        if (tools != null)
        {
            foreach (var tool in tools)
            {
                // 工具 schema 整体序列化统计，避免遗漏 Parameters 的嵌套结构
                if (tool != null) total += CountText(tool.ToJson());
            }
        }

        return total;
    }

    /// <summary>统计单条消息的 UTF-8 字节数。含角色、名称、正文、思考、工具调用</summary>
    /// <param name="message">消息</param>
    /// <returns>UTF-8 字节数</returns>
    public static Int64 CountMessage(ChatMessage? message)
    {
        if (message == null) return 0;

        var total = 0L;
        total += CountText(message.Role);
        total += CountText(message.Name);
        total += CountText(message.ToolCallId);

        if (message.Contents is { Count: > 0 })
        {
            foreach (var content in message.Contents)
            {
                switch (content)
                {
                    case TextContent text:
                        total += CountText(text.Text);
                        break;
                    case FunctionCallContent call:
                        total += CountText(call.Name);
                        total += CountText(call.Arguments);
                        break;
                    case FunctionResultContent result:
                        total += CountText(result.Name);
                        total += CountText(result.Result?.ToString());
                        break;
                }
            }
        }
        else if (message.Content is String text)
            total += CountText(text);
        else if (message.Content != null)
        {
            // 网关透传场景：Content 可能是 JSON 反序列化后的字典/列表
            total += CountText(message.Content is System.Collections.IEnumerable and not String
                ? message.Content.ToJson()
                : message.Content.ToString());
        }

        total += CountText(message.ReasoningContent);

        if (message.ToolCalls != null)
        {
            foreach (var call in message.ToolCalls)
            {
                total += CountText(call.Id);
                total += CountText(call.Type);
                total += CountText(call.Function?.Name);
                total += CountText(call.Function?.Arguments);
            }
        }

        return total;
    }

    /// <summary>统计文本的 UTF-8 字节数</summary>
    /// <param name="text">文本，null 或空返回 0</param>
    /// <returns>UTF-8 字节数</returns>
    public static Int64 CountText(String? text) => text.IsNullOrEmpty() ? 0 : Encoding.UTF8.GetByteCount(text);
}
