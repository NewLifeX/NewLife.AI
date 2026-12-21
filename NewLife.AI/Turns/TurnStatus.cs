namespace NewLife.AI.Turns;

/// <summary>轮次状态。一轮对话由一条助手消息承载，状态只表示后台执行进度。</summary>
public enum TurnStatus
{
    /// <summary>进行中</summary>
    Running = 0,

    /// <summary>已完成</summary>
    Completed = 1,

    /// <summary>失败</summary>
    Failed = 2,

    /// <summary>已取消</summary>
    Cancelled = 3,
}
