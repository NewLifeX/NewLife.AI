namespace NewLife.AI.Tools;

/// <summary>Token 预算计算结果。输入预算与本次输出上限</summary>
/// <remarks>
/// <para><see cref="InputBudget"/> 为 -1 表示不限制上下文（与模型 ContextLength 的负值语义一致）。</para>
/// <para><see cref="MaxTokens"/> 为 0 表示调用方未指定、也不使用默认值，应沿用上游默认。</para>
/// </remarks>
public readonly struct TokenBudget
{
    /// <summary>输入 Token 预算。请求消息 + 工具 schema 的估算总量不应超过此值；-1 表示不限制</summary>
    public Int32 InputBudget { get; }

    /// <summary>本次输出上限。作为 max_tokens 发送给上游；0 表示不主动设置</summary>
    public Int32 MaxTokens { get; }

    /// <summary>初始化预算结果</summary>
    /// <param name="inputBudget">输入预算；-1 表示不限制</param>
    /// <param name="maxTokens">输出上限；0 表示不主动设置</param>
    public TokenBudget(Int32 inputBudget, Int32 maxTokens)
    {
        InputBudget = inputBudget;
        MaxTokens = maxTokens;
    }
}

/// <summary>上下文窗口与输出预算计算器</summary>
/// <remarks>
/// <para>主流大模型服务商的上下文约束是“输入 Token + 输出 Token ≤ 上下文窗口”，
/// 输出上限单独约束（如 DeepSeek V4：窗口 1M、max_tokens 最大 384K）。
/// 因此输入预算必须从窗口里扣掉本次输出上限，而不能固定按窗口的某个比例预留。</para>
/// <para>计算顺序：先确定本次输出上限（调用方指定 &gt; 系统默认），再钳制到模型输出上限，
/// 最后用“窗口 − 输出上限”得到输入预算；并保证至少保留 <see cref="MinInputTokens"/> 的输入空间。
/// 系统默认输出额外限制为不超过窗口一半，避免默认值几乎吃满小窗口模型的输入空间。</para>
/// </remarks>
public static class TokenBudgetCalculator
{
    /// <summary>默认上下文窗口（Token）。模型未配置 ContextLength 时使用</summary>
    public const Int32 DefaultContextLength = 128 * 1024;

    /// <summary>最少保留的输入 Token 数。避免输出上限把输入空间挤到无法工作</summary>
    public const Int32 MinInputTokens = 1024;

    /// <summary>计算输入预算与本次输出上限</summary>
    /// <param name="contextLength">模型上下文窗口（输入 + 输出共享）。0 使用 <see cref="DefaultContextLength"/>，负值表示不限制</param>
    /// <param name="maxOutputTokens">模型最大输出 Token 数。0 表示未知</param>
    /// <param name="requestedMaxTokens">调用方指定的输出上限。null 或 ≤0 表示未指定</param>
    /// <param name="defaultMaxTokens">系统默认输出上限。调用方未指定时使用；0 表示不主动设置</param>
    /// <returns>输入预算与输出上限</returns>
    /// <example>
    /// <code>
    /// // DeepSeek V4：窗口 1M、最大输出 384K，调用方要求 384K 输出 → 输入预算 640K
    /// var budget = TokenBudgetCalculator.Calculate(1048576, 393216, 393216, 8192);
    /// // budget.InputBudget = 655360, budget.MaxTokens = 393216
    ///
    /// // 未指定输出，系统默认 8K → 输入预算约 1.016M
    /// budget = TokenBudgetCalculator.Calculate(1048576, 393216, null, 8192);
    /// // budget.InputBudget = 1040384, budget.MaxTokens = 8192
    /// </code>
    /// </example>
    public static TokenBudget Calculate(Int32 contextLength, Int32 maxOutputTokens, Int32? requestedMaxTokens, Int32 defaultMaxTokens)
    {
        if (contextLength == 0) contextLength = DefaultContextLength;

        var requested = requestedMaxTokens is > 0;
        var maxTokens = requested ? requestedMaxTokens.GetValueOrDefault() : defaultMaxTokens > 0 ? defaultMaxTokens : 0;
        if (maxTokens > 0 && maxOutputTokens > 0 && maxTokens > maxOutputTokens) maxTokens = maxOutputTokens;

        if (contextLength < 0) return new TokenBudget(-1, maxTokens);

        if (maxTokens <= 0) return new TokenBudget(contextLength, 0);

        // 至少保留一段输入空间，避免超大输出请求把窗口全部吃掉
        var minInput = Math.Min(MinInputTokens, Math.Max(1, contextLength - 1));

        // 默认输出（调用方未显式指定）最多占窗口一半：思考模式默认 64K 在 32K 窗口模型上会被钳制成 31K，
        // 输入只剩 MinInputTokens，而输入还含工具 schema，直接触发上下文守卫中断且无任何回复
        if (!requested)
        {
            var defaultCap = Math.Max(minInput, contextLength / 2);
            if (maxTokens > defaultCap) maxTokens = defaultCap;
        }

        var maxAllowedOutput = Math.Max(1, contextLength - minInput);
        if (maxTokens > maxAllowedOutput) maxTokens = maxAllowedOutput;

        return new TokenBudget(contextLength - maxTokens, maxTokens);
    }

    /// <summary>按实际输入估算重算输出上限。调用方请求的输出可能几乎占满窗口（如客户端发 30K+ max_tokens），
    /// 把输入预算挤到 <see cref="MinInputTokens"/>，使本可容纳的会话也被判超预算。
    /// 输入优先：输出退让到“窗口 − 实际输入”，但至少保留约 1/8 窗口（256~4096）供模型作答</summary>
    /// <param name="contextLength">模型上下文窗口。0 使用 <see cref="DefaultContextLength"/>，负值表示不限制</param>
    /// <param name="maxTokens">原输出上限。<see cref="TokenBudget.MaxTokens"/> 为 0（不主动设置）时原样返回</param>
    /// <param name="estimatedInputTokens">实际输入估算（含工具 schema）</param>
    /// <returns>按输入优先重算后的预算</returns>
    public static TokenBudget FitToInput(Int32 contextLength, Int32 maxTokens, Int32 estimatedInputTokens)
    {
        if (contextLength == 0) contextLength = DefaultContextLength;
        if (contextLength < 0) return new TokenBudget(-1, maxTokens);
        if (maxTokens <= 0) return new TokenBudget(contextLength, 0);

        // 输入 + 输出仍在窗口内，维持原输出上限
        if (estimatedInputTokens + maxTokens <= contextLength) return new TokenBudget(contextLength - maxTokens, maxTokens);

        var minOutput = Math.Min(Math.Max(contextLength / 8, 256), 4096);
        var output = estimatedInputTokens >= contextLength
            ? minOutput
            : Math.Max(minOutput, Math.Min(maxTokens, contextLength - estimatedInputTokens));

        return new TokenBudget(contextLength - output, output);
    }
}
