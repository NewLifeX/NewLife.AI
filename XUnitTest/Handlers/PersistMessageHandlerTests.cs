using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Handlers;
using NewLife.AI.Turns;
using NewLife.ChatAI.Entity;
using NewLife.ChatAI.Handlers;
using NewLife.ChatAI.Services;
using XUnitTest.Helpers;
using Xunit;

namespace XUnitTest.Handlers;

/// <summary>PersistMessageHandler 单元测试：OnAfter 早返回保护 + 字段写入逻辑</summary>
[DisplayName("PersistMessageHandler 测试")]
public class PersistMessageHandlerTests
{
    private static async Task RunContributeAsync(PersistMessageHandler handler, IChatContext context)
    {
        var draft = new TurnDraft { Context = context };
        foreach (var segment in context.SystemSegments)
            draft.SystemSegments.Add(segment);
        foreach (var segment in context.TailSegments)
            draft.TailSegments.Add(segment);
        draft.SelectedTools.UnionWith(context.SelectedTools);
        await handler.ContributeAsync(draft, default);
        context.SystemSegments.Clear();
        foreach (var segment in draft.SystemSegments)
            context.SystemSegments.Add(segment);
        context.TailSegments.Clear();
        foreach (var segment in draft.TailSegments)
            context.TailSegments.Add(segment);
        context.SelectedTools.Clear();
        context.SelectedTools.UnionWith(draft.SelectedTools);
    }

    private static async Task RunCompletedAsync(PersistMessageHandler handler, IChatContext context, CancellationToken cancellationToken = default)
    {
        var status = context.HasError ? TurnStatus.Failed
            : cancellationToken.IsCancellationRequested ? TurnStatus.Cancelled
            : TurnStatus.Completed;
        await handler.HandleAsync(new TurnCompleted { Context = context, Status = status }, cancellationToken);
    }

    [Fact]
    [DisplayName("来源范围—网关领域模式决定是否声明网关来源")]
    public void SupportedSources_FollowsGatewayDomainMode()
    {
        var setting = new ChatSetting();
        var handler = new PersistMessageHandler(setting);
        var scope = Assert.IsAssignableFrom<ITurnSourceScope>(handler);

        Assert.Equal(ChatFlowSource.Web | ChatFlowSource.Schedule | ChatFlowSource.SubAgent, scope.SupportedSources);

        setting.EnableGatewayDomainMode = true;

        Assert.Equal(ChatFlowSource.Web | ChatFlowSource.Gateway | ChatFlowSource.Schedule | ChatFlowSource.SubAgent, scope.SupportedSources);
    }

    #region OnBefore — 总是返回 CompletedTask

    [Fact]
    [DisplayName("OnBefore—始终立即返回")]
    public async Task OnBefore_AlwaysReturnsImmediately()
    {
        var handler = new PersistMessageHandler(ChatSetting.Current);
        var flow = BuildFlow(withAssistantMessage: false);
        await RunContributeAsync(handler, flow);
    }

    #endregion

    #region OnAfter — 早返回保护

    [Fact]
    [DisplayName("OnAfter—非 MessageFlowContext 时立即返回")]
    public async Task OnAfter_NotFlowContext_ReturnsImmediately()
    {
        var handler = new PersistMessageHandler(ChatSetting.Current);
        await RunCompletedAsync(handler, new FakeContext());
    }

    [DatabaseFact]
    [DisplayName("OnAfter—AssistantMessage 为 null 时立即返回")]
    public async Task OnAfter_NullAssistantMessage_ReturnsImmediately()
    {
        var handler = new PersistMessageHandler(ChatSetting.Current);
        var flow = BuildFlow(withAssistantMessage: false);

        await RunCompletedAsync(handler, flow);
        // 无异常即通过
    }

    #endregion

    #region OnAfter — 字段写入（通过子类截断 Update 调用）

    [Fact]
    [DisplayName("OnAfter—ThinkingBuilder 有内容时写入 ThinkingContent")]
    public async Task OnAfter_ThinkingBuilderHasContent_WrittenToThinkingContent()
    {
        var handler = new PersistMessageHandler(ChatSetting.Current);
        var flow = BuildFlow(withAssistantMessage: true);
        flow.ThinkingBuilder.Append("这是思考内容");
        flow.ContentBuilder.Append("回复正文");

        // 注意：OnAfter 最终会调用 assistantMsg.Update()，这需要 DB。
        // 此处测试提前检查，通过捕获异常后验证字段已写入
        try { await RunCompletedAsync(handler, flow); }
        catch { /* DB 未就绪时忽略持久化异常，仍然验证字段赋值发生 */ }

        Assert.Equal("回复正文", flow.AssistantMessage.Content);
        Assert.Equal("这是思考内容", flow.AssistantMessage.ThinkingContent);
    }

    [Fact]
    [DisplayName("OnAfter—HasError=true 且内容为空时写入 [生成失败]")]
    public async Task OnAfter_HasErrorAndEmptyContent_WritesFailurePlaceholder()
    {
        var handler = new PersistMessageHandler(ChatSetting.Current);
        var flow = BuildFlow(withAssistantMessage: true);
        flow.HasError = true;
        // ContentBuilder 为空

        try { await RunCompletedAsync(handler, flow); }
        catch { /* 忽略 DB 异常 */ }

        Assert.Equal("[生成失败]", flow.AssistantMessage.Content);
    }

    [Fact]
    [DisplayName("OnAfter—内容为空但思考非空时写入 [已中断]（不残留空白）")]
    public async Task OnAfter_EmptyContentWithThinking_WritesInterruptedPlaceholder()
    {
        var handler = new PersistMessageHandler(ChatSetting.Current);
        var flow = BuildFlow(withAssistantMessage: true);
        flow.ThinkingBuilder.Append("这是思考内容");

        try { await RunCompletedAsync(handler, flow); }
        catch { /* 忽略 DB 异常 */ }

        Assert.Equal("[已中断]", flow.AssistantMessage.Content);
        Assert.Equal("这是思考内容", flow.AssistantMessage.ThinkingContent);
    }

    [Fact]
    [DisplayName("OnAfter—HasError=true 且有错误详情时附加到内容末尾")]
    public async Task OnAfter_HasErrorWithDetail_AppendsToContent()
    {
        var handler = new PersistMessageHandler(ChatSetting.Current);
        var flow = BuildFlow(withAssistantMessage: true);
        flow.HasError = true;
        flow.ContentBuilder.Append("部分回复");
        flow.DeferredError = new ChatStreamEvent { Type = "error", Message = "⚠️ 生成已中断：额度不足" };

        try { await RunCompletedAsync(handler, flow); }
        catch { /* 忽略 DB 异常 */ }

        var content = flow.AssistantMessage.Content;
        Assert.Contains("部分回复", content);
        Assert.Contains("额度不足", content);
        Assert.Contains(ChatErrorExplainService.ErrorBlockMarker, content);
        Assert.Equal("error", flow.AssistantMessage.FinishReason);
    }

    [Fact]
    [DisplayName("OnAfter—HasError=true 且内容为空时写入错误块而非失败占位")]
    public async Task OnAfter_HasErrorWithDetailAndEmptyContent_WritesErrorBlock()
    {
        var handler = new PersistMessageHandler(ChatSetting.Current);
        var flow = BuildFlow(withAssistantMessage: true);
        flow.HasError = true;
        flow.DeferredError = new ChatStreamEvent { Type = "error", Message = "⚠️ 生成已中断：未开通" };

        try { await RunCompletedAsync(handler, flow); }
        catch { /* 忽略 DB 异常 */ }

        var content = flow.AssistantMessage.Content;
        Assert.Contains("未开通", content);
        Assert.DoesNotContain("[生成失败]", content);
        Assert.StartsWith(ChatErrorExplainService.ErrorBlockMarker, content);
        Assert.Equal("error", flow.AssistantMessage.FinishReason);
    }

    [Fact]
    [DisplayName("OnAfter—Usage 有值时写入 Token 字段")]
    public async Task OnAfter_WithUsage_WritesTokenFields()
    {
        var handler = new PersistMessageHandler(ChatSetting.Current);
        var flow = BuildFlow(withAssistantMessage: true);
        flow.ContentBuilder.Append("回复内容");
        flow.Usage = new UsageDetails { InputTokens = 15, OutputTokens = 30, TotalTokens = 45, ElapsedMs = 500 };

        try { await RunCompletedAsync(handler, flow); }
        catch { /* 忽略 DB 异常 */ }

        Assert.Equal(15, flow.AssistantMessage.InputTokens);
        Assert.Equal(30, flow.AssistantMessage.OutputTokens);
        Assert.Equal(45, flow.AssistantMessage.TotalTokens);
    }

    [Fact]
    [DisplayName("OnAfter—ToolCalls 有值时写入 ToolNames 字段")]
    public async Task OnAfter_WithToolCalls_WritesToolNames()
    {
        var handler = new PersistMessageHandler(ChatSetting.Current);
        var flow = BuildFlow(withAssistantMessage: true);
        flow.ContentBuilder.Append("使用了工具");
        flow.ToolCalls.Add(new ToolCallDto("tool-1", "search_web", ToolCallStatus.Done));
        flow.ToolCalls.Add(new ToolCallDto("tool-2", "read_file", ToolCallStatus.Done));

        try { await RunCompletedAsync(handler, flow); }
        catch { /* 忽略 DB 异常 */ }

        Assert.Contains("search_web", flow.AssistantMessage.ToolNames);
        Assert.Contains("read_file", flow.AssistantMessage.ToolNames);
    }

    #endregion

    #region 网关记录开关（按密钥）

    [Fact]
    [DisplayName("OnAfter—网关记录开关关闭时跳过持久化（不写字段）")]
    public async Task OnAfter_GatewayRecordingDisabled_SkipsPersist()
    {
        var handler = new PersistMessageHandler(new ChatSetting { EnableGatewayDomainMode = true });
        var flow = BuildFlow(withAssistantMessage: true);
        flow.Source = ChatFlowSource.Gateway;
        flow[MessageFlowForGateway.EnableRecordingItemKey] = false;
        flow.ContentBuilder.Append("网关回复");

        await RunCompletedAsync(handler, flow);

        // 跳过持久化：内容不写入消息实体，也不会触发 DB 异常
        Assert.Null(flow.AssistantMessage.Content);
    }

    [Fact]
    [DisplayName("OnBefore—网关记录开关关闭时跳过持久化（不写字段）")]
    public async Task OnBefore_GatewayRecordingDisabled_SkipsPersist()
    {
        var handler = new PersistMessageHandler(new ChatSetting { EnableGatewayDomainMode = true });
        var flow = BuildFlow(withAssistantMessage: false);
        flow.Source = ChatFlowSource.Gateway;
        flow[MessageFlowForGateway.EnableRecordingItemKey] = false;
        flow.UserMessage = new DbChatMessage { Id = 2 };
        flow.ContextMessages.Add(new AiChatMessage { Role = "user", Content = "你好" });

        // 跳过时不会调用 Update（DB 未就绪也不应抛异常）
        await RunContributeAsync(handler, flow);

        Assert.Null(flow.UserMessage.ThinkingContent);
    }

    [Fact]
    [DisplayName("OnAfter—网关记录开关缺省（未注入）时保持既有行为")]
    public async Task OnAfter_GatewayRecordingDefault_WritesFields()
    {
        var handler = new PersistMessageHandler(new ChatSetting { EnableGatewayDomainMode = true });
        var flow = BuildFlow(withAssistantMessage: true);
        flow.Source = ChatFlowSource.Gateway;
        flow.ContentBuilder.Append("网关回复");

        try { await RunCompletedAsync(handler, flow); }
        catch { /* DB 未就绪时忽略持久化异常 */ }

        Assert.Equal("网关回复", flow.AssistantMessage.Content);
    }

    [Fact]
    [DisplayName("OnAfter—正常结束时助手消息轮次状态为已完成")]
    public async Task OnAfter_Success_MarksTurnCompleted()
    {
        var handler = new PersistMessageHandler(ChatSetting.Current);
        var flow = BuildFlow();
        flow.AssistantMessage.TurnStatus = TurnStatus.Running;
        flow.ContentBuilder.Append("正常回复");

        try { await RunCompletedAsync(handler, flow); }
        catch { /* DB 未就绪时忽略持久化异常 */ }

        Assert.Equal(TurnStatus.Completed, flow.AssistantMessage.TurnStatus);
        Assert.Null(flow.AssistantMessage.ErrorCode);
    }

    [Fact]
    [DisplayName("OnAfter—上下文报错时助手消息轮次状态为失败")]
    public async Task OnAfter_HasError_MarksTurnFailed()
    {
        var handler = new PersistMessageHandler(ChatSetting.Current);
        var flow = BuildFlow();
        flow.HasError = true;
        flow.CancelCode = "PROVIDER_ERROR";

        try { await RunCompletedAsync(handler, flow); }
        catch { /* DB 未就绪时忽略持久化异常 */ }

        Assert.Equal(TurnStatus.Failed, flow.AssistantMessage.TurnStatus);
        Assert.Equal("PROVIDER_ERROR", flow.AssistantMessage.ErrorCode);
    }

    [Fact]
    [DisplayName("OnAfter—调用方令牌取消时助手消息轮次状态为已取消")]
    public async Task OnAfter_CancelledToken_MarksTurnCancelled()
    {
        var handler = new PersistMessageHandler(ChatSetting.Current);
        var flow = BuildFlow();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        try { await RunCompletedAsync(handler, flow, cts.Token); }
        catch { /* DB 未就绪时忽略持久化异常 */ }

        Assert.Equal(TurnStatus.Cancelled, flow.AssistantMessage.TurnStatus);
        Assert.Equal("CANCELLED", flow.AssistantMessage.ErrorCode);
    }

    [Fact]
    [DisplayName("OnAfter—轮次校验告警写入用户消息 ContextMeta")]
    public async Task OnAfter_ValidationWarnings_WrittenToContextMeta()
    {
        var handler = new PersistMessageHandler(ChatSetting.Current);
        var flow = BuildFlow();
        flow.UserMessage = new DbChatMessage { Id = 2, Role = "user" };
        var outcome = new TurnOutcome { Warnings = { "引用不完整" } };
        outcome.Items["checked"] = true;
        flow[TurnOutcome.ContextKey] = outcome;

        try { await RunCompletedAsync(handler, flow); }
        catch { /* DB 未就绪时忽略持久化异常 */ }

        Assert.NotNull(flow.UserMessage.ContextMeta);
        Assert.Contains("引用不完整", flow.UserMessage.ContextMeta);
        Assert.Contains("checked", flow.UserMessage.ContextMeta);
    }

    [Fact]
    [DisplayName("OnAfter—本轮 TurnProfile 名称与摘要写入 ContextMeta")]
    public async Task OnAfter_TurnProfile_WrittenToContextMeta()
    {
        var handler = new PersistMessageHandler(ChatSetting.Current);
        var flow = BuildFlow();
        flow.UserMessage = new DbChatMessage { Id = 2, Role = "user" };
        flow.Profile = new TurnProfile { Name = "web-test", EnableTools = true };

        try { await RunCompletedAsync(handler, flow); }
        catch { /* DB 未就绪时忽略持久化异常 */ }

        Assert.NotNull(flow.UserMessage.ContextMeta);
        Assert.Contains("web-test", flow.UserMessage.ContextMeta);
        Assert.Contains("tools=True", flow.UserMessage.ContextMeta);
    }

    [Fact]
    [DisplayName("OnAfter—TurnProfile.Persist=false 时不写助手消息")]
    public async Task OnAfter_ProfilePersistFalse_SkipsPersistence()
    {
        var handler = new PersistMessageHandler(ChatSetting.Current);
        var flow = BuildFlow();
        flow.Profile = new TurnProfile { Name = "ephemeral", Persist = false };
        flow.UserMessage = new DbChatMessage { Id = 2, Role = "user" };
        flow.AssistantMessage!.Content = "before";
        flow.ContentBuilder.Append("after");

        await RunCompletedAsync(handler, flow);

        Assert.Equal("before", flow.AssistantMessage.Content);
        Assert.Null(flow.UserMessage.ContextMeta);
    }

    #endregion

    // ── 工厂方法 ──────────────────────────────────────────────────────────

    private static MessageFlowContext BuildFlow(Boolean withAssistantMessage = true)
    {
        var flow = new MessageFlowContext
        {
            Conversation = new Conversation { Id = 1 },
            ModelConfig = new ModelConfig { Code = "test-model" },
        };

        if (withAssistantMessage)
            flow.AssistantMessage = new DbChatMessage { Id = 1 };

        return flow;
    }

    private sealed class FakeContext : IChatContext
    {
        public FlowKind Kind { get; set; }
        public Int32 UserId { get; set; }
        public Int32 SkillId { get; set; }
        public ThinkingMode ThinkingMode { get; set; }
        public IConversation Conversation { get; set; } = null!;
        public IModelConfig ModelConfig { get; set; } = null!;
        public IChatMessage? UserMessage { get; set; }
        public IChatMessage AssistantMessage { get; set; } = null!;
        public IList<AiChatMessage> ContextMessages { get; set; } = new List<AiChatMessage>();
        public String? SystemPrompt { get; set; }
        public Action<String>? OnSystemReady { get; set; }
        public IList<String> SystemSegments { get; } = new List<String>();
        public IList<String> TailSegments { get; } = new List<String>();
        public ISet<String> SelectedTools { get; } = new HashSet<String>();
        public ISet<String> AvailableToolNames { get; } = new HashSet<String>();
        public ChatOptions Options { get; set; } = new();
        public String? FinishReason { get; set; }
        public System.Text.StringBuilder ContentBuilder { get; } = new();
        public System.Text.StringBuilder ThinkingBuilder { get; } = new();
        public List<ToolCallDto> ToolCalls { get; } = [];
        public UsageDetails? Usage { get; set; }
        public IDictionary<String, UsageDetails> SubFlowUsages { get; } = new Dictionary<String, UsageDetails>(StringComparer.OrdinalIgnoreCase);
        public Boolean HasError { get; set; }
        public String? CancelCode { get; set; }
        public String? CancelMessage { get; set; }
        public ChatFlowSource Source { get; set; } = ChatFlowSource.Web;
        public IDictionary<String, Object?> Items { get; } = new Dictionary<String, Object?>(StringComparer.OrdinalIgnoreCase);
        public IList<ISkill> ActivatedSkills => [];
        public Object? this[String key]
        {
            get => Items.TryGetValue(key, out var v) ? v : null;
            set => Items[key] = value;
        }
    }
}
