using System.ComponentModel;
using NewLife.Cube;

namespace NewLife.ChatAI.Areas.Tools;

/// <summary>工具与知识区域</summary>
[DisplayName("工具与知识")]
[Menu(800, true, Icon = "fa-plug", LastUpdate = "20261231")]
public class ToolsArea : AreaBase
{
    /// <summary>初始化</summary>
    public ToolsArea() : base(nameof(ToolsArea).TrimSuffix("Area")) { }
}
