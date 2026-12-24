using System.Text;
using System.Text.RegularExpressions;
using NewLife.AI.Tools;
using NewLife.ChatAI.Tools;
using NewLife.Log;

namespace NewLife.ChatAI.Services;

/// <summary>技能服务。提供技能查询、使用记录和系统提示词构建</summary>
/// <remarks>实例化技能服务</remarks>
/// <param name="chatSetting">AI对话系统配置</param>
/// <param name="log">日志</param>
/// <param name="customToolSource">外部工具来源，用于触发词匹配；为空时只匹配内置工具</param>
public class SkillService(IChatSetting chatSetting, ILog log, ICustomToolSource? customToolSource = null)
{
    /// <summary>@引用最大递归深度</summary>
    private const Int32 MaxReferenceDepth = 3;

    #region 查询
    /// <summary>获取SkillBar展示列表。最近使用的非系统技能 + 高排序非系统技能，去重后最多返回指定数量</summary>
    /// <param name="userId">用户编号</param>
    /// <param name="maxCount">最大返回数量</param>
    /// <returns></returns>
    public IList<Skill> GetSkillBarList(Int32 userId, Int32 projectId = 0, Int32 maxCount = 8)
    {
        var result = new List<Skill>();
        var addedIds = new HashSet<Int32>();

        var recentSkillIds = GetRecentSkillIds(userId);

        foreach (var skillId in recentSkillIds)
        {
            if (result.Count >= maxCount) break;
            var skill = GetSkillById(skillId);
            if (skill != null && skill.Enable && !skill.IsSystem && addedIds.Add(skill.Id))
                result.Add(skill);
        }

        if (result.Count < maxCount)
        {
            var normalSkills = GetVisibleSkills(userId, projectId).OrderByDescending(e => e.Sort).ThenByDescending(e => e.Id).ToList();
            foreach (var skill in normalSkills)
            {
                if (result.Count >= maxCount) break;
                if (addedIds.Add(skill.Id))
                    result.Add(skill);
            }
        }

        return result;
    }

    /// <summary>获取当前用户可见的启用技能列表。规则：全局(UserId=0) + 自己的(UserId=本人) + 项目专属(ProjectId=当前项目)</summary>
    /// <param name="userId">用户编号</param>
    /// <param name="projectId">项目编号，0=不限制项目</param>
    /// <param name="category">分类筛选（可选）</param>
    /// <returns></returns>
    public IList<Skill> GetVisibleSkills(Int32 userId, Int32 projectId = 0, String? category = null)
    {
        var all = GetAllSkills(category);
        return all.Where(e => e.UserId == 0 || e.UserId == userId || (projectId > 0 && e.ProjectId == projectId)).ToList();
    }

    /// <summary>获取全部启用的技能列表</summary>
    /// <param name="category">分类筛选（可选）</param>
    /// <returns></returns>
    public virtual IList<Skill> GetAllSkills(String? category = null)
    {
        if (!String.IsNullOrEmpty(category))
            return Skill.FindAllByCategory(category).Where(e => e.Enable).OrderByDescending(e => e.Sort).ThenByDescending(e => e.Id).ToList();

        return Skill.FindAllEnabled();
    }

    /// <summary>获取@提及下拉列表的技能。按用户最近使用优先、其余按Sort降序，支持关键词模糊过滤</summary>
    /// <param name="userId">用户编号</param>
    /// <param name="keyword">搜索关键词（可选），按Code/Name模糊匹配</param>
    /// <param name="maxCount">最大返回数量，默认20</param>
    /// <returns></returns>
    public IList<Skill> GetMentionSkills(Int32 userId, Int32 projectId = 0, String? keyword = null, Int32 maxCount = 20)
    {
        var allSkills = GetVisibleSkills(userId, projectId);

        if (!String.IsNullOrEmpty(keyword))
            allSkills = allSkills.Where(e => (e.Code?.Contains(keyword, StringComparison.OrdinalIgnoreCase) ?? false) || (e.Name?.Contains(keyword, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();

        var recentSkillIds = GetRecentSkillIds(userId);
        var recentOrder = new Dictionary<Int32, Int32>();
        for (var i = 0; i < recentSkillIds.Count; i++)
        {
            recentOrder[recentSkillIds[i]] = recentSkillIds.Count - i;
        }

        var result = allSkills
            .OrderByDescending(e => recentOrder.TryGetValue(e.Id, out var w) ? w : 0)
            .ThenByDescending(e => e.Sort)
            .ThenByDescending(e => e.Id)
            .Take(maxCount)
            .ToList();

        return result;
    }

    /// <summary>获取全部分类列表</summary>
    /// <returns></returns>
    public IDictionary<String, String> GetCategories() => Skill.GetCategoryList();
    #endregion

    #region 使用记录
    /// <summary>记录技能使用。读取用户参数配置，将当前技能插入最前并保留最近3个</summary>
    /// <param name="userId">用户编号</param>
    /// <param name="skillId">技能编号</param>
    public void RecordUsage(Int32 userId, Int32 skillId)
    {
        if (userId <= 0 || skillId <= 0) return;

        var p = XCode.Membership.Parameter.GetOrAdd(userId, "ChatAI", "RecentSkills");
        var ids = p.GetList<Int32>().ToList();

        ids.Remove(skillId);
        ids.Insert(0, skillId);

        if (ids.Count > 3) ids = ids.Take(3).ToList();

        p.SetList(ids);
        p.Save();
    }
    #endregion

    #region 系统提示词构建
    /// <summary>解析消息中所有 @技能名 引用（跳过 @工具名）。用于把显式引用的技能加入会话技能包</summary>
    /// <param name="content">用户消息内容</param>
    /// <returns>被引用的技能列表，按出现顺序去重</returns>
    public IList<Skill> ResolveReferencedSkills(String? content)
    {
        var result = new List<Skill>();
        if (content.IsNullOrEmpty()) return result;

        var ids = new HashSet<Int32>();
        var matches = Regex.Matches(content, @"@([\w\u4e00-\u9fff]+)");
        foreach (Match match in matches)
        {
            var name = match.Groups[1].Value;
            var tool = NativeTool.FindByNameOrDisplayName(name);
            if (tool is { Enable: true }) continue;

            var skill = FindSkillByName(name);
            if (skill != null && skill.Enable && !skill.IsSystem && !skill.Content.IsNullOrWhiteSpace() && ids.Add(skill.Id))
                result.Add(skill);
        }

        return result;
    }

    /// <summary>解析消息中第一个 @技能名 引用（跳过 @工具名）。用于会话尚未绑定主技能时把显式引用的技能提升为会话主技能</summary>
    /// <param name="content">用户消息内容</param>
    /// <returns>第一个被引用的技能；没有时返回 null</returns>
    public Skill? ResolveReferencedSkill(String? content) => ResolveReferencedSkills(content).FirstOrDefault();

    /// <summary>按名称、编码或 code/name 组合串查找技能</summary>
    /// <param name="nameOrCode">技能名称、编码，或历史消息里记录的 code/name</param>
    /// <returns>技能；未找到返回 null</returns>
    public Skill? ResolveSkill(String? nameOrCode)
    {
        if (nameOrCode.IsNullOrEmpty()) return null;

        var name = nameOrCode.Trim();
        var skill = FindSkillByName(name);
        if (skill != null) return skill;

        var idx = name.IndexOf('/');
        if (idx > 0)
        {
            skill = FindSkillByName(name[..idx]);
            if (skill != null) return skill;

            skill = FindSkillByName(name[(idx + 1)..]);
        }

        return skill;
    }

    /// <summary>构建会话级稳定技能提示词。主技能在前，会话辅助技能其次，命中的系统技能最后，用于头部 system</summary>
    /// <param name="conversationSkillId">会话当前激活的主技能编号</param>
    /// <param name="historyUserText">上下文中的用户消息合集，用于系统技能触发词判定；为空时带触发词的系统技能不注入</param>
    /// <param name="selectedTools">用于收集技能内容中 @ToolName 引用的工具名称集合；为 null 时就是不收集</param>
    /// <param name="skillCollector">用于收集本轮实际注入的技能名称（Code/Name 格式）；为 null 时不收集</param>
    /// <param name="injectedSkillIds">已注入的技能 ID 集合，供后续 @引用去重；为 null 时内部新建</param>
    /// <param name="sessionSkillIds">会话内已激活的辅助技能（@引用/触发命中），按顺序追加在主技能之后；为 null 时只注入主技能与系统技能</param>
    /// <returns>拼接后的技能提示词，无技能时返回 null</returns>
    public String? BuildStableSkillPrompt(Int32 conversationSkillId, String? historyUserText, ISet<String>? selectedTools = null, ICollection<String>? skillCollector = null, ISet<Int32>? injectedSkillIds = null, IEnumerable<Int32>? sessionSkillIds = null)
    {
        var parts = new List<String>();
        var injected = injectedSkillIds ?? new HashSet<Int32>();
        var stickySkillIds = sessionSkillIds == null ? null : new HashSet<Int32>(sessionSkillIds);

        // 主技能在前：它决定本会话的角色与主要流程
        if (conversationSkillId > 0)
        {
            var skill = GetSkillById(conversationSkillId);
            if (skill != null && skill.Enable && !skill.Content.IsNullOrWhiteSpace() && injected.Add(skill.Id))
            {
                var resolved = ResolveReferences(skill.Content, 0, [], selectedTools);
                parts.Add(FormatSkillContent(skill, resolved));
                skillCollector?.Add($"{skill.Code}/{skill.Name}");
            }
        }

        // 会话辅助技能：@引用或触发命中后长期保留，避免每轮在尾部来回变化
        if (sessionSkillIds != null)
        {
            foreach (var id in sessionSkillIds)
            {
                if (id <= 0 || id == conversationSkillId) continue;
                var skill = GetSkillById(id);
                if (skill == null || !skill.Enable || skill.IsSystem || skill.Content.IsNullOrWhiteSpace() || !injected.Add(skill.Id)) continue;

                var resolved = ResolveReferences(skill.Content, 0, [], selectedTools);
                parts.Add(FormatSkillContent(skill, resolved));
                skillCollector?.Add($"{skill.Code}/{skill.Name}");
            }
        }

        // 系统技能最后。无触发词视为常驻（如愿景理念）；有触发词的命中时注入，命中过则跟随会话技能包粘滞，避免触发消息滑出窗口后掉出头部
        foreach (var skill in GetSystemSkills())
        {
            if (skill.Content.IsNullOrWhiteSpace() || !injected.Add(skill.Id)) continue;
            if (!skill.Triggers.IsNullOrWhiteSpace()
                && (stickySkillIds == null || !stickySkillIds.Contains(skill.Id))
                && (historyUserText.IsNullOrEmpty() || !TriggerMatcher.IsMatched(historyUserText, skill.Triggers))) continue;

            var resolved = ResolveReferences(skill.Content, 0, [], selectedTools);
            parts.Add(resolved);
            skillCollector?.Add($"{skill.Code}/{skill.Name}");
        }

        return JoinWithBudget(parts);
    }

    /// <summary>构建轮次级技能提示词。只解析消息中的 @技能名 引用，用于尾部动态段</summary>
    /// <param name="messageContent">用户消息内容（用于解析 @引用）</param>
    /// <param name="selectedTools">用于收集消息中 @ToolName 引用的工具名称集合；为 null 时就是不收集</param>
    /// <param name="skillCollector">用于收集本轮实际注入的技能名称（Code/Name 格式）；为 null 时不收集</param>
    /// <param name="injectedSkillIds">已注入的技能 ID 集合，用于跨来源去重；为 null 时不做去重</param>
    /// <returns>拼接后的技能提示词，无引用时返回 null</returns>
    public String? BuildReferencedSkillPrompt(String? messageContent, ISet<String>? selectedTools = null, ICollection<String>? skillCollector = null, ISet<Int32>? injectedSkillIds = null)
    {
        if (messageContent.IsNullOrEmpty()) return null;

        var parts = ResolveMessageReferences(messageContent, selectedTools, skillCollector, injectedSkillIds);
        return parts == null ? null : JoinWithBudget(parts);
    }

    /// <summary>读取一个技能正文，展开其中引用的其他技能，并收集它引用的工具名称</summary>
    /// <param name="skillId">技能编号</param>
    /// <param name="selectedTools">收集技能正文中 @工具名 引用的工具名称</param>
    /// <returns>带技能名称的流程参考；技能不存在或正文为空时返回 null</returns>
    public String? BuildSkillReference(Int32 skillId, ISet<String>? selectedTools = null)
    {
        var skill = GetSkillById(skillId);
        if (skill == null || !skill.Enable || skill.Content.IsNullOrWhiteSpace()) return null;

        var resolved = ResolveReferences(skill.Content, 0, [], selectedTools);
        return $"## 流程参考：{skill.Name}\n{FormatSkillContent(skill, resolved)}";
    }

    /// <summary>构建技能系统提示词。按优先级拼接：系统技能 → 会话激活技能 → 消息@引用技能</summary>
    /// <remarks>兼容入口，供不区分头尾的调用方使用；新代码优先用 <see cref="BuildStableSkillPrompt"/> 与 <see cref="BuildReferencedSkillPrompt"/></remarks>
    /// <param name="conversationSkillId">会话当前激活的技能编号</param>
    /// <param name="messageContent">用户消息内容（用于解析@引用，同时作为系统技能触发词文本）</param>
    /// <param name="selectedTools">用于收集消息中 @ToolName 引用的工具名称集合；为 null 时就是不收集</param>
    /// <param name="skillCollector">用于收集本轮实际注入的技能名称（Code/Name 格式）；为 null 时不收集</param>
    /// <returns>拼接后的技能提示词，无技能时返回 null</returns>
    public String? BuildSkillPrompt(Int32 conversationSkillId, String? messageContent, ISet<String>? selectedTools = null, ICollection<String>? skillCollector = null)
    {
        var injected = new HashSet<Int32>();
        var stable = BuildStableSkillPrompt(conversationSkillId, messageContent, selectedTools, skillCollector, injected);
        var refs = BuildReferencedSkillPrompt(messageContent, selectedTools, skillCollector, injected);

        if (stable.IsNullOrEmpty()) return refs;
        if (refs.IsNullOrEmpty()) return stable;

        return stable + "\n\n" + refs;
    }

    /// <summary>拼接技能片段并应用总预算</summary>
    /// <param name="parts">技能片段列表</param>
    /// <returns>拼接结果；无片段时返回 null</returns>
    private String? JoinWithBudget(List<String> parts)
    {
        if (parts.Count == 0) return null;

        var result = String.Join("\n\n", parts);
        var budget = chatSetting.SkillBudgetChars;
        if (budget > 0 && result.Length > budget)
        {
            var cutPos = result.LastIndexOf("\n\n", budget, StringComparison.Ordinal);
            if (cutPos <= 0) cutPos = budget;
            result = result[..cutPos];
        }

        return result;
    }

    /// <summary>解析消息中的 @技能名/@工具名 引用。工具优先匹配加入 selectedTools，无工具匹配时再查找技能获取提示词内容</summary>
    /// <param name="content">消息内容</param>
    /// <param name="selectedTools">收集工具引用的集合；为 null 时不收集</param>
    /// <param name="skillCollector">收集技能名称（Code/Name 格式）的列表；为 null 时不收集</param>
    /// <param name="injectedIds">已注入的技能 ID 集合，用于跨来源去重；为 null 时不做去重</param>
    /// <returns></returns>
    private List<String>? ResolveMessageReferences(String content, ISet<String>? selectedTools = null, ICollection<String>? skillCollector = null, ISet<Int32>? injectedIds = null)
    {
        var matches = Regex.Matches(content, @"@([\w\u4e00-\u9fff]+)");
        if (matches.Count == 0) return null;

        var parts = new List<String>();
        var resolved = new HashSet<String>(StringComparer.OrdinalIgnoreCase);

        foreach (Match match in matches)
        {
            var skillName = match.Groups[1].Value;
            if (!resolved.Add(skillName)) continue;

            var tool = NativeTool.FindByNameOrDisplayName(skillName);
            if (tool is { Enable: true })
            {
                if (!tool.Name.IsNullOrWhiteSpace()) selectedTools?.Add(tool.Name);
                continue;
            }

            var skill = FindSkillByName(skillName);
            if (skill != null && skill.Enable && !String.IsNullOrWhiteSpace(skill.Content))
            {
                if (injectedIds != null && !injectedIds.Add(skill.Id)) continue;

                var content2 = ResolveReferences(skill.Content, 0, [], selectedTools);
                parts.Add(FormatSkillContent(skill, content2));
                skillCollector?.Add($"{skill.Code}/{skill.Name}");
            }
        }

        return parts.Count > 0 ? parts : null;
    }

    /// <summary>为非系统技能的内容添加元数据头，使 AI 能识别技能编号和名称，便于工具调用时引用</summary>
    /// <param name="skill">技能实体</param>
    /// <param name="resolvedContent">已展开@引用的技能内容</param>
    /// <returns>带元数据头的技能内容</returns>
    private static String FormatSkillContent(Skill skill, String resolvedContent)
    {
        if (skill.IsSystem) return resolvedContent;

        return $"[技能: {skill.Name} (id={skill.Id}, code={skill.Code})]\n{resolvedContent}";
    }

    /// <summary>递归解析技能内容中的 @引用（最多3层，检测循环引用）</summary>
    /// <param name="content">技能内容文本</param>
    /// <param name="depth">当前递归深度</param>
    /// <param name="visited">已访问的技能名集合（用于循环检测）</param>
    /// <param name="selectedTools">收集工具引用的集合；技能内容中 @工具名 匹配到启用的工具时自动加入</param>
    /// <returns>展开后的内容</returns>
    private String ResolveReferences(String content, Int32 depth, HashSet<String> visited, ISet<String>? selectedTools = null)
    {
        if (depth >= MaxReferenceDepth) return content;

        var matches = Regex.Matches(content, @"@([\w\u4e00-\u9fff]+)");
        if (matches.Count == 0) return content;

        var sb = new StringBuilder(content);
        for (var i = matches.Count - 1; i >= 0; i--)
        {
            var match = matches[i];
            var skillName = match.Groups[1].Value;

            if (visited.Contains(skillName))
            {
                log?.Warn("Skill @reference loop detected: {0}", skillName);
                continue;
            }

            var tool = NativeTool.FindByNameOrDisplayName(skillName);
            if (tool is { Enable: true })
            {
                if (!tool.Name.IsNullOrWhiteSpace()) selectedTools?.Add(tool.Name);
                continue;
            }

            var skill = FindSkillByName(skillName);
            if (skill != null && skill.Enable && !String.IsNullOrWhiteSpace(skill.Content))
            {
                var childVisited = new HashSet<String>(visited, StringComparer.OrdinalIgnoreCase) { skillName };
                var resolved = ResolveReferences(skill.Content, depth + 1, childVisited, selectedTools);
                sb.Remove(match.Index, match.Length);
                sb.Insert(match.Index, resolved);
            }
        }

        return sb.ToString();
    }

    #endregion

    #region 数据访问（可被测试覆盖）
    /// <summary>获取所有启用的系统技能，按 Sort 降序。用户同 Code 技能优先覆盖系统内置版本</summary>
    /// <returns></returns>
    protected virtual IList<Skill> GetSystemSkills()
    {
        var systemSkills = Skill.GetSystemSkills();

        var userSkills = Skill.FindAllEnabled().Where(e => !e.IsSystem).ToList();
        if (userSkills.Count == 0) return systemSkills;

        var userMap = new Dictionary<String, Skill>(StringComparer.OrdinalIgnoreCase);
        foreach (var us in userSkills)
        {
            if (!us.Code.IsNullOrWhiteSpace())
                userMap[us.Code] = us;
        }

        if (userMap.Count == 0) return systemSkills;

        var result = new List<Skill>(systemSkills.Count);
        foreach (var ss in systemSkills)
        {
            if (!ss.Code.IsNullOrWhiteSpace() && userMap.TryGetValue(ss.Code, out var userSkill))
                result.Add(userSkill);
            else
                result.Add(ss);
        }

        return result;
    }

    /// <summary>根据编号获取技能</summary>
    /// <param name="id">技能编号</param>
    /// <returns></returns>
    protected virtual Skill? GetSkillById(Int32 id) => Skill.FindById(id);

    /// <summary>获取用户最近使用的技能ID列表，按最近使用排序</summary>
    /// <param name="userId">用户编号</param>
    /// <returns></returns>
    protected virtual IList<Int32> GetRecentSkillIds(Int32 userId)
    {
        var p = XCode.Membership.Parameter.GetOrAdd(userId, "ChatAI", "RecentSkills");
        return p.GetList<Int32>();
    }

    /// <summary>根据用户消息内容匹配所有命中的技能。遍历启用技能，消息包含任一触发词时加入结果列表（按Sort降序）</summary>
    /// <param name="content">用户消息内容</param>
    /// <param name="primaryOnly">仅匹配主技能（IsPrimary=true）</param>
    /// <param name="projectId">项目编号。大于 0 时仅匹配全局技能（ProjectId=0）与该项目的专属技能，用于网关/渠道项目接入</param>
    /// <returns>匹配到的技能列表，无匹配返回空列表</returns>
    public IList<Skill> MatchSkillsByContent(String? content, Boolean primaryOnly = false, Int32 projectId = 0)
    {
        var result = new List<Skill>();
        if (content.IsNullOrWhiteSpace()) return result;

        var allSkills = GetAllEnabledSkillsForTriggerMatch();
        if (projectId > 0)
            allSkills = allSkills.Where(e => e.ProjectId == 0 || e.ProjectId == projectId).ToList();
        foreach (var skill in allSkills)
        {
            if (primaryOnly && !skill.IsPrimary) continue;
            if (skill.Triggers.IsNullOrWhiteSpace()) continue;

            if (TriggerMatcher.IsMatched(content, skill.Triggers)) result.Add(skill);
        }

        result.Sort((a, b) =>
        {
            var sortCompare = b.Sort.CompareTo(a.Sort);
            return sortCompare != 0 ? sortCompare : b.Id.CompareTo(a.Id);
        });

        return result;
    }

    /// <summary>根据用户消息内容匹配触发词技能。遍历所有启用且设置了触发词的技能，消息包含任一触发词时返回该技能（按Sort降序优先）</summary>
    /// <param name="content">用户消息内容</param>
    /// <returns>匹配到的技能，无匹配返回 null</returns>
    public Skill? MatchSkillByContent(String? content) => MatchSkillsByContent(content).FirstOrDefault();

    /// <summary>获取所有启用的主技能列表（IsPrimary=true），按Sort降序</summary>
    /// <param name="userId">用户编号。大于 0 或 projectId 大于 0 时按可见范围过滤</param>
    /// <param name="projectId">项目编号。0 表示不限制项目</param>
    /// <returns>主技能列表</returns>
    public IList<Skill> GetPrimarySkills(Int32 userId = 0, Int32 projectId = 0)
    {
        var skills = userId > 0 || projectId > 0 ? GetVisibleSkills(userId, projectId) : GetAllSkills();
        return skills
            .Where(e => e.IsPrimary)
            .OrderByDescending(e => e.Sort)
            .ThenByDescending(e => e.Id)
            .ToList();
    }

    /// <summary>根据消息内容匹配原生工具触发词。仅返回启用且 IsSystem=false 的工具名称集合</summary>
    /// <param name="content">用户消息内容</param>
    /// <returns>命中的工具名称集合</returns>
    public ISet<String> MatchNativeToolNamesByContent(String? content)
    {
        var result = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        if (content.IsNullOrWhiteSpace()) return result;

        var tools = GetNativeToolsForTriggerMatch();
        foreach (var tool in tools.OrderByDescending(e => e.Sort).ThenByDescending(e => e.Id))
        {
            if (tool.Name.IsNullOrWhiteSpace() || tool.IsSystem || tool.Triggers.IsNullOrWhiteSpace()) continue;

            if (TriggerMatcher.IsMatched(content, tool.Triggers)) result.Add(tool.Name);
        }

        // 自定义工具与内置工具共用触发词机制
        foreach (var tool in GetCustomToolsForTriggerMatch().OrderByDescending(e => e.Sort).ThenByDescending(e => e.Id))
        {
            if (tool.Name.IsNullOrWhiteSpace() || tool.Triggers.IsNullOrWhiteSpace()) continue;

            if (TriggerMatcher.IsMatched(content, tool.Triggers)) result.Add(tool.Name);
        }

        return result;
    }

    /// <summary>根据助手回复内容匹配助手触发词工具。仅返回启用且 IsSystem=false 且设置了 AssistantTriggers 的工具名称集合</summary>
    /// <param name="content">AI 上一轮回复内容</param>
    /// <returns>命中的工具名称集合</returns>
    public ISet<String> MatchNativeToolNamesByAssistantContent(String? content)
    {
        var result = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
        if (content.IsNullOrWhiteSpace()) return result;

        var tools = GetNativeToolsForTriggerMatch();
        foreach (var tool in tools.OrderByDescending(e => e.Sort).ThenByDescending(e => e.Id))
        {
            if (tool.Name.IsNullOrWhiteSpace() || tool.IsSystem || tool.AssistantTriggers.IsNullOrWhiteSpace()) continue;

            if (TriggerMatcher.IsMatched(content, tool.AssistantTriggers)) result.Add(tool.Name);
        }

        // 自定义工具与内置工具共用助手触发词机制
        foreach (var tool in GetCustomToolsForTriggerMatch().OrderByDescending(e => e.Sort).ThenByDescending(e => e.Id))
        {
            if (tool.Name.IsNullOrWhiteSpace() || tool.AssistantTriggers.IsNullOrWhiteSpace()) continue;

            if (TriggerMatcher.IsMatched(content, tool.AssistantTriggers)) result.Add(tool.Name);
        }

        return result;
    }

    /// <summary>获取所有启用的技能列表（用于触发词匹配）。可在子类中覆盖以支持测试</summary>
    protected virtual IList<Skill> GetAllEnabledSkillsForTriggerMatch() => Skill.FindAllEnabled();

    /// <summary>获取启用的原生工具列表（用于触发词匹配）。可在子类中覆盖以支持测试</summary>
    protected virtual IList<NativeTool> GetNativeToolsForTriggerMatch() => NativeTool.FindAllEnabled();

    /// <summary>获取启用的外部工具列表（用于触发词匹配）。可在子类中覆盖以支持测试</summary>
    /// <remarks>触发词匹配是增强能力，读取失败时退化为空列表，不影响对话主流程</remarks>
    protected virtual IList<ToolDescriptor> GetCustomToolsForTriggerMatch()
    {
        try
        {
            return customToolSource?.GetEnabledTools() ?? [];
        }
        catch (Exception ex)
        {
            log.Debug("Load custom tools for trigger match failed: {0}", ex.Message);
            return [];
        }
    }

    /// <summary>按名称或编码查找技能</summary>
    /// <param name="name">技能名称或编码</param>
    /// <returns></returns>
    protected virtual Skill? FindSkillByName(String name)
    {
        var skill = Skill.FindByCode(name);
        if (skill != null) return skill;

        return Skill.FindByName(name);
    }
    #endregion
}
