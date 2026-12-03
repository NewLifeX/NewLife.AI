using System.Reflection;

namespace NewLife.AI.Handlers;

/// <summary>对话处理器调用链管理器。以单例形式托管 <see cref="IChatHandler"/> 列表，
/// 并根据 <see cref="ChatHandlerOrderAttribute"/> 特性构建排好序的 BeforeHandlers / AfterHandlers / Interceptors 视图。</summary>
/// <remarks>
/// <para><b>排序规则：</b></para>
/// <list type="bullet">
/// <item>标注了 <see cref="ChatHandlerOrderAttribute"/> 且对应槽值 &gt; 0 的处理器，按标注值升序排列。</item>
/// <item>未标注或槽值为 0 的处理器，按 <c>1000 + 注册索引 × 100</c> 自动赋值（注册索引为全局注册序）。</item>
/// <item>排序值相同时，按注册序稳定排列（先注册者排前）。</item>
/// </list>
/// <para><b>线程安全：</b>构建缓存后只读，<see cref="Add"/>/<see cref="Remove{T}"/>/<see cref="Replace{T}"/> 均通过锁保护，
/// 修改后自动使缓存失效，下次访问时重建。通常在应用启动时一次性构建完成，热路径不受锁影响。</para>
/// </remarks>
public class ChatHandlerChain
{
    #region 字段

    private readonly List<IChatHandler> _handlers = [];
    private readonly Object _lock = new();

    // 懒缓存：修改后置 null，下次访问时重建
    private IReadOnlyList<IChatHandler>? _beforeHandlers;
    private IReadOnlyList<IChatHandler>? _afterHandlers;
    private IReadOnlyList<IChatHandler>? _interceptors;

    #endregion

    #region 属性

    /// <summary>已按 BeforeOrder 排序的 OnBefore 处理器列表（仅含 <see cref="ChatHandlerCapabilities.Before"/> 能力）。首次访问时构建并缓存</summary>
    public IReadOnlyList<IChatHandler> BeforeHandlers => GetHandlers(ref _beforeHandlers, ChatHandlerCapabilities.Before, isBefore: true);

    /// <summary>已按 AfterOrder 排序的 OnAfter 处理器列表（仅含 <see cref="ChatHandlerCapabilities.After"/> 能力）。首次访问时构建并缓存</summary>
    public IReadOnlyList<IChatHandler> AfterHandlers => GetHandlers(ref _afterHandlers, ChatHandlerCapabilities.After, isBefore: false);

    /// <summary>已按注册序排列的 Interceptor 处理器列表（仅含 <see cref="ChatHandlerCapabilities.Interceptor"/> 能力）。首次访问时构建并缓存。
    /// 洋葱链按此列表 <b>倒序</b> 包裹，第 0 个处于最外层</summary>
    public IReadOnlyList<IChatHandler> Interceptors => GetHandlers(ref _interceptors, ChatHandlerCapabilities.Interceptor, isBefore: false);

    /// <summary>已注册的处理器快照，按注册顺序返回。用于把现有链原样传给新的消息层核心。</summary>
    public IReadOnlyList<IChatHandler> Handlers
    {
        get { lock (_lock) return [.. _handlers]; }
    }

    /// <summary>判断处理器是否属于必选插件集。标记 <see cref="ChatPluginAttribute.Mandatory"/> 的处理器不能被可选开关关闭。</summary>
    /// <param name="handler">处理器实例</param>
    /// <returns>true=必选；false=可选</returns>
    public static Boolean IsMandatory(IChatHandler handler)
        => handler != null && handler.GetType().GetCustomAttribute<ChatPluginAttribute>()?.Mandatory == true;

    /// <summary>只构建必选插件链。用于“关闭所有可选插件”的入口或降级模式。</summary>
    /// <param name="handlers">全量处理器</param>
    /// <param name="source">入口来源</param>
    /// <returns>仅含必选处理器的链</returns>
    public static ChatHandlerChain BuildMandatory(IEnumerable<IChatHandler> handlers, ChatFlowSource source)
        => BuildFor(handlers.Where(IsMandatory), source, fullChain: true);

    /// <summary>已注册的处理器总数</summary>
    public Int32 Count
    {
        get { lock (_lock) return _handlers.Count; }
    }

    #endregion

    #region 构造

    /// <summary>创建空链</summary>
    public ChatHandlerChain() { }

    /// <summary>从处理器集合创建链（通常由 DI 工厂调用）</summary>
    /// <param name="handlers">处理器集合，按注册顺序传入</param>
    public ChatHandlerChain(IEnumerable<IChatHandler> handlers)
    {
        foreach (var h in handlers)
            _handlers.Add(h);
    }

    #endregion

    #region 修改方法

    /// <summary>追加一个处理器到链末尾</summary>
    /// <param name="handler">处理器实例</param>
    public void Add(IChatHandler handler)
    {
        lock (_lock)
        {
            _handlers.Add(handler);
            Invalidate();
        }
    }

    /// <summary>移除链中所有 <typeparamref name="THandler"/> 类型的处理器</summary>
    /// <typeparam name="THandler">要移除的处理器类型</typeparam>
    public void Remove<THandler>() where THandler : IChatHandler
    {
        lock (_lock)
        {
            var removed = false;
            for (var i = _handlers.Count - 1; i >= 0; i--)
            {
                if (_handlers[i] is THandler)
                {
                    _handlers.RemoveAt(i);
                    removed = true;
                }
            }
            if (removed) Invalidate();
        }
    }

    /// <summary>将链中第一个 <typeparamref name="TOld"/> 类型的处理器替换为 <paramref name="newHandler"/>。
    /// 若链中不存在 <typeparamref name="TOld"/>，则将 <paramref name="newHandler"/> 追加到末尾</summary>
    /// <typeparam name="TOld">要替换的处理器类型</typeparam>
    /// <param name="newHandler">新处理器实例</param>
    public void Replace<TOld>(IChatHandler newHandler) where TOld : IChatHandler
    {
        lock (_lock)
        {
            for (var i = 0; i < _handlers.Count; i++)
            {
                if (_handlers[i] is TOld)
                {
                    _handlers[i] = newHandler;
                    Invalidate();
                    return;
                }
            }
            // 未找到则追加
            _handlers.Add(newHandler);
            Invalidate();
        }
    }

    #endregion

    #region 内部构建

    /// <summary>使三个缓存视图全部失效，下次访问时重建</summary>
    private void Invalidate()
    {
        _beforeHandlers = null;
        _afterHandlers = null;
        _interceptors = null;
    }

    /// <summary>按能力过滤并排序，返回只读列表</summary>
    /// <param name="capability">目标能力标志（Before 或 After）</param>
    /// <param name="isBefore">true = 读取 Before 槽值；false = 读取 After 槽值</param>
    /// <returns>已排序的处理器只读列表</returns>
    private IReadOnlyList<IChatHandler> BuildSorted(ChatHandlerCapabilities capability, Boolean isBefore)
    {
        List<IChatHandler> snapshot;
        lock (_lock) snapshot = [.. _handlers];

        if (snapshot.Count == 0) return [];

        // 为每个处理器计算有效排序值
        var indexed = new List<(IChatHandler Handler, Int32 EffOrder, Int32 RegIdx)>(snapshot.Count);
        for (var i = 0; i < snapshot.Count; i++)
        {
            var h = snapshot[i];
            if (!h.Capabilities.HasFlag(capability)) continue;

            var raw = ReadOrder(h, isBefore);
            var eff = raw > 0 ? raw : 1000 + i * 100;
            indexed.Add((h, eff, i));
        }

        // 按有效排序值升序，值相同时按注册序稳定排列
        indexed.Sort(static (a, b) =>
        {
            var cmp = a.EffOrder.CompareTo(b.EffOrder);
            return cmp != 0 ? cmp : a.RegIdx.CompareTo(b.RegIdx);
        });

        return indexed.Select(static x => x.Handler).ToList().AsReadOnly();
    }

    /// <summary>按 Interceptor 能力过滤，保持注册顺序（洋葱链由调用方倒序包裹）</summary>
    /// <returns>已过滤的处理器只读列表</returns>
    private IReadOnlyList<IChatHandler> BuildInterceptors()
    {
        List<IChatHandler> snapshot;
        lock (_lock) snapshot = [.. _handlers];

        return snapshot.Where(h => h.Capabilities.HasFlag(ChatHandlerCapabilities.Interceptor)).ToList().AsReadOnly();
    }

    /// <summary>从处理器类型的 <see cref="ChatHandlerOrderAttribute"/> 读取排序值</summary>
    /// <param name="handler">处理器实例</param>
    /// <param name="isBefore">true = 读 Before 值；false = 读 After 值</param>
    /// <returns>原始排序值；未标注时返回 0</returns>
    private static Int32 ReadOrder(IChatHandler handler, Boolean isBefore)
    {
        var attr = handler.GetType().GetCustomAttribute<ChatHandlerOrderAttribute>(inherit: true);
        if (attr == null) return 0;
        return isBefore ? attr.Before : attr.After;
    }

    /// <summary>获取处理器视图缓存，锁内双检（A-32：原 ??= 写入无锁，读线程构建期间 Invalidate 置 null 会导致旧列表写回后永久过期）</summary>
    /// <param name="cache">缓存字段引用</param>
    /// <param name="capability">目标能力标志</param>
    /// <param name="isBefore">true = Before 视图；false = After/Interceptor 视图</param>
    /// <returns>缓存或新构建的只读列表</returns>
    private IReadOnlyList<IChatHandler> GetHandlers(ref IReadOnlyList<IChatHandler>? cache, ChatHandlerCapabilities capability, Boolean isBefore)
    {
        var value = cache;
        if (value != null) return value;

        lock (_lock)
        {
            // 双检：等待锁期间可能已被其他线程构建
            if (cache == null)
            {
                cache = capability == ChatHandlerCapabilities.Interceptor
                    ? BuildInterceptors()
                    : BuildSorted(capability, isBefore);
            }
            return cache;
        }
    }

    #endregion

    #region 工厂方法

    /// <summary>根据来源与链模式从全量 Handler 集合中构建适合当前渠道的处理器链</summary>
    /// <param name="handlers">DI 解析的全量 <see cref="IChatHandler"/> 集合</param>
    /// <param name="source">当前消息流来源（Web / Gateway / Channel）；<see cref="ChatFlowSource.All"/> 表示不按来源过滤</param>
    /// <param name="fullChain">true = 完整链（保留所有 <see cref="ChatHandlerTier.Full"/> Handler）；
    /// false = 精简链（仅保留 <see cref="ChatHandlerTier.Core"/> Handler）</param>
    /// <param name="includeOptional">是否包含可选插件。false 时只保留 <see cref="ChatPluginAttribute.Mandatory"/> 标记的处理器</param>
    /// <returns>已按来源和层级过滤的新 <see cref="ChatHandlerChain"/> 实例</returns>
    /// <remarks>
    /// <para><b>过滤规则：</b></para>
    /// <list type="bullet">
    ///   <item>未实现 <see cref="IChatHandlerScope"/> 的 Handler → 视为 All + Full，始终进入完整链，精简链下剔除</item>
    ///   <item>实现了接口但 <see cref="IChatHandlerScope.SupportedSources"/> 不含当前 <paramref name="source"/> → 剔除</item>
    ///   <item>来源匹配且 <see cref="IChatHandlerScope.Tier"/> == Core → 始终保留</item>
    ///   <item>来源匹配且 Tier == Full 且 <paramref name="fullChain"/> == false → 剔除</item>
    /// </list>
    /// </remarks>
    public static ChatHandlerChain BuildFor(IEnumerable<IChatHandler> handlers, ChatFlowSource source, Boolean fullChain, Boolean includeOptional = true)
    {
        var sourceHandlers = includeOptional ? handlers : handlers.Where(IsMandatory);
        var filtered = sourceHandlers.Where(h =>
        {
            if (h is not IChatHandlerScope scope)
            {
                // 未声明范围：视为 All + Full；精简链下剔除，完整链下保留
                return fullChain;
            }

            // 来源不匹配：直接剔除。All 表示不按来源过滤
            if (source != ChatFlowSource.All && !scope.SupportedSources.HasFlag(source)) return false;

            // Core 级别：无论完整/精简链均保留
            if (scope.Tier == ChatHandlerTier.Core) return true;

            // Full 级别：仅完整链保留
            return fullChain;
        });

        return new ChatHandlerChain(filtered);
    }

    #endregion
}
