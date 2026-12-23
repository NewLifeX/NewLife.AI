using System.Collections;

namespace NewLife.AI.Tools;

/// <summary>工具循环回填 assistant 历史时允许保留的协议回放字段</summary>
/// <remarks>
/// 只复制模型下一轮必须原样看到的签名类扩展字段，避免展示字段或其他临时元数据混入历史。
/// 新增协议需要回放字段时，在此登记白名单即可让流式与非流式共用同一规则。
/// </remarks>
internal static class ToolReplayItems
{
    /// <summary>允许回填到 assistant 历史消息的扩展字段白名单</summary>
    private static readonly String[] _keys =
    [
        "Signature",
        "RedactedThinking",
        "ThoughtSignature",
    ];

    /// <summary>从消息扩展字段中按白名单复制回放字段，并复制可变的列表值</summary>
    /// <param name="source">模型响应消息的扩展字段</param>
    /// <returns>仅包含白名单回放字段的新字典</returns>
    public static Dictionary<String, Object?> CopyFrom(IDictionary<String, Object?>? source)
    {
        var items = new Dictionary<String, Object?>();
        Merge(items, source);
        return items;
    }

    /// <summary>按白名单合并一帧或整条消息的回放字段。字符串取最新非空值，列表按到达顺序追加</summary>
    /// <param name="target">累积回放字段的目标字典</param>
    /// <param name="source">待合并的扩展字段</param>
    public static void Merge(IDictionary<String, Object?> target, IDictionary<String, Object?>? source)
    {
        if (target == null || source == null || source.Count == 0) return;

        foreach (var key in _keys)
        {
            if (!source.TryGetValue(key, out var value) || value == null) continue;

            if (value is String text)
            {
                if (!text.IsNullOrEmpty()) target[key] = text;
            }
            else if (value is IList<String> strings)
            {
                if (strings.Count == 0) continue;
                if (target.TryGetValue(key, out var existing) && existing is List<String> list)
                    list.AddRange(strings);
                else
                    target[key] = new List<String>(strings);
            }
            else if (value is IList<Object> objects)
            {
                if (objects.Count == 0) continue;
                if (target.TryGetValue(key, out var existing) && existing is List<Object> list)
                    list.AddRange(objects);
                else
                    target[key] = new List<Object>(objects);
            }
            else if (value is IEnumerable enumerable)
            {
                var values = new List<Object>();
                foreach (var item in enumerable)
                {
                    if (item != null) values.Add(item);
                }
                if (values.Count == 0) continue;
                if (target.TryGetValue(key, out var existing) && existing is List<Object> list)
                    list.AddRange(values);
                else
                    target[key] = values;
            }
            else
            {
                // 未来协议可能使用布尔或数值型回放标记；白名单字段以外仍不可进入历史
                target[key] = value;
            }
        }
    }
}
