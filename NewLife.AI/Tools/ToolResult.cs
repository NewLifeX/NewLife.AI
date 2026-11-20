using NewLife.Data;

namespace NewLife.AI.Tools;

/// <summary>工具结果默认实现。支持 String 隐式转换和 IExtend 元数据</summary>
/// <remarks>
/// <para>普通工具（99% 场景）：直接 return 字符串，隐式转换为 ToolResult，内容受众为 Both。</para>
/// <para>可视化工具（show_xxx）：显式构造 ToolResult，传入 ToolContent.ForLlm + ToolContent.ForUser/Svg。</para>
/// <para>失败场景：设置 IsError = true。</para>
/// </remarks>
public class ToolResult : IToolResult, IStructuredToolResult, IExtend
{
    #region 属性
    /// <summary>内容块列表</summary>
    public IList<ToolContent> Contents { get; } = [];

    /// <summary>是否失败</summary>
    public Boolean IsError { get; init; }

    /// <summary>规范输出。可选；提供后模型侧优先使用 JSON，前端仍使用 User 受众内容</summary>
    public ToolOutput? Output { get; set; }

    /// <summary>扩展元数据。如执行耗时、来源等</summary>
    public IDictionary<String, Object?> Items { get; } = new Dictionary<String, Object?>();

    /// <summary>通过键读写扩展元数据</summary>
    /// <param name="key">键</param>
    public Object? this[String key]
    {
        get => Items.TryGetValue(key, out var v) ? v : null;
        set => Items[key] = value;
    }
    #endregion

    #region 构造
    /// <summary>实例化空结果</summary>
    public ToolResult() { }

    /// <summary>创建双受众工具结果：User 内容发前端渲染，Llm 内容作模型摘要。可视化/文档类工具统一入口，避免重复构造</summary>
    /// <param name="userContent">前端用户受众内容（完整渲染数据）</param>
    /// <param name="llmContent">LLM 受众摘要（简短确认，避免大结果污染模型上下文）</param>
    /// <param name="isError">是否失败标记，失败时 ToolChatClient 以 error 事件发出</param>
    /// <returns>双受众工具结果</returns>
    public static ToolResult ForAudiences(String userContent, String llmContent, Boolean isError = false)
        => new(ToolContent.ForUser(userContent), ToolContent.ForLlm(llmContent)) { IsError = isError };

    /// <summary>从内容块列表构造</summary>
    public ToolResult(params ToolContent[] contents)
    {
        foreach (var c in contents) Contents.Add(c);
    }

    /// <summary>从文本构造（Both 受众）</summary>
    public ToolResult(String content)
    {
        Contents.Add(ToolContent.ForBoth(content));
    }

    /// <summary>设置规范输出并返回当前结果，便于链式构造</summary>
    /// <param name="output">规范输出</param>
    /// <returns>当前结果</returns>
    public ToolResult WithOutput(ToolOutput output)
    {
        Output = output;
        return this;
    }
    #endregion

    #region 转换
    /// <summary>String → ToolResult 隐式转换。现有 return "result" 代码零改动</summary>
    public static implicit operator ToolResult(String content) => new(content);

    /// <summary>ToolResult → String 隐式转换。提取首个 User 受众内容（优先）或首个内容块，便于测试和日志场景</summary>
    public static implicit operator String(ToolResult result)
    {
        if (result.Contents.Count == 0) return "";
        var user = result.Contents.FirstOrDefault(c => c.Audience.HasFlag(ToolAudience.User));
        return user?.Data ?? result.Contents[0].Data;
    }
    #endregion
}
