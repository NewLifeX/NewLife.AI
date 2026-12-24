namespace NewLife.ChatAI.Services;

/// <summary>轮次输入准备器。在用户消息入库、请求参数写入流程之后、构建模型上下文之前运行，只处理明确的外部输入，不参与提示词渲染。</summary>
public interface ITurnInputPreparer
{
    /// <summary>把明确的请求输入写入会话状态或补充本轮流程状态</summary>
    /// <param name="flow">消息流上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    ValueTask PrepareAsync(MessageFlowContext flow, CancellationToken cancellationToken = default);
}
