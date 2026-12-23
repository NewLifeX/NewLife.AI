using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Handlers;
using NewLife.AI.Tools;
using NewLife.AI.Turns;
using NewLife.ChatAI.Entity;
using NewLife.ChatAI.Handlers;
using NewLife.ChatAI.Services;
using NewLife.Log;
using Xunit;

namespace XUnitTest.Handlers;

/// <summary>SkillActivationHandler 单元测试：OnBefore/OnAfter 空值保护、system 消息注入逻辑</summary>
[DisplayName("SkillActivationHandler 测试")]
public class SkillActivationHandlerTests
{
    private static async Task RunContributeAsync(SkillActivationHandler handler, IChatContext context)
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

    #region OnBefore — skillService 为 null 时立即返回

    [Fact]
    [DisplayName("OnBefore—skillService 为 null 时立即返回")]
    public async Task OnBefore_NullSkillService_ReturnsImmediately()
    {
        var handler = new SkillActivationHandler(null);
        var ctx = BuildContext();

        await RunContributeAsync(handler, ctx);

        // 未注入任何消息
        Assert.Empty(ctx.ContextMessages);
    }

    [Fact]
    [DisplayName("OnBefore—非 MessageFlowContext 且 skillService=null 时正常返回")]
    public async Task OnBefore_NotFlowContext_SkillServiceNull_ReturnsImmediately()
    {
        var handler = new SkillActivationHandler(null);
        // SkillActivationHandler 先检查 skillService == null，再检查 MessageFlowContext
        await RunContributeAsync(handler, new FakeContext());
    }

    [Fact]
    [DisplayName("OnBefore—网关技能开关关闭时不执行技能匹配与注入")]
    public async Task OnBefore_GatewaySkillDisabled_SkipsActivation()
    {
        var handler = new SkillActivationHandler(new SkillService(new ChatSetting(), null!));
        var ctx = BuildContext();
        ctx[MessageFlowForGateway.EnableSkillItemKey] = false;

        await RunContributeAsync(handler, ctx);

        // 直接返回：不注入任何系统段，也不写会话技能绑定
        Assert.Empty(ctx.SystemSegments);
        Assert.Equal(0, ctx.SkillId);
    }

    #endregion

    #region OnAfter — 早返回保护

    [Fact]
    [DisplayName("OnAfter—skillService 为 null 时立即返回")]
    public async Task OnAfter_NullSkillService_ReturnsImmediately()
    {
        var handler = new SkillActivationHandler(null);
        var ctx = BuildContext();
        ctx.SkillId = 1;
        ctx.UserId = 100;

        await handler.HandleAsync(new TurnCompleted { Context = ctx });
    }

    [Fact]
    [DisplayName("OnAfter—SkillId == 0 时立即返回（无技能激活）")]
    public async Task OnAfter_SkillIdZero_ReturnsImmediately()
    {
        var handler = new SkillActivationHandler(null);
        var ctx = BuildContext();
        ctx.SkillId = 0;
        ctx.UserId = 100;

        await handler.HandleAsync(new TurnCompleted { Context = ctx });
    }

    [Fact]
    [DisplayName("OnAfter—UserId == 0 时立即返回（匿名用户）")]
    public async Task OnAfter_UserIdZero_ReturnsImmediately()
    {
        var handler = new SkillActivationHandler(null);
        var ctx = BuildContext();
        ctx.SkillId = 5;
        ctx.UserId = 0;

        await handler.HandleAsync(new TurnCompleted { Context = ctx });
    }

    [Fact]
    [DisplayName("OnAfter—HasError=true 时立即返回")]
    public async Task OnAfter_HasError_ReturnsImmediately()
    {
        var handler = new SkillActivationHandler(null);
        var ctx = BuildContext();
        ctx.SkillId = 5;
        ctx.UserId = 100;
        ctx.HasError = true;

        await handler.HandleAsync(new TurnCompleted { Context = ctx });
    }

    #endregion

    #region ResolveSkillByContent — 基类实现为空操作

    [Fact]
    [DisplayName("ResolveSkillByContent（基类）—不修改 SkillId")]
    public void ResolveSkillByContent_BaseClass_NoOp()
    {
        // 通过可访问的子类包装暴露 protected 方法
        var handler = new ExposedSkillActivationHandler(null);
        var ctx = BuildContext();
        ctx.SkillId = 0;

        handler.ExposedResolveSkillByContent(ctx, "任意消息内容");

        Assert.Equal(0, ctx.SkillId);
    }

    [Fact]
    [DisplayName("系统技能命中触发词时不作为主技能")]
    public void ResolveSkillByContent_SystemSkillMatched_NotPrimary()
    {
        var system = new Skill { Id = 1, Code = "sys", Name = "系统技能", Content = "系统", IsSystem = true, Enable = true, Triggers = "测试" };
        var normal = new Skill { Id = 2, Code = "normal", Name = "普通技能", Content = "普通", IsSystem = false, Enable = true, Triggers = "测试", Sort = 10 };
        var handler = new ExposedSkillActivationHandler(new TestableSkillService([system, normal]));
        var ctx = BuildContext();

        handler.ExposedResolveSkillByContent(ctx, "测试一下");

        Assert.Equal(2, ctx.SkillId);
    }

    #endregion

    #region ExplicitOnly — 只注入显式技能，不重新启用自动触发

    [Fact]
    [DisplayName("显式模式—技能栏显式编码只注入所选技能，不按正文触发词自动召回")]
    public async Task ExplicitOnly_RequestSkillCode_InjectsSelectedSkillOnly()
    {
        var selected = new Skill { Id = 10, Code = "explicit-code", Name = "显式技能", Content = "显式技能正文", IsSystem = false, Enable = true };
        var automatic = new Skill { Id = 11, Code = "auto-skill", Name = "自动技能", Content = "自动技能正文", IsSystem = false, Enable = true, Triggers = "触发文本" };
        var handler = new SkillActivationHandler(new TestableSkillService([selected, automatic])) { ExplicitOnly = true };
        var context = BuildContext();
        context.UserMessage = new DbChatMessage { Content = "请处理触发文本" };
        context["RequestSkillCode"] = "explicit-code";

        await RunContributeAsync(handler, context);

        var prompt = String.Join("\n", context.SystemSegments);
        Assert.Contains("显式技能正文", prompt);
        Assert.DoesNotContain("自动技能正文", prompt);
        Assert.Equal(selected.Id, context.SkillId);
        Assert.Contains(context.ActivatedSkills, e => e.Id == selected.Id);
    }

    [Fact]
    [DisplayName("显式模式—没有显式选择/默认技能时不按正文触发词自动激活")]
    public async Task ExplicitOnly_AutoTriggerWithoutExplicitSelection_IsNotInjected()
    {
        var automatic = new Skill { Id = 11, Code = "auto-skill", Name = "自动技能", Content = "自动技能正文", IsSystem = false, Enable = true, Triggers = "触发文本" };
        var handler = new SkillActivationHandler(new TestableSkillService([automatic])) { ExplicitOnly = true };
        var context = BuildContext();
        context.UserMessage = new DbChatMessage { Content = "请处理触发文本" };

        await RunContributeAsync(handler, context);

        Assert.Empty(context.SystemSegments);
        Assert.Equal(0, context.SkillId);
        Assert.Empty(context.ActivatedSkills);
    }

    [Fact]
    [DisplayName("显式模式—技能栏传 none 清除会话绑定后不立刻回落到默认技能")]
    public async Task ExplicitOnly_RequestSkillCodeNone_ClearsConversationSkill()
    {
        var skill = new Skill { Id = 10, Code = "explicit-code", Name = "显式技能", Content = "显式技能正文", IsSystem = false, Enable = true };
        var handler = new SkillActivationHandler(new TestableSkillService([skill])) { ExplicitOnly = true };
        var context = BuildContext();
        context.UserMessage = new DbChatMessage { Content = "普通问题" };
        context["RequestSkillCode"] = "none";
        context.SkillId = skill.Id;

        await RunContributeAsync(handler, context);

        Assert.Empty(context.SystemSegments);
        Assert.Equal(0, context.SkillId);
    }

    #endregion

    // ── 工厂方法 ──────────────────────────────────────────────────────────

    private static MessageFlowContext BuildContext() => new()
    {
        Conversation = new Conversation(),
        ModelConfig = new ModelConfig(),
    };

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

    /// <summary>暴露 protected ResolveSkillByContent 供测试调用</summary>
    private sealed class ExposedSkillActivationHandler(SkillService? skillService)
        : SkillActivationHandler(skillService)
    {
        public void ExposedResolveSkillByContent(IChatContext context, String? content)
            => ResolveSkillByContent(context, content);

        public String ExposedBuildSkillCatalog(SkillService svc)
            => BuildSkillCatalog(svc);
    }

    /// <summary>覆盖 GetAllSkills 的可测试 SkillService，使用内存数据</summary>
    private sealed class TestableSkillService(IList<Skill> skills)
        : SkillService(NewLife.ChatAI.ChatSetting.Current, Logger.Null)
    {
        public override IList<Skill> GetAllSkills(String? category = null) =>
            skills.Where(e => e.Enable).OrderByDescending(e => e.Sort).ThenByDescending(e => e.Id).ToList();

        protected override IList<Skill> GetAllEnabledSkillsForTriggerMatch() =>
            skills.Where(e => e.Enable).OrderByDescending(e => e.Sort).ThenByDescending(e => e.Id).ToList();

        protected override Skill? FindSkillByName(String name) =>
            skills.FirstOrDefault(e => e.Enable && (e.Code == name || e.Name == name));
    }

    #region BuildSkillCatalog — 系统技能不入目录

    [Fact]
    [DisplayName("BuildSkillCatalog—系统技能不列入目录，普通技能正常列出")]
    public void BuildSkillCatalog_SystemSkillsExcluded()
    {
        var handler = new ExposedSkillActivationHandler(null);
        var svc = new TestableSkillService(new List<Skill>
        {
            new() { Id = 1, Code = "star-vision", Name = "愿景理念", IsSystem = true, Enable = true, Sort = 100 },
            new() { Id = 2, Code = "translator", Name = "翻译助手", IsSystem = false, Enable = true, Sort = 80 },
            new() { Id = 3, Code = "ppt-slide", Name = "PPT单页", IsSystem = false, Enable = true, Sort = 10 },
        });

        var catalog = handler.ExposedBuildSkillCatalog(svc);

        Assert.Contains("translator/翻译助手", catalog);
        Assert.Contains("ppt-slide/PPT单页", catalog);
        Assert.DoesNotContain("star-vision", catalog);
        Assert.DoesNotContain("愿景理念", catalog);
    }

    #endregion
}
