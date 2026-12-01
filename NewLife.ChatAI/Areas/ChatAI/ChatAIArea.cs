using System.ComponentModel;
using NewLife.Cube;

namespace NewLife.ChatAI.Areas.ChatAI;

/// <summary>AI对话区域</summary>
[DisplayName("AI对话")]
[Menu(1000, true, Icon = "fa-comments", LastUpdate = "20261231")]
public class ChatAIArea : AreaBase
{
    /// <summary>初始化</summary>
    public ChatAIArea() : base(nameof(ChatAIArea).TrimSuffix("Area")) { }
}
