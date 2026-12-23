using NewLife.Collections;
using NewLife.AI.Turns;
using NewLife.Log;
using System.Text.RegularExpressions;

namespace NewLife.ChatAI.Handlers;

/// <summary>技能激活处理器。事前解析消息中的技能引用，注入技能 Prompt 到 system 消息；事后记录技能使用次数</summary>
/// <remarks>
/// <para>事前：从 <c>flow["NewSkillCode"]</c>（请求显式指定）或 <c>flow.SkillId</c>（会话已绑定）解析当前激活技能，
/// 将技能 Prompt 加入 <see cref="IChatContext.SystemSegments"/> 待写入 system 消息，并列出技能目录。
/// 触发词命中选择工具由 <c>ToolContextHandler</c>（StarChat）处理并填充 <see cref="IChatContext.SelectedTools"/>。</para>
/// <para>事后：当 <c>SkillId &gt; 0</c> 且未短路时调用 <see cref="SkillService.RecordUsage"/> 累加技能使用计数。</para>
/// </remarks>
/// <param name="skillService">技能服务（可为 null）</param>
public class SkillActivationHandler(SkillService? skillService) : ITurnContributor, ITurnCompletedHandler
{
    /// <summary>派生类访问 <see cref="SkillService"/> 实例</summary>
    protected SkillService? SkillServiceInstance => skillService;

    /// <summary>仅启用显式技能：跳过正文自动匹配、历史技能包和系统技能触发词，只注入技能栏/预设、@技能或用户默认技能。默认 false 保持原有入口行为。</summary>
    public Boolean ExplicitOnly { get; set; }

    /// <inheritdoc/>
    public ValueTask ContributeAsync(TurnDraft draft, CancellationToken cancellationToken = default)
    {
        if (draft.Context is not IChatContext context) return ValueTask.CompletedTask;

        // 网关密钥关闭技能注入时整体跳过：不匹配、不注入、不写会话技能绑定
        if (!MessageFlowForGateway.IsCapabilityEnabled(context, MessageFlowForGateway.EnableSkillItemKey)) return ValueTask.CompletedTask;

        if (skillService == null) return ValueTask.CompletedTask;
        if (ExplicitOnly) return ContributeExplicitAsync(draft, context, skillService);
        //using var span = tracer?.NewSpan("handler:SkillActivation");

        // 1. 处理请求中显式指定的技能切换（"none" 清除；其它编码切换；未指定则不变）
        if (context is MessageFlowContext flow && flow["RequestSkillCode"] is String skillCode && !skillCode.IsNullOrEmpty())
        {
            var conversation = flow.Conversation;
            if (skillCode.EqualIgnoreCase("none"))
            {
                if (conversation.Id > 0 && conversation.SkillId != 0)
                {
                    conversation.SkillId = 0;
                    conversation.SkillName = null;
                    conversation.Update();
                }
                flow.SkillId = 0;
            }
            else
            {
                var skill = Skill.FindByCode(skillCode);
                if (skill != null && skill.Enable)
                {
                    if (conversation.Id > 0 && conversation.SkillId != skill.Id)
                    {
                        conversation.SkillId = skill.Id;
                        conversation.SkillName = skill.Name;
                        conversation.Update();
                    }
                    flow.SkillId = skill.Id;
                    flow.ActivatedSkills.Add(skill);
                }
            }
        }

        // 优先从 UserMessage 取内容（不经 ApplyCacheControl 清零），Regenerate 场景 UserMessage 为 null 时回退到 ContextMessages
        var lastUserContent = context.UserMessage?.Content
            ?? context.ContextMessages?.LastOrDefault(m => m.Role == "user")?.Content as String;

        // 基于用户消息内容自动匹配技能（StarChat 与 ChatAI 均支持）
        ResolveSkillByContent(context, lastUserContent);

        // 用户显式 @ 技能：会话尚未绑定主技能时，把第一个 @ 技能提升为会话主技能（优先于默认技能）
        if (context.SkillId <= 0 && !lastUserContent.IsNullOrEmpty())
        {
            var referencedSkill = skillService.ResolveReferencedSkill(lastUserContent);
            if (referencedSkill != null)
            {
                context.SkillId = referencedSkill.Id;
                if (context is MessageFlowContext flowRef)
                {
                    var conversation = flowRef.Conversation;
                    if (conversation.Id > 0 && conversation.SkillId != referencedSkill.Id)
                    {
                        conversation.SkillId = referencedSkill.Id;
                        conversation.SkillName = referencedSkill.Name;
                        conversation.Update();
                    }
                    if (!flowRef.ActivatedSkills.Any(s => s.Id == referencedSkill.Id))
                        flowRef.ActivatedSkills.Add(referencedSkill);
                }
            }
        }

        // 续轮粘滞：会话已有绑定技能且上述路径未覆盖时，加入 ActivatedSkills
        if (context.SkillId > 0 && context is MessageFlowContext flow2)
        {
            var stickySkill = Skill.FindById(context.SkillId);
            if (stickySkill != null && stickySkill.Enable && !stickySkill.IsSystem)
            {
                // 避免重复添加（RequestSkillCode 或触发词可能已命中同一技能）
                if (!flow2.ActivatedSkills.Any(s => s.Id == stickySkill.Id))
                    flow2.ActivatedSkills.Add(stickySkill);
            }
        }

        // 默认技能兜底：上述全部路径（RequestSkillCode / 触发词 / 续轮粘滞）均未激活技能时，
        // 读取 UserSetting.DefaultSkill 作为用户首选技能
        if (context.SkillId <= 0 && context.UserId > 0 && context is MessageFlowContext flow3)
        {
            var userSetting = UserSetting.FindByUserId(context.UserId);
            var defaultSkillCode = userSetting?.DefaultSkill;
            if (!defaultSkillCode.IsNullOrEmpty())
            {
                var defaultSkill = Skill.FindByCode(defaultSkillCode);
                if (defaultSkill != null && defaultSkill.Enable)
                {
                    var conversation = flow3.Conversation;
                    if (conversation.Id > 0 && conversation.SkillId != defaultSkill.Id)
                    {
                        conversation.SkillId = defaultSkill.Id;
                        conversation.SkillName = defaultSkill.Name;
                        conversation.Update();
                    }
                    flow3.SkillId = defaultSkill.Id;
                    flow3.ActivatedSkills.Add(defaultSkill);
                }
            }
        }

        // 注入技能 Prompt（已选中工具由 ToolContextHandler 在上游填充）
        var skillNames = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        var injectedSkillIds = new HashSet<Int32>();
        var historyUserText = BuildHistoryUserText(context) ?? lastUserContent;

        // 会话技能包：历史轮次注入过的技能 + 本轮触发/引用，全部固定在头部，避免每轮在尾部变化。
        // 历史技能先入列，新技能只追加到末尾，保证同一批技能在头部的位置稳定。
        var sessionSkillIds = new List<Int32>();
        var sessionSkillSet = new HashSet<Int32>();
        void AddSessionSkill(Int32 id)
        {
            if (id > 0 && id != context.SkillId && sessionSkillSet.Add(id)) sessionSkillIds.Add(id);
        }

        if (context is MessageFlowContext flowHistory)
        {
            foreach (var message in flowHistory.HistoryMessages)
            {
                if (!message.Role.EqualIgnoreCase("user") || message.SkillNames.IsNullOrEmpty()) continue;
                foreach (var name in message.SkillNames.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    var skill = skillService.ResolveSkill(name);
                    if (skill != null && skill.Enable) AddSessionSkill(skill.Id);
                }
            }
        }
        foreach (var activated in context.ActivatedSkills)
        {
            if (!activated.IsSystem) AddSessionSkill(activated.Id);
        }
        foreach (var skill in skillService.ResolveReferencedSkills(lastUserContent))
        {
            AddSessionSkill(skill.Id);
        }

        // 主技能 + 会话辅助技能 + 命中的系统技能 → 头部（会话级稳定）。
        // 技能里的 @工具 单独收集，交给 ToolContextHandler 按“用户 @ > 技能 @ > 匹配”的顺序占位。
        var skillToolNames = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        var stablePrompt = skillService.BuildStableSkillPrompt(context.SkillId, historyUserText, skillToolNames, skillNames, injectedSkillIds, sessionSkillIds);
        if (!stablePrompt.IsNullOrWhiteSpace())
        {
            draft.SystemSegments.Add(stablePrompt.Trim());
#if STARCHAT
            NewLife.StarChat.Services.Evolution.PromptAssemblyLog.Record(context, "skill", "skill-pack", true, "injected", stablePrompt.Length, "head");
#endif
        }
        context["SkillToolNames"] = skillToolNames;

        // 用户消息追加技能名称与可用工具
        if (skillNames.Count > 0 && context.UserMessage is DbChatMessage userMessage)
        {
            // 技能名可能是编码或者中文名，而列表里面基本都是 "code/name" 格式。
            var skillName = context.Conversation.SkillName;
            if (!skillName.IsNullOrEmpty() && !skillNames.Any(e => e == skillName || e.StartsWith(skillName + "/") || e.EndsWith("/" + skillName)))
                skillNames.Add(skillName);

            userMessage.SkillNames = String.Join(",", skillNames);
            userMessage.Update();

            DefaultSpan.Current?.AppendTag(userMessage.SkillNames!);
        }

        // 技能目录：将所有技能以 code/name + 描述形式注入，供模型参考
        var catalog = BuildSkillCatalog(skillService);
        if (!catalog.IsNullOrWhiteSpace())
            draft.SystemSegments.Add(catalog);

        return ValueTask.CompletedTask;
    }

    /// <summary>注入用户显式选择的技能。只认技能栏/预设、会话已绑定技能、本轮 @技能和用户默认技能；不按正文触发词自动召回。</summary>
    /// <param name="draft">当前轮次草稿</param>
    /// <param name="context">对话上下文</param>
    /// <param name="skillService">技能服务</param>
    /// <returns></returns>
    private ValueTask ContributeExplicitAsync(TurnDraft draft, IChatContext context, SkillService skillService)
    {
        var flow = context as MessageFlowContext;
        var lastUserContent = context.UserMessage?.Content
            ?? context.ContextMessages?.LastOrDefault(m => m.Role.EqualIgnoreCase("user"))?.Content as String;
        var mentionSkills = skillService.ResolveReferencedSkills(lastUserContent);
        var selected = new List<Skill>();
        Skill? primary = null;
        var requestCleared = false;

        // 1. 技能栏/预设的显式编码（none 表示清除会话技能）
        if (flow != null && flow["RequestSkillCode"] is String requestCode && !requestCode.IsNullOrEmpty())
        {
            if (requestCode.EqualIgnoreCase("none"))
            {
                if (flow.Conversation != null && flow.Conversation.Id > 0 && flow.Conversation.SkillId != 0)
                {
                    flow.Conversation.SkillId = 0;
                    flow.Conversation.SkillName = null;
                    flow.Conversation.Update();
                }
                flow.SkillId = 0;
                requestCleared = true;
            }
            else
            {
                var requested = skillService.ResolveSkill(requestCode);
                if (requested != null && requested.Enable) primary = requested;
            }
        }

        // 2. 会话已绑定的技能（技能栏选择后持久化，刷新页面后仍生效）
        if (primary == null && context.SkillId > 0)
        {
            var bound = Skill.FindById(context.SkillId);
            if (bound != null && bound.Enable) primary = bound;
        }

        // 3. 本轮消息中的 @技能 显式引用
        if (primary == null && mentionSkills.Count > 0) primary = mentionSkills[0];

        // 4. 用户默认技能仅在没有任何显式选择/绑定时兜底，不改变用户取消技能的选择
        if (primary == null && !requestCleared && context.UserId > 0)
        {
            var defaultCode = UserSetting.FindByUserId(context.UserId)?.DefaultSkill;
            if (!defaultCode.IsNullOrEmpty()
                && !defaultCode.EqualIgnoreCase("general")
                && !defaultCode.EqualIgnoreCase("none"))
            {
                var defaultSkill = skillService.ResolveSkill(defaultCode);
                if (defaultSkill != null && defaultSkill.Enable) primary = defaultSkill;
            }
        }

        if (primary != null)
        {
            context.SkillId = primary.Id;
            if (flow?.Conversation != null && flow.Conversation.Id > 0 && flow.Conversation.SkillId != primary.Id)
            {
                flow.Conversation.SkillId = primary.Id;
                flow.Conversation.SkillName = primary.Name;
                flow.Conversation.Update();
            }
            selected.Add(primary);
        }

        foreach (var skill in mentionSkills)
        {
            if (primary == null || skill.Id != primary.Id) selected.Add(skill);
        }

        var unique = new List<Skill>();
        var seen = new HashSet<Int32>();
        foreach (var skill in selected)
        {
            if (skill.Id > 0 && seen.Add(skill.Id)) unique.Add(skill);
        }
        if (unique.Count == 0) return ValueTask.CompletedTask;

        foreach (var skill in unique)
        {
            if (!context.ActivatedSkills.Any(e => e.Id == skill.Id)) context.ActivatedSkills.Add(skill);
        }

        // 用现有公开的 @引用构建器格式化正文并收集技能里的 @工具（复用递归引用展开和预算裁剪）。
        // 这里不调用 BuildStableSkillPrompt：它会自动追加系统技能，不属于显式技能边界。
        var skillTools = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        var tokens = new List<String>();
        foreach (var skill in unique)
        {
            var token = BuildMentionToken(skill);
            if (!token.IsNullOrEmpty()) tokens.Add("@" + token);
        }
        var injected = new HashSet<Int32>();
        var prompt = tokens.Count > 0
            ? skillService.BuildReferencedSkillPrompt(String.Join(" ", tokens), skillTools, null, injected)
            : null;

        var parts = new List<String>();
        if (!prompt.IsNullOrWhiteSpace()) parts.Add(prompt.Trim());
        foreach (var skill in unique)
        {
            if (injected.Contains(skill.Id) || skill.Content.IsNullOrWhiteSpace()) continue;
            // 极少数技能编码/名称含空格等无法合成 @ 标识时，保证显式选中的技能仍注入正文。
            parts.Add($"[技能: {skill.Name} (id={skill.Id}, code={skill.Code})]\n{skill.Content}");
        }
        if (parts.Count > 0) draft.SystemSegments.Add(String.Join("\n\n", parts));
        if (skillTools.Count > 0) context["SkillToolNames"] = skillTools;

        if (context.UserMessage is DbChatMessage userMessage)
        {
            userMessage.SkillNames = String.Join(",", unique.Select(e => e.Code.IsNullOrEmpty() ? e.Name : $"{e.Code}/{e.Name}"));
            if (userMessage.Id > 0) userMessage.Update();
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>把技能转换为 @ 引用标识；优先编码，编码含非 \w 字符时退回名称。</summary>
    /// <param name="skill">技能</param>
    /// <returns>可匹配 @ 正则的标识；均不可用时返回空</returns>
    private static String? BuildMentionToken(Skill skill)
    {
        foreach (var value in new[] { skill.Code, skill.Name })
        {
            if (!value.IsNullOrEmpty() && Regex.IsMatch(value, @"^[\w\u4e00-\u9fff]+$")) return value;
        }
        return null;
    }

    /// <inheritdoc/>
    public ValueTask HandleAsync(TurnCompleted completed, CancellationToken cancellationToken = default)
    {
        // 失败/取消的轮次不累计技能使用次数。
        if (!completed.Succeeded) return ValueTask.CompletedTask;
        if (completed.Context is not IChatContext context) return ValueTask.CompletedTask;
        if (!MessageFlowForGateway.IsCapabilityEnabled(context, MessageFlowForGateway.EnableSkillItemKey)) return ValueTask.CompletedTask;
        if (skillService == null || context.SkillId <= 0 || context.UserId <= 0) return ValueTask.CompletedTask;
        if (context.HasError) return ValueTask.CompletedTask;

        skillService.RecordUsage(context.UserId, context.SkillId);

        return ValueTask.CompletedTask;
    }

    /// <summary>拼接上下文中的用户消息，用于系统技能触发词判定。只用最后一条会让刚命中的系统技能下一轮掉出头部</summary>
    /// <param name="context">对话上下文</param>
    /// <returns>用户消息合集；没有时返回 null</returns>
    private static String? BuildHistoryUserText(IChatContext context)
    {
        var messages = context.ContextMessages;
        if (messages == null) return null;

        var parts = new List<String>();
        foreach (var message in messages)
        {
            if (!message.Role.EqualIgnoreCase("user")) continue;
            if (message.Content is String text && !text.IsNullOrEmpty()) parts.Add(text);
        }

        return parts.Count == 0 ? null : String.Join("\n", parts);
    }

    /// <summary>基于用户消息内容自动匹配技能。所有命中技能加入 ActivatedSkills，取 Sort 最高者为当前 SkillId（不覆盖已有显式选择）。
    /// 仅匹配非系统技能（IsSystem=false）；系统技能由 <see cref="SkillService.BuildStableSkillPrompt"/> 按触发词或常驻规则注入，不参与主技能竞争</summary>
    /// <param name="context">对话上下文</param>
    /// <param name="lastUserContent">最后一条用户消息文本</param>
    protected virtual void ResolveSkillByContent(IChatContext context, String? lastUserContent)
    {
        if (skillService == null) return;

        // 网关/渠道项目接入按项目过滤技能；Web 场景 context["ProjectId"] 为空保持全量行为
        var matches = skillService.MatchSkillsByContent(lastUserContent, projectId: ResolveProjectId(context));
        if (matches.Count == 0) return;

        // 会话级技能只从非系统技能中选择；系统技能固定注入，不参与主技能竞争
        var candidates = matches.Where(e => !e.IsSystem).ToList();
        if (candidates.Count == 0) return;

        // 全部命中技能加入 ActivatedSkills，供 IntentGateHandler 做模式判断
        if (context is MessageFlowContext flow)
        {
            foreach (var skill in candidates)
            {
                if (!flow.ActivatedSkills.Any(s => s.Id == skill.Id))
                    flow.ActivatedSkills.Add(skill);
            }
        }

        // 若尚无显式激活的技能（RequestSkillCode 未设置），取 Sort 最高者作为当前技能并持久化
        if (context.SkillId > 0) return;

        var best = candidates[0];
        context.SkillId = best.Id;

        if (context is MessageFlowContext flow2)
        {
            var conversation = flow2.Conversation;
            if (conversation.Id > 0 && conversation.SkillId != best.Id)
            {
                conversation.SkillId = best.Id;
                conversation.SkillName = best.Name;
                conversation.Update();
            }
        }
    }

    /// <summary>解析当前请求的项目编号。优先使用会话实体 ProjectId（StarChat 独有），缺失时回退读取上下文扩展字段（网关/渠道注入）</summary>
    /// <param name="context">对话上下文</param>
    /// <returns>项目编号，0 表示个人/未指定</returns>
    private static Int32 ResolveProjectId(IChatContext context)
    {
#if STARCHAT
        if (context.Conversation is Conversation conversation && conversation.ProjectId > 0)
            return conversation.ProjectId;
#endif
        return context["ProjectId"].ToInt();
    }

    /// <summary>构建技能目录。列出所有启用技能的编码、名称和描述</summary>
    /// <param name="svc">技能服务</param>
    /// <returns>技能目录文本；无可列技能时返回空字符串</returns>
    protected virtual String BuildSkillCatalog(SkillService svc)
    {
        // 系统技能（IsSystem=true）由头部提示词按触发词或常驻规则注入全文，目录只列可激活技能，避免重复广告
        var allSkills = svc.GetAllSkills().Where(e => !e.IsSystem).ToList();
        if (allSkills.Count == 0) return String.Empty;

        var sb = Pool.StringBuilder.Get();
        sb.AppendLine("## 可用技能目录");
        sb.AppendLine("以下技能可通过 @技能编码 或在会话设置中激活：");
        foreach (var skill in allSkills)
        {
            var entry = skill.Code.IsNullOrEmpty() ? skill.Name : $"{skill.Code}/{skill.Name}";
            var desc = skill.Description;
            if (desc.IsNullOrEmpty()) desc = "No description";
            if (desc.Length > 60) desc = desc.Substring(0, 60) + "...";
            sb.AppendLine($"- {entry}：{desc}");
        }
        return sb.Return(true);
    }
}
