namespace NewLife.AI.Turns;

/// <summary>输出守卫的检查结果。</summary>
public readonly struct OutputGuardResult
{
    private OutputGuardResult(Boolean allowed, String? content)
    {
        Allowed = allowed;
        Content = content;
    }

    /// <summary>是否允许下发</summary>
    public Boolean Allowed { get; }

    /// <summary>改写后的文本。空表示保持原样；空字符串表示把本块改成空文本</summary>
    public String? Content { get; }

    /// <summary>放行且不改写</summary>
    /// <returns>放行结果</returns>
    public static OutputGuardResult Allow() => new(true, null);

    /// <summary>放行并改写为指定文本</summary>
    /// <param name="content">改写后的文本，可以为空字符串</param>
    /// <returns>改写结果</returns>
    public static OutputGuardResult Rewrite(String content)
    {
        if (content == null) throw new ArgumentNullException(nameof(content));

        return new(true, content);
    }

    /// <summary>拦截，不下发本块</summary>
    /// <returns>拦截结果</returns>
    public static OutputGuardResult Block() => new(false, null);
}
