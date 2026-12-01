using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using NewLife.AI.Clients.Anthropic;
using NewLife.AI.Clients.OpenAI;

namespace NewLife.AI.Clients;

/// <summary>AI 客户端注册表。描述符驱动，按编码查找服务商定义并通过工厂创建客户端实例</summary>
/// <remarks>
/// <list type="bullet">
/// <item>注册的是无状态 <see cref="AiClientDescriptor"/> 数据对象，而非服务商单例</item>
/// <item>每次调用 <see cref="AiClientDescriptor.Factory"/> 创建新客户端实例，天然无状态</item>
/// </list>
/// </remarks>
public class AiClientRegistry
{
    #region 属性
    // A-60：使用 ConcurrentDictionary 支持运行时并发 Register + 查询（Default 是公共可变单例）
    private readonly ConcurrentDictionary<String, AiClientDescriptor> _descriptors = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<String, AiClientDescriptor> _displayNames = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>已注册的描述符字典（Code → 描述符，大小写不敏感）</summary>
    public ConcurrentDictionary<String, AiClientDescriptor> Descriptors => _descriptors;

    /// <summary>全局默认实例。包含所有内置服务商描述符</summary>
    public static AiClientRegistry Default { get; } = CreateDefault();
    #endregion

    #region 注册
    /// <summary>注册一个服务商描述符</summary>
    /// <param name="descriptor">描述符实例</param>
    /// <returns>当前实例（支持链式调用）</returns>
    public AiClientRegistry Register(AiClientDescriptor descriptor)
    {
        if (descriptor == null) throw new ArgumentNullException(nameof(descriptor));

        // A-65：同 Code 重注册时清理旧 DisplayName 条目，避免 _displayNames 残留过期描述符
        if (_descriptors.TryGetValue(descriptor.Code, out var old))
        {
            if (!old.DisplayName.IsNullOrEmpty() && !old.DisplayName.Equals(descriptor.DisplayName, StringComparison.OrdinalIgnoreCase))
                _displayNames.TryRemove(old.DisplayName, out _);
        }

        _descriptors[descriptor.Code] = descriptor;
        if (!descriptor.DisplayName.IsNullOrEmpty())
            _displayNames[descriptor.DisplayName] = descriptor;

        return this;
    }

    /// <summary>扫描指定程序集中所有标注了 <see cref="AiClientAttribute"/> 的 <see cref="IChatClient"/> 实现类，自动注册服务商描述符</summary>
    /// <remarks>
    /// 可多次调用以注册来自不同程序集的服务商，同一 Code 后注册者覆盖先注册者。<br/>
    /// 支持链式调用：<c>registry.Register(asm1).Register(asm2)</c>
    /// </remarks>
    /// <param name="assembly">要扫描的目标程序集</param>
    /// <returns>当前实例（支持链式调用）</returns>
    [RequiresUnreferencedCode("程序集扫描依赖运行时类型元数据，裁剪后可能找不到服务商类型；AOT 下请改用 Register(Type) 或 Register(AiClientDescriptor) 显式注册")]
    [RequiresDynamicCode("服务商实例通过构造函数反射创建，AOT 下需要保留对应构造函数")]
    public AiClientRegistry Register(Assembly assembly)
    {
        if (assembly == null) throw new ArgumentNullException(nameof(assembly));

        // 收集所有标注了 [AiClient] 的 IChatClient 具体类型
        var entries = new List<(Int32 order, AiClientAttribute attr, Type type)>();
        // A-66：GetTypes 遇类型加载失败（插件程序集常见）抛 ReflectionTypeLoadException，用 GetTypes 的异常子集降级
        Type[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            types = ex.Types.Where(t => t != null).Cast<Type>().ToArray();
        }
        foreach (var type in types)
        {
            if (type.IsAbstract || type.IsInterface) continue;
            if (!typeof(IChatClient).IsAssignableFrom(type)) continue;

            var clientAttrs = type.GetCustomAttributes<AiClientAttribute>(false).ToArray();
            if (clientAttrs.Length == 0) continue;

            foreach (var attr in clientAttrs)
                entries.Add((attr.Order, attr, type));
        }

        // 按 Order 排序，保证注册顺序可预期
        foreach (var (_, attr, type) in entries.OrderBy(e => e.order).ThenBy(e => e.attr.Code))
            Register(BuildDescriptor(attr, type));

        return this;
    }

    /// <summary>注册一个 <see cref="IChatClient"/> 实现类型上标注的所有 <see cref="AiClientAttribute"/> 为服务商描述符</summary>
    [RequiresDynamicCode("服务商实例通过构造函数反射创建，AOT 下需要保留对应构造函数")]
    public AiClientRegistry Register<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] T>() where T : IChatClient => Register(typeof(T));

    /// <summary>将指定 <see cref="IChatClient"/> 实现类型上标注的所有 <see cref="AiClientAttribute"/> 注册为服务商描述符</summary>
    /// <remarks>
    /// 适用于精确注册某一具体实现类，而无需扫描整个程序集。<br/>
    /// 类型上无任何 <see cref="AiClientAttribute"/> 时静默跳过，不抛出异常。
    /// </remarks>
    /// <param name="type">标注了 <see cref="AiClientAttribute"/> 的 <see cref="IChatClient"/> 具体实现类型</param>
    /// <returns>当前实例（支持链式调用）</returns>
    /// <exception cref="ArgumentNullException">type 为 null 时抛出</exception>
    /// <exception cref="ArgumentException">type 为抽象类或接口，或未实现 <see cref="IChatClient"/> 时抛出</exception>
    [RequiresDynamicCode("服务商实例通过构造函数反射创建，AOT 下需要保留对应构造函数")]
    [UnconditionalSuppressMessage("Trimming", "IL2077", Justification = "类型参数已声明 PublicConstructors 要求，元组/排序临时值不携带注解")]
    public AiClientRegistry Register([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] Type type)
    {
        if (type == null) throw new ArgumentNullException(nameof(type));
        if (type.IsAbstract || type.IsInterface)
            throw new ArgumentException(L.T("Type {0} cannot be an abstract class or interface", type.FullName), nameof(type));
        if (!typeof(IChatClient).IsAssignableFrom(type))
            throw new ArgumentException(L.T("Type {0} must implement IChatClient", type.FullName), nameof(type));

        var clientAttrs = type.GetCustomAttributes<AiClientAttribute>(false).ToArray();
        if (clientAttrs.Length == 0) return this;

        foreach (var (_, attr, t) in clientAttrs
            .Select(attr => (attr.Order, attr, type))
            .OrderBy(e => e.Order).ThenBy(e => e.attr.Code))
            Register(BuildDescriptor(attr, t));

        return this;
    }
    #endregion

    #region 查找
    /// <summary>按服务商编码或显示名称获取描述符（大小写不敏感）</summary>
    /// <remarks>优先按 Code 查找；未命中时按 DisplayName 回退，方便用人类可读名称查询</remarks>
    /// <param name="code">服务商编码（如 "OpenAI"）或显示名称（如 "深度求索"）</param>
    /// <returns>描述符，未注册时返回 null</returns>
    public AiClientDescriptor? GetDescriptor(String code)
    {
        if (String.IsNullOrWhiteSpace(code)) return null;

        if (_descriptors.TryGetValue(code, out var descriptor)) return descriptor;

        // 按显示名称回退查找
        if (_displayNames.TryGetValue(code, out descriptor)) return descriptor;

        return descriptor;
    }

    /// <summary>按服务商编码或显示名称创建客户端实例</summary>
    /// <param name="code">服务商编码（如 "OpenAI"）或显示名称（如 "深度求索"）</param>
    /// <param name="options">连接选项（ApiKey、Model、Endpoint 等）</param>
    /// <returns>已绑定连接参数的客户端实例</returns>
    /// <exception cref="ArgumentException">编码未注册时抛出</exception>
    public IChatClient CreateClient(String code, AiClientOptions options)
    {
        var descriptor = GetDescriptor(code)
            ?? throw new ArgumentException(L.T("Unregistered provider code: {0}", code), nameof(code));
        return descriptor.Factory(options);
    }

    /// <summary>以 API 密钥和可选模型快速创建客户端实例</summary>
    /// <param name="code">服务商编码（如 "DashScope"）或显示名称</param>
    /// <param name="apiKey">API 密钥</param>
    /// <param name="model">默认模型编码，为空时由每次请求指定</param>
    /// <param name="endpoint">API 地址覆盖；为空时使用服务商默认地址</param>
    /// <returns>已绑定连接参数的客户端实例</returns>
    public IChatClient CreateClient(String code, String apiKey, String? model = null, String? endpoint = null)
        => CreateClient(code, new AiClientOptions { ApiKey = apiKey, Model = model, Endpoint = endpoint });
    #endregion

    #region 默认实例
    // AOT 场景由冒烟工程通过 TrimmerRootAssembly 保留 NewLife.AI 程序集，扫描才可命中内置服务商
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "内置程序集在 AOT 场景下由 TrimmerRootAssembly 保留，扫描可命中全部服务商")]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "内置服务商的构造函数由 TrimmerRootAssembly 保留")]
    private static AiClientRegistry CreateDefault()
    {
        var registry = new AiClientRegistry();
        registry.Register(typeof(AiClientRegistry).Assembly);
        // LiteLLM 需要按接入点协议切换客户端，无法用单类型的 [AiClient] 特性表达，手工注册描述符
        registry.Register(CreateLiteLLMDescriptor());
        return registry;
    }

    /// <summary>创建 LiteLLM 描述符。工厂按 <see cref="AiClientOptions.Protocol"/> 在 OpenAI 兼容与 Anthropic Messages 之间切换</summary>
    /// <returns>LiteLLM 描述符</returns>
    private static AiClientDescriptor CreateLiteLLMDescriptor() => new()
    {
        Code = "LiteLLM",
        DisplayName = "LiteLLM 网关",
        Description = "LiteLLM 统一大模型网关，兼容 OpenAI/Anthropic 协议，支持 /model/info 模型明细",
        DefaultEndpoint = "http://localhost:4000",
        Protocol = "OpenAI",
        Models = [],
        Factory = opts =>
        {
            if (String.IsNullOrEmpty(opts.Endpoint)) opts.Endpoint = "http://localhost:4000";

            var protocol = opts.Protocol;
            if (String.Equals(protocol, "AnthropicMessages", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(protocol, "Anthropic", StringComparison.OrdinalIgnoreCase))
                return new AnthropicChatClient(opts);

            return new LiteLLMChatClient(opts);
        },
    };

    [RequiresDynamicCode("服务商实例通过构造函数反射创建，AOT 下需要保留对应构造函数")]
    private static AiClientDescriptor BuildDescriptor(AiClientAttribute attr, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] Type type)
    {
        // 收集该类上所有 [AiClientModel]，按 Code 归属过滤
        var allModels = type.GetCustomAttributes<AiClientModelAttribute>(false).ToArray();
        var isSingle = type.GetCustomAttributes<AiClientAttribute>(false).Count() == 1;

        var models = allModels
            .Where(m => isSingle ? (m.Code == null || m.Code == attr.Code) : m.Code == attr.Code)
            .Select(m =>
            {
                var caps = new AiProviderCapabilities(m.Thinking, m.FunctionCalling, m.Vision, m.Audio, m.Speech, m.ImageGeneration, m.VideoGeneration, m.Embedding, m.Rerank, m.ContextLength, m.ReasoningEfforts);
                AiModelPricing? pricing = (m.InputPrice > 0 || m.OutputPrice > 0)
                    ? new AiModelPricing((Decimal)m.InputPrice, (Decimal)m.OutputPrice, (Decimal)m.CachedInputPrice, (Decimal)m.CacheCreationPrice)
                    : null;
                return new AiModelInfo(m.Model, m.DisplayName, caps, pricing, m.MaxOutputTokens);
            })
            .ToArray();

        // 找接受 AiClientOptions 为第一参数的构造函数
        var ctor = type.GetConstructors()
            .FirstOrDefault(c =>
            {
                var ps = c.GetParameters();
                return ps.Length >= 1 && ps[0].ParameterType == typeof(AiClientOptions);
            });
        var ctorParamCount = ctor?.GetParameters().Length ?? 0;

        var chatPath = attr.ChatPath;
        var defaultEndpoint = attr.DefaultEndpoint;

        return new AiClientDescriptor
        {
            Code = attr.Code,
            DisplayName = attr.DisplayName,
            Description = attr.Description,
            DefaultEndpoint = defaultEndpoint,
            Protocol = attr.Protocol,
            Models = models,
            Factory = opts =>
            {
                // 直接引用调用方 opts（故意设计）：内部回填默认端点等修改同步反映到调用方，
                // 复用同一 AiClientOptions 创建多服务商时，各服务商默认端点对调用方可见可查。
                // 勿改为克隆（A-84 曾误改，已恢复）
                if (String.IsNullOrEmpty(opts.Endpoint)) opts.Endpoint = defaultEndpoint;
                Object? instance;
                if (ctor != null)
                {
                    var args = new Object[ctorParamCount];
                    args[0] = opts;
                    instance = ctor.Invoke(args);
                }
                else
                    instance = Activator.CreateInstance(type, opts);

                if (instance is AiClientBase clientBase)
                {
                    clientBase.Name = attr.DisplayName;
                    if (!chatPath.IsNullOrEmpty()) clientBase.ChatPath = chatPath;
                }
                return (IChatClient)instance!;
            },
        };
    }
    #endregion
}
