using System.Collections.Concurrent;
using System.Diagnostics;
using NewLife.AI.Agents;
using NewLife.AI.Models;
using NewLife.Log;
using NewLife.Serialization;

namespace NewLife.AI.Tools;

/// <summary>默认工具执行器。按工具路由调用提供者，统一处理权限三档、熔断、参数错误与异常收口。</summary>
public sealed class ToolExecutor : IToolExecutor
{
    private readonly ConcurrentDictionary<(IToolProvider, String), CircuitBreakerPolicy> _breakers = new();

    /// <inheritdoc />
    public async Task<IToolResult> ExecuteAsync(ToolExecutionRequest request, CancellationToken cancellationToken = default)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));

        var toolName = ToolNameHelper.Resolve(request.ToolName, request.Providers);
        var argumentsJson = request.ArgumentsJson;

        // async iterator 跨 yield 不保留 AsyncLocal：工具调用发生在多次 yield 之后，当前上下文已不是 ai:tool:loop。
        // NewSpan 前重新挂载父级埋点为当前上下文，使 ParentId/TraceId 由 Start 自然继承；并行多工具各自重挂互不污染。
        if (request.ParentSpan != null) DefaultSpan.Current = request.ParentSpan;

        using var span = request.Tracer?.NewSpan($"ai:tool:{toolName}", argumentsJson);
        var sw = Stopwatch.StartNew();

        // 把执行耗时写进结果，供 ToolRunResult.Steps 使用；所有返回路径都经过这里
        IToolResult Tag(IToolResult result)
        {
            if (result is ToolResult tr) tr["ElapsedMs"] = sw.ElapsedMilliseconds;
            return result;
        }

        // 工具回调辅助方法：安全调用 OnToolExecuted，回调异常不中断工具执行
        async Task FireCallbackAsync(IToolResult result)
        {
            var callback = request.OnToolExecuted;
            if (callback == null) return;
            try
            {
                var content = ToolResultHelper.ProjectUser(result) ?? ToolResultHelper.ProjectLlm(result, toolName);
                var summary = ToolResultHelper.TruncateSummary(content);
                var args = new ToolCallEventArgs(toolName, argumentsJson, summary, result.IsError, sw.ElapsedMilliseconds);
                await callback(args).ConfigureAwait(false);
            }
            catch
            {
                // 回调异常不应中断工具执行流程
            }
        }

        IToolProvider? provider = null;
        try
        {
            // 只执行本轮已经直接声明的工具。未装载的工具不能凭名字猜测参数执行，必须先加载定义再直接调用。
            if (!request.ToolMap.TryGetValue(toolName, out provider))
            {
                var suggestedFix = BuildUnavailableSuggestion(toolName, request.ToolMap);
                var unavailable = ToolResultHelper.Error("TOOL_NOT_AVAILABLE", L.T("Tool '{0}' is not available in this step. Load its definition first and call it directly.", toolName), suggestedFix);
                await FireCallbackAsync(unavailable).ConfigureAwait(false);
                return Tag(unavailable);
            }

            // 权限三档检查（代码强制原则：权限由代码控制，不依赖提示词约束）
            if (!request.Approved)
            {
                var approvalPolicy = request.ApprovalPolicy;
                var approvalProvider = request.ApprovalProvider;
                var approvalName = toolName;
                var approvalArgs = argumentsJson;
                var tier = (approvalPolicy as IToolArgumentTierProvider)?.GetToolTier(approvalName, approvalArgs)
                    ?? approvalPolicy?.GetToolTier(approvalName)
                    ?? (approvalProvider as IToolArgumentTierProvider)?.GetToolTier(approvalName, approvalArgs)
                    ?? approvalProvider?.GetToolTier(approvalName)
                    ?? ToolApprovalTier.Ask;
                if (tier == ToolApprovalTier.Deny)
                {
                    var result = ToolResultHelper.Error("PERMISSION_DENIED", L.T("Tool {0} is blocked by the code layer (high-risk operation)", approvalName));
                    await FireCallbackAsync(result).ConfigureAwait(false);
                    return Tag(result);
                }

                if (tier == ToolApprovalTier.Ask && (approvalPolicy != null || approvalProvider != null))
                {
                    ToolApprovalResult approval;
                    var approvalContext = ToolApprovalContext.FromRequest(request.Context?.Request);
                    if (approvalPolicy != null)
                    {
                        approval = await approvalPolicy.RequestApprovalAsync(approvalName, approvalArgs, cancellationToken).ConfigureAwait(false);
                    }
                    else if (approvalContext != null && approvalProvider is IToolApprovalContextProvider contextProvider)
                    {
                        approval = await contextProvider.RequestApprovalAsync(approvalName, approvalArgs, approvalContext, cancellationToken).ConfigureAwait(false);
                    }
                    else
                    {
                        approval = await approvalProvider!.RequestApprovalAsync(approvalName, approvalArgs, cancellationToken).ConfigureAwait(false);
                    }
                    if (!approval.Approved)
                    {
                        var result = ToolResultHelper.Error("USER_DENIED", L.T("Tool {0} was rejected by the user", approvalName));
                        await FireCallbackAsync(result).ConfigureAwait(false);
                        return Tag(result);
                    }
                    // 等待人工审批期间管理员可能把档位收紧为 Deny；批准只覆盖 Ask，不能越过当前硬阻断。
                    var currentTier = (approvalPolicy as IToolArgumentTierProvider)?.GetToolTier(approvalName, approvalArgs)
                        ?? approvalPolicy?.GetToolTier(approvalName)
                        ?? (approvalProvider as IToolArgumentTierProvider)?.GetToolTier(approvalName, approvalArgs)
                        ?? approvalProvider?.GetToolTier(approvalName)
                        ?? ToolApprovalTier.Ask;
                    if (currentTier == ToolApprovalTier.Deny)
                    {
                        var result = ToolResultHelper.Error("PERMISSION_DENIED", L.T("Tool {0} is blocked by the code layer (high-risk operation)", approvalName));
                        await FireCallbackAsync(result).ConfigureAwait(false);
                        return Tag(result);
                    }
                }
            }
            // tier == Allow 或已带审批通过：直接放行

            // 熔断检查：Open 状态直接降级，避免雪崩效应。按 Provider+工具名 粒度熔断，避免单工具连续失败连坐同 Provider 全部工具
            var breakerKey = (provider!, toolName);
            var breaker = _breakers.GetOrAdd(breakerKey, _ => new CircuitBreakerPolicy(request.FailureThreshold, request.CooldownSeconds));
            if (!breaker.TryAcquire())
            {
                var remaining = breaker.RemainingCooldownSeconds;
                var result = ToolResultHelper.Error("CIRCUIT_OPEN", L.T("The tool provider is temporarily unavailable (circuit open) and is expected to recover in {0}s. Contact the administrator to reset the circuit breaker if a retry is needed now", remaining));
                await FireCallbackAsync(result).ConfigureAwait(false);
                return Tag(result);
            }

            IToolResult callResult;
            try
            {
                var ctx = request.Context;
                callResult = await provider!.CallToolAsync(toolName, argumentsJson, ctx, cancellationToken).ConfigureAwait(false);
                breaker.RecordSuccess();

                // 记录工具返回结果的总字符长度，替代原始大对象序列化，避免大结果在埋点中二次膨胀
                if (callResult != null)
                {
                    span?.Value = callResult.Contents.Sum(c => c.Data?.Length ?? 0);
                }
            }
            catch (ToolParameterException)
            {
                breaker.ReleaseProbe();
                throw;
            }
            catch (ToolException)
            {
                breaker.ReleaseProbe();
                throw;
            }
            catch (OperationCanceledException)
            {
                breaker.ReleaseProbe();
                throw;
            }
            catch (Exception)
            {
                breaker.RecordFailure();
                throw;
            }

            // 工具返回 null 视为执行失败，转为错误结果避免下游 NRE
            callResult ??= ToolResultHelper.Error("NULL_RESULT", L.T("Tool {0} returned an empty result", toolName));

            // 规范输出必须通过自身 Schema；失败时按结构化错误回喂，避免模型消费脏数据
            if (!callResult.IsError && callResult is IStructuredToolResult { Output: { } output } && !output.TryValidate(out var outputError))
            {
                var invalid = ToolResultHelper.Error("INVALID_TOOL_OUTPUT", L.T("Tool {0} output did not match its schema: {1}", toolName, outputError ?? "unknown error"));
                await FireCallbackAsync(invalid).ConfigureAwait(false);
                return Tag(invalid);
            }

            await FireCallbackAsync(callResult).ConfigureAwait(false);
            return Tag(callResult);
        }
        catch (ToolParameterException ex)
        {
            span?.SetError(ex, null);
            WriteLog(request.Log, "Tool {0} parameter error: {1}", toolName, ex.Message);
            // 附上这个工具当前的参数说明，让模型知道该怎样改，而不是只收到一句转换失败
            var scheme = provider != null ? ToolResultHelper.GetSchemaHint(toolName, provider) : null;
            var result = ToolResultHelper.BuildArgumentError(toolName, ex.Message, scheme);
            await FireCallbackAsync(result).ConfigureAwait(false);
            return Tag(result);
        }
        catch (ToolException toolEx)
        {
            // 工具方法抛出的结构化异常（含 ForUser/ForLlm 受众分离），包装为 ToolResult 以保留受众信息
            span?.SetError(toolEx, null);

            // 自动构建 ForLlm——工具只需提供差异化恢复指引，框架负责拼接：
            // 1. 拼接 ForUser 错误描述（若 ForLlm 未以 ForUser 开头，避免重复）
            // 2. 拼接工具名前缀 [xxx 调用失败]（若工具未自带）
            var toolPrefix = L.T("[{0} call failed] ", toolName);
            var userContent = toolEx.ForUser ?? String.Empty;
            var llmContent = toolEx.ForLlm ?? String.Empty;
            if (!llmContent.IsNullOrEmpty() &&
                !llmContent.StartsWith(userContent, StringComparison.Ordinal))
            {
                llmContent = $"{userContent}。{llmContent}";
            }
            if (!llmContent.StartsWith(toolPrefix))
                llmContent = $"{toolPrefix}{llmContent}";

            var result = ToolResult.ForAudiences(userContent, llmContent, true);
            await FireCallbackAsync(result).ConfigureAwait(false);
            return Tag(result);
        }
        catch (Exception ex)
        {
            span?.SetError(ex, null);
            // 记录完整异常（含堆栈），否则 EXECUTION_ERROR 仅回传 ex.Message，生产事故无法定位根因
            WriteLog(request.Log, "Tool {0} execution error: {1}", toolName, ex);
            if (ex is OperationCanceledException) throw;
            // 意外故障仍是错误结果：前端只拿用户提示，模型拿异常类型与原因用于解释、纠错，完整堆栈留在日志里排查
            var errorResult = ToolResultHelper.Error("EXECUTION_ERROR", $"{ex.GetType().Name}: {ex.Message}", null, L.T("The tool could not complete. Please try again later."));
            await FireCallbackAsync(errorResult).ConfigureAwait(false);
            return Tag(errorResult);
        }
    }

    private static void WriteLog(ILog? log, String format, params Object[] args)
    {
        var msg = args == null || args.Length == 0 ? format : String.Format(format, args);

        // 日志全文落盘；埋点标签截断防超大文本（异常堆栈等）撑爆标签存储
        DefaultSpan.Current?.AppendTag(msg.Length <= 1000 ? msg : msg[..1000]);
        log?.Info(msg);
    }

    /// <summary>为本轮未装载的工具生成可执行的装载建议，让模型下一步能自行纠正</summary>
    /// <param name="toolName">模型请求的工具名</param>
    /// <param name="toolMap">本轮可见工具的路由表</param>
    /// <returns>只回传给模型的修复建议；没有可用装载入口时返回 null</returns>
    private static String? BuildUnavailableSuggestion(String toolName, IReadOnlyDictionary<String, IToolProvider> toolMap)
    {
        if (toolMap.ContainsKey(ToolDefinitionProvider.ToolName))
            return $"Call {ToolDefinitionProvider.ToolName} with names=[\"{toolName}\"] first. It loads the definition into the next step without executing {toolName}; then call {toolName} directly with arguments matching that definition.";

        if (toolMap.ContainsKey("search_resources"))
            return $"Call search_resources with query=\"{toolName}\", type=\"tool\", detail=\"full\" first. It loads the definition into the next step without executing {toolName}; then call {toolName} directly with arguments matching that definition.";

        return null;
    }
}

/// <summary>工具执行共用的结果与错误辅助方法。</summary>
internal static class ToolResultHelper
{
    internal static String ProjectLlm(IToolResult result, String toolName) => ToolResultProjection.ProjectLlm(result, toolName);

    internal static String? ProjectUser(IToolResult result) => ToolResultProjection.ProjectUser(result);

    internal static String? TruncateSummary(String? content, Int32 maxLength = 200)
    {
        if (String.IsNullOrWhiteSpace(content)) return content;
        if (content!.Length <= maxLength) return content;
        return content[..maxLength] + "...";
    }

    internal static ToolResult Error(String code, String message, String? hint = null, String? forUser = null)
    {
        var error = ToolError.Create(code, message, hint, forUser);
        // 有面向用户的文案时拆分受众：前端只拿用户版本，模型拿完整错误（含技术原因与修复建议）
        return forUser == null
            ? new ToolResult(error.ToJson()) { IsError = true }
            : ToolResult.ForAudiences(error.ToUserJson(code), error.ToJson(), true);
    }

    internal static ToolResult BuildArgumentError(String toolName, String detail, String? suggestedFix)
    {
        var hint = suggestedFix ?? L.T("Rewrite the arguments as native JSON according to the schema. Do not send arrays or objects as strings.");
        var error = ToolError.Create("INVALID_ARGUMENTS", L.T("Invalid parameter for tool {0}: {1}", toolName, detail), hint,
            L.T("The tool arguments are invalid. Please try again."));
        return ToolResult.ForAudiences(error.ToUserJson("INVALID_ARGUMENTS"), error.ToJson(), true);
    }

    internal static String? GetSchemaHint(String toolName, IToolProvider provider)
    {
        try
        {
            var allTools = provider.GetTools(null);
            var match = allTools?.FirstOrDefault(t => t.Function?.Name != null &&
                String.Equals(t.Function.Name, toolName, StringComparison.OrdinalIgnoreCase));
            var schema = match?.Function?.Parameters;
            if (schema == null) return null;
            return L.T("Tool {0} expects this parameter schema: {1}. Retry according to the schema.", toolName, schema.ToJson());
        }
        catch
        {
            return null;
        }
    }
}
