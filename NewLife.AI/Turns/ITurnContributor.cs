namespace NewLife.AI.Turns;

/// <summary>轮次贡献者。在原有处理器准备完上下文之后、合并系统片段之前，向草稿补充内容或工具范围。</summary>
/// <remarks>贡献者只修改草稿，不写库、不发事件、不直接回答问题；可通过 <see cref="TurnDraft.Context"/> 读取本轮上下文。</remarks>
public interface ITurnContributor
{
    /// <summary>向轮次草稿补充内容</summary>
    /// <param name="draft">当前轮次的可编辑草稿</param>
    /// <param name="cancellationToken">取消令牌</param>
    ValueTask ContributeAsync(TurnDraft draft, CancellationToken cancellationToken = default);
}
