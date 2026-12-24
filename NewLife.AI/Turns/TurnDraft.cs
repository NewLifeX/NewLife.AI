using NewLife.AI.Handlers;

namespace NewLife.AI.Turns;

/// <summary>轮次草稿。贡献者可在这里追加系统片段、尾部片段或选择工具，检查通过后再写回本轮上下文。</summary>
public sealed class TurnDraft
{
    /// <summary>本轮上下文。由核心在创建草稿时填入，贡献者只读使用；内容写回仍以草稿为准</summary>
    public IChatContext? Context { get; init; }

    /// <summary>待注入的会话级稳定上下文片段</summary>
    public List<String> SystemSegments { get; } = [];

    /// <summary>待提交的命名系统段。由核心在贡献者执行后按来源登记，稳定段名用于跨轮比较新增、替换或退役</summary>
    public List<SystemPromptSection> SystemSections { get; } = [];

    /// <summary>待写入受控系统指令区的受信任行为指令。与普通稳定上下文不同，它每次模型调用都保留在首条 system 中，不参与历史裁剪；只允许当前显式选择的内容写入</summary>
    public List<String> InstructionSegments { get; } = [];

    /// <summary>待注入的轮次级动态上下文片段</summary>
    public List<String> TailSegments { get; } = [];

    /// <summary>本轮显式选择的工具名称集合</summary>
    public HashSet<String> SelectedTools { get; } = new(StringComparer.OrdinalIgnoreCase);
}
