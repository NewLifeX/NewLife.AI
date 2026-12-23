using System.Collections.Concurrent;
using System.IO;
using NewLife.AI.Models;
using NewLife.AI.Tools;
using NewLife.Serialization;

namespace NewLife.AI.Agents;

/// <summary>工具审批请求。作为可序列化记录保存到任务检查点，支持跨请求恢复</summary>
public class ToolApprovalRequest
{
    /// <summary>请求编号</summary>
    public String Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>工具名称</summary>
    public String ToolName { get; set; } = "";

    /// <summary>模型分配的工具调用编号。恢复时按此编号与 assistant(tool_calls) 配对</summary>
    public String? ToolCallId { get; set; }

    /// <summary>工具参数</summary>
    public String? Arguments { get; set; }

    /// <summary>审批原因/提示</summary>
    public String? Reason { get; set; }

    /// <summary>创建时间</summary>
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;
}

/// <summary>工具审批响应</summary>
public class ToolApprovalResponse
{
    /// <summary>对应的审批请求编号</summary>
    public String RequestId { get; set; } = "";

    /// <summary>是否批准</summary>
    public Boolean Approved { get; set; }

    /// <summary>审批意见</summary>
    public String? Reason { get; set; }
}

/// <summary>任务检查点。保存长任务的完整进度，支持崩溃恢复、暂停/恢复和人工审批</summary>
public class TaskCheckpoint
{
    /// <summary>任务编号</summary>
    public String TaskId { get; set; } = "";

    /// <summary>任务目标</summary>
    public String Goal { get; set; } = "";

    /// <summary>智能体编号。宿主映射到自己的任务表时使用</summary>
    public Int32 AgentId { get; set; }

    /// <summary>会话编号。宿主映射到自己的会话表时使用</summary>
    public Int64 ConversationId { get; set; }

    /// <summary>最大任务轮数。用于宿主展示进度条</summary>
    public Int32 MaxIterations { get; set; }

    /// <summary>系统提示词</summary>
    public String? SystemPrompt { get; set; }

    /// <summary>已完成的任务轮次</summary>
    public Int32 Iteration { get; set; }

    /// <summary>完整消息历史（含系统、用户、助手、工具和反馈）</summary>
    public IList<ChatMessage> Messages { get; set; } = [];

    /// <summary>最后一轮输出</summary>
    public String? LastOutput { get; set; }

    /// <summary>最后一轮评估结果</summary>
    public TaskEvaluation? LastEvaluation { get; set; }

    /// <summary>最后一轮工具循环结果</summary>
    public ToolRunResult? LastToolRun { get; set; }

    /// <summary>结束原因。null 表示任务尚未结束，可继续</summary>
    public TaskLoopStopReason? StopReason { get; set; }

    /// <summary>累计模型调用次数</summary>
    public Int32 TotalModelCalls { get; set; }

    /// <summary>累计工具调用次数</summary>
    public Int32 TotalToolCalls { get; set; }

    /// <summary>累计耗时（毫秒）</summary>
    public Int64 ElapsedMs { get; set; }

    /// <summary>任务级预算配置快照。恢复时若调用方未重新指定预算，则继续使用该上限</summary>
    public RunBudget? Budget { get; set; }

    /// <summary>任务级同名同参工具调用累计次数，跨外层轮次与审批恢复持久化</summary>
    public IDictionary<String, Int32> ToolCallCounts { get; set; } = new Dictionary<String, Int32>(StringComparer.Ordinal);

    /// <summary>任务级连续整轮失败次数（含已触发换思路提示后归零的计数）</summary>
    public Int32 ConsecutiveFailureRounds { get; set; }

    /// <summary>任务级连续错误轮次，仅在成功工具轮后归零</summary>
    public Int32 ConsecutiveErrorRounds { get; set; }

    /// <summary>任务自定义状态（计划、待办、产物清单等）</summary>
    public IDictionary<String, Object?> State { get; set; } = new Dictionary<String, Object?>();

    /// <summary>待审批操作</summary>
    public IList<ToolApprovalRequest> PendingApprovals { get; set; } = [];

    /// <summary>创建时间</summary>
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;

    /// <summary>更新时间</summary>
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.Now;
}

/// <summary>任务检查点存储。核心库只定义契约，宿主可接数据库、Redis 或对象存储</summary>
public interface ITaskCheckpointStore
{
    /// <summary>保存检查点</summary>
    /// <param name="checkpoint">检查点</param>
    /// <param name="cancellationToken">取消令牌</param>
    Task SaveAsync(TaskCheckpoint checkpoint, CancellationToken cancellationToken = default);

    /// <summary>加载检查点。不存在时返回 null</summary>
    /// <param name="taskId">任务编号</param>
    /// <param name="cancellationToken">取消令牌</param>
    Task<TaskCheckpoint?> LoadAsync(String taskId, CancellationToken cancellationToken = default);

    /// <summary>列出所有检查点</summary>
    /// <param name="cancellationToken">取消令牌</param>
    Task<IList<TaskCheckpoint>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>删除检查点</summary>
    /// <param name="taskId">任务编号</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>是否删除成功</returns>
    Task<Boolean> DeleteAsync(String taskId, CancellationToken cancellationToken = default);
}

/// <summary>内存任务检查点存储。适用于测试、单进程短任务</summary>
public class InMemoryTaskCheckpointStore : ITaskCheckpointStore
{
    private readonly ConcurrentDictionary<String, TaskCheckpoint> _items = new(StringComparer.Ordinal);

    /// <inheritdoc/>
    public Task SaveAsync(TaskCheckpoint checkpoint, CancellationToken cancellationToken = default)
    {
        if (checkpoint == null) throw new ArgumentNullException(nameof(checkpoint));
        checkpoint.UpdatedAt = DateTimeOffset.Now;
        _items[checkpoint.TaskId] = checkpoint;
        return Task.FromResult(0);
    }

    /// <inheritdoc/>
    public Task<TaskCheckpoint?> LoadAsync(String taskId, CancellationToken cancellationToken = default)
        => Task.FromResult(_items.TryGetValue(taskId, out var checkpoint) ? checkpoint : null);

    /// <inheritdoc/>
    public Task<IList<TaskCheckpoint>> ListAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IList<TaskCheckpoint>>(_items.Values.ToList());

    /// <inheritdoc/>
    public Task<Boolean> DeleteAsync(String taskId, CancellationToken cancellationToken = default)
        => Task.FromResult(_items.TryRemove(taskId, out _));
}

/// <summary>文件任务检查点存储。每个任务一个 JSON 文件，适用于单机长任务和本地开发</summary>
public class FileTaskCheckpointStore : ITaskCheckpointStore
{
    /// <summary>存储目录</summary>
    public String DirectoryPath { get; }

    /// <summary>使用目录构造存储</summary>
    /// <param name="directoryPath">存储目录</param>
    public FileTaskCheckpointStore(String directoryPath)
    {
        if (directoryPath.IsNullOrEmpty()) throw new ArgumentNullException(nameof(directoryPath));
        DirectoryPath = directoryPath;
    }

    /// <inheritdoc/>
    public Task SaveAsync(TaskCheckpoint checkpoint, CancellationToken cancellationToken = default)
    {
        if (checkpoint == null) throw new ArgumentNullException(nameof(checkpoint));

        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            Directory.CreateDirectory(DirectoryPath);
            checkpoint.UpdatedAt = DateTimeOffset.Now;
            File.WriteAllText(GetPath(checkpoint.TaskId), JsonHelper.ToJson(checkpoint));
        }, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<TaskCheckpoint?> LoadAsync(String taskId, CancellationToken cancellationToken = default)
    {
        return Task.Run<TaskCheckpoint?>(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = GetPath(taskId);
            if (!File.Exists(path)) return null;
            return File.ReadAllText(path).ToJsonEntity<TaskCheckpoint>();
        }, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<IList<TaskCheckpoint>> ListAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run<IList<TaskCheckpoint>>(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Directory.Exists(DirectoryPath)) return [];
            var list = new List<TaskCheckpoint>();
            foreach (var path in Directory.GetFiles(DirectoryPath, "*.json"))
            {
                try
                {
                    var checkpoint = File.ReadAllText(path).ToJsonEntity<TaskCheckpoint>();
                    if (checkpoint != null) list.Add(checkpoint);
                }
                catch
                {
                    // 单个损坏文件不影响其它任务检查点
                }
            }
            return list;
        }, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<Boolean> DeleteAsync(String taskId, CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = GetPath(taskId);
            if (!File.Exists(path)) return false;
            File.Delete(path);
            return true;
        }, cancellationToken);
    }

    private String GetPath(String taskId)
    {
        var name = taskId ?? "";
        foreach (var ch in Path.GetInvalidFileNameChars())
            name = name.Replace(ch, '_');
        if (name.Length == 0) name = "default";
        return Path.Combine(DirectoryPath, name + ".json");
    }
}
