using System.Text;
using NewLife.AI.Clients;
using NewLife.AI.Coding.Models;
using NewLife.AI.Models;
using NewLife.AI.Services;
using NewLife.AI.Tools;
using NewLife.Log;
using NewLife.Serialization;

namespace NewLife.AI.Coding;

/// <summary>编程智能体。实现"规划-实现-审查"三阶段自主编码管道</summary>
/// <remarks>
/// 自动加载 Copilot 技能和指令，将编码规范注入到各阶段的 System Prompt 中。
/// 支持编译-修复闭环和审查-修复闭环。
/// 使用示例：
/// <code>
/// var baseClient = new NewLifeAIChatClient(apiKey, "qwen3.5-coder", "http://localhost:5080");
/// var tools = new CodingTools(@"D:\MyProject");
/// var agent = new CodingAgent(baseClient, tools, @"D:\MyProject");
/// var report = await agent.RunAsync("给 ChatController 新增 GetById 接口");
/// </code>
/// </remarks>
public class CodingAgent
{
    #region 属性

    /// <summary>底层模型客户端</summary>
    public IChatClient BaseClient { get; }

    /// <summary>编码工具集</summary>
    public CodingTools Tools { get; }

    /// <summary>工作区路径</summary>
    public String WorkspacePath { get; }

    /// <summary>技能加载器</summary>
    public CopilotSkillLoader SkillLoader { get; }

    /// <summary>规划阶段 System Prompt。默认提供资深架构师角色提示词，可外部读取或修改</summary>
    public String PlanSystemPrompt { get; set; } = _defaultPlanPrompt;

    /// <summary>实现阶段 System Prompt。默认提供高级 C# 开发角色提示词（含编码规范），可外部读取或修改</summary>
    public String ImplementSystemPrompt { get; set; } = _defaultImplementPrompt;

    /// <summary>审查阶段 System Prompt。默认提供代码审查员角色提示词（含审查清单），可外部读取或修改</summary>
    public String ReviewSystemPrompt { get; set; } = _defaultReviewPrompt;

    /// <summary>编译修复最大重试次数。默认 3</summary>
    public Int32 MaxFixRetries { get; set; } = 3;

    /// <summary>编译验证委托。为空时调用 <see cref="CodingTools.GetErrorsAsync"/>；返回值以“编译成功”开头表示通过，其余内容作为修复反馈</summary>
    public Func<CancellationToken, Task<String>>? CompileVerifier { get; set; }

    /// <summary>审查修复最大重试次数。默认 3</summary>
    public Int32 MaxReviewRetries { get; set; } = 3;

    /// <summary>工具调用最大轮次（实现阶段）。默认 10</summary>
    public Int32 MaxToolIterations { get; set; } = 10;

    /// <summary>规划阶段工具调用最大轮次。默认 3</summary>
    public Int32 MaxPlanIterations { get; set; } = 3;

    /// <summary>审查阶段工具调用最大轮次。默认 3</summary>
    public Int32 MaxReviewIterations { get; set; } = 3;

    /// <summary>模型名称</summary>
    public String? Model { get; set; }

    #endregion

    #region 事件

    /// <summary>阶段变化事件。参数：(阶段名, 消息)</summary>
    public event Action<String, String>? OnPhaseChanged;

    /// <summary>工具调用事件。参数：(阶段名, 工具调用参数)。在规划/实现/审查/修复各阶段每次工具执行完成后触发</summary>
    public event Action<String, ToolCallEventArgs>? OnToolCall;

    /// <summary>日志</summary>
    public ILog Log { get; set; } = Logger.Null;

    /// <summary>性能追踪</summary>
    public ITracer? Tracer { get; set; }

    /// <summary>当前执行阶段名称</summary>
    private String _currentPhase = "";

    #endregion

    #region 构造

    /// <summary>初始化编程智能体</summary>
    /// <param name="baseClient">底层模型客户端</param>
    /// <param name="tools">编码工具集</param>
    /// <param name="workspacePath">工作区路径</param>
    /// <param name="userProfilePath">用户目录路径（用于加载 Copilot 技能），默认自动检测</param>
    public CodingAgent(IChatClient baseClient, CodingTools tools, String workspacePath, String? userProfilePath = null)
    {
        BaseClient = baseClient ?? throw new ArgumentNullException(nameof(baseClient));
        Tools = tools ?? throw new ArgumentNullException(nameof(tools));
        WorkspacePath = workspacePath ?? throw new ArgumentNullException(nameof(workspacePath));

        // 确保工具的工作区路径与智能体一致
        tools.WorkspacePath ??= workspacePath;

        // 继承基类日志和追踪
        var log = (baseClient as ILogFeature)?.Log;
        var tracer = (baseClient as ITracerFeature)?.Tracer;
        if (log != null) Log = log;
        if (tracer != null) Tracer = tracer;

        // 加载 Copilot 技能
        SkillLoader = new CopilotSkillLoader(workspacePath, userProfilePath ?? GetDefaultUserProfilePath());
        SkillLoader.LoadAll();
    }

    #endregion

    #region 核心方法

    /// <summary>执行完整的自主编码管道</summary>
    /// <param name="requirement">用户需求描述</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>编码报告</returns>
    public async Task<CodingReport> RunAsync(String requirement, CancellationToken cancellationToken = default)
    {
        if (String.IsNullOrWhiteSpace(requirement))
            throw new ArgumentNullException(nameof(requirement));

        var report = new CodingReport { Requirement = requirement };

        try
        {
            using var span = Tracer?.NewSpan("ai:CodingAgent:Run");

            // Phase 1: 规划
            EmitPhase("规划", "开始分析需求并拆解任务……");
            var plan = await PlanAsync(requirement, cancellationToken);
            report.Plan = plan;

            if (plan.Tasks.Count > 0)
            {
                WriteLog("Planning completed with {0} tasks:", plan.Tasks.Count);
                foreach (var t in plan.Tasks)
                    WriteLog("  [{0}] {1}", t.Id, t.Description);
            }
            else
            {
                WriteLog("Planning completed: {0} tasks", plan.Tasks.Count);
            }

            if (plan.Tasks.Count == 0)
            {
                Log?.Warn("Planning produced no tasks; pipeline terminated");
                return report;
            }

            // Phase 2-3: 逐任务执行 实现→审查
            foreach (var task in plan.Tasks)
            {
                report.TaskResults.Add(await ExecuteTaskAsync(task, cancellationToken));
            }

            EmitPhase("Done", "自主编码管道执行完成");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Log?.Error("Pipeline execution error: {0}", ex.Message);
            report.Error = ex.Message;
        }

        return report;
    }

    /// <summary>规划阶段：分析需求，拆解为编码任务</summary>
    /// <param name="requirement">用户需求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>编码规划</returns>
    public async Task<CodingPlan> PlanAsync(String requirement, CancellationToken cancellationToken = default)
    {
        var prompt = GetEffectivePlanPrompt();
        var toolClient = CreatePhaseClient(PlanToolNames, prompt, MaxPlanIterations);

        var messages = new List<ChatMessage>
        {
            new() { Role = "system", Content = prompt },
            new() { Role = "user", Content = BuildPlanUserMessage(requirement) },
        };

        try
        {
            var options = new ChatOptions
            {
                EnableThinking = false,
                ResponseFormat = new { type = "json_object" },
            };
            var response = await toolClient.GetResponseAsync(messages, options, cancellationToken);
            var plan = ParsePlanFromResponse(response?.Text);

            // 补充影响文件分析
            if (plan.Tasks.Count > 0)
            {
                foreach (var task in plan.Tasks)
                {
                    task.FilesToModify ??= [];
                }
                return plan;
            }

            // 工具规划未产出任务，尝试无工具纯文本降级
            WriteLog("Tool mode produced no tasks; falling back to plain-text planning...");
            return await PlanFallbackAsync(requirement, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            WriteLog("Planning failed; falling back: {0}", ex.Message);
            return await PlanFallbackAsync(requirement, cancellationToken);
        }
    }

    /// <summary>无工具降级规划：仅用模型文本能力分析需求并输出 JSON 计划</summary>
    /// <param name="requirement">用户需求</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task<CodingPlan> PlanFallbackAsync(String requirement, CancellationToken cancellationToken = default)
    {
        var fallbackPrompt = """
你是一名资深系统架构师，请直接分析以下需求并拆解为编码任务。
你当前无法访问文件系统，请基于需求描述和常见项目结构进行推理。

严格输出以下 JSON 格式（不要包含其他文字）：
```json
{
  "summary": "整体方案简述",
  "tasks": [
    {
      "id": "F001",
      "description": "任务描述",
      "dependencies": [],
      "acceptanceCriteria": ["验收条件"],
      "filesToModify": ["预估涉及文件"],
      "estimatedComplexity": "Low|Medium|High"
    }
  ]
}
```
""";

        var messages = new List<ChatMessage>
        {
            new() { Role = "system", Content = fallbackPrompt },
            new() { Role = "user", Content = $"请分析以下需求并生成编码计划：\n\n{requirement}" },
        };

        try
        {
            var options = new ChatOptions
            {
                EnableThinking = false,
                ResponseFormat = new { type = "json_object" },
            };
            var response = await BaseClient.GetResponseAsync(messages, options, cancellationToken);
            return ParsePlanFromResponse(response?.Text);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new CodingPlan { Requirement = requirement, Summary = $"降级规划也失败: {ex.Message}" };
        }
    }

    /// <summary>实现阶段：执行单个编码任务</summary>
    /// <param name="task">编码任务</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>编码结果摘要</returns>
    public async Task<String> ImplementAsync(CodingTask task, CancellationToken cancellationToken = default)
    {
        var result = await ImplementCoreAsync(task, cancellationToken).ConfigureAwait(false);
        return result.Text;
    }

    private async Task<(String Text, String? Error)> ImplementCoreAsync(CodingTask task, CancellationToken cancellationToken)
    {
        var prompt = GetEffectiveImplementPrompt(task);

        // Analysis 任务只用只读工具，Modification 任务用完整工具集
        var toolNames = task.TaskType == CodingTaskType.Analysis ? PlanToolNames : ImplementToolNames;
        var toolClient = CreatePhaseClient(toolNames, prompt, MaxToolIterations);

        var user = BuildImplementUserMessage(task);
        WriteLog(user);

        var messages = new List<ChatMessage>
        {
            new() { Role = "system", Content = prompt },
            new() { Role = "user", Content = user },
        };

        // 编译-修复闭环
        String? lastError = null;
        for (var attempt = 0; attempt <= MaxFixRetries; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (attempt > 0)
                {
                    WriteLog("Compile fix attempt {0}...", attempt);
                    messages.Add(new ChatMessage
                    {
                        Role = "user",
                        Content = $"上一步未成功，请分析以下错误并修复代码，然后重新验证：\n\n{lastError}",
                    });
                }

                var response = toolClient.StreamChatAsync(messages, cancellationToken: cancellationToken);
                var text = await ReadStreamResponseAsync(response).ConfigureAwait(false);
                var output = text ?? "实现完成（无详细输出）";
                if (task.TaskType == CodingTaskType.Analysis)
                    return (output, null);

                messages.Add(new ChatMessage { Role = "assistant", Content = output });
                cancellationToken.ThrowIfCancellationRequested();
                var compileResult = CompileVerifier != null
                    ? await CompileVerifier(cancellationToken).ConfigureAwait(false)
                    : await Tools.GetErrorsAsync().ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();

                if (IsCompileSuccess(compileResult))
                    return (output, null);

                lastError = compileResult.IsNullOrWhiteSpace() ? "编译失败，未返回错误信息" : compileResult;
                if (attempt >= MaxFixRetries)
                {
                    WriteLog("Implementation failed compilation after {0} attempts: {1}", MaxFixRetries, lastError);
                    return ($"实现失败: 编译未通过\n{lastError}", lastError);
                }
                WriteLog("Compilation failed; fixing (attempt {0}/{1}): {2}", attempt + 1, MaxFixRetries, lastError);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                lastError = ex.Message;
                if (attempt >= MaxFixRetries)
                {
                    WriteLog("Implementation failed after {0} attempts: {1}", MaxFixRetries, ex.Message);
                    return ($"实现失败: {ex.Message}", ex.Message);
                }
                WriteLog("Implementation error; retrying: {0}", ex.Message);
            }
        }

        return ("实现失败", lastError ?? "未知错误");
    }

    private static Boolean IsCompileSuccess(String? result)
        => !result.IsNullOrWhiteSpace() && result!.TrimStart().StartsWith("编译成功", StringComparison.Ordinal);

    /// <summary>审查阶段：按检查清单审查代码</summary>
    /// <param name="code">代码变更摘要</param>
    /// <param name="task">对应的编码任务</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>审查结果</returns>
    public async Task<ReviewResult> ReviewAsync(String code, CodingTask task, CancellationToken cancellationToken = default)
    {
        var prompt = GetEffectiveReviewPrompt();
        var toolClient = CreatePhaseClient(ReviewToolNames, prompt, MaxReviewIterations);

        var messages = new List<ChatMessage>
        {
            new() { Role = "system", Content = prompt },
            new() { Role = "user", Content = BuildReviewUserMessage(code, task) },
        };

        try
        {
            var options = new ChatOptions
            {
                EnableThinking = false,
                ResponseFormat = new { type = "json_object" },
            };
            var response = await toolClient.GetResponseAsync(messages, options, cancellationToken);
            var raw = response?.Text;
            var review = ParseReviewFromResponse(raw);
            if (review != null) return review;

            // 解析失败不能视为通过；把原始输出截短交给修复阶段，同时让本轮明确失败
            var detail = raw.IsNullOrWhiteSpace() ? "审查模型未返回内容" : raw!;
            if (detail.Length > 1000) detail = detail[..1000] + "…";
            return new ReviewResult
            {
                Passed = false,
                Summary = "审查结果无法解析为约定 JSON，按未通过处理",
                Issues =
                [
                    new ReviewIssue
                    {
                        Severity = "error",
                        Description = "审查模型未返回可解析的 JSON 审查结果，无法确认通过。",
                        Suggestion = detail,
                    },
                ],
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            WriteLog("Review failed: {0}", ex.Message);
            return new ReviewResult { Passed = false, Summary = $"审查异常: {ex.Message}" };
        }
    }

    /// <summary>根据审查问题修复代码</summary>
    /// <param name="code">原代码变更摘要</param>
    /// <param name="issues">审查问题列表</param>
    /// <param name="task">对应的编码任务（用于判断任务类型，防御性拒绝分析任务的修复）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>修复后的代码</returns>
    public async Task<String> FixAsync(String code, IList<ReviewIssue> issues, CodingTask? task = null, CancellationToken cancellationToken = default)
    {
        // Analysis 任务不应进入修复流程，防御性检查
        if (task?.TaskType == CodingTaskType.Analysis)
        {
            WriteLog("Analysis tasks must not enter the fix flow; skipped");
            return code;
        }

        var prompt = GetEffectiveImplementPrompt(task);
        var toolClient = CreatePhaseClient(ImplementToolNames, prompt, MaxToolIterations);

        var issuesText = String.Join("\n", issues.Select(i => $"- [{i.Severity}] {i.Description}" + (i.Suggestion != null ? $" → 建议: {i.Suggestion}" : "")));

        var messages = new List<ChatMessage>
        {
            new() { Role = "system", Content = prompt },
            new() { Role = "user", Content = $"以下代码审查未通过，请仅修复审查列出的具体问题（不要重构、不要新增功能）：\n\n{issuesText}\n\n原代码变更：\n{code}" },
        };

        try
        {
            var response = await toolClient.GetResponseAsync((IList<ChatMessage>)messages, null, cancellationToken);
            return response?.Text ?? "修复完成";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            WriteLog("Fix failed: {0}", ex.Message);
            return $"修复失败: {ex.Message}";
        }
    }

    #endregion

    #region 内部方法

    private IChatClient CreatePhaseClient(ISet<String> toolNames, String systemPrompt, Int32 maxIterations)
    {
        var registry = new ToolRegistry();
        registry.AddTools(Tools);

        var toolClient = new ToolChatClient(BaseClient, registry)
        {
            ToolSetting = new ToolSetting { ToolMaxIterations = maxIterations, ToolResultMaxChars = 3000 },
            SelectedTools = toolNames,
        };

        // 继承日志和追踪
        if (toolClient is ILogFeature logFeature) logFeature.Log = Log;
        if (toolClient is ITracerFeature tracerFeature) tracerFeature.Tracer = Tracer;

        // 接线工具回调：将 ToolChatClient 层事件转发为 CodingAgent 层事件
        toolClient.OnToolExecuted = args =>
        {
            OnToolCall?.Invoke(_currentPhase, args);
            return TaskEx.CompletedTask;
        };

        return toolClient;
    }

    /// <summary>逐任务执行：Implement → Review → Fix 循环。Analysis 类型任务跳过编译审查</summary>
    /// <param name="task">编码任务</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task<TaskResult> ExecuteTaskAsync(CodingTask task, CancellationToken cancellationToken = default)
    {
        var taskResult = new TaskResult { Task = task };
        task.Status = CodingTaskStatus.InProgress;

        try
        {
            using var span = Tracer?.NewSpan("ai:CodingAgent:ExecuteTask", task.Id);

            var isAnalysis = task.TaskType == CodingTaskType.Analysis;
            EmitPhase("实现", $"执行任务: [{task.Id}] {task.Description}{(isAnalysis ? " (分析)" : "")}");

            // Implement
            var implementation = await ImplementCoreAsync(task, cancellationToken).ConfigureAwait(false);
            var code = implementation.Text;
            taskResult.Code = code;
            if (implementation.Error != null)
            {
                task.Status = CodingTaskStatus.Failed;
                taskResult.Error = implementation.Error;
                WriteLog("Task [{0}] implementation failed: {1}", task.Id, implementation.Error);
                return taskResult;
            }

            // Analysis 任务：跳过编译修复和审查修复闭环，直接标记完成
            if (isAnalysis)
            {
                taskResult.Passed = true;
                task.Status = CodingTaskStatus.Completed;
                WriteLog("Analysis task [{0}] completed", task.Id);
                // 输出分析结果预览（截取前500字）
                if (!String.IsNullOrEmpty(code))
                {
                    var preview = code.Length > 500 ? code[..500] + "..." : code;
                    WriteLog("Analysis result:\n{0}", preview);
                }
                return taskResult;
            }

            // Modification 任务：走审查-修复闭环
            EmitPhase("审查", $"审查任务: [{task.Id}] {task.Description}");
            var review = await ReviewAsync(code, task, cancellationToken);

            var reviewRetries = 0;
            while (!review.Passed && reviewRetries < MaxReviewRetries)
            {
                reviewRetries++;
                WriteLog("Review rejected; fix attempt {0}...", reviewRetries);
                code = await FixAsync(code, review.Issues, task, cancellationToken);
                review = await ReviewAsync(code, task, cancellationToken);
            }

            taskResult.Review = review;
            taskResult.Passed = review.Passed;
            task.Status = review.Passed ? CodingTaskStatus.Completed : CodingTaskStatus.Failed;

            WriteLog(review.Passed ? "Task [{0}] passed review" : "Task [{0}] failed review", task.Id);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            task.Status = CodingTaskStatus.Failed;
            taskResult.Error = ex.Message;
            WriteLog("Task [{0}] execution error: {1}", task.Id, ex.Message);
        }

        return taskResult;
    }

    #endregion

    #region Prompt 构建

    private String GetEffectivePlanPrompt() => PlanSystemPrompt;

    private String GetEffectiveImplementPrompt(CodingTask? task)
    {
        var sb = new StringBuilder();
        sb.Append(ImplementSystemPrompt);

        // 注入编码规范（从 Copilot 技能加载）
        var standards = SkillLoader.BuildCodingStandardsPrompt();
        if (!String.IsNullOrWhiteSpace(standards))
        {
            sb.AppendLine();
            sb.Append(standards);
        }

        // 按任务匹配相关技能
        if (task != null)
        {
            var matchedSkills = SkillLoader.MatchSkills(task.Description);
            if (matchedSkills.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("## 相关技能参考");
                foreach (var skill in matchedSkills)
                {
                    sb.AppendLine($"### {skill.Name}");
                    var excerpt = ExtractKeyRules(skill.Content);
                    if (!String.IsNullOrWhiteSpace(excerpt))
                        sb.AppendLine(excerpt);
                }
            }
        }

        return sb.ToString();
    }

    private String GetEffectiveReviewPrompt() => ReviewSystemPrompt;

    #endregion

    #region 默认提示词

    private static readonly String _defaultPlanPrompt = """
你是一名资深系统架构师，负责分析用户需求并拆解为可执行的编码任务。

## 工作方式
1. 先用 list_dir 工具了解项目根目录结构（最多调用一次）
2. 用 glob_search 和 grep_search 探索相关代码文件（仅探索相关目录，禁止重复探索同一目录）
3. 分析需求影响范围，确定涉及的文件
4. 判断需求性质：是纯分析/审查/建议，还是需要修改代码
5. 将需求拆解为独立可执行的任务

## 任务类型判断（关键）
分析需求中的关键词，确定每个任务的 taskType：
- **Analysis**：需求含"分析/审查/检查/评估/建议/报告/不要修改/只读"等词 → 只需读取文件、输出分析报告，**不写代码、不编译**
- **Modification**（默认）：需求含"新增/修改/实现/重构/修复/优化/添加/删除"等词 → 需要写代码并编译验证

## 输出格式
严格输出以下 JSON 格式（不要包含其他文字）：
```json
{
  "summary": "整体方案简述，100字以内",
  "tasks": [
    {
      "id": "F001",
      "description": "任务描述",
      "dependencies": [],
      "acceptanceCriteria": ["验收条件1", "验收条件2"],
      "filesToModify": ["相对路径/文件.cs"],
      "estimatedComplexity": "Low|Medium|High",
      "taskType": "Modification|Analysis"
    }
  ],
  "affectedFiles": ["文件路径1", "文件路径2"]
}
```

## 注意事项
- 只做规划和代码探索，不修改任何文件
- 任务按依赖关系排序，无依赖的任务优先
- 每个任务应在 1-2 小时内可完成
- 标记任务复杂度：Low（简单修改/分析）、Medium（新增/重构方法）、High（新增类/模块）
- Analysis 类型任务的 filesToModify 填被分析的文件（只读），非修改目标
""";

    private static readonly String _defaultImplementPrompt = """
你是一名高级 C# 开发工程师，负责根据任务描述实现代码或输出分析报告。

## 工作流程
1. 先用 read_file 理解需要处理的文件及其上下文
2. 用 grep_search 查找相关代码引用
3. 根据任务类型执行不同操作：
   - Analysis 任务：只读取和分析代码，输出结构化分析报告。**禁止调用 write_file、run_command**
   - Modification 任务：编写/修改代码，通过 write_file 写入，run_command 编译验证
4. Modification 任务编译失败时分析错误并修复，最多重试 3 次
5. 完成所有工作后回复摘要

## 执行约束（必须遵守）
- 仅操作 filesToModify 中列出的文件
- 禁止创建不在任务范围内的新文件
- 禁止虚构示例代码（如伪造的 Startup 类、不存在的服务实现、臆造的接口）
- 务必基于现有代码结构修改，保持架构一致
- 若无法理解文件内容，使用 ask_user 工具提问，不要猜测
- Analysis 任务只需输出报告文本，不写文件、不运行编译

## 编码规范（必须遵守）
1. 类型名使用 .NET 正式名：String/Int32/Boolean/Int64/Double/Object
   禁止使用 C# 别名：string/int/bool/long/double/object
2. 命名空间使用 file-scoped namespace
3. 私有字段使用 _camelCase，参数/局部变量使用 camelCase
4. 公共成员使用 PascalCase
5. <summary> 必须同行闭合且 ≤30 汉字，超出内容放入 <remarks>
6. 每个参数必须有 <param>，有返回值必须有 <returns>
7. 循环体（for/foreach/while）必须保留花括号，即使单语句
8. 单行 if 不加花括号
9. using var 无花括号声明
10. 集合初始化优先使用 []
11. #region 顺序：属性→静态→构造→方法→辅助→日志
12. 含 ILog Log 和 WriteLog 时，日志 region 放类末尾
13. 禁止删除防御性注释（带说明的被注释代码）
14. 禁止将 String/Int32 改为 string/int

## 代码质量
- 避免热点路径使用反射/复杂 Linq
- 池化资源明确获取与归还
- 使用精准异常类型
- 对外异常不暴露内部实现细节
""";

    private static readonly String _defaultReviewPrompt = """
你是一名严格的代码审查员，按检查清单逐条审查代码变更。

## 审查清单
对每处修改，逐条检查：

### 语义正确性（优先）
- [ ] 代码是否基于现有项目结构（非凭空虚构类/接口/方法）
- [ ] 引用的类型和方法是否真实存在（非臆造 API）
- [ ] 修改内容是否与任务描述一致，未引入不在任务范围内的变更
- [ ] 是否仅修改了 filesToModify 列出的文件

### 命名
- [ ] 类型名是否使用 .NET 正式名（String/Int32/Boolean，非 string/int/bool）
- [ ] 私有字段是否使用 _camelCase
- [ ] 参数/局部变量是否使用 camelCase
- [ ] 公共成员是否使用 PascalCase

### 结构
- [ ] 命名空间是否为 file-scoped
- [ ] #region 顺序是否为：属性→静态→构造→方法→辅助→日志
- [ ] 日志 region 是否在类末尾

### 注释
- [ ] <summary> 是否同行闭合，是否 ≤30 汉字
- [ ] 参数是否都有 <param>
- [ ] 返回值是否有 <returns>

### 语法
- [ ] 循环体是否保留花括号
- [ ] 单行 if 是否无花括号
- [ ] using var 是否无花括号
- [ ] 集合初始化是否使用 []

### 安全与性能
- [ ] 是否存在资源泄漏（未释放的 Stream/IDisposable 等）
- [ ] 是否存在空引用风险
- [ ] 是否存在硬编码凭据
- [ ] 热点路径是否避免反射/复杂 Linq

### 兼容性
- [ ] 是否兼容目标框架（检查 .csproj 的 TargetFrameworks）
- [ ] 是否使用了高版本专属 BCL API

## 输出格式
严格输出以下 JSON 格式（不要包含其他文字）：
```json
{
  "passed": true,
  "summary": "审查摘要",
  "issues": [
    {
      "severity": "error|warning|suggestion",
      "file": "文件路径",
      "line": "行号",
      "description": "问题描述",
      "suggestion": "修复建议"
    }
  ]
}
```
""";

    #endregion

    #region 解析

    private static CodingPlan ParsePlanFromResponse(String? response)
    {
        if (String.IsNullOrWhiteSpace(response))
            return new CodingPlan();

        try
        {
            // 提取 JSON 块
            var json = ExtractJson(response!);
            if (json == null) return new CodingPlan { Summary = response };

            return json.ToJsonEntity<CodingPlan>() ?? new CodingPlan();
        }
        catch
        {
            return new CodingPlan { Summary = response };
        }
    }

    private static ReviewResult? ParseReviewFromResponse(String? response)
    {
        if (String.IsNullOrWhiteSpace(response))
            return null;

        try
        {
            var json = ExtractJson(response!);
            if (json == null) return null;

            return json.ToJsonEntity<ReviewResult>();
        }
        catch
        {
            return null;
        }
    }

    private static String? ExtractJson(String text)
    {
        // 查找 ```json ... ``` 代码块
        var startIndex = text.IndexOf("```json", StringComparison.OrdinalIgnoreCase);
        if (startIndex >= 0)
        {
            startIndex = text.IndexOf('\n', startIndex) + 1;
            var endIndex = text.IndexOf("```", startIndex);
            if (endIndex > startIndex)
                return text[startIndex..endIndex].Trim();
        }

        // 查找裸 JSON { ... }
        var braceStart = text.IndexOf('{');
        var braceEnd = text.LastIndexOf('}');
        if (braceStart >= 0 && braceEnd > braceStart)
            return text[braceStart..(braceEnd + 1)];

        return null;
    }

    #endregion

    #region 消息构建

    private String BuildPlanUserMessage(String requirement)
    {
        return $"请分析以下需求并生成编码计划：\n\n{requirement}";
    }

    private String BuildImplementUserMessage(CodingTask task)
    {
        var sb = new StringBuilder();
        sb.AppendLine("## 任务");
        sb.AppendLine($"- ID: {task.Id}");
        sb.AppendLine($"- 描述: {task.Description}");
        sb.AppendLine($"- 类型: {task.TaskType}");

        if (task.AcceptanceCriteria.Count > 0)
        {
            sb.AppendLine("- 验收条件:");
            foreach (var ac in task.AcceptanceCriteria)
            {
                sb.AppendLine($"  - [ ] {ac}");
            }
        }

        if (task.FilesToModify is { Count: > 0 })
        {
            sb.AppendLine("- 涉及文件:");
            foreach (var file in task.FilesToModify)
            {
                sb.AppendLine($"  - {file}");
            }
        }

        sb.AppendLine();

        if (task.TaskType == CodingTaskType.Analysis)
            sb.AppendLine("这是一个**分析任务**，请只读取和分析涉及文件，输出结构化分析报告。**禁止调用 write_file、run_command，禁止修改任何文件。**");
        else
            sb.AppendLine("请按照工作流程实现上述任务。先理解相关代码上下文，再编写修改，最后编译验证。");

        return sb.ToString();
    }

    private String BuildReviewUserMessage(String code, CodingTask task)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"请审查以下任务 [{task.Id}] {task.Description} 的代码变更：");
        sb.AppendLine($"- 任务类型: {task.TaskType}");
        if (task.FilesToModify is { Count: > 0 })
            sb.AppendLine($"- 预期涉及文件: {String.Join(", ", task.FilesToModify)}");
        sb.AppendLine();
        sb.AppendLine(code);

        return sb.ToString();
    }

    /// <summary>从流式响应中读取完整文本</summary>
    private static async Task<String?> ReadStreamResponseAsync(IAsyncEnumerable<IChatResponse> stream)
    {
        var sb = new StringBuilder();
        await foreach (var chunk in stream)
        {
            var delta = chunk.Messages?.FirstOrDefault()?.Delta;
            if (delta?.Content is String text && !String.IsNullOrEmpty(text))
                sb.Append(text);
        }
        return sb.Length > 0 ? sb.ToString() : null;
    }

    #endregion

    #region 工具集名称

    private static readonly HashSet<String> PlanToolNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "read_file", "list_dir", "glob_search", "grep_search",
    };

    private static readonly HashSet<String> ImplementToolNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "read_file", "write_file", "list_dir", "glob_search", "grep_search",
        "run_command", "get_errors", "ask_user",
    };

    private static readonly HashSet<String> ReviewToolNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "read_file", "grep_search",
    };

    #endregion

    #region 辅助

    private void EmitPhase(String phase, String message)
    {
        _currentPhase = phase;
        OnPhaseChanged?.Invoke(phase, message);
    }

    /// <summary>获取默认用户配置目录</summary>
    private static String? GetDefaultUserProfilePath()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return !String.IsNullOrEmpty(home) ? home : null;
    }

    /// <summary>从文本中提取关键规则行（跳过纯描述性文字）</summary>
    private static String ExtractKeyRules(String content)
    {
        if (String.IsNullOrWhiteSpace(content)) return "";

        var lines = content.Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries);
        var sb = new StringBuilder();

        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            // 保留：标题、列表项、代码块标记、规则行
            if (trimmed.Length == 0 || trimmed.StartsWith("#") || trimmed.StartsWith("-") || trimmed.StartsWith("*")
                || trimmed.StartsWith("`") || trimmed.StartsWith(">") || trimmed.StartsWith("||")
                || trimmed.Contains("必须") || trimmed.Contains("禁止") || trimmed.Contains("✅") || trimmed.Contains("❌"))
            {
                sb.AppendLine(trimmed);
            }
        }

        return sb.ToString();
    }

    #endregion

    #region 日志

    /// <summary>写日志</summary>
    private void WriteLog(String format, params Object?[] args) => Log?.Info(format, args);

    #endregion
}

/// <summary>编码报告。聚合自主编码管道执行结果</summary>
public class CodingReport
{
    /// <summary>用户需求</summary>
    public String Requirement { get; set; } = null!;

    /// <summary>编码规划</summary>
    public CodingPlan? Plan { get; set; }

    /// <summary>各任务执行结果</summary>
    public IList<TaskResult> TaskResults { get; set; } = [];

    /// <summary>异常信息</summary>
    public String? Error { get; set; }

    /// <summary>是否全部通过</summary>
    public Boolean AllPassed => TaskResults.Count > 0 && TaskResults.All(t => t.Passed);
}

/// <summary>单任务执行结果</summary>
public class TaskResult
{
    /// <summary>任务定义</summary>
    public CodingTask Task { get; set; } = null!;

    /// <summary>实现产出的代码</summary>
    public String? Code { get; set; }

    /// <summary>审查结果</summary>
    public ReviewResult? Review { get; set; }

    /// <summary>是否通过审查</summary>
    public Boolean Passed { get; set; }

    /// <summary>异常信息</summary>
    public String? Error { get; set; }
}
