namespace NewLife.AI.Models;

/// <summary>推理强度归一化工具。收敛服务商别名，并按模型声明的能力档位就近降级</summary>
/// <remarks>
/// <para>通用别名：minimal 收敛为 low，ultra 收敛为 max。</para>
/// <para>模型只声明部分档位时，按 low / high / max 三档就近映射；none 不受支持时不下发。</para>
/// </remarks>
public static class ReasoningEffortHelper
{
    /// <summary>归一化推理强度</summary>
    /// <param name="input">请求中的推理强度，可为空</param>
    /// <param name="supported">模型支持的档位，逗号分隔；为空时仅做别名收敛</param>
    /// <returns>归一化后的档位；无有效值返回 null</returns>
    public static String? Normalize(String? input, String? supported = null)
    {
        if (String.IsNullOrWhiteSpace(input)) return null;

        var value = input.Trim().ToLowerInvariant();
        if (value == "minimal") value = "low";
        else if (value == "ultra") value = "max";

        if (String.IsNullOrWhiteSpace(supported)) return value;

        var levels = supported.Split(',');
        var found = false;
        for (var i = 0; i < levels.Length; i++)
        {
            var level = levels[i].Trim().ToLowerInvariant();
            if (level.Length == 0) continue;
            if (level == value) return value;
            found = true;
        }

        // 模型未声明任何有效档位时按通用值下发
        if (!found) return value;

        // none 表示关闭推理，模型不支持该档位时不下发
        if (value == "none") return null;

        var tier = value switch
        {
            "low" => "low",
            "medium" or "high" or "xhigh" => "high",
            "max" => "max",
            _ => value,
        };

        for (var i = 0; i < levels.Length; i++)
        {
            if (levels[i].Trim().Equals(tier, StringComparison.OrdinalIgnoreCase)) return tier;
        }

        // 目标档位缺失时退化为最接近的支持档位；同距优先较低档，避免超出模型能力
        var target = Rank(tier);
        var best = (String?)null;
        var bestDistance = Int32.MaxValue;
        var bestRank = Int32.MaxValue;
        for (var i = 0; i < levels.Length; i++)
        {
            var level = levels[i].Trim().ToLowerInvariant();
            if (level.Length == 0) continue;

            var rank = Rank(level);
            var distance = Math.Abs(rank - target);
            if (distance < bestDistance || (distance == bestDistance && rank < bestRank))
            {
                best = level;
                bestDistance = distance;
                bestRank = rank;
            }
        }

        return best ?? value;
    }

    private static Int32 Rank(String value) => value switch
    {
        "none" => 0,
        "minimal" or "low" => 1,
        "medium" => 2,
        "high" => 3,
        "xhigh" => 4,
        "max" or "ultra" => 5,
        _ => 2,
    };
}
