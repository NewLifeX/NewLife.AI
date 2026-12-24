using NewLife.AI.Models;
using NewLife.Serialization;

namespace NewLife.ChatAI.Services;

/// <summary>模型请求增量能力解析。显式声明优先；未知值、解析失败回退保守能力。DeepSeek Flash 系列内置历史内 system 默认能力</summary>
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
        if (model == null) return ChatRequestCapabilities.Conservative;

        ChatModelSetting? setting = null;
        if (!model.Settings.IsNullOrEmpty())
        {
            try
            {
                setting = model.Settings.ToJsonEntity<ChatModelSetting>();
            }
            catch
            {
                return ChatRequestCapabilities.Conservative;
            }
        }

        var declaredSystemMode = setting?.SystemUpdateMode;
        var systemInHistory = IsMode(declaredSystemMode, InHistory);
        // DeepSeek Flash 系列默认声明历史内 system 更新（与 DSH 内置模型目录一致）；
        // 显式填写其他模式表示运营方主动关闭，仍按声明值回退顶部合并。
        if (!systemInHistory && declaredSystemMode.IsNullOrWhiteSpace() && SystemHistoryModels.IsDeepSeekFlash(model.Code))
            systemInHistory = true;
        var toolAdditionOnly = IsMode(setting?.ToolUpdateMode, AdditionOnly);
        var toolsInHistory = IsMode(setting?.ToolUpdateMode, InHistory);
        if (!systemInHistory && !toolAdditionOnly && !toolsInHistory) return ChatRequestCapabilities.Conservative;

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
