using NewLife.AI.Services;
using NewLife.AI.Tools;
using NewLife.AI.Turns;

namespace NewLife.AI.Clients;

/// <summary>客户端管道装配选项。统一描述过滤器、工具与字节统计的装配方式。</summary>
public class ChatClientPipelineOptions
{
    /// <summary>步骤请求整形策略。在步骤循环内、每次模型调用前于发送副本上按列表顺序执行</summary>
    public IList<IStepRequestPolicy> RequestPolicies { get; set; } = [];

    /// <summary>请求观察者。在步骤请求整形完成后、每次模型调用前调用</summary>
    public IList<ITurnRequestObserver> RequestObservers { get; set; } = [];

    /// <summary>工具提供者。仅在 <see cref="EnableTools"/> 为 true 且 <see cref="ToolSetting"/> 非空时装配</summary>
    public IToolProvider[] ToolProviders { get; set; } = [];

    /// <summary>工具循环配置</summary>
    public IToolSetting? ToolSetting { get; set; }

    /// <summary>工具可见性过滤集合；null 全量，空集合仅系统工具，非空集合系统工具 + 指定工具</summary>
    public ISet<String>? SelectedTools { get; set; }

    /// <summary>工具审批提供者；null 表示不启用审批</summary>
    public IToolApprovalProvider? ToolApprovalProvider { get; set; }

    /// <summary>工具结果外部化存储；null 时超长结果回退为头尾截断</summary>
    public IToolResultStorage? ToolResultStorage { get; set; }

    /// <summary>是否装配工具循环。默认 true</summary>
    public Boolean EnableTools { get; set; } = true;

    /// <summary>是否在最内层装配字节统计。默认 true</summary>
    public Boolean EnableUsageByte { get; set; } = true;

    /// <summary>工具客户端装配后的扩展回调。在字节统计包装前调用，可直接设置 ToolChatClient 的检查点/审批钩子</summary>
    public Action<ToolChatClient>? ConfigureToolClient { get; set; }

    /// <summary>可选的自定义步骤循环工厂。非空且满足工具装配条件时，替代内置 <see cref="ToolChatClient"/></summary>
    public Func<IChatClient, IToolProvider[], IStepLoop>? StepLoopFactory { get; set; }
}

/// <summary>客户端管道工厂。统一装配“步骤请求整形 → 工具循环 → 字节统计”，保证所有调用方顺序一致。</summary>
/// <remarks>
/// 装配顺序固定为：工具循环在最外层，步骤请求整形位于工具循环与字节统计之间，字节统计紧贴协议客户端。
/// 这样工具循环每一轮的真实请求都会先经过步骤请求整形，再经过字节统计并到达协议客户端。
/// </remarks>
public static class ChatClientPipeline
{
    /// <summary>按选项装配客户端管道</summary>
    /// <param name="rawClient">原始模型客户端</param>
    /// <param name="options">装配选项；null 时使用默认选项</param>
    /// <returns>装配后的客户端，调用方负责释放</returns>
    public static IChatClient Create(IChatClient rawClient, ChatClientPipelineOptions? options = null)
    {
        if (rawClient == null) throw new ArgumentNullException(nameof(rawClient));

        options ??= new ChatClientPipelineOptions();

        var builder = rawClient.AsBuilder();

        var providers = options.ToolProviders;
        if (options.EnableTools && providers.Length > 0 && options.ToolSetting != null)
        {
            if (options.StepLoopFactory != null)
            {
                builder = builder.Use(inner => options.StepLoopFactory(inner, providers));
            }
            else if (options.ConfigureToolClient != null)
            {
                builder = builder.Use(inner =>
                {
                    var toolClient = new ToolChatClient(inner, providers)
                    {
                        ApprovalProvider = options.ToolApprovalProvider,
                        ToolSetting = options.ToolSetting,
                        SelectedTools = options.SelectedTools,
                        ResultStorage = options.ToolResultStorage,
                    };
                    options.ConfigureToolClient(toolClient);
                    return toolClient;
                });
            }
            else
            {
                builder = builder.UseTools(options.ToolApprovalProvider, options.ToolSetting, options.SelectedTools, options.ToolResultStorage, providers);
            }
        }

        // ChatClientBuilder 先添加的中间件在最外层：先加工具循环、再加步骤请求整形，最后加字节统计，
        // 最终调用顺序为 工具循环 → 步骤请求整形 → 字节统计 → 协议客户端，工具轮次每步都会重新整形发送副本。
        if (options.RequestPolicies.Count > 0 || options.RequestObservers.Count > 0)
        {
            var policies = new List<IStepRequestPolicy>();
            foreach (var policy in options.RequestPolicies)
                if (policy != null) policies.Add(policy);
            var observers = new List<ITurnRequestObserver>();
            foreach (var observer in options.RequestObservers)
                if (observer != null) observers.Add(observer);
            if (policies.Count > 0 || observers.Count > 0)
                builder = builder.Use(inner => new StepRequestChatClient(inner, policies, observers));
        }

        if (options.EnableUsageByte) builder = builder.Use(inner => new UsageByteChatClient(inner));

        return builder.Build();
    }
}
