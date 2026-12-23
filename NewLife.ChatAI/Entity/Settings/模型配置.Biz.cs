using System.ComponentModel;
using System.Runtime.Serialization;
using System.Web.Script.Serialization;
using System.Xml.Serialization;
using NewLife;
using NewLife.AI.Clients;
using NewLife.AI.Interfaces;
using NewLife.Common;
using NewLife.Data;
using NewLife.Log;
using XCode;
using XCode.Cache;
using XCode.Membership;

namespace NewLife.ChatAI.Entity;

public partial class ModelConfig : Entity<ModelConfig>, IModelConfig
{
    #region 对象操作
    // 控制最大缓存数量，Find/FindAll查询方法在表行数小于该值时走实体缓存
    private static Int32 MaxCacheCount = 1000;

    static ModelConfig()
    {
        // 累加字段，生成 Update xx Set Count=Count+1234 Where xxx
        //var df = Meta.Factory.AdditionalFields;
        //df.Add(nameof(ContextLength));

        // 拦截器 UserFilter、TimeFilter、IPFilter
        Meta.Filters.Add(new UserFilter { AllowEmpty = false });
        Meta.Filters.Add<TimeFilter>();
        Meta.Filters.Add(new IPFilter { AllowEmpty = false });

        // 实体缓存
        // var ec = Meta.Cache;
        // ec.Expire = 60;
    }

    /// <summary>验证并修补数据，返回验证结果，或者通过抛出异常的方式提示验证失败。</summary>
    /// <param name="method">添删改方法</param>
    public override Boolean Valid(DataMethod method)
    {
        //if (method == DataMethod.Delete) return true;
        // 如果没有脏数据，则不需要进行任何处理
        if (!HasDirty) return true;

        // 建议先调用基类方法，基类方法会做一些统一处理
        if (!base.Valid(method)) return false;

        // 在新插入数据或者修改了指定字段时进行修正

        if (Code.IsNullOrEmpty() && !Name.IsNullOrEmpty()) Code = PinYin.Get(Name);
        if (Name.IsNullOrEmpty()) Name = Code;

        return true;
    }

    /// <summary>首次连接数据库时初始化数据，仅用于实体类重载，用户不应该调用该方法</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    protected override void InitData()
    {
        // 新逻辑：从 ProviderConfig 表读取已配置的提供商，为每个提供商创建默认模型配置
        var providers = ProviderConfig.FindAll();
        if (providers == null || providers.Count == 0)
        {
            if (XTrace.Debug) XTrace.WriteLine("No enabled provider configuration found, skipping ModelConfig initialization");
            return;
        }

        // 获取已有编码集合，用于跳过已存在的配置
        var list = FindAll();

        var count = 0;
        var sort = list.Count > 0 ? list.Max(e => e.Sort) + 1 : 1;

        foreach (var provider in providers)
        {
            if (provider.Provider.IsNullOrEmpty()) continue;

            // 为每个提供商创建一个默认模型配置
            var descriptor = AiClientRegistry.Default.GetDescriptor(provider.Provider)
                ?? AiClientRegistry.Default.GetDescriptor(provider.Code);
            if (descriptor == null || descriptor.Models == null || descriptor.Models.Length == 0) continue;

            foreach (var model in descriptor.Models)
            {
                // 上游模型优先匹配：管理员把内部编码映射到提供商模型名后，避免按上游名重复建档
                var entity = list.FirstOrDefault(e => e.ProviderId == provider.Id && !e.UpstreamModel.IsNullOrEmpty() && e.UpstreamModel.EqualIgnoreCase(model.Model))
                    ?? list.FirstOrDefault(e => e.ProviderId == provider.Id && e.Code.EqualIgnoreCase(model.Model));
                if (entity == null)
                {
                    entity = new ModelConfig
                    {
                        Code = model.Model,
                        //Name = model.DisplayName ?? model.Model,
                        ProviderId = provider.Id,
                        Enable = provider.Enable,
                        Sort = sort++,
                    };

                    XTrace.WriteLine("Creating default model configuration for provider {0}", provider.Name);
                }

                // 锁定模型保护：管理员保存过的模型不再被程序覆盖名称与特性
                if (!entity.Locked)
                {
                    entity.Name = model.DisplayName ?? model.Model;
                    if (model.Capabilities != null)
                    {
                        entity.SupportThinking = model.Capabilities.SupportThinking;
                        entity.SupportFunction = model.Capabilities.SupportFunction;
                        entity.SupportVision = model.Capabilities.SupportVision;
                        entity.SupportAudio = model.Capabilities.SupportAudio;
                        entity.SupportSpeech = model.Capabilities.SupportSpeech;
                        entity.SupportImage = model.Capabilities.SupportImage;
                        entity.SupportVideo = model.Capabilities.SupportVideo;
                        entity.SupportEmbedding = model.Capabilities.SupportEmbedding;
                        entity.SupportRerank = model.Capabilities.SupportRerank;
                        entity.ReasoningEfforts = model.Capabilities.ReasoningEfforts;
                        if (model.Capabilities.ContextLength > 0) entity.ContextLength = model.Capabilities.ContextLength;
                    }
                }

                count += entity.Save();
            }
        }

        if (count > 0)
            XTrace.WriteLine("Finished initializing ModelConfig data, {0} model configs modified!", count);
    }

    ///// <summary>已重载。基类先调用Valid(true)验证数据，然后在事务保护内调用OnInsert</summary>
    ///// <returns></returns>
    //public override Int32 Insert()
    //{
    //    return base.Insert();
    //}

    ///// <summary>已重载。在事务保护范围内处理业务，位于Valid之后</summary>
    ///// <returns></returns>
    //protected override Int32 OnDelete()
    //{
    //    return base.OnDelete();
    //}
    #endregion

    #region 扩展属性
    /// <summary>关联的提供商配置</summary>
    [XmlIgnore, IgnoreDataMember, ScriptIgnore]
    public ProviderConfig ProviderInfo => Extends.Get(nameof(ProviderInfo), k => ProviderConfig.FindById(ProviderId));

    /// <summary>角色组名</summary>
    [Map(__.RoleIds)]
    public virtual String? RoleNames => Extends.Get(nameof(RoleNames), k => RoleIds.SplitAsInt().Select(e => Role.FindByID(e)).Join(",", e => e.Name));

    /// <summary>部门组名</summary>
    [Map(__.DepartmentIds)]
    public virtual String? DepartmentNames => Extends.Get(nameof(DepartmentNames), k => DepartmentIds.SplitAsInt().Select(e => Department.FindByID(e)).Join(",", e => e.Name));
    #endregion

    #region 高级查询
    /// <summary>获取所有启用的模型配置，按排序降序、编号降序。模型自身已启用且关联提供商未禁用时才认为可用</summary>
    public static IList<ModelConfig> FindAllEnabled()
    {
        var list = Meta.Count < MaxCacheCount ? FindAllWithCache() : FindAll(_.Enable == true);
        return list.Where(e => e.Enable && e.ProviderInfo?.Enable == true).OrderByDescending(e => e.Sort).ThenByDescending(e => e.Id).ToList();
    }

    /// <summary>判断该模型是否为对话模型（可走文本 LLM 对话链路）。计算属性，不存库</summary>
    /// <remarks>
    /// 含语音识别/语音合成/嵌入/排序专用特征的模型不是对话模型（语音合成请在发信框音色选择中使用）；
    /// 其余模型中，具备思考/工具/视觉任一 LLM 能力，或不带图像/视频生成标记的纯文本模型，视为对话模型
    /// </remarks>
    public Boolean IsChatModel =>
        !SupportAudio && !SupportSpeech && !SupportEmbedding && !SupportRerank
        && (SupportThinking || SupportFunction || SupportVision || (!SupportImage && !SupportVideo));

    /// <summary>判断该模型是否可出现在主模型选择器（/chat 首页选择器）。计算属性，不存库</summary>
    /// <remarks>主模型 = 对话模型 + 媒体生成模型（文生图/文生视频/图生视频）；语音识别/语音合成/嵌入/排序模型不可作为主模型</remarks>
    public Boolean IsMainModel => IsChatModel || SupportImage || SupportVideo;

    // Select Count(Id) as Id,ProviderId From ModelConfig Where CreateTime>'2020-01-24 00:00:00' Group By ProviderId Order By Id Desc limit 20
    static readonly FieldCache<ModelConfig> _ProviderCache = new(nameof(ProviderId))
    {
        //Where = _.CreateTime > DateTime.Today.AddDays(-30) & Expression.Empty
    };

    /// <summary>获取提供商列表，字段缓存10分钟，分组统计数据最多的前20种，用于魔方前台下拉选择</summary>
    /// <returns></returns>
    public static IDictionary<String, String> GetProviderList() => _ProviderCache.FindAllName();
    #endregion

    #region 业务操作
    /// <summary>获取有效接口地址。从关联的提供商配置中获取</summary>
    /// <returns></returns>
    public String GetEffectiveEndpoint()
    {
        var provider = ProviderInfo;
        return provider?.Endpoint ?? "";
    }

    /// <summary>获取有效密钥。从关联的提供商配置中获取</summary>
    /// <returns></returns>
    public String GetEffectiveApiKey()
    {
        var provider = ProviderInfo;
        return provider?.ApiKey ?? "";
    }

    /// <summary>获取有效的提供商代码。从关联的提供商配置中获取</summary>
    /// <returns></returns>
    public String GetEffectiveProvider()
    {
        var provider = ProviderInfo;
        return provider?.Provider ?? "";
    }

    /// <summary>获取有效模型编码。优先返回上游模型，为空时回退到内部编码</summary>
    /// <returns></returns>
    public String GetEffectiveModelCode()
    {
        if (!UpstreamModel.IsNullOrEmpty()) return UpstreamModel;

        return Code ?? "";
    }

    /// <summary>检查用户是否有权限使用此模型</summary>
    /// <param name="roleIds">用户角色组</param>
    /// <param name="departmentId">用户部门编号</param>
    /// <returns>true表示有权限，false表示无权限</returns>
    public Boolean CheckPermission(Int32[] roleIds, Int32 departmentId)
    {
        // 未设置角色组和部门组，不限制
        if (RoleIds.IsNullOrEmpty() && DepartmentIds.IsNullOrEmpty()) return true;

        // 检查角色权限
        if (!RoleIds.IsNullOrEmpty() && roleIds != null && roleIds.Length > 0)
        {
            var roleArray = RoleIds.Split(',').Select(x => x.ToInt()).ToArray();
            if (roleArray.Intersect(roleIds).Any()) return true;
        }

        // 检查部门权限：用户部门或其任意祖先部门命中白名单即放行
        if (!DepartmentIds.IsNullOrEmpty())
        {
            var deptArray = DepartmentIds.SplitAsInt();
            if (DepartmentHelper.GetDepartmentChain(departmentId).Any(id => deptArray.Contains(id))) return true;
        }

        return false;
    }

    /// <summary>根据编码查找启用的模型配置。模型自身已启用且关联提供商未禁用时才认为可用</summary>
    /// <param name="code">模型编码</param>
    /// <returns>模型配置，未找到返回null</returns>
    public static ModelConfig FindByCode(String code)
    {
        if (code.IsNullOrEmpty()) return null;

        var candidates = NewLife.AI.Clients.ModelIdAliases.GetCandidateIds(code);
        return FindAllWithCache().FirstOrDefault(e => e.Enable && e.ProviderInfo?.Enable == true && candidates.Any(id => e.Code.EqualIgnoreCase(id)));
    }

    /// <summary>根据编码或名称查找启用的模型配置。优先按Code匹配，再按Name匹配</summary>
    /// <param name="name">模型编码或名称</param>
    /// <returns>模型配置，未找到返回null</returns>
    public static ModelConfig? FindByCodeOrName(String name)
    {
        if (name.IsNullOrEmpty()) return null;

        var list = FindAllWithCache().Where(e => e.Enable && e.ProviderInfo?.Enable == true).ToList();
        var candidates = NewLife.AI.Clients.ModelIdAliases.GetCandidateIds(name);
        foreach (var id in candidates)
        {
            var match = list.FirstOrDefault(e => e.Code.EqualIgnoreCase(id));
            if (match != null) return match;
        }

        return list.FirstOrDefault(e => e.Name.EqualIgnoreCase(name));
    }

    /// <summary>根据提供商与模型编码查找模型配置。优先按上游模型匹配，未命中再按内部编码匹配。
    /// 用于模型发现/同步回连既有记录：管理员为自定义模型配置上游模型后，同步按上游名命中同一记录，避免重复建档</summary>
    /// <param name="providerId">提供商</param>
    /// <param name="code">模型编码（上游模型名或内部编码）</param>
    /// <returns>实体对象，未找到返回null</returns>
    public static ModelConfig? FindByProviderIdAndUpstreamOrCode(Int32 providerId, String? code)
    {
        if (providerId < 0) return null;
        if (code.IsNullOrEmpty()) return null;

        // 实体缓存
        var list = Meta.Session.Count < MaxCacheCount
            ? Meta.Cache.FindAll(e => e.ProviderId == providerId)
            : FindAll(_.ProviderId == providerId);

        return list.FirstOrDefault(e => !e.UpstreamModel.IsNullOrEmpty() && e.UpstreamModel.EqualIgnoreCase(code))
            ?? list.FirstOrDefault(e => e.Code.EqualIgnoreCase(code));
    }

    /// <summary>获取用户可用的模型列表</summary>
    /// <param name="roleIds">用户角色组</param>
    /// <param name="departmentId">用户部门编号</param>
    /// <returns></returns>
    public static IList<ModelConfig> FindAllByPermission(Int32[] roleIds, Int32 departmentId)
    {
        //var list = FindAll(_.Enable == true, _.Sort.Desc() & _.Id.Desc(), null, 0, 0);
        var list = FindAllWithCache().Where(e => e.Enable && e.ProviderInfo?.Enable == true).OrderByDescending(e => e.Sort).ThenByDescending(e => e.Id).ToList();
        if (list.Count == 0) return list;

        // 过滤有权限的模型，同时检查提供商级别权限
        return list.Where(e => e.CheckPermission(roleIds, departmentId) && (e.ProviderInfo == null || e.ProviderInfo.CheckPermission(roleIds, departmentId))).ToList();
    }

    /// <summary>高级搜索。用于魔方前台列表页</summary>
    /// <param name="providerId">提供商编号</param>
    /// <param name="code">编码</param>
    /// <param name="supportThinking">支持思考</param>
    /// <param name="supportFunction">支持函数调用</param>
    /// <param name="supportVision">支持视觉</param>
    /// <param name="supportAudio">支持音频</param>
    /// <param name="supportImage">支持图像生成</param>
    /// <param name="supportVideo">支持视频生成</param>
    /// <param name="enable">启用</param>
    /// <param name="start">创建时间开始</param>
    /// <param name="end">创建时间结束</param>
    /// <param name="key">关键字</param>
    /// <param name="page">分页参数</param>
    /// <returns></returns>
    public static IList<ModelConfig> Search(Int32 providerId, String code, Boolean? supportThinking, Boolean? supportFunction, Boolean? supportVision, Boolean? supportAudio, Boolean? supportImage, Boolean? supportVideo, Boolean? enable, DateTime start, DateTime end, String key, PageParameter page)
    {
        var exp = new WhereExpression();

        if (providerId >= 0) exp &= _.ProviderId == providerId;
        if (!code.IsNullOrEmpty()) exp &= _.Code == code;
        if (supportThinking != null) exp &= _.SupportThinking == supportThinking.Value;
        if (supportFunction != null) exp &= _.SupportFunction == supportFunction.Value;
        if (supportVision != null) exp &= _.SupportVision == supportVision.Value;
        if (supportAudio != null) exp &= _.SupportAudio == supportAudio.Value;
        if (supportImage != null) exp &= _.SupportImage == supportImage.Value;
        if (supportVideo != null) exp &= _.SupportVideo == supportVideo.Value;
        if (enable != null) exp &= _.Enable == enable.Value;

        exp &= _.CreateTime.Between(start, end);

        if (!key.IsNullOrEmpty()) exp &= SearchWhereByKeys(key);

        return FindAll(exp, page);
    }
    #endregion
}
