using NewLife.AI.Models;
using NewLife.Serialization;

namespace NewLife.ChatAI.Services;

/// <summary>模型请求增量能力解析。只采用模型设置中的显式声明，未知值、缺省值及解析失败一律回退保守能力</summary>
public static class ChatModelCapabilities
{
    /// <summary>允许系统更新在历史中追加的声明值</summary>
    public const String InHistory = "in-history";

    /// <summary>允许工具仅追加声明的声明值</summary>
    public const String AdditionOnly = "addition-only";

    /// <summary>读取模型设置中的能力声明；未声明或无法解析时返回保守能力</summary>
    /// <param name="model">模型配置</param>
    /// <returns>请求增量能力</returns>
    public static ChatRequestCapabilities Resolve(ModelConfig? model)
    {
        if (model == null || model.Settings.IsNullOrEmpty()) return ChatRequestCapabilities.Conservative;

        ChatModelSetting? setting;
        try
        {
            setting = model.Settings.ToJsonEntity<ChatModelSetting>();
        }
        catch
        {
            return ChatRequestCapabilities.Conservative;
        }
        if (setting == null) return ChatRequestCapabilities.Conservative;

        var systemInHistory = IsMode(setting.SystemUpdateMode, InHistory);
        var toolAdditionOnly = IsMode(setting.ToolUpdateMode, AdditionOnly);
        var toolsInHistory = IsMode(setting.ToolUpdateMode, InHistory);
        if (!systemInHistory && !toolAdditionOnly && !toolsInHistory)
            return ChatRequestCapabilities.Conservative;

        return new ChatRequestCapabilities
        {
            SystemInHistory = systemInHistory,
            ToolAdditionOnly = toolAdditionOnly,
            ToolsInHistory = toolsInHistory,
        };
    }

    private static Boolean IsMode(String? value, String expected)
        => !value.IsNullOrWhiteSpace() && String.Equals(value!.Trim(), expected, StringComparison.OrdinalIgnoreCase);
}
