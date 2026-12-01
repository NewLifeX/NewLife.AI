using System.ComponentModel;
using NewLife.Cube;

namespace NewLife.ChatAI.Areas.Settings;

/// <summary>AI配置区域</summary>
[DisplayName("AI配置")]
[Menu(900, true, Icon = "fa-sliders", LastUpdate = "20261231")]
public class SettingsArea : AreaBase
{
    /// <summary>初始化</summary>
    public SettingsArea() : base(nameof(SettingsArea).TrimSuffix("Area")) { }
}
