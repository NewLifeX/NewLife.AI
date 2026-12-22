using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.FileProviders;
using NewLife.AI.Filters;
using NewLife.AI.Tools;
using NewLife.Caching;
using NewLife.ChatAI.Filters;
using NewLife.ChatAI.Handlers;
using NewLife.ChatAI.Tools;
using NewLife.Cube.Extensions;
using NewLife.Log;
using NewLife.Serialization;

namespace NewLife.ChatAI;

/// <summary>ChatAI 服务注册与中间件扩展方法</summary>
/// <remarks>
/// 独立部署时，直接使用 Program.cs：
///   services.AddChatAI()
///   app.UseChatAI(redirectToChat: true)
///
/// 作为子模块被其他项目引用时：
///   services.AddChatAI()
///   app.UseChatAI()   // redirectToChat 默认 false，不干扰主应用的默认路由
/// </remarks>
public static class ChatAIExtensions
{
    #region 服务注册

    /// <summary>注册 ChatAI 所需的全部服务</summary>
    /// <param name="services">服务集合</param>
    /// <returns></returns>
    public static IServiceCollection AddChatAI(this IServiceCollection services)
    {
        // SPA 静态资源缓存策略（同时作用于 UseStaticFiles 与 MapFallbackToFile）：
        // - chat.html（无 hash 入口）no-cache：可缓存但每次条件验证（配合 ETag 返回 304），发布后立即生效
        // - /assets/**（带 hash）immutable 一年强缓存：内容变更时文件名 hash 变化自然失效，零重复下载
        services.Configure<StaticFileOptions>(options =>
        {
            options.OnPrepareResponse = ctx =>
            {
                var path = ctx.Context.Request.Path.Value;
                if (path.IsNullOrEmpty()) return;
                if (path.EndsWith("chat.html", StringComparison.OrdinalIgnoreCase))
                    ctx.Context.Response.Headers["Cache-Control"] = "no-cache";
                else if (path.StartsWith("/assets/", StringComparison.OrdinalIgnoreCase))
                    ctx.Context.Response.Headers["Cache-Control"] = "public, max-age=31536000, immutable";
            };
        });

        services.AddScoped<ChatApplicationService>();
        services.AddScoped<IMessageFlow, MessageFlowForWeb>();
        services.AddSingleton<IChatSetting>(_ => ChatSetting.Current);
        services.AddSingleton(_ => ChatSetting.Current);
        services.AddSingleton<IChatLocationResolver, ChatLocationResolver>();
        services.AddSingleton<SkillService>();
        services.AddSingleton<UsageService>();
        services.AddSingleton<CaptchaService>();
        services.AddSingleton<ModelService>();
        services.AddSingleton<IChatErrorExplainer>(sp => new ChatErrorExplainService(
            sp.GetRequiredService<ModelService>(),
            sp.GetService<ICacheProvider>(),
            sp.GetService<ILog>())
        { Enabled = () => ChatSetting.Current.EnableErrorAnalysis });
        services.AddSingleton<GatewayService>();
        services.AddSingleton<MessageFlowForGateway>();

        // 数据库查询工具
        services.AddSingleton<DbSchemaService>();
        services.AddSingleton<TableMetadataOrganizeService>();
        services.AddSingleton<DbQueryToolService>();

        // IChatHandler 三段式调用链（OnBefore 正序、核心 LLM 在 MessageFlow.InvokeLlmAsync、OnAfter 正序）
        // OnBefore 与 OnAfter 均按注册顺序正序执行，顺序意义：见 Doc/L2-IChatHandler架构.md
        // 不再注册 ContextRoundsHandler：已移除会话轮数硬限制（对齐竞品，轮数不是资源，Token 才是，由滑动窗口 + TokenBudgetFilter 兜底）
        services.AddSingleton<SuggestedCacheHandler>();
        services.AddSingleton<NewLife.AI.Turns.IAnswerSource>(sp => sp.GetRequiredService<SuggestedCacheHandler>()); // 0. 命中缓存时直接回答并跳过模型
        services.AddSingleton<NewLife.AI.Turns.ITurnCompletedHandler>(sp => sp.GetRequiredService<PersistMessageHandler>()); // 6. 轮次完成后落库消息/会话
        services.AddSingleton<NewLife.AI.Turns.ITurnCompletedHandler>(sp => sp.GetRequiredService<SuggestedCacheHandler>()); // 0. 轮次完成后回写推荐缓存
        services.AddSingleton<SkillActivationHandler>();
        services.AddSingleton<NewLife.AI.Turns.ITurnContributor>(sp => sp.GetRequiredService<SkillActivationHandler>());  // 2. 技能解析与注入
        services.AddSingleton<NewLife.AI.Turns.ITurnCompletedHandler>(sp => sp.GetRequiredService<SkillActivationHandler>());  // 2. 技能使用计数
        services.AddSingleton<NewLife.AI.Turns.ITurnContributor, ToolContextHandler>();      // 2.5 工具仓位填充与选择 / 超仓工具目录注入
        services.AddSingleton<TitleGenerationHandler>();
        services.AddSingleton<NewLife.AI.Turns.ITurnContributor>(sp => sp.GetRequiredService<TitleGenerationHandler>()); // 3. 选择/启动内联标题
        services.AddSingleton<NewLife.AI.Turns.ITurnCompletedHandler>(sp => sp.GetRequiredService<TitleGenerationHandler>()); // 3. 轮次完成后回退生成标题
        services.AddSingleton<LearningHandler>();
        services.AddSingleton<NewLife.AI.Turns.ITurnContributor>(sp => sp.GetRequiredService<LearningHandler>()); // 4. 注入记忆
        services.AddSingleton<NewLife.AI.Turns.ITurnCompletedHandler>(sp => sp.GetRequiredService<LearningHandler>()); // 4. 轮次完成后触发自学习分析
        services.AddSingleton<NewLife.AI.Turns.ITurnCompletedHandler, UsageRecordHandler>(); // 5. 轮次完成后写入用量
        services.AddSingleton<PersistMessageHandler>();
        services.AddSingleton<NewLife.AI.Turns.ITurnContributor>(sp => sp.GetRequiredService<PersistMessageHandler>()); // 6. 最后快照落库

        // 请求快照过滤器：必须位于过滤器链最后一环，采集工具装配完成后的头/中/尾 system、历史窗口与工具定义
        services.AddSingleton<NewLife.AI.Turns.ITurnRequestObserver, ContextSnapshotFilter>();

        // Web UI 主调用链：收集全部已注册的 IChatHandler，按 [ChatHandlerOrder] 特性构建有序视图
        // TryAdd 语义：上层项目已注册时不重复注册
        services.TryAddSingleton(sp => new ChatHandlerChain(sp.GetServices<IChatHandler>()));

        // 工具服务注册（工具提供者实现）
        RegisterToolServices(services);

        // 原生 .NET 工具注册（通过配置器模式，支持外部项目追加工具）
        services.ConfigureToolRegistry((sp, registry) =>
        {
            registry.AddTools<HolidayToolService>();
            registry.AddTools<BuiltinToolService>();
            registry.AddTools<ToolDispatchToolService>();
            registry.AddTools<NetworkToolService>();
            registry.AddTools<CurrentUserTool>();
            registry.AddTools<WidgetToolService>();
            registry.AddTools<ChartToolService>();
            registry.AddTools<MapAnnotationToolService>();
            registry.AddTools<TimelineToolService>();
            registry.AddTools<MindmapToolService>();
            registry.AddTools<KanbanToolService>();
            registry.AddTools<DbQueryToolService>();
            // 工具名别名：模型按旧习惯调用 query_sql 时路由到 run_sql（仅服务端 fallback，不进 LLM Schema）
            registry.AddToolAlias("query_sql", "run_sql");
            registry.AddTools<BuildPptToolService>();
            registry.AddTools<BuildExcelToolService>();
            registry.AddTools<BuildDocToolService>();
        });

        services.TryAddSingleton(sp =>
        {
            var registry = new ToolRegistry { ServiceProvider = sp };
            foreach (var cfg in sp.GetServices<ToolRegistryConfigurator>())
            {
                cfg.Configure(sp, registry);
            }
            return registry;
        });

        services.AddSingleton<McpClientService>();
        services.AddSingleton<IToolProvider>(p => p.GetRequiredService<McpClientService>());
        services.AddSingleton<IToolProvider, DbToolProvider>();

        services.AddSingleton<BackgroundGenerationService>();
        services.AddSingleton<MemoryService>();
        services.AddSingleton<ConversationAnalysisService>();
        services.AddHttpClient("McpClient");

        // 消息频率限制器
        services.AddSingleton<MessageRateLimiter>();

        // 注册网关 JSON 输入格式化器，根据 Action 标记属性选择 snake_case / camelCase 反序列化
        services.Configure<MvcOptions>(options =>
        {
            var defaultJsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web)
            {
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            };
            SystemJson.Apply(defaultJsonOptions, true);
            options.InputFormatters.Insert(0, new GatewayJsonInputFormatter(defaultJsonOptions));
        });

        services.AddHostedService<DataPreloadService>();

        return services;
    }

    /// <summary>向 ToolRegistry 追加注册自定义工具。可多次调用，所有配置器按注册顺序执行</summary>
    /// <param name="services">服务集合</param>
    /// <param name="configure">配置动作，接收服务提供者和 ToolRegistry 实例</param>
    /// <returns></returns>
    public static IServiceCollection ConfigureToolRegistry(this IServiceCollection services, Action<IServiceProvider, ToolRegistry> configure)
    {
        services.AddSingleton(new ToolRegistryConfigurator(configure));
        return services;
    }

    #endregion

    #region 中间件配置

    /// <summary>配置 ChatAI 中间件：嵌入静态资源（SPA 前端），以及可选的根路由重定向</summary>
    /// <param name="app">应用构建器</param>
    /// <param name="redirectToChat">
    /// 是否将根路由 "/" 重定向到 "/chat"。
    /// 独立部署时为 true；作为子模块嵌入时为 false（默认），不干扰主应用确定的路由前缀
    /// </param>
    /// <returns></returns>
    public static WebApplication UseChatAI(this WebApplication app, Boolean redirectToChat = false)
    {
        // 按 Accept-Language 切换运行时消息语言：Localization.Culture 未固定时，请求内异常/日志使用客户端首选语言
        app.Use(async (context, next) =>
        {
            using var _ = RequestCultureScope.Create(context.Request.Headers.AcceptLanguage.ToString());
            await next();
        });

        // 嵌入在 DLL 中的 wwwroot 文件，作为静态资源
        var env = app.Environment;
        var assembly = typeof(ChatAIExtensions).Assembly;
        var embeddedProvider = new CubeEmbeddedFileProvider(assembly, "NewLife.ChatAI.wwwroot");

        if (!env.WebRootPath.IsNullOrEmpty() && Directory.Exists(env.WebRootPath) && env.WebRootFileProvider != null)
        {
            // 嵌入资源优先，再到主机的 WebRootFileProvider，覆盖 Cube 内嵌视图文件夹
            env.WebRootFileProvider = new CompositeFileProvider(
                env.WebRootFileProvider,
                embeddedProvider);
        }
        else
        {
            env.WebRootFileProvider = embeddedProvider;
        }

        app.UseStaticFiles();

        // 独立部署时，根路径自动跳转到 /chat；否则，回退到未匹配路径的 chat.html
        // 子模块模式不注册根路由，保持与主应用的路由体系兼容
        if (redirectToChat)
        {
            app.MapGet("/", () => Results.Redirect("/chat"));
            // 仅对 /chat/* 与 /share/* 路径做 SPA 兜底，不干扰其他模块（如 Cube 后台）的路由
            app.MapFallbackToFile("/chat/{**path}", "chat.html");
            app.MapFallbackToFile("/share/{**path}", "chat.html");
        }

        return app;
    }

    #endregion

    #region 工具服务注册

    /// <summary>从 NativeTool 表读取配置并注册工具服务实现。首次启动表为空时使用硬编码默认值，
    /// 外部同名注册的接口不受影响（TryAdd 语义）</summary>
    /// <param name="services">服务集合</param>
    private static void RegisterToolServices(IServiceCollection services)
    {
        // 从 NativeTool 表读取配置，首次启动表为空时使用硬编码默认值
        var toolMap = LoadToolConfigFromDb();

        var ipTool = toolMap.GetValueOrDefault("get_ip_location");
        var ipProviders = ipTool?.Providers ?? "pconline";

        var weatherTool = toolMap.GetValueOrDefault("get_weather");
        var weatherProviders = weatherTool?.Providers ?? "nmc,wttr";

        var translateTool = toolMap.GetValueOrDefault("translate");
        var translateProviders = translateTool?.Providers ?? "mymemory";

        var searchTool = toolMap.GetValueOrDefault("web_search");
        var searchProviders = searchTool?.Providers ?? "bing_rss,duckduckgo";
        var searchKey = searchTool?.ApiKey ?? "";

        var fetchTool = toolMap.GetValueOrDefault("web_fetch");
        var fetchProviders = fetchTool?.Providers ?? "direct";

        // IP 归属地
        foreach (var name in SplitProviders(ipProviders))
        {
            switch (name)
            {
                case "pconline": services.AddSingleton<IIpLocationService>(_ => new IpLocationPconlineService()); break;
            }
        }

        // 注意：以下服务均通过显式工厂构造，强制使用 ToolHelper 的共享 HttpClient。
        // 若按类型注册，DI 会把 AddHttpClient 注册的默认 HttpClient 注入可选构造参数，
        // 绕过 ToolHelper 的 IPv4 优先连接（部分站点首个解析地址不可达时默认栈会一直卡到超时）。
        // 天气
        foreach (var name in SplitProviders(weatherProviders))
        {
            switch (name)
            {
                case "nmc": services.AddSingleton<IWeatherService>(_ => new WeatherNmcService()); break;
                case "wttr": services.AddSingleton<IWeatherService>(_ => new WeatherWttrService()); break;
            }
        }

        // 翻译
        foreach (var name in SplitProviders(translateProviders))
        {
            switch (name)
            {
                case "mymemory": services.AddSingleton<ITranslateService>(_ => new TranslateMyMemoryService()); break;
            }
        }

        // 搜索
        foreach (var name in SplitProviders(searchProviders))
        {
            switch (name)
            {
                case "bing": services.AddSingleton<ISearchService>(sp => new SearchBingService(searchKey)); break;
                case "bing_rss": services.AddSingleton<ISearchService>(_ => new SearchBingRssService()); break;
                case "serper": services.AddSingleton<ISearchService>(sp => new SearchSerperService(searchKey)); break;
                case "duckduckgo": services.AddSingleton<ISearchService>(_ => new SearchDuckDuckGoService()); break;
                case "sogou": services.AddSingleton<ISearchService>(_ => new SearchSogouService()); break;
            }
        }

        // 网页抓取
        foreach (var name in SplitProviders(fetchProviders))
        {
            switch (name)
            {
                case "direct": services.AddSingleton<IWebFetchService>(_ => new WebFetchDirectService()); break;
            }
        }
    }

    /// <summary>从 NativeTool 表加载工具配置，首次启动为空时返回空字典（供调用方使用默认值）</summary>
    private static Dictionary<String, NativeTool> LoadToolConfigFromDb()
    {
        try
        {
            var list = NativeTool.FindAllWithCache();
            return list.ToDictionary(t => t.Name!, StringComparer.OrdinalIgnoreCase);
        }
        catch
        {
            // 数据库未就绪（首次启动）时，默认返回空字典，使用硬编码默认值
            return [];
        }
    }

    /// <summary>将逗号分隔的提供者列表拆分为数组，去除空白</summary>
    private static String[] SplitProviders(String? providers) =>
        String.IsNullOrWhiteSpace(providers)
            ? []
            : providers.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    #endregion
}
