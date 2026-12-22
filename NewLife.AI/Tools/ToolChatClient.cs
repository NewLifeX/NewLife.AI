using NewLife.AI.Clients;

namespace NewLife.AI.Tools;

/// <summary>工具对话客户端中间件。保留原构造与公开属性，循环实现位于 <see cref="ToolStepLoop"/>。</summary>
/// <remarks>兼容入口：新代码可直接使用 <see cref="ToolStepLoop"/>；本类继承其全部属性、回调与 <see cref="IStepLoop"/> 实现。</remarks>
/// <param name="innerClient">内层客户端</param>
/// <param name="providers">工具提供者列表（按工具名路由；未找到则抛 <see cref="InvalidOperationException"/>）</param>
public class ToolChatClient(IChatClient innerClient, params IToolProvider[] providers) : ToolStepLoop(innerClient, providers)
{
}
