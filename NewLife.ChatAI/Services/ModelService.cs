using System.Security.Cryptography;
using System.Text;
using NewLife.AI.Clients;
using NewLife.AI.Clients.Ollama;
using NewLife.AI.Clients.OpenAI;
using NewLife.AI.Embedding;
using NewLife.AI.Interfaces;
using NewLife.Collections;
using NewLife.Log;
using NewLife.Serialization;
using XCode.Membership;
using ILog = NewLife.Log.ILog;

namespace NewLife.ChatAI.Services;

/// <summary>模型服务。封装模型解析与客户端创建，解耦业务服务对 GatewayService 的依赖</summary>
/// <remarks>
/// 将模型路由（按 ID/Code 查找 ModelConfig）与客户端工厂（BuildOptions + AiClientRegistry.Factory）
/// 统一收口，业务服务只需注入 ModelService 即可获取可用模型和对应的 IChatClient 实例。
/// </remarks>
public class ModelService(IChatSetting chatSetting, UsageService? usageService, ITracer tracer, ILog log, IProviderStatusManager? providerStatus = null)
{
    private readonly AiClientRegistry _registry = AiClientRegistry.Default;

    #region 模型解析
    /// <summary>根据 AppKey 获取该密钥所属用户可使用的模型列表</summary>
    /// <param name="appKey">应用密钥实体</param>
    /// <returns>经权限过滤的启用模型列表</returns>
    public IList<ModelConfig> GetModelsForAppKey(AppKey appKey)
    {
        Int32[] roleIds = [];
        var departmentId = 0;

        if (appKey.UserId > 0)
        {
            var iuser = ManageProvider.Provider?.FindByID(appKey.UserId) as IUser;
            roleIds = iuser?.RoleIds?.SplitAsInt() ?? [];
            departmentId = iuser?.DepartmentId ?? 0;
        }

        var models = ModelConfig.FindAllByPermission(roleIds, departmentId);
        return models.Where(e => IsModelAllowed(appKey, e)).ToList();
    }

    /// <summary>检查 AppKey 是否允许访问指定模型。若未配置模型限制则放行</summary>
    /// <param name="appKey">应用密钥</param>
    /// <param name="model">模型配置</param>
    /// <returns>true 表示允许访问</returns>
    public Boolean IsModelAllowed(AppKey appKey, ModelConfig model)
    {
        if (appKey == null || model == null) return false;

        var set = appKey.GetAllowedModels();
        if (set.Count == 0) return true;

        if (!model.Code.IsNullOrEmpty() && set.Contains(model.Code)) return true;
        if (!model.Name.IsNullOrEmpty() && set.Contains(model.Name)) return true;

        return false;
    }

    /// <summary>获取所有公开可用的模型列表。不做 AppKey 权限过滤，仅保留启用且提供商可用的模型</summary>
    /// <returns>所有公开模型列表，按排序降序、编号降序排列</returns>
    public IList<ModelConfig> GetAllPublicModels() => ModelConfig.FindAllEnabled();

    /// <summary>对模型列表做关键字和能力二次过滤</summary>
    /// <param name="models">待过滤的模型列表</param>
    /// <param name="keyword">关键字，匹配模型的 Code 或 Name（忽略大小写子串匹配）</param>
    /// <param name="capabilities">逗号分隔的能力枚举，如 vision,function。要求模型同时具备所列全部能力</param>
    /// <param name="supportThinking">支持思考</param>
    /// <param name="supportFunction">支持函数调用</param>
    /// <param name="supportVision">支持视觉</param>
    /// <param name="supportAudio">支持音频</param>
    /// <param name="supportSpeech">支持语音合成</param>
    /// <param name="supportImage">支持图像生成</param>
    /// <param name="supportVideo">支持视频生成</param>
    /// <param name="supportEmbedding">支持嵌入向量</param>
    /// <param name="supportRerank">支持重排序</param>
    /// <returns>过滤后的模型列表</returns>
    public IList<ModelConfig> FilterModels(IList<ModelConfig> models, String? keyword, String? capabilities,
        Boolean? supportThinking, Boolean? supportFunction, Boolean? supportVision, Boolean? supportAudio,
        Boolean? supportSpeech, Boolean? supportImage, Boolean? supportVideo, Boolean? supportEmbedding, Boolean? supportRerank)
    {
        if (models.Count == 0) return models;

        // 解析能力枚举
        HashSet<String> capSet = [];
        if (!capabilities.IsNullOrEmpty())
        {
            foreach (var item in capabilities!.Split([',', '，', ';', ' '], StringSplitOptions.RemoveEmptyEntries))
            {
                var v = item.Trim();
                if (v.Length > 0) capSet.Add(v.ToLower());
            }
        }

        var query = models.AsEnumerable();

        // 关键字过滤
        if (!keyword.IsNullOrEmpty())
        {
            var kw = keyword!;
            query = query.Where(e =>
                (!e.Code.IsNullOrEmpty() && e.Code.Contains(kw, StringComparison.OrdinalIgnoreCase)) ||
                (!e.Name.IsNullOrEmpty() && e.Name.Contains(kw, StringComparison.OrdinalIgnoreCase)));
        }

        // 能力枚举过滤（AND 逻辑：模型必须同时具备所有指定能力）
        foreach (var cap in capSet)
        {
            query = cap switch
            {
                "chat" => query.Where(e => e.IsChatModel),
                "thinking" => query.Where(e => e.SupportThinking),
                "function" => query.Where(e => e.SupportFunction),
                "vision" => query.Where(e => e.SupportVision),
                "audio" => query.Where(e => e.SupportAudio),
                "speech" => query.Where(e => e.SupportSpeech),
                "image" => query.Where(e => e.SupportImage),
                "video" => query.Where(e => e.SupportVideo),
                "embedding" => query.Where(e => e.SupportEmbedding),
                "rerank" => query.Where(e => e.SupportRerank),
                _ => query,
            };
        }

        // OpenAI 风格独立能力过滤（与能力枚举叠加，AND 逻辑）
        if (supportThinking.HasValue) query = query.Where(e => e.SupportThinking == supportThinking.Value);
        if (supportFunction.HasValue) query = query.Where(e => e.SupportFunction == supportFunction.Value);
        if (supportVision.HasValue) query = query.Where(e => e.SupportVision == supportVision.Value);
        if (supportAudio.HasValue) query = query.Where(e => e.SupportAudio == supportAudio.Value);
        if (supportSpeech.HasValue) query = query.Where(e => e.SupportSpeech == supportSpeech.Value);
        if (supportImage.HasValue) query = query.Where(e => e.SupportImage == supportImage.Value);
        if (supportVideo.HasValue) query = query.Where(e => e.SupportVideo == supportVideo.Value);
        if (supportEmbedding.HasValue) query = query.Where(e => e.SupportEmbedding == supportEmbedding.Value);
        if (supportRerank.HasValue) query = query.Where(e => e.SupportRerank == supportRerank.Value);

        return query.ToList();
    }

    /// <summary>根据模型编号查找模型配置</summary>
    /// <param name="modelId">模型编号</param>
    /// <returns>模型配置，未找到或未启用返回 null</returns>
    public ModelConfig? ResolveModel(Int32 modelId)
    {
        if (modelId <= 0) return null;

        var config = ModelConfig.FindById(modelId);
        if (config == null || !config.Enable) return null;

        return config;
    }

    /// <summary>根据模型编号查找模型配置，当编号为 0 或找不到时自动降级为系统默认模型</summary>
    /// <param name="modelId">模型编号，0 表示自动选择默认模型</param>
    /// <returns>模型配置，系统无可用模型时返回 null</returns>
    public ModelConfig? ResolveModelOrDefault(Int32 modelId)
    {
        if (modelId > 0)
        {
            var config = ModelConfig.FindById(modelId);
            if (config != null && config.Enable) return config;
        }

        var models = ModelConfig.FindAllEnabled().OrderByDescending(e => e.Sort).ThenByDescending(e => e.Id).ToList();
        return SelectDefaultModel(models, chatSetting.DefaultModel);
    }

    /// <summary>根据模型编码查找模型配置</summary>
    /// <param name="modelCode">模型编码</param>
    /// <returns>模型配置，未找到返回 null</returns>
    public ModelConfig? ResolveModelByCode(String? modelCode)
    {
        if (String.IsNullOrWhiteSpace(modelCode)) return null;

        return ModelConfig.FindByCode(modelCode);
    }

    /// <summary>解析轻量模型配置。优先按 ChatSetting.LightweightModel 编码查找；未配置时选择优先级最高的 flash/lite/mini/small 轻量文本模型；仍未找到时依次回退到 fallbackModelId 或主模型</summary>
    /// <remarks>服务商已停用时其模型不参与选择，与 <see cref="ResolveModelsByCode"/> 保持一致</remarks>
    /// <param name="fallbackModelId">兜底模型编号（通常为当前对话模型），0 表示使用主模型</param>
    /// <returns>模型配置，未找到返回 null</returns>
    public ModelConfig? ResolveLightweightModel(Int32 fallbackModelId = 0)
    {
        if (!chatSetting.LightweightModel.IsNullOrEmpty())
        {
            var config = ModelConfig.FindByCode(chatSetting.LightweightModel);
            if (config != null && config.Enable && config.ProviderInfo?.Enable == true) return config;
        }

        var models = ModelConfig.FindAllEnabled()
            .Where(e => e.ProviderInfo?.Enable == true)
            .OrderByDescending(e => e.Sort).ThenByDescending(e => e.Id).ToList();
        var lightweight = models.FirstOrDefault(e => e.IsChatModel && IsLightweightCode(e.Code, e.Name));
        if (lightweight != null) return lightweight;

        if (fallbackModelId > 0)
        {
            var fallback = models.FirstOrDefault(e => e.Id == fallbackModelId);
            if (fallback != null) return fallback;
        }

        return SelectDefaultModel(models, chatSetting.DefaultModel);
    }

    /// <summary>解析嵌入模型配置。优先按 ChatSetting.EmbedModel 编码查找；未配置时选择优先级最高的嵌入模型（SupportEmbedding=true）；仍未找到则返回 null（调用方退化到本地哈希嵌入）</summary>
    /// <returns>嵌入模型配置，未找到返回 null</returns>
    public ModelConfig? GetEmbeddingModel()
    {
        if (!chatSetting.EmbedModel.IsNullOrEmpty())
        {
            var config = ModelConfig.FindByCode(chatSetting.EmbedModel);
            if (config != null && config.Enable) return config;
        }

        var models = ModelConfig.FindAllEnabled().OrderByDescending(e => e.Sort).ThenByDescending(e => e.Id).ToList();
        return models.FirstOrDefault(e => e.SupportEmbedding);
    }

    /// <summary>解析重排序模型配置。优先按 ChatSetting.RerankModel 编码查找；未配置则返回 null（调用方跳过 CrossEncoder 重排步骤）</summary>
    /// <returns>重排序模型配置，未配置或模型不存在返回 null</returns>
    public ModelConfig? GetRerankModel()
    {
        if (chatSetting.RerankModel.IsNullOrEmpty()) return null;

        var config = ModelConfig.FindByCode(chatSetting.RerankModel);
        if (config != null && config.Enable) return config;

        return null;
    }

    /// <summary>从已启用模型列表中按优先级选出默认文本模型</summary>
    /// <param name="models">已启用的模型列表</param>
    /// <param name="defaultModelId">系统配置的默认模型编号，0 表示不指定</param>
    /// <returns>选出的模型配置，列表为空时返回 null</returns>
    internal static ModelConfig? SelectDefaultModel(IList<ModelConfig> models, Int32 defaultModelId)
    {
        if (models == null || models.Count == 0) return null;

        if (defaultModelId > 0)
        {
            var preferred = models.FirstOrDefault(e => e.Id == defaultModelId);
            if (preferred != null) return preferred;
        }

        // 只允许对话模型作为默认模型：嵌入/重排/语音/图像/视频模型无法走文本对话链路
        return models.FirstOrDefault(e => e.IsChatModel) ?? models.FirstOrDefault();
    }

    /// <summary>判断模型编码或名称是否含有轻量模型标识（flash/lite/mini/small）</summary>
    private static Boolean IsLightweightCode(String? code, String? name)
    {
        var text = ((code ?? "") + " " + (name ?? "")).ToLower();
        return text.Contains("flash") || text.Contains("lite") || text.Contains("mini") || text.Contains("small");
    }
    #endregion

    #region 客户端创建
    private readonly IProviderStatusManager? _providerStatus = providerStatus;

    /// <summary>根据模型配置创建 AI 客户端实例</summary>
    /// <param name="config">模型配置</param>
    /// <returns>已绑定连接参数的客户端实例，服务商未注册时返回 null</returns>
    public IChatClient? CreateClient(ModelConfig config)
    {
        if (config == null) return null;

        var providerConfig = config.ProviderInfo;
        if (providerConfig == null || providerConfig.Provider.IsNullOrWhiteSpace()) return null;

        var descriptor = _registry.GetDescriptor(providerConfig.Provider);
        if (descriptor == null) return null;

        var client = descriptor.Factory(BuildOptions(config));
        if (client is ITracerFeature tf) tf.Tracer = tracer;
        if (client is ILogFeature lf) lf.Log = log;

        return client;
    }

    /// <summary>按模型编码查找所有启用的模型配置（同编码不同提供商），按 Sort 降序排列。
    /// 首个为最高优先级。可用于主备切换：遍历列表依次检查提供商可用性。</summary>
    /// <param name="modelCode">模型编码</param>
    /// <returns>已排序的模型配置列表，未找到返回空列表</returns>
    public IList<ModelConfig> ResolveModelsByCode(String? modelCode)
    {
        if (String.IsNullOrWhiteSpace(modelCode)) return [];

        // 官方 API ID 是当前编码；历史别名同时匹配，已有调用和保存的设置无需迁移字符串字段
        var candidates = ModelIdAliases.GetCandidateIds(modelCode);
        return ModelConfig.FindAllWithCache()
            .Where(e => e.Enable && e.ProviderInfo?.Enable == true && candidates.Any(code => e.Code.EqualIgnoreCase(code)))
            .OrderByDescending(e => e.Sort)
            .ThenByDescending(e => e.Id)
            .ToList();
    }

    /// <summary>内置模型别名表。客户端写死自家模型名时按前缀归一到已配置的主模型；顺序敏感，长前缀在前。
    /// 精确同名模型始终优先，别名只在精确匹配失败后生效</summary>
    private static readonly KeyValuePair<String, String>[] _modelAliases =
    [
        new("claude-opus", "deepseek-v4-pro"),
        new("claude-sonnet", "deepseek-flash"),
        new("claude-haiku", "deepseek-flash"),
    ];

    /// <summary>解析模型别名。派生类可覆盖以接入配置化的别名表</summary>
    /// <param name="modelCode">请求的模型名</param>
    /// <returns>目标模型名；无别名返回 null</returns>
    protected virtual String? ResolveModelAlias(String? modelCode)
    {
        if (String.IsNullOrWhiteSpace(modelCode)) return null;

        foreach (var item in _modelAliases)
        {
            if (modelCode.StartsWith(item.Key, StringComparison.OrdinalIgnoreCase)) return item.Value;
        }

        return null;
    }

    /// <summary>按模型编码查找第一个可用的模型配置（主备切换）。
    /// 遍历同编码的全部 ModelConfig（按 Sort 降序），检查提供商可用性（通过 IsProviderAvailable 回调），
    /// 返回第一个可用项。全部不可用时返回 null。</summary>
    /// <param name="modelCode">模型编码</param>
    /// <returns>可用的模型配置，未找到返回 null</returns>
    public ModelConfig? ResolveAvailableModelByCode(String? modelCode)
    {
        var models = ResolveModelsByCode(modelCode);
        if (models.Count == 0)
        {
            // 别名兜底：Claude Code / Copilot 等客户端写死自家模型名，精确匹配失败时归一到已配置的目标模型
            var alias = ResolveModelAlias(modelCode);
            if (!alias.IsNullOrEmpty() && !alias.EqualIgnoreCase(modelCode))
            {
                log?.Info("Model '{0}' is aliased to '{1}'", modelCode, alias);
                models = ResolveModelsByCode(alias);
            }
        }
        if (models.Count == 0) return null;

        foreach (var model in models)
        {
            var pc = model.ProviderInfo;
            if (pc == null) continue;

            // 检查提供商可用性（如 ProviderStatusManager）
            if (_providerStatus != null && !_providerStatus.IsAvailable(pc.Id))
                continue;

            return model;
        }

        return null;
    }

    /// <summary>检查模型的服务商是否已注册可用</summary>
    /// <param name="config">模型配置</param>
    /// <returns>true 表示可创建客户端</returns>
    public Boolean IsAvailable(ModelConfig? config)
    {
        if (config == null) return false;

        var providerConfig = config.ProviderInfo;
        if (providerConfig == null || providerConfig.Provider.IsNullOrWhiteSpace()) return false;

        return _registry.GetDescriptor(providerConfig.Provider) != null;
    }

    /// <summary>根据模型配置创建嵌入向量客户端。通过注册表创建 IChatClient 后转型为 IEmbeddingClient，支持所有已注册服务商</summary>
    /// <param name="config">模型配置（embedding 专用模型）</param>
    /// <returns>已绑定连接参数的嵌入客户端，配置为空或客户端不支持嵌入时返回 null</returns>
    public IEmbeddingClient? CreateEmbeddingClient(ModelConfig config)
    {
        if (config == null) return null;

        var client = CreateClient(config);
        return client as IEmbeddingClient;
    }

    /// <summary>构建服务商连接选项。从关联的 ProviderConfig 获取 Endpoint/ApiKey，从 ModelConfig 获取默认模型和协议</summary>
    /// <param name="model">模型配置</param>
    /// <returns>连接选项</returns>
    protected virtual AiClientOptions BuildOptions(ModelConfig model)
    {
        var providerConfig = model.ProviderInfo;
        return new AiClientOptions
        {
            Code = providerConfig.Provider,
            Endpoint = model.GetEffectiveEndpoint(),
            ApiKey = model.GetEffectiveApiKey(),
            Model = model.GetEffectiveModelCode(),
            Protocol = providerConfig?.ApiProtocol,
            Organization = providerConfig?.Organization,
        };
    }
    #endregion

    #region 包装调用
    /// <summary>调用 LLM 并记录用量。封装创建客户端→调用→记录用量→释放全流程</summary>
    /// <param name="model">模型配置</param>
    /// <param name="conversation">会话上下文，null 时不记录用量</param>
    /// <param name="userMessage">用户消息文本</param>
    /// <param name="systemMessage">系统消息文本，null 时不发送系统消息</param>
    /// <param name="options">LLM 调用选项</param>
    /// <param name="source">用量来源标记（Title/Compact/Knowledge 等）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>模型输出文本，客户端不可用或调用失败时返回 null</returns>
    public async Task<String?> CallAsync(ModelConfig model, IConversation? conversation, String userMessage, String? systemMessage, ChatOptions? options, String source, CancellationToken cancellationToken = default)
    {
        var rawClient = CreateClient(model);
        if (rawClient == null) return null;

        // 子流程同样统计字节与估算值，保证 Title/Compact/Memory 等调用也能参与用量校准
        using var client = ChatClientPipeline.Create(rawClient, new ChatClientPipelineOptions { EnableTools = false });

        IList<AiChatMessage> messages = systemMessage.IsNullOrEmpty()
            ? [new AiChatMessage { Role = "user", Content = userMessage }]
            : [new AiChatMessage { Role = "system", Content = systemMessage }, new AiChatMessage { Role = "user", Content = userMessage }];

        options ??= new();
        options.EnableThinking ??= false;
#if STARCHAT
        // 子流程显式输出上限也要服从模型上限，避免上游因 max_tokens 超限直接拒绝
        if (options.MaxTokens is > 0 && model.MaxOutputTokens > 0 && options.MaxTokens > model.MaxOutputTokens)
            options.MaxTokens = model.MaxOutputTokens;
#endif
        var response = await client.GetResponseAsync(messages, options, cancellationToken).ConfigureAwait(false);

        if (conversation != null && usageService != null && response.Usage != null)
            usageService.Record(conversation, null, null, model, response.Usage, source);

        return response.Text;
    }

    /// <summary>构建嵌入请求并应用模型定制设置</summary>
    /// <param name="model">嵌入模型配置</param>
    /// <param name="input">嵌入文本</param>
    /// <returns>嵌入请求</returns>
    private static EmbeddingRequest BuildEmbeddingRequest(ModelConfig model, IList<String> input)
    {
        var req = new EmbeddingRequest { Input = input, Model = model.GetEffectiveModelCode() };

        // 应用模型定制设置
        if (!model.Settings.IsNullOrEmpty())
        {
            try
            {
                var settings = model.Settings.ToJsonEntity<EmbeddingModelSetting>();
                if (settings != null)
                {
                    if (settings.EncodingFormat != null) req.EncodingFormat = settings.EncodingFormat;
                    if (settings.Dimensions != null) req.Dimensions = settings.Dimensions;

                    // Items 中的额外参数通过 IExtend 传递
                    if (settings.Items is { Count: > 0 })
                    {
                        foreach (var kv in settings.Items)
                        {
                            if (kv.Value != null)
                                req[kv.Key] = kv.Value;
                        }
                    }
                }
            }
            catch
            {
                // 解析失败时忽略，使用默认请求
            }
        }

        return req;
    }

    /// <summary>嵌入单条文本并记录用量。API 客户端不可用时返回 null，调用方自行回退本地哈希嵌入</summary>
    /// <param name="model">嵌入模型配置</param>
    /// <param name="conversation">会话上下文，null 时不记录用量</param>
    /// <param name="text">嵌入文本</param>
    /// <param name="source">用量来源标记，默认 Embedding</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>嵌入向量，客户端不可用时返回 null</returns>
    public async Task<Single[]?> EmbedAsync(ModelConfig model, IConversation? conversation, String text, String source = "Embedding", CancellationToken cancellationToken = default)
    {
        using var client = CreateEmbeddingClient(model);
        if (client == null) return null;

        var req = BuildEmbeddingRequest(model, [text]);
        var response = await client.GenerateAsync(req, cancellationToken).ConfigureAwait(false);

        if (conversation != null && usageService != null && response.Usage != null)
        {
            var usage = response.Usage;
            var ud = new UsageDetails { InputTokens = usage.PromptTokens, OutputTokens = usage.TotalTokens - usage.PromptTokens, TotalTokens = usage.TotalTokens };
            usageService.Record(conversation, null, null, model, ud, source);
        }

        return response.Data.FirstOrDefault()?.Embedding;
    }

    /// <summary>批量嵌入文本列表并记录用量。每批次独立记录；API 客户端不可用时返回空数组，调用方自行回退本地哈希嵌入</summary>
    /// <param name="model">嵌入模型配置</param>
    /// <param name="conversation">会话上下文，null 时不记录用量</param>
    /// <param name="texts">文本列表</param>
    /// <param name="source">用量来源标记，默认 Embedding</param>
    /// <param name="batchSize">每批次嵌入文本数，默认 10（DashScope 等国产模型上限）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>与 texts 等长的向量数组，API 客户端不可用时返回空数组</returns>
    public async Task<Single[][]> BulkEmbedAsync(ModelConfig model, IConversation? conversation, IList<String> texts, String source = "Embedding", Int32 batchSize = 10, CancellationToken cancellationToken = default)
    {
        if (texts.Count == 0) return [];

        using var client = CreateEmbeddingClient(model);
        if (client == null) return [];

        var result = new Single[texts.Count][];
        for (var offset = 0; offset < texts.Count; offset += batchSize)
        {
            var batch = texts.Skip(offset).Take(batchSize).ToList();
            var req = BuildEmbeddingRequest(model, batch);
            var response = await client.GenerateAsync(req, cancellationToken).ConfigureAwait(false);
            var baseIdx = offset;
            foreach (var item in response.Data.OrderBy(x => x.Index))
            {
                var idx = baseIdx + item.Index;
                if (idx < result.Length)
                    result[idx] = item.Embedding ?? [];
            }
            if (conversation != null && usageService != null && response.Usage != null)
            {
                var usage = response.Usage;
                var ud = new UsageDetails { InputTokens = usage.PromptTokens, OutputTokens = usage.TotalTokens - usage.PromptTokens, TotalTokens = usage.TotalTokens };
                usageService.Record(conversation, null, null, model, ud, source);
            }
        }
        // 服务端响应可能缺失部分条目，对应元素保持 null；统一补空数组，兑现"与 texts 等长且无 null 元素"契约，避免调用方解引用 null
        for (var i = 0; i < result.Length; i++)
            result[i] ??= [];

        return result;
    }
    #endregion

    #region 模型发现
    /// <summary>探测指定提供商的模型列表并同步到数据库。支持 Ollama 和 OpenAI 兼容协议</summary>
    /// <param name="providerConfig">提供商配置</param>
    /// <returns>发现结果描述字符串</returns>
    public async Task<String> DiscoverAsync(ProviderConfig providerConfig)
    {
        String[] models;
        if (providerConfig.Code == "Ollama")
            models = await DiscoverLocalOllamaAsync().ConfigureAwait(false);
        else if (providerConfig.Code == "OllamaCloud")
            models = await DiscoverCloudOllamaAsync().ConfigureAwait(false);
        else
            models = await DiscoverByProviderAsync(providerConfig).ConfigureAwait(false);

        return models.Length == 0
            ? $"{providerConfig.Name} 未发现任何模型"
            : $"{providerConfig.Name} 发现 {models.Length} 个模型：{models.Join("、")}";
    }

    /// <summary>遍历所有 ModelConfig 记录，从模型元数据解析链刷新模型能力（能力位/上下文/推理强度）。
    /// 能力值由解析链合成：高优先级精确值（如 StarChat ModelData 元数据表）声明优先，
    /// 描述符/家族推断补齐未声明字段；仅覆盖未锁定模型</summary>
    /// <remarks>
    /// 启动时由 DataPreloadService 调用一次。模型元数据刷新（价格/全量）、发现与初始化入口均消费
    /// 同一条解析链，能力与价格同源，避免多个写者（粗值推断 vs 精确元数据表）相互覆盖造成每次启动翻转写入。
    /// </remarks>
    public async Task RefreshModelCapabilitiesAsync()
    {
        var allModels = ModelConfig.FindAll();
        var count = 0;

        foreach (var model in allModels)
        {
            try
            {
                var provider = model.ProviderInfo;
                if (provider == null || provider.Provider.IsNullOrEmpty()) continue;

                // 模型元数据解析链：高优先级精确值优先，低优先级（描述符/家族推断）补未声明字段。
                // 匹配键用有效模型编码（上游模型优先，为空回退内部编码）：元数据表/描述符以提供商模型名为准
                var md = ModelMetadataResolverChain.Resolve(provider.Code ?? provider.Provider, model.GetEffectiveModelCode());
                if (md == null || !md.HasCapability) continue;

                // 仅未锁定模型覆盖（管理员保存后自动锁定，禁止自动覆盖）
                if (!model.Locked)
                {
                    if (md.SupportThinking != null) model.SupportThinking = md.SupportThinking.Value;
                    if (md.SupportFunction != null) model.SupportFunction = md.SupportFunction.Value;
                    if (md.SupportVision != null) model.SupportVision = md.SupportVision.Value;
                    if (md.SupportAudio != null) model.SupportAudio = md.SupportAudio.Value;
                    if (md.SupportSpeech != null) model.SupportSpeech = md.SupportSpeech.Value;
                    if (md.SupportImage != null) model.SupportImage = md.SupportImage.Value;
                    if (md.SupportVideo != null) model.SupportVideo = md.SupportVideo.Value;
                    if (md.SupportEmbedding != null) model.SupportEmbedding = md.SupportEmbedding.Value;
                    if (md.SupportRerank != null) model.SupportRerank = md.SupportRerank.Value;
                    if (md.ContextLength is > 0) model.ContextLength = md.ContextLength.Value;
                }

                // ReasoningEfforts 仅填空（已有值不覆盖，精确覆盖由模型元数据刷新入口处理）
                if (model.ReasoningEfforts.IsNullOrEmpty() && !md.ReasoningEfforts.IsNullOrEmpty())
                    model.ReasoningEfforts = md.ReasoningEfforts;

                // 嵌入向量模型且 Settings 为空时，自动写入默认设置项（保留 null 字段，使管理员看到可配置项）
                if (model.SupportEmbedding && model.Settings.IsNullOrEmpty())
                {
                    var defaultSettings = new EmbeddingModelSetting();
                    model.Settings = defaultSettings.ToJson(false, false, false);
                }

                count += model.Save();
            }
            catch (Exception ex)
            {
                log?.Debug("Failed to refresh capabilities of model {0}/{1}: {2}", model.ProviderId, model.Code, ex.Message);
            }
        }

        if (count > 0)
            XTrace.WriteLine("Model capability refresh completed, {0} model configs updated", count);
    }

    /// <summary>初始化指定提供商的所有模型。设置未锁定模型的能力、价格和默认 Settings</summary>
    /// <param name="providerConfig">提供商配置</param>
    /// <returns>初始化结果描述</returns>
    public async Task<String> InitModelsByProviderAsync(ProviderConfig providerConfig)
    {
        if (providerConfig == null) return "提供商配置为空";

        var descriptor = _registry.GetDescriptor(providerConfig.Provider)
            ?? _registry.GetDescriptor(providerConfig.Code);
        if (descriptor == null) return $"未找到服务商 '{providerConfig.Provider}' 的描述符";

        // LiteLLM 的 /model/info 是网关侧真值，优先它，避免用别名做本地元数据推断
        if (String.Equals(providerConfig.Provider, "LiteLLM", StringComparison.OrdinalIgnoreCase))
        {
            var found = await DiscoverByProviderAsync(providerConfig).ConfigureAwait(false);
            return found.Length == 0
                ? $"{providerConfig.Name} 未发现任何模型"
                : $"已从 LiteLLM 同步 {found.Length} 个模型：{found.Join("、")}";
        }

        var models = ModelConfig.FindAllByProviderId(providerConfig.Id);
        if (models == null || models.Count == 0) return $"提供商 '{providerConfig.Name}' 下没有模型";

        var updated = 0;
        foreach (var model in models)
        {
            // 模型元数据解析链：精确值优先（如 StarChat ModelData 元数据表），描述符/家族推断补未声明。
            // 匹配键用有效模型编码（上游模型优先，为空回退内部编码）：元数据表/描述符以提供商模型名为准
            var md = ModelMetadataResolverChain.Resolve(providerConfig.Code ?? providerConfig.Provider, model.GetEffectiveModelCode());
            if (md == null || !md.HasAny) continue;

            // 显示名：精确/描述符注册优先；未注册变体不覆盖已有名称
            if (!md.Name.IsNullOrEmpty()) model.Name = md.Name;

            // 模型简介：写入备注（未锁定模型；管理员保存后自动锁定，保护人工备注）
            if (!model.Locked && !md.Description.IsNullOrEmpty() && model.Remark != md.Description) model.Remark = md.Description;

            // 未锁定时更新能力（合成值：精确声明位优先，推断补缺）
            if (!model.Locked && md.HasCapability)
            {
                if (md.SupportThinking != null) model.SupportThinking = md.SupportThinking.Value;
                if (md.SupportFunction != null) model.SupportFunction = md.SupportFunction.Value;
                if (md.SupportVision != null) model.SupportVision = md.SupportVision.Value;
                if (md.SupportAudio != null) model.SupportAudio = md.SupportAudio.Value;
                if (md.SupportSpeech != null) model.SupportSpeech = md.SupportSpeech.Value;
                if (md.SupportImage != null) model.SupportImage = md.SupportImage.Value;
                if (md.SupportVideo != null) model.SupportVideo = md.SupportVideo.Value;
                if (md.SupportEmbedding != null) model.SupportEmbedding = md.SupportEmbedding.Value;
                if (md.SupportRerank != null) model.SupportRerank = md.SupportRerank.Value;
                if (md.ContextLength is > 0) model.ContextLength = md.ContextLength.Value;
            }

            // 价格初始化（StarChat 专属）：Token 四档 或 非 Token 单价
#if STARCHAT
            if (md.Pricing != null || md.PricingMode != null)
            {
                var mode = md.PricingMode;
                if (mode == null || mode == NewLife.AI.Models.PricingMode.Token)
                {
                    if (md.Pricing != null)
                    {
                        var pricing = md.Pricing;
                        model.PricingMode = NewLife.AI.Models.PricingMode.Token;
                        model.InputPrice = pricing.InputPrice;
                        model.OutputPrice = pricing.OutputPrice;
                        model.CachedInputPrice = pricing.CachedInputPrice > 0 ? pricing.CachedInputPrice : 0;
                        model.CacheCreationPrice = pricing.CacheCreationPrice > 0 ? pricing.CacheCreationPrice : 0;
                        model.Unit = "";
                    }
                }
                else if (md.UnitPrice is { } unit)
                {
                    // 非 Token：单价承载（元/张、元/秒、元/百万Token、元/千字符），四档清零
                    model.PricingMode = mode.Value;
                    model.InputPrice = unit;
                    model.OutputPrice = 0;
                    model.CachedInputPrice = 0;
                    model.CacheCreationPrice = 0;
                    model.Unit = md.UnitName ?? "";
                }
            }
#endif

            // 嵌入向量模型且 Settings 为空时自动初始化
            if (model.SupportEmbedding && model.Settings.IsNullOrEmpty())
            {
                var defaultSettings = new EmbeddingModelSetting();
                model.Settings = defaultSettings.ToJson(false, false, false);
            }

            if (model.Save() > 0) updated++;
        }

        return $"初始化完成，已更新 {updated}/{models.Count} 个模型";
    }

    /// <summary>遍历所有已启用提供商并触发模型发现。由后台定时器周期调用</summary>
    public async Task DoDiscoverAsync()
    {
        // 遍历所有已启用的提供商配置，尝试通过 OpenAI（/v1/models）发现模型
        var enabledConfigs = ProviderConfig.FindAllEnabled();
        foreach (var providerConfig in enabledConfigs)
        {
            // Ollama 单独处理
            if (providerConfig.Code == "Ollama" || providerConfig.Code == "OllamaCloud") continue;

            // 只处理 OpenAI 兼容协议；LiteLLM 的多个协议接入点都通过同一个 OpenAI 兼容面发现模型
            var protocol = providerConfig.ApiProtocol;
            var isLiteLLM = String.Equals(providerConfig.Provider, "LiteLLM", StringComparison.OrdinalIgnoreCase);
            if (!isLiteLLM && !protocol.IsNullOrEmpty() && protocol != "OpenAI" && protocol != "ChatCompletions") continue;

            if (!providerConfig.Enable || providerConfig.ApiKey.IsNullOrEmpty()) continue;

            // 快速激活窗口：尝试在创建时10分钟内即便未开启也发现
            if (!providerConfig.Enable)
            {
                if (providerConfig.Code == "NewLifeAI" && (DateTime.Now - providerConfig.CreateTime).TotalMinutes < 10)
                {
                    if (providerConfig.ApiKey.IsNullOrEmpty()) providerConfig.ApiKey = "sk-NewLifeAI2026";
                }
                else continue;
            }

            // 配置了 ApiKey 才尝试发现
            if (providerConfig.ApiKey.IsNullOrEmpty()) continue;

            try
            {
                await DiscoverByProviderAsync(providerConfig).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                log?.Debug("{0} model discovery failed: {1}", providerConfig.Name, ex.Message);
            }
        }

        try
        {
            await DiscoverCloudOllamaAsync().ConfigureAwait(false);
            await DiscoverLocalOllamaAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            log?.Debug("Ollama probe failed: {0}", ex.Message);
        }
    }

    /// <summary>探测本地 Ollama 实例并同步模型到数据库</summary>
    private async Task<String[]> DiscoverLocalOllamaAsync()
    {
        var providerConfig = ProviderConfig.FindByCode("Ollama");
        if (providerConfig == null) return [];

        // 未启用时，仅当创建时间不足10分钟才忽略启用开关（快速激活窗口）
        if (!providerConfig.Enable && (DateTime.Now - providerConfig.CreateTime).TotalMinutes >= 10) return [];

        var opts = new AiClientOptions
        {
            Endpoint = providerConfig.Endpoint.IsNullOrEmpty() ? null : providerConfig.Endpoint,
        };
        using var client = new OllamaChatClient(opts);

        // 检查 Ollama 是否在线
        var version = await client.GetVersionAsync().ConfigureAwait(false);
        if (version == null) return [];

        // 如果配置未启用但刚创建，Ollama 在线则自动启用
        if (!providerConfig.Enable)
        {
            providerConfig.Enable = true;
            providerConfig.Save();
            log?.Info("Ollama provider has been enabled automatically, version: {0}", version);
        }

        // 获取已安装模型列表
        var tags = await client.ListModelsAsync().ConfigureAwait(false);
        if (tags?.Models == null || tags.Models.Length == 0)
        {
            // Ollama 在线但没有任何模型，自动拉取默认轻量模型
            const String defaultModel = "qwen3.5:0.8b";
            log?.Info("Ollama has no model yet, starting to pull {0} (may take several minutes)...", defaultModel);
            try
            {
                var status = await client.PullModelAsync(defaultModel).ConfigureAwait(false);
                log?.Info("Ollama pull of {0} completed, status: {1}", defaultModel, status?.Status);
            }
            catch (Exception ex)
            {
                log?.Debug("Ollama pull of {0} failed: {1}", defaultModel, ex.Message);
            }

            // 拉取后重新获取列表
            tags = await client.ListModelsAsync().ConfigureAwait(false);
        }
        if (tags?.Models == null || tags.Models.Length == 0) return [];

        return SyncModelsToConfig(tags, providerConfig);
    }

    /// <summary>探测云端 Ollama 并同步模型到数据库</summary>
    private async Task<String[]> DiscoverCloudOllamaAsync()
    {
        var providerConfig = ProviderConfig.FindByCode("OllamaCloud");
        if (providerConfig == null || !providerConfig.Enable || providerConfig.ApiKey.IsNullOrEmpty()) return [];

        var opts = new AiClientOptions
        {
            Endpoint = providerConfig.Endpoint,
            ApiKey = providerConfig.ApiKey,
        };
        using var client = new OllamaChatClient(opts);

        var tags = await client.ListModelsAsync().ConfigureAwait(false);
        if (tags?.Models == null || tags.Models.Length == 0) return [];

        return SyncModelsToConfig(tags, providerConfig);
    }

    /// <summary>将 Ollama 模型列表同步到模型配置表</summary>
    /// <param name="tags">Ollama 模型标签列表</param>
    /// <param name="providerConfig">提供商配置</param>
    /// <returns>已处理的模型编码列表</returns>
    private String[] SyncModelsToConfig(OllamaTagsResponse tags, ProviderConfig providerConfig)
    {
        if (tags.Models == null || tags.Models.Length == 0) return [];

        var codes = new List<String>();
        var synced = 0;
        foreach (var model in tags.Models)
        {
            if (model.Name == null) continue;

            // 尊重 ModelLimit 设置
            if (providerConfig.ModelLimit > 0 && synced >= providerConfig.ModelLimit) break;

            var modelCode = model.Model;
            codes.Add(modelCode!);
            // 上游模型优先回连既有记录：自定义内部编码 + 上游映射的模型，避免按上游名重复建档
            var config = ModelConfig.FindByProviderIdAndUpstreamOrCode(providerConfig.Id, modelCode);
            //if (config != null) continue;

            var name = model.Name.TrimSuffix(":latest");
            if (name.IsNullOrEmpty()) name = model.Details?.Family ?? modelCode;

            var psize = model.Details?.ParameterSize;
            if (!psize.IsNullOrEmpty()) name = $"{name} ({psize})";

            var isNew = config == null;
            config ??= new ModelConfig
            {
                ProviderId = providerConfig.Id,
                Code = modelCode,
                //Name = name,
                Enable = providerConfig.Enable,
            };
            // 锁定模型保护：管理员保存过的模型不再被上游接口名覆盖
            if (!config.Locked) config.Name = name;
            if (model.ModifiedAt > DateTime.MinValue) config.ModelTime = model.ModifiedAt;

            // 模型能力解析链：新建模型总是推断；已有模型仅当全未配置时才覆盖（保护用户手动设置）
            if (isNew || (!config.SupportThinking && !config.SupportVision && !config.SupportImage))
            {
                var md = ModelMetadataResolverChain.Resolve(providerConfig.Code ?? providerConfig.Provider, modelCode);
                if (md != null)
                {
                    // 模型简介：写入备注（新建或未锁定风格；保护人工备注）
                    if (!md.Description.IsNullOrEmpty() && config.Remark != md.Description) config.Remark = md.Description;
                    if (md.SupportThinking != null) config.SupportThinking = md.SupportThinking.Value;
                    if (md.SupportFunction != null) config.SupportFunction = md.SupportFunction.Value;
                    if (md.SupportVision != null) config.SupportVision = md.SupportVision.Value;
                    if (md.SupportAudio != null) config.SupportAudio = md.SupportAudio.Value;
                    if (md.SupportSpeech != null) config.SupportSpeech = md.SupportSpeech.Value;
                    if (md.SupportImage != null) config.SupportImage = md.SupportImage.Value;
                    if (md.SupportVideo != null) config.SupportVideo = md.SupportVideo.Value;
                    if (md.SupportEmbedding != null) config.SupportEmbedding = md.SupportEmbedding.Value;
                    if (md.SupportRerank != null) config.SupportRerank = md.SupportRerank.Value;
                    if (md.ContextLength is > 0) config.ContextLength = md.ContextLength.Value;
                }

                // 嵌入向量模型且 Settings 为空时，自动写入默认设置项
                if (config.SupportEmbedding && config.Settings.IsNullOrEmpty())
                {
                    var defaultSettings = new EmbeddingModelSetting();
                    config.Settings = defaultSettings.ToJson(false, false, false);
                }
            }

            if (config.Save() > 0)
            {
                synced++;
                log?.Info("Syncing {0} model: {1}", providerConfig.Name, modelCode);
            }
        }
        return [.. codes];
    }

    /// <summary>通用 OpenAI 兼容模型发现。通过创建 OpenAIChatClient 调用 ListModelsAsync 获取并同步模型列表</summary>
    /// <param name="providerConfig">提供商配置</param>
    /// <returns>已处理的模型编码列表</returns>
    private async Task<String[]> DiscoverByProviderAsync(ProviderConfig providerConfig)
    {
        // 按编码查找描述符，调用描述符所指的工厂创建客户端
        var descriptor = _registry.GetDescriptor(providerConfig.Provider)
            ?? _registry.GetDescriptor(providerConfig.Code);

        var opts = new AiClientOptions
        {
            Endpoint = providerConfig.Endpoint.IsNullOrEmpty() ? descriptor?.DefaultEndpoint : providerConfig.Endpoint,
            ApiKey = providerConfig.ApiKey,
            // LiteLLM 的 /model/info 与 /v1/models 不依赖聊天协议，发现时固定走 OpenAI 兼容面；
            // 其他客户端保持 Protocol 为空，避免覆盖 Bedrock region 等特殊语义
            Protocol = String.Equals(providerConfig.Provider, "LiteLLM", StringComparison.OrdinalIgnoreCase) ? "OpenAI" : null,
        };

        using var client = descriptor?.Factory(opts) ?? new OpenAIChatClient(opts);

        // LiteLLM 优先读取 /model/info 明细，拿能力、上下文、价格与上游模型名
        if (client is IModelDetailClient detailClient)
        {
            var details = await detailClient.ListModelDetailsAsync().ConfigureAwait(false);
            if (details?.Data is { Length: > 0 })
            {
                if (!providerConfig.Enable)
                {
                    providerConfig.Enable = true;
                    providerConfig.Save();
                    log?.Info("{0} provider has been enabled automatically, {1} model details available", providerConfig.Name, details.Data.Length);
                }

                return SyncModelsFromDetails(providerConfig, details);
            }
        }

        if (client is not IModelListClient listClient) return [];

        var modelList = await listClient.ListModelsAsync().ConfigureAwait(false);
        if (modelList?.Data == null || modelList.Data.Length == 0) return [];

        // 如果配置未启用但刚创建，发现可用模型则自动启用
        if (!providerConfig.Enable)
        {
            providerConfig.Enable = true;
            providerConfig.Save();
            log?.Info("{0} provider has been enabled automatically, {1} models available", providerConfig.Name, modelList.Data.Length);
        }

        return SyncModelsFromList(providerConfig, modelList, listClient);
    }

    /// <summary>将 LiteLLM /model/info 明细同步到模型配置表</summary>
    /// <param name="providerConfig">提供商配置</param>
    /// <param name="details">模型明细响应</param>
    /// <returns>已处理的模型编码列表</returns>
    private String[] SyncModelsFromDetails(ProviderConfig providerConfig, ModelDetailResponse details)
    {
        if (details.Data == null) return [];

        var summaries = MergeModelDetails(details.Data)
            .Where(e => MatchesModelFilter(providerConfig.ModelFilter, e.ModelName, e.DisplayName))
            .ToList();
        if (providerConfig.ModelLimit > 0) summaries = summaries.Take(providerConfig.ModelLimit).ToList();

        var codes = new List<String>();
        foreach (var detail in summaries)
        {
            codes.Add(detail.ModelName);

            // 上游模型优先回连既有记录：自定义内部编码 + 上游映射的模型，避免按上游名重复建档
            var config = ModelConfig.FindByProviderIdAndUpstreamOrCode(providerConfig.Id, detail.ModelName);
            config ??= new ModelConfig
            {
                ProviderId = providerConfig.Id,
                Code = BuildModelCode(providerConfig, detail.ModelName),
                Enable = providerConfig.Enable,
            };

            ApplyModelDetail(config, providerConfig, detail);
            if (config.Save() > 0)
                log?.Info("Syncing {0} model: {1}", providerConfig.Name, detail.ModelName);
        }

        return [.. codes];
    }

    /// <summary>按 model_name 合并多个 deployment 的明细</summary>
    /// <param name="entries">模型明细条目</param>
    /// <returns>去重合并后的明细</returns>
    internal static IList<ModelDetailSummary> MergeModelDetails(ModelDetailEntry[] entries)
    {
        var list = new List<ModelDetailSummary>();
        foreach (var group in entries.Where(e => !e.ModelName.IsNullOrEmpty()).GroupBy(e => e.ModelName!, StringComparer.OrdinalIgnoreCase))
        {
            var first = group.First();
            var info = group.Select(e => e.ModelInfo).Where(e => e != null).ToArray();
            var summary = new ModelDetailSummary
            {
                ModelName = first.ModelName!,
                DisplayName = group.Select(e => e.TeamPublicModelName).FirstOrDefault(e => !e.IsNullOrEmpty()) ?? first.ModelName!,
                UpstreamModel = group.Select(e => e.LitellmParams?.Model).FirstOrDefault(e => !e.IsNullOrEmpty()),
                BaseModel = info.Select(e => e!.BaseModel).FirstOrDefault(e => !e.IsNullOrEmpty()),
                Mode = info.Select(e => e!.Mode).FirstOrDefault(e => !e.IsNullOrEmpty()),
                MaxInputTokens = info.Length == 0 ? 0 : info.Max(e => e!.MaxInputTokens ?? 0),
                MaxOutputTokens = info.Length == 0 ? 0 : info.Max(e => e!.MaxOutputTokens ?? 0),
                SupportsFunctionCalling = Or(info.Select(e => e!.SupportsFunctionCalling)),
                SupportsVision = Or(info.Select(e => e!.SupportsVision)),
                SupportsReasoning = Or(info.Select(e => e!.SupportsReasoning)),
                SupportsAudioInput = Or(info.Select(e => e!.SupportsAudioInput)),
                SupportsAudioOutput = Or(info.Select(e => e!.SupportsAudioOutput)),
                SupportsPromptCaching = Or(info.Select(e => e!.SupportsPromptCaching)),
                SupportedEndpoints = info.SelectMany(e => e!.SupportedEndpoints ?? []).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
                InputCostPerToken = FirstNonZero(info.Select(e => e!.InputCostPerToken)),
                OutputCostPerToken = FirstNonZero(info.Select(e => e!.OutputCostPerToken)),
                CacheReadInputTokenCost = FirstNonZero(info.Select(e => e!.CacheReadInputTokenCost)),
                CacheCreationInputTokenCost = FirstNonZero(info.Select(e => e!.CacheCreationInputTokenCost)),
                InputCostPerCharacter = FirstNonZero(info.Select(e => e!.InputCostPerCharacter)),
                InputCostPerImage = FirstNonZero(info.Select(e => e!.InputCostPerImage)),
                OutputCostPerImage = FirstNonZero(info.Select(e => e!.OutputCostPerImage)),
                InputCostPerSecond = FirstNonZero(info.Select(e => e!.InputCostPerSecond)),
                OutputCostPerSecond = FirstNonZero(info.Select(e => e!.OutputCostPerSecond)),
                OutputCostPerSecond720p = FirstNonZero(info.Select(e => e!.OutputCostPerSecond720p)),
                OutputCostPerSecond1080p = FirstNonZero(info.Select(e => e!.OutputCostPerSecond1080p)),
                OutputCostPerSecond4k = FirstNonZero(info.Select(e => e!.OutputCostPerSecond4k)),
            };
            list.Add(summary);
        }
        return list;
    }

    /// <summary>把单条模型明细写入模型配置。Locked 记录不覆盖</summary>
    /// <param name="config">模型配置</param>
    /// <param name="providerConfig">提供商配置</param>
    /// <param name="detail">模型明细</param>
    internal static void ApplyModelDetail(ModelConfig config, ProviderConfig providerConfig, ModelDetailSummary detail)
    {
        if (config.Locked) return;

        config.Name = detail.DisplayName;
        // 保留管理员手工配置的上游映射；仅在为空或与网关别名一致时刷新
        if (config.UpstreamModel.IsNullOrEmpty() || config.UpstreamModel.EqualIgnoreCase(detail.ModelName))
            config.UpstreamModel = detail.ModelName;

        var (mdProvider, mdModel) = ResolveMetadataKeys(providerConfig, detail);
        var md = ModelMetadataResolverChain.Resolve(mdProvider, mdModel)
            ?? ModelMetadataResolverChain.Resolve(providerConfig.Code ?? providerConfig.Provider, detail.ModelName);

        if (detail.MaxInputTokens > 0) config.ContextLength = detail.MaxInputTokens;
        else if (md?.ContextLength is > 0) config.ContextLength = md.ContextLength.Value;
#if STARCHAT
        if (detail.MaxOutputTokens > 0) config.MaxOutputTokens = detail.MaxOutputTokens;
#endif

        if (detail.SupportsFunctionCalling != null) config.SupportFunction = detail.SupportsFunctionCalling.Value;
        else if (md?.SupportFunction != null) config.SupportFunction = md.SupportFunction.Value;

        if (detail.SupportsVision != null) config.SupportVision = detail.SupportsVision.Value;
        else if (md?.SupportVision != null) config.SupportVision = md.SupportVision.Value;

        if (detail.SupportsReasoning != null) config.SupportThinking = detail.SupportsReasoning.Value;
        else if (md?.SupportThinking != null) config.SupportThinking = md.SupportThinking.Value;

        if (detail.SupportsAudioInput != null) config.SupportAudio = detail.SupportsAudioInput.Value;
        else if (md?.SupportAudio != null) config.SupportAudio = md.SupportAudio.Value;

        if (detail.SupportsAudioOutput != null) config.SupportSpeech = detail.SupportsAudioOutput.Value;
        else if (md?.SupportSpeech != null) config.SupportSpeech = md.SupportSpeech.Value;

        if (detail.SupportsPromptCaching != null) config.EnablePromptCache = detail.SupportsPromptCaching.Value;

        ApplyMode(config, detail.Mode, md);

        if (config.ReasoningEfforts.IsNullOrEmpty() && md != null && !md.ReasoningEfforts.IsNullOrEmpty())
            config.ReasoningEfforts = md.ReasoningEfforts;

        if (config.Remark.IsNullOrEmpty() && md != null && !md.Description.IsNullOrEmpty())
            config.Remark = md.Description;

#if STARCHAT
        ApplyPricing(config, providerConfig, detail, md);
#endif

        if (config.SupportEmbedding && config.Settings.IsNullOrEmpty())
        {
            var defaultSettings = new EmbeddingModelSetting();
            config.Settings = defaultSettings.ToJson(false, false, false);
        }
    }

    /// <summary>按 mode 补充能力位与计费模式</summary>
    /// <param name="config">模型配置</param>
    /// <param name="mode">LiteLLM 计费模式</param>
    /// <param name="md">本地模型元数据兜底</param>
    private static void ApplyMode(ModelConfig config, String? mode, AiModelMetadata? md)
    {
        if (mode.IsNullOrEmpty())
        {
            if (md?.SupportEmbedding == true) config.SupportEmbedding = true;
            if (md?.SupportImage == true) config.SupportImage = true;
            if (md?.SupportVideo == true) config.SupportVideo = true;
            if (md?.SupportRerank == true) config.SupportRerank = true;
            return;
        }

        switch (mode.ToLowerInvariant())
        {
            case "embedding":
                config.SupportEmbedding = true;
#if STARCHAT
                config.PricingMode = PricingMode.Embedding;
#endif
                break;
            case "image_generation":
                config.SupportImage = true;
#if STARCHAT
                config.PricingMode = PricingMode.Image;
#endif
                break;
            case "audio_speech":
                config.SupportSpeech = true;
#if STARCHAT
                config.PricingMode = PricingMode.Speech;
#endif
                break;
            case "audio_transcription":
                config.SupportAudio = true;
#if STARCHAT
                config.PricingMode = PricingMode.Token;
#endif
                break;
            case "rerank":
                config.SupportRerank = true;
                break;
            case "video_generation":
                config.SupportVideo = true;
#if STARCHAT
                config.PricingMode = PricingMode.Video;
#endif
                break;
        }
    }

#if STARCHAT
    /// <summary>应用 LiteLLM 价格。PriceFactor=0 时不同步价格，保留管理员手工价格</summary>
    /// <param name="config">模型配置</param>
    /// <param name="providerConfig">提供商配置</param>
    /// <param name="detail">模型明细</param>
    /// <param name="md">本地模型元数据兜底</param>
    private static void ApplyPricing(ModelConfig config, ProviderConfig providerConfig, ModelDetailSummary detail, AiModelMetadata? md)
    {
        var factor = providerConfig.PriceFactor;
        if (factor <= 0) return;
        if (config.SupportEmbedding && detail.InputCostPerToken is > 0)
        {
            config.PricingMode = PricingMode.Embedding;
            config.UnitPrice = ToCnyPerMillion(detail.InputCostPerToken.Value, factor);
            config.Unit = "百万Token";
            config.InputPrice = 0;
            config.OutputPrice = 0;
            config.CachedInputPrice = 0;
            config.CacheCreationPrice = 0;
            return;
        }

        if (detail.InputCostPerImage is > 0 || detail.OutputCostPerImage is > 0)
        {
            config.PricingMode = PricingMode.Image;
            config.UnitPrice = ToCnyUnit(detail.InputCostPerImage ?? detail.OutputCostPerImage!.Value, factor);
            config.Unit = "张";
            config.InputPrice = 0;
            config.OutputPrice = 0;
            config.CachedInputPrice = 0;
            config.CacheCreationPrice = 0;
            return;
        }

        if (detail.InputCostPerSecond is > 0 || detail.OutputCostPerSecond is > 0 || detail.OutputCostPerSecond720p is > 0)
        {
            config.PricingMode = PricingMode.Video;
            config.UnitPrice = ToCnyUnit(detail.InputCostPerSecond ?? detail.OutputCostPerSecond ?? detail.OutputCostPerSecond720p!.Value, factor);
            config.Unit = "秒";
            config.InputPrice = 0;
            config.OutputPrice = 0;
            config.CachedInputPrice = 0;
            config.CacheCreationPrice = 0;
            config.PriceTiers = BuildVideoPriceTiers(detail, factor);
            return;
        }

        if (detail.InputCostPerCharacter is > 0)
        {
            config.PricingMode = PricingMode.Speech;
            config.UnitPrice = ToCnyUnit(detail.InputCostPerCharacter.Value * 1000, factor);
            config.Unit = "千字符";
            config.InputPrice = 0;
            config.OutputPrice = 0;
            config.CachedInputPrice = 0;
            config.CacheCreationPrice = 0;
            return;
        }

        if (detail.InputCostPerToken is > 0)
        {
            config.PricingMode = PricingMode.Token;
            config.InputPrice = ToCnyPerMillion(detail.InputCostPerToken.Value, factor);
            config.OutputPrice = detail.OutputCostPerToken is > 0 ? ToCnyPerMillion(detail.OutputCostPerToken.Value, factor) : 0;
            config.CachedInputPrice = detail.CacheReadInputTokenCost is > 0 ? ToCnyPerMillion(detail.CacheReadInputTokenCost.Value, factor) : 0;
            config.CacheCreationPrice = detail.CacheCreationInputTokenCost is > 0 ? ToCnyPerMillion(detail.CacheCreationInputTokenCost.Value, factor) : 0;
            config.Unit = "";
            return;
            }

        // 网关没有价格或未配置 PriceFactor 时，使用本地模型元数据兜底
        if (md?.Pricing != null && config.PricingMode == PricingMode.Token)
        {
            config.InputPrice = md.Pricing.InputPrice;
            config.OutputPrice = md.Pricing.OutputPrice;
            config.CachedInputPrice = md.Pricing.CachedInputPrice;
            config.CacheCreationPrice = md.Pricing.CacheCreationPrice;
            config.Unit = "";
        }
        else if (md?.UnitPrice is { } unit)
        {
            config.PricingMode = md.PricingMode ?? config.PricingMode;
            config.UnitPrice = unit;
            config.Unit = md.UnitName ?? "";
        }
    }

    /// <summary>把 USD/Token 换算为元/百万Token</summary>
    private static Decimal ToCnyPerMillion(Double usdPerToken, Decimal factor) => Math.Round((Decimal)usdPerToken * 1_000_000m * factor, 2);

    /// <summary>把 USD 单价换算为元单价，保留 6 位小数</summary>
    private static Decimal ToCnyUnit(Double usd, Decimal factor) => Math.Round((Decimal)usd * factor, 6);

    /// <summary>构建视频分辨率分档价格</summary>
    private static String? BuildVideoPriceTiers(ModelDetailSummary detail, Decimal factor)
    {
        var tiers = new Dictionary<String, Decimal>();
        if (detail.OutputCostPerSecond720p is > 0) tiers["720P"] = ToCnyUnit(detail.OutputCostPerSecond720p.Value, factor);
        if (detail.OutputCostPerSecond1080p is > 0) tiers["1080P"] = ToCnyUnit(detail.OutputCostPerSecond1080p.Value, factor);
        if (detail.OutputCostPerSecond4k is > 0) tiers["4K"] = ToCnyUnit(detail.OutputCostPerSecond4k.Value, factor);
        return tiers.Count > 0 ? tiers.ToJson(false, false, false) : null;
    }
#endif

    /// <summary>解析上游模型名，映射到本地模型元数据表的提供商/模型键</summary>
    internal static (String provider, String model) ResolveMetadataKeys(ProviderConfig providerConfig, ModelDetailSummary detail)
    {
        var upstream = !detail.UpstreamModel.IsNullOrEmpty() ? detail.UpstreamModel : detail.BaseModel;
        if (!upstream.IsNullOrEmpty())
        {
            var index = upstream.IndexOf('/');
            if (index > 0)
            {
                var provider = MapUpstreamProvider(upstream[..index]);
                var model = upstream[(index + 1)..];
                if (!provider.IsNullOrEmpty() && !model.IsNullOrEmpty()) return (provider, model);
            }
            return (providerConfig.Code ?? providerConfig.Provider ?? "", upstream);
        }

        return (providerConfig.Code ?? providerConfig.Provider ?? "", detail.ModelName);
    }

    /// <summary>把 LiteLLM 上游厂商前缀映射到本地模型元数据表编码</summary>
    private static String MapUpstreamProvider(String provider) => provider.ToLowerInvariant() switch
    {
        "dashscope" or "qwencloud" or "qwen_ai_platform" => "DashScope",
        "anthropic" => "Anthropic",
        "openai" or "azure" or "azure_ai" => "OpenAI",
        "gemini" or "vertex_ai" or "google" => "Gemini",
        "bedrock" => "Bedrock",
        "deepseek" => "DeepSeek",
        "moonshot" => "Moonshot",
        "zhipu" or "zhipuai" => "Zhipu",
        "minimax" => "MiniMax",
        "hunyuan" or "tencent" or "tx" => "Hunyuan",
        "volcengine" or "doubao" => "VolcEngine",
        "qianfan" or "baidu" => "Qianfan",
        "spark" or "xfyun" => "Spark",
        "stepfun" => "Stepfun",
        "mimo" => "MiMo",
        "xai" => "XAI",
        _ => provider,
    };

    /// <summary>模型过滤匹配。支持包含、=精确、!排除，先排除后包含</summary>
    /// <param name="filter">逗号分隔的过滤表达式</param>
    /// <param name="names">用于匹配的模型名（请求名、显示名）</param>
    /// <returns>是否保留</returns>
    internal static Boolean MatchesModelFilter(String? filter, params String?[] names)
    {
        if (filter.IsNullOrEmpty()) return true;

        var items = filter!.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(e => e.Trim()).Where(e => e.Length > 0).ToArray();
        if (items.Length == 0) return true;

        var values = names.Where(e => !e.IsNullOrEmpty()).Select(e => e!).ToArray();
        if (values.Length == 0) return true;

        // 先处理排除项，命中即拒绝
        foreach (var item in items.Where(e => e.StartsWith("!", StringComparison.Ordinal)))
        {
            var pattern = item[1..];
            if (pattern.Length > 0 && values.Any(e => e.Contains(pattern, StringComparison.OrdinalIgnoreCase))) return false;
        }

        var includes = items.Where(e => !e.StartsWith("!", StringComparison.Ordinal)).ToArray();
        if (includes.Length == 0) return true;

        foreach (var item in includes)
        {
            var exact = item.StartsWith("=", StringComparison.Ordinal);
            var pattern = exact ? item[1..] : item;
            if (pattern.Length == 0) continue;
            if (values.Any(e => exact ? e.Equals(pattern, StringComparison.OrdinalIgnoreCase) : e.Contains(pattern, StringComparison.OrdinalIgnoreCase)))
                return true;
        }

        return false;
    }

    /// <summary>生成安全的模型编码。非字母数字转连字符；中文等无法转写时用稳定哈希</summary>
    private static String BuildModelCode(ProviderConfig providerConfig, String name)
    {
        var code = SlugifyModelCode(name);
        if (code.IsNullOrEmpty()) code = "model-" + ShortHash(name);

        var existing = ModelConfig.FindAllByProviderId(providerConfig.Id) ?? [];
        var baseCode = code;
        var index = 2;
        while (existing.Any(e => e.Code.EqualIgnoreCase(code) && !String.Equals(e.UpstreamModel, name, StringComparison.OrdinalIgnoreCase)))
            code = $"{baseCode}-{index++}";

        return code;
    }

    /// <summary>模型名转 URL 安全编码</summary>
    internal static String SlugifyModelCode(String name)
    {
        var sb = Pool.StringBuilder.Get();
        foreach (var ch in name.ToLowerInvariant())
        {
            if (ch is >= 'a' and <= 'z' or >= '0' and <= '9')
                sb.Append(ch);
            else if (sb.Length > 0 && sb[sb.Length - 1] != '-')
                sb.Append('-');
        }
        return sb.Return(true).Trim('-');
    }

    /// <summary>稳定短哈希，用于无法 slug 的模型名</summary>
    private static String ShortHash(String text)
    {
        using var sha = SHA256.Create();
        var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
        return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant()[..8];
    }

    private static Boolean? Or(IEnumerable<Boolean?> values)
    {
        var array = values.Where(e => e.HasValue).Select(e => e.Value).ToArray();
        return array.Length == 0 ? null : array.Any(e => e);
    }

    private static Double? FirstNonZero(IEnumerable<Double?> values) => values.FirstOrDefault(e => e is > 0);

    /// <summary>LiteLLM /model/info 合并后的模型明细</summary>
    internal sealed class ModelDetailSummary
    {
        public String ModelName { get; set; } = "";
        public String DisplayName { get; set; } = "";
        public String? UpstreamModel { get; set; }
        public String? BaseModel { get; set; }
        public String? Mode { get; set; }
        public Int32 MaxInputTokens { get; set; }
        public Int32 MaxOutputTokens { get; set; }
        public Boolean? SupportsFunctionCalling { get; set; }
        public Boolean? SupportsVision { get; set; }
        public Boolean? SupportsReasoning { get; set; }
        public Boolean? SupportsAudioInput { get; set; }
        public Boolean? SupportsAudioOutput { get; set; }
        public Boolean? SupportsPromptCaching { get; set; }
        public String[] SupportedEndpoints { get; set; } = [];
        public Double? InputCostPerToken { get; set; }
        public Double? OutputCostPerToken { get; set; }
        public Double? CacheReadInputTokenCost { get; set; }
        public Double? CacheCreationInputTokenCost { get; set; }
        public Double? InputCostPerCharacter { get; set; }
        public Double? InputCostPerImage { get; set; }
        public Double? OutputCostPerImage { get; set; }
        public Double? InputCostPerSecond { get; set; }
        public Double? OutputCostPerSecond { get; set; }
        public Double? OutputCostPerSecond720p { get; set; }
        public Double? OutputCostPerSecond1080p { get; set; }
        public Double? OutputCostPerSecond4k { get; set; }
    }

    /// <summary>将 OpenAI 兼容模型列表同步到模型配置表</summary>
    /// <param name="providerConfig">提供商配置</param>
    /// <param name="modelList">远端模型列表</param>
    /// <param name="client">协议客户端，用于按命名规律推断显示名</param>
    /// <returns>已处理的模型编码列表</returns>
    private String[] SyncModelsFromList(ProviderConfig providerConfig, ModelListResponse modelList, IModelListClient? client = null)
    {
        if (modelList.Data == null) return [];

        var models = modelList.Data.AsEnumerable();
        var codes = new List<String>();

        // 按 ModelFilter 过滤：支持包含、=精确、!排除，先排除后包含
        if (!providerConfig.ModelFilter.IsNullOrEmpty())
            models = models.Where(m => MatchesModelFilter(providerConfig.ModelFilter, m.Id, m.Name));

        // 按 ModelLimit 限制最大发现数量
        var limit = providerConfig.ModelLimit;
        if (limit > 0) models = models.OrderByDescending(e => e.Created).Take(limit);

        foreach (var model in models)
        {
            if (model.Id.IsNullOrEmpty()) continue;

            // 上游模型优先回连既有记录：自定义内部编码 + 上游映射的模型，避免按上游名重复建档
            var config = ModelConfig.FindByProviderIdAndUpstreamOrCode(providerConfig.Id, model.Id!);
            //if (config != null) continue;

            codes.Add(model.Id!);
            var isNew = config == null;
            config ??= new ModelConfig
            {
                ProviderId = providerConfig.Id,
                Code = model.Id!,
                //Name = model.Name!,
                Enable = providerConfig.Enable,
            };

            // 模型元数据解析链：精确值优先（如 StarChat ModelData），描述符/家族推断补未声明
            var md = ModelMetadataResolverChain.Resolve(providerConfig.Code ?? providerConfig.Provider, model.Id);

            // 锁定模型保护：管理员保存过的模型不再被上游接口名覆盖
            if (!config.Locked && !model.Name.IsNullOrEmpty()) config.Name = model.Name;

            // 新建模型且名称为空时，优先取链合成显示名（精确/描述符注册），其次按命名规律（连字符各段首字母大写）推断
            if (isNew && config.Name.IsNullOrEmpty())
                config.Name = md?.Name ?? (client as AiClientBase)?.InferModelDisplayName(model.Id);

            if (model.Created > DateTime.MinValue) config.ModelTime = model.Created;

            // 模型能力解析链：新建模型总是推断；已有模型仅当未锁定时才覆盖
            if ((isNew || !config.Locked) && md != null)
            {
                // 模型简介：写入备注（新建或未锁定模型；管理员保存后自动锁定，保护人工备注）
                if (!md.Description.IsNullOrEmpty() && config.Remark != md.Description) config.Remark = md.Description;
                if (md.SupportThinking != null) config.SupportThinking = md.SupportThinking.Value;
                if (md.SupportFunction != null) config.SupportFunction = md.SupportFunction.Value;
                if (md.SupportVision != null) config.SupportVision = md.SupportVision.Value;
                if (md.SupportAudio != null) config.SupportAudio = md.SupportAudio.Value;
                if (md.SupportSpeech != null) config.SupportSpeech = md.SupportSpeech.Value;
                if (md.SupportImage != null) config.SupportImage = md.SupportImage.Value;
                if (md.SupportVideo != null) config.SupportVideo = md.SupportVideo.Value;
                if (md.SupportEmbedding != null) config.SupportEmbedding = md.SupportEmbedding.Value;
                if (md.SupportRerank != null) config.SupportRerank = md.SupportRerank.Value;
                if (config.ReasoningEfforts.IsNullOrEmpty() && !md.ReasoningEfforts.IsNullOrEmpty())
                    config.ReasoningEfforts = md.ReasoningEfforts;
                if (md.ContextLength is > 0) config.ContextLength = md.ContextLength.Value;
            }

            // 上游列表自带能力位（如 TEI /info 的嵌入/重排）补元数据链未声明项
            if (isNew || !config.Locked)
            {
                if (model.SupportEmbedding) config.SupportEmbedding = true;
                if (model.SupportRerank) config.SupportRerank = true;
            }

            // 嵌入向量模型且 Settings 为空时，自动写入默认设置项
            if (config.SupportEmbedding && config.Settings.IsNullOrEmpty())
                config.Settings = new EmbeddingModelSetting().ToJson(false, false, false);

            // API 返回的上下文长度优先（如 OpenRouter）
            if (model.ContextLength > 0) config.ContextLength = model.ContextLength;

            if (config.Save() > 0)
                log?.Info("Syncing {0} model: {1}", providerConfig.Name, model.Id);
        }
        return [.. codes];
    }
    #endregion
}
