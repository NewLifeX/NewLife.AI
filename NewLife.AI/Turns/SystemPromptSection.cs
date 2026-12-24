namespace NewLife.AI.Turns;

/// <summary>系统提示词命名段。稳定名称标识同一来源的系统文本，供跨轮增量投递比较。</summary>
/// <param name="Name">稳定段名。同一来源跨轮保持相同，用于判断新增、替换或退役</param>
/// <param name="Text">段正文</param>
public sealed record SystemPromptSection(String Name, String Text);
