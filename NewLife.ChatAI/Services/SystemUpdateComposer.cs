using NewLife.AI.Turns;
using NewLife.Serialization;

namespace NewLife.ChatAI.Services;

/// <summary>系统提示词增量编排。按命名段比较跨轮状态，生成新增、替换与退役通知，避免每轮重写首条 system</summary>
public static class SystemUpdateComposer
{
    private const String ReplacementTemplate = "The following instructions replace the earlier ones from {0}:";
    private const String RetirementTemplate = "The earlier instructions from {0} no longer apply.";

    /// <summary>把命名段整理为有序状态字典。空白段忽略；同名段后者覆盖前者</summary>
    /// <param name="sections">当前系统段</param>
    /// <returns>稳定段名到正文档的映射</returns>
    public static Dictionary<String, String> BuildState(IEnumerable<SystemPromptSection> sections)
    {
        var map = new Dictionary<String, String>(StringComparer.Ordinal);
        if (sections == null) return map;

        foreach (var section in sections)
        {
            if (section == null || section.Name.IsNullOrWhiteSpace()) continue;

            var text = section.Text?.Trim();
            if (text.IsNullOrEmpty()) continue;

            map[section.Name] = text;
        }
        return map;
    }

    /// <summary>序列化当前命名段状态，供助手消息持久化和下一轮比较</summary>
    /// <param name="sections">当前系统段</param>
    /// <returns>状态 JSON；没有有效段时为 {}</returns>
    public static String SerializeState(IEnumerable<SystemPromptSection> sections) => BuildState(sections).ToJson();

    /// <summary>解析助手消息持久化的系统段状态。空值、空串或格式错误均按空状态处理</summary>
    /// <param name="json">状态 JSON</param>
    /// <returns>段名到正文的映射</returns>
    public static Dictionary<String, String> ParseState(String? json)
    {
        if (json.IsNullOrWhiteSpace()) return new(StringComparer.Ordinal);

        try
        {
            var map = json.ToJsonEntity<Dictionary<String, String>>();
            if (map == null) return new(StringComparer.Ordinal);
            return new Dictionary<String, String>(map, StringComparer.Ordinal);
        }
        catch
        {
            return new(StringComparer.Ordinal);
        }
    }

    /// <summary>根据上一轮已提交状态生成本轮系统更新文本；首轮或切换模型后全量新增</summary>
    /// <param name="previous">上一轮已提交的段状态</param>
    /// <param name="current">本轮当前段列表</param>
    /// <returns>按退役通知、再新增/替换顺序排列的 system 消息正文</returns>
    public static IReadOnlyList<String> BuildUpdates(IReadOnlyDictionary<String, String> previous, IReadOnlyList<SystemPromptSection> current)
        => BuildUpdates(previous, BuildState(current));

    /// <summary>根据已提交状态生成历史回放所需的系统更新文本</summary>
    /// <param name="previous">上一轮已提交的段状态</param>
    /// <param name="current">当前已提交状态</param>
    /// <returns>按退役通知、再新增/替换顺序排列的 system 消息正文</returns>
    public static IReadOnlyList<String> BuildUpdates(IReadOnlyDictionary<String, String> previous, IReadOnlyDictionary<String, String> current)
    {
        var updates = new List<String>();
        previous ??= new Dictionary<String, String>(StringComparer.Ordinal);
        if (current == null) return updates;

        foreach (var key in previous.Keys)
        {
            if (!current.ContainsKey(key)) updates.Add(String.Format(RetirementTemplate, key));
        }

        foreach (var pair in current)
        {
            if (pair.Value.IsNullOrWhiteSpace()) continue;
            if (!previous.TryGetValue(pair.Key, out var old))
                updates.Add(pair.Value);
            else if (!String.Equals(old, pair.Value, StringComparison.Ordinal))
                updates.Add(String.Format(ReplacementTemplate, pair.Key) + "\n\n" + pair.Value);
        }
        return updates;
    }
}
