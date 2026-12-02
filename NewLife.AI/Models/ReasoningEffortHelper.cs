namespace NewLife.AI.Models;

/// <summary>推理强度归一化帮助类。不同客户端会传入差异很大的档位名（minimal/medium/xhigh/ultra…），
/// 而模型只接受自身支持的子集；这里把输入收敛到模型支持的档位，避免上游返回 400。</summary>
/// <remarks>
/// 两条规则：
/// <list type="bullet">
/// <item>通用别名收敛：minimal→low、ultra→max，其余标准档位保持不变，避免抹平模型真实支持的细档位</item>
/// <item>按能力就近降级：模型支持列表存在时，优先精确匹配；不支持则按"就近"顺序落到最近档位，例如只支持 low/high/max 的模型收到 medium 会落到 high</item>
/// </list>
/// </remarks>
public static class ReasoningEffortHelper
{
    #region 常量
    /// <summary>关闭思考。部分服务商（如 DeepSeek）用 none 表示关闭</summary>
    public const String None = "none";

    /// <summary>最低推理强度</summary>
    public const String Low = "low";

    /// <summary>中等推理强度</summary>
    public const String Medium = "medium";

    /// <summary>高推理强度，多数服务商的默认值</summary>
    public const String High = "high";

    /// <summary>超高推理强度</summary>
    public const String XHigh = "xhigh";

    /// <summary>最大推理强度</summary>
    public const String Max = "max";

    /// <summary>就近降级顺序。键为输入档位，值为从最接近到最远的候选档位</summary>
    private static readonly Dictionary<String, String[]> _ladder = new(StringComparer.OrdinalIgnoreCase)
    {
        ["minimal"] = ["minimal", Low, Medium, High, Max],
        [Low] = [Low, "minimal", Medium, High, Max],
        [Medium] = [Medium, High, Low, Max],
        [High] = [High, Max, Medium, Low],
        [XHigh] = [XHigh, High, Max, Medium, Low],
        [Max] = [Max, XHigh, High, Medium, Low],
        ["ultra"] = [Max, XHigh, High, Medium, Low],
    };
    #endregion

    #region 方法
    /// <summary>通用别名归一化。minimal→low、ultra→max，其余标准档位原样返回（转小写）</summary>
    /// <param name="effort">原始推理强度</param>
    /// <returns>归一化后的档位；空输入返回 null</returns>
    public static String? Normalize(String? effort)
    {
        if (effort.IsNullOrWhiteSpace()) return null;

        return effort.Trim().ToLowerInvariant() switch
        {
            "minimal" => Low,
            "ultra" => Max,
            var value => value,
        };
    }

    /// <summary>按模型支持能力归一化推理强度。模型支持列表为空时只做别名归一化</summary>
    /// <param name="effort">原始推理强度</param>
    /// <param name="supportedEfforts">模型支持的档位，逗号分隔，如 "low,high,max"</param>
    /// <returns>模型支持的档位；无法匹配时返回 null 表示不下发该参数</returns>
    public static String? Normalize(String? effort, String? supportedEfforts)
    {
        var value = Normalize(effort);
        if (value == null) return null;

        // 未声明能力时保持原值，交给上游自行校验
        if (supportedEfforts.IsNullOrWhiteSpace()) return value;

        var parts = supportedEfforts!.Split(',');
        var supported = new List<String>();
        foreach (var part in parts)
        {
            var item = part.Trim();
            if (item.Length > 0) supported.Add(item);
        }
        foreach (var item in supported)
        {
            if (item.Equals(value, StringComparison.OrdinalIgnoreCase)) return item.ToLowerInvariant();
        }

        // none 表示关闭思考，模型不支持时不下发，避免被误判为未知档位
        if (value == None) return null;

        // 就近降级：取候选中第一个被模型支持的档位
        if (_ladder.TryGetValue(value, out var candidates))
        {
            foreach (var candidate in candidates)
            {
                foreach (var item in supported)
                {
                    if (item.Equals(candidate, StringComparison.OrdinalIgnoreCase)) return item.ToLowerInvariant();
                }
            }
        }

        // 完全没有交集时退回模型的首个档位，至少保证参数合法
        return supported.Count > 0 ? supported[0].ToLowerInvariant() : null;
    }
    #endregion
}
