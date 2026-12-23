namespace NewLife.AI.Clients;

/// <summary>模型官方 API ID 迁移记录</summary>
/// <param name="Provider">服务商标识</param>
/// <param name="LegacyId">历史模型编码</param>
/// <param name="OfficialId">官方 API 模型 ID</param>
public sealed record ModelIdAlias(String Provider, String LegacyId, String OfficialId);

/// <summary>模型官方 API ID 别名。官方名称是当前编码，历史名称仅用于兼容已有配置和调用方。</summary>
public static class ModelIdAliases
{
    private static readonly ModelIdAlias[] _all =
    [
        // Anthropic：官方 Messages API 使用连字符版本号
        new("Anthropic", "claude-fable-5.2", "claude-fable-5-2"),
        new("Anthropic", "claude-mythos-5.2", "claude-mythos-5-2"),
        new("Anthropic", "claude-fable-5.1", "claude-fable-5-1"),
        new("Anthropic", "claude-opus-5.5", "claude-opus-5-5"),
        new("Anthropic", "claude-opus-4.8", "claude-opus-4-8"),
        new("Anthropic", "claude-opus-4.5", "claude-opus-4-5"),
        new("Anthropic", "claude-sonnet-5.5", "claude-sonnet-5-5"),
        new("Anthropic", "claude-sonnet-4.5", "claude-sonnet-4-5"),
        new("Anthropic", "claude-haiku-5.5", "claude-haiku-5-5"),

        // 火山方舟：模型 ID 带版本日期后缀，2026-12-23 按官方模型列表核对
        new("VolcEngine", "doubao-seed-2.1-pro", "doubao-seed-2-1-pro-260915"),
        new("VolcEngine", "doubao-seed-2.1-lite", "doubao-seed-2-1-lite-260915"),
        new("VolcEngine", "doubao-seed-2.1-turbo", "doubao-seed-2-1-turbo-260628"),
        new("VolcEngine", "doubao-seed-2.0-lite", "doubao-seed-2-0-lite-260428"),
        new("VolcEngine", "doubao-seed-2.0-mini", "doubao-seed-2-0-mini-260428"),
        new("VolcEngine", "doubao-seed-character", "doubao-seed-character-260628"),
        new("VolcEngine", "doubao-seed-translation", "doubao-seed-translation-250915"),
        new("VolcEngine", "deepseek-v4.1-flash", "deepseek-v4-1-flash-261017"),
        new("VolcEngine", "deepseek-v4.1-flash-economy", "deepseek-v4-1-flash-economy-261017"),
        new("VolcEngine", "deepseek-v4-pro-ga", "deepseek-v4-pro-ga-260813"),
        new("VolcEngine", "deepseek-v4-flash-ga", "deepseek-v4-flash-ga-260731"),
        new("VolcEngine", "glm-5.3-flash", "glm-5-3-flash-260828"),
        new("VolcEngine", "glm-5.2", "glm-5-2-260617"),
        new("VolcEngine", "kimi-k3.1-pro", "kimi-k3-1-pro-261024"),
        new("VolcEngine", "doubao-seedream-5-5", "doubao-seedream-5-5-261028"),
        new("VolcEngine", "doubao-seedream-5-0-pro", "doubao-seedream-5-0-pro-260628"),
        new("VolcEngine", "doubao-seedream-5-0-flash", "doubao-seedream-5-0-flash-260915"),
        new("VolcEngine", "doubao-seedream-4-0", "doubao-seedream-4-0-260415"),
    ];

    /// <summary>全部历史编码迁移记录</summary>
    public static IReadOnlyList<ModelIdAlias> All => _all;

    /// <summary>获取请求模型 ID 可命中的编码集合。官方编码最先，历史编码只在对应记录仍存在时参与匹配。</summary>
    /// <param name="modelId">请求的模型编码</param>
    /// <returns>候选编码集合；空输入返回空集合</returns>
    public static IReadOnlyList<String> GetCandidateIds(String? modelId)
    {
        if (String.IsNullOrWhiteSpace(modelId)) return [];

        var list = new List<String> { modelId };
        foreach (var alias in _all)
        {
            if (alias.LegacyId.Equals(modelId, StringComparison.OrdinalIgnoreCase) &&
                !list.Contains(alias.OfficialId, StringComparer.OrdinalIgnoreCase))
                list.Add(alias.OfficialId);
        }

        return list;
    }

    /// <summary>查找指定服务商的历史编码对应的官方 API ID</summary>
    /// <param name="provider">服务商标识</param>
    /// <param name="legacyId">历史模型编码</param>
    /// <returns>官方 API ID；无迁移记录时返回 null</returns>
    public static String? GetOfficialId(String? provider, String? legacyId)
    {
        if (String.IsNullOrWhiteSpace(provider) || String.IsNullOrWhiteSpace(legacyId)) return null;

        foreach (var alias in _all)
        {
            if (alias.Provider.Equals(provider, StringComparison.OrdinalIgnoreCase) &&
                alias.LegacyId.Equals(legacyId, StringComparison.OrdinalIgnoreCase))
                return alias.OfficialId;
        }

        return null;
    }
}
