using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using NewLife.AI.ModelContextProtocol;
using NewLife.AI.Tools;
using NewLife.Log;
using NewLife.Serialization;

namespace NewLife.ChatAI.Tools;

/// <summary>MCP 客户端服务。连接远程 MCP Server，发现工具并执行工具调用。实现 <see cref="IToolProvider"/> 以供 <c>ToolChatClient</c> 直接集成</summary>
/// <remarks>
/// 传输仅支持 Streamable HTTP（配置为 Http）：会协商 JSON/SSE 响应、保存并回传 Mcp-Session-Id，并完成 initialize/initialized 握手。
/// Sse/Stdio 配置会在发现或调用前明确抛错，不再静默按 JSON POST 发送。
/// 多个服务出现同名工具时，对外名称改用 <c>mcp_{ServerId}__{原始工具名}</c>；唯一工具名保持原名。
/// </remarks>
/// <remarks>实例化 MCP 客户端服务</remarks>
/// <param name="log">日志</param>
/// <param name="httpClientFactory">HTTP 客户端工厂。提供命名客户端，handler 生命周期由工厂管理</param>
/// <param name="chatSetting">AI 对话配置（读取 EnableMcp / EnableFunctionCalling 控制工具可见性）</param>
public class McpClientService(ILog log, IHttpClientFactory httpClientFactory, IChatSetting chatSetting) : IToolProvider
{
    #region 测试挂钩
    /// <summary>配置查找器。测试可注入内存配置，避免依赖数据库</summary>
    internal Func<Int32, McpServerConfig?>? ConfigFinder { get; set; }

    /// <summary>配置列表加载器。测试可注入内存配置</summary>
    internal Func<IList<McpServerConfig>>? ConfigsLoader { get; set; }

    /// <summary>配置保存器。测试可注入无落库动作</summary>
    internal Action<McpServerConfig>? ConfigSaver { get; set; }
    #endregion

    #region 缓存
    private IList<McpToolInfo>? _allToolsCache;
    private Int64 _allToolsCacheExpiry;
    /// <summary>GetAllTools 结果缓存 TTL（毫秒）。McpServerConfig 实体缓存兜底，此处再缓存反序列化后的 McpToolInfo 列表</summary>
    private const Int64 AllToolsCacheTtlMs = 30_000;
    #endregion

    #region 会话
    private sealed class SessionState
    {
        public readonly SemaphoreSlim Gate = new(1, 1);
        public String? Endpoint;
        public String? SessionId;
        public String? ProtocolVersion;
        public Boolean Initialized;
    }

    private sealed record SessionSnapshot(String? SessionId, String? ProtocolVersion);

    private sealed class McpSessionExpiredException : Exception;

    /// <summary>每个 MCP 服务的 Streamable HTTP 会话。initialize 后保存 Mcp-Session-Id 与协议版本</summary>
    private readonly ConcurrentDictionary<Int32, SessionState> _sessions = new();

    private Int32 _requestIdSeed;
    #endregion

    #region 工具发现
    /// <summary>发现指定 MCP Server 的可用工具列表，并更新到数据库</summary>
    /// <param name="serverId">MCP 服务配置编号</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>发现的工具列表</returns>
    public async Task<IList<ToolDefinition>> DiscoverToolsAsync(Int32 serverId, CancellationToken cancellationToken = default)
    {
        var config = FindConfig(serverId);
        if (config == null) throw new ArgumentException(Localization.Translate("MCP server configuration {0} does not exist", serverId));

        if (!config.Enable) throw new InvalidOperationException(Localization.Translate("MCP server '{0}' is not enabled", config.Name));
        EnsureSupportedTransport(config);

        // 发送 tools/list 请求
        // SendRequestAsync 会在首次请求前完成 initialize + notifications/initialized，并保存会话
        var request = new JsonRpcRequest("2.0", "tools/list", null, NextRequestId());
        var response = await SendRequestAsync(config, request, cancellationToken).ConfigureAwait(false);

        if (response.Error != null)
        {
            var error = response.Error.ToJson().ToJsonEntity<JsonRpcError>();
            throw new InvalidOperationException(Localization.Translate("Tool discovery failed: {0}", error?.Message));
        }

        // 解析工具列表
        var result = response.Result?.ToJson().ToJsonEntity<ToolListResult>();
        var tools = result?.Tools ?? [];

        // 更新数据库
        config.AvailableTools = tools.ToJson();
        SaveConfig(config);
        _allToolsCache = null;
        _allToolsCacheExpiry = 0;

        log?.Info("MCP Server '{0}' discovered {1} tools", config.Name, tools.Count);

        return tools;
    }

    /// <summary>获取所有已启用 MCP Server 的工具列表（带 30 s 缓存）</summary>
    /// <remarks>发生重名时 <see cref="McpToolInfo.Name"/> 是带稳定服务前缀的对外名称，<see cref="McpToolInfo.OriginalName"/> 保留远端原始名</remarks>
    /// <returns>工具列表，包含服务名称</returns>
    public IList<McpToolInfo> GetAllTools()
    {
        var now = Runtime.TickCount64;
        if (_allToolsCache != null && now < _allToolsCacheExpiry) return _allToolsCache;

        var list = BuildAllTools();
        _allToolsCache = list;
        _allToolsCacheExpiry = now + AllToolsCacheTtlMs;
        return list;
    }

    /// <summary>遍历已启用 MCP Server，反序列化工具清单，构建 <see cref="McpToolInfo"/> 列表</summary>
    private List<McpToolInfo> BuildAllTools()
    {
        var list = new List<McpToolInfo>();
        var servers = LoadConfigs();

        foreach (var server in servers)
        {
            if (!server.Enable) continue;
            if (server.AvailableTools.IsNullOrEmpty()) continue;

            var tools = server.AvailableTools.ToJsonEntity<IList<ToolDefinition>>();
            if (tools == null) continue;

            // 解析禁用工具列表（逗号分隔，支持 * 通配）
            var disabled = ParseDisabledPatterns(server.DisabledTools);

            foreach (var tool in tools)
            {
                if (IsToolDisabled(tool.Name, disabled)) continue;

                list.Add(new McpToolInfo
                {
                    ServerId = server.Id,
                    ServerName = server.Name,
                    Name = tool.Name,
                    Description = tool.Description,
                    InputSchema = tool.InputSchema,
                });
            }
        }

        ResolveToolNames(list);
        return list;
    }

    /// <summary>解析禁用工具字符串为匹配模式列表。逗号分隔，每项支持 * 前缀通配</summary>
    /// <param name="disabledTools">逗号分隔的禁用工具名列表，如 "dangerous_tool,search_*"</param>
    /// <returns>禁用匹配模式列表；空数组表示无禁用</returns>
    private static String[] ParseDisabledPatterns(String? disabledTools)
    {
        if (disabledTools.IsNullOrWhiteSpace()) return [];

        return disabledTools
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(p => p.Length > 0)
            .ToArray();
    }

    /// <summary>判断工具名是否匹配禁用列表。支持 * 和 ? 通配符匹配</summary>
    /// <param name="toolName">工具名</param>
    /// <param name="patterns">禁用匹配模式列表</param>
    /// <returns>true 表示该工具应被禁用</returns>
    private static Boolean IsToolDisabled(String toolName, String[] patterns)
    {
        if (patterns.Length == 0) return false;

        foreach (var pattern in patterns)
        {
            if (pattern.IsMatch(toolName, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    /// <summary>实现 <see cref="IToolProvider.GetTools(ISet{String}?)"/>。将已启用 MCP 工具转换为 <see cref="ChatTool"/> 列表</summary>
    /// <param name="filterNames">工具可见性过滤集合；null 返回全部已启用 MCP 工具；非 null 时因 MCP 无系统工具概念，
    /// 按契约退化为仅返回 filterNames 匹配工具（空集合返回空）</param>
    /// <returns>工具定义列表，供注入 ChatCompletionRequest.Tools</returns>
    public IList<ChatTool> GetTools(ISet<String>? filterNames = null)
    {
        // 未启用 MCP 或函数调用时，不暴露任何 MCP 工具（在访问 DB 前短路）
        if (!chatSetting.EnableMcp || !chatSetting.EnableFunctionCalling) return [];

        var mcpTools = GetAllTools();
        var tools = new List<ChatTool>(mcpTools.Count);
        foreach (var t in mcpTools)
        {
            if (filterNames != null && !filterNames.Contains(t.Name)) continue;

            tools.Add(new ChatTool
            {
                Type = "function",
                Function = new FunctionDefinition
                {
                    Name = t.Name,
                    Description = t.Description,
                    Parameters = t.InputSchema,
                },
            });
        }
        return tools;
    }

    /// <summary>根据消息内容匹配 MCP 触发词，返回应自动激活的工具名称集合</summary>
    /// <param name="content">用户消息</param>
    /// <returns>工具名称集合</returns>
    public ISet<String> MatchToolNamesByContent(String? content)
    {
        var result = new HashSet<String>(StringComparer.OrdinalIgnoreCase);

        // 未启用 MCP 时不做触发词匹配（在访问 DB 前短路）
        if (!chatSetting.EnableMcp) return result;

        // 名称冲突时以服务编号为前缀，触发词也必须返回改名后的对外名称，才能与 GetTools(filterNames) 对应
        var allTools = GetAllTools();
        var servers = LoadConfigs();
        foreach (var server in servers)
        {
            if (!server.Enable || server.AvailableTools.IsNullOrEmpty()) continue;

            var names = new List<String>();
            foreach (var tool in allTools)
            {
                if (tool.ServerId == server.Id && !tool.Name.IsNullOrEmpty()) names.Add(tool.Name);
            }
            if (names.Count == 0) continue;

            // 触发词为空：该 MCP 服务默认每轮可用
            if (server.Triggers.IsNullOrWhiteSpace() || IsTriggered(server.Triggers, content))
            {
                foreach (var name in names) result.Add(name);
            }
        }

        return result;
    }
    #endregion

    #region 工具调用
    /// <summary>直接调用指定服务的 MCP 工具。toolName 使用远端原始名称，不走对外重名映射</summary>
    /// <param name="serverId">MCP 服务编号</param>
    /// <param name="toolName">工具名称</param>
    /// <param name="arguments">调用参数</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>调用结果</returns>
    public async Task<ToolCallResult> CallToolAsync(Int32 serverId, String toolName, Dictionary<String, Object?> arguments, CancellationToken cancellationToken = default)
    {
        var config = FindConfig(serverId);
        if (config == null) throw new ArgumentException(Localization.Translate("MCP server configuration {0} does not exist", serverId));

        if (!config.Enable) throw new InvalidOperationException(Localization.Translate("MCP server '{0}' is not enabled", config.Name));
        EnsureSupportedTransport(config);

        var toolParams = new ToolCallParams(toolName, arguments, null);
        var request = new JsonRpcRequest("2.0", "tools/call", toolParams, NextRequestId());
        var response = await SendRequestAsync(config, request, cancellationToken).ConfigureAwait(false);

        if (response.Error != null)
        {
            var error = response.Error.ToJson().ToJsonEntity<JsonRpcError>();
            throw new InvalidOperationException(Localization.Translate("Tool call failed: {0}", error?.Message));
        }

        var result = response.Result?.ToJson().ToJsonEntity<ToolCallResult>();
        return result ?? new ToolCallResult([], true);
    }

    /// <summary>实现 <see cref="IToolProvider.CallToolAsync"/>。按对外工具名查找并调用，重名工具使用 mcp_{ServerId}__{原始名}</summary>
    /// <param name="toolName">工具名称</param>
    /// <param name="arguments">参数 JSON 字符串</param>
    /// <param name="context">调用上下文，可为 null</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>调用结果文本；工具未找到时抛 <see cref="KeyNotFoundException"/></returns>
    async Task<IToolResult> IToolProvider.CallToolAsync(String toolName, String? arguments, ToolCallContext? context, CancellationToken cancellationToken)
    {
        var allTools = GetAllTools();
        var tool = allTools.FirstOrDefault(t => t.Name.EqualIgnoreCase(toolName));
        if (tool == null) throw new KeyNotFoundException(Localization.Translate("MCP tool not found: '{0}'", toolName));

        var args = new Dictionary<String, Object?>();
        if (!arguments.IsNullOrEmpty())
        {
            var parsed = arguments.ToJsonEntity<Dictionary<String, Object?>>();
            if (parsed != null) args = parsed;
        }
        // 对外名称可能因多服务重名而带服务前缀；远端仍使用发现时的原始工具名
        var remoteName = tool.OriginalName.IsNullOrEmpty() ? tool.Name : tool.OriginalName!;
        var result = await CallToolAsync(tool.ServerId, remoteName, args, cancellationToken).ConfigureAwait(false);

        var content = result.Content == null
            ? String.Empty
            : String.Join("\n", result.Content.Select(c => c.Text ?? String.Empty));
        return new ToolResult(content) { IsError = result.IsError };
    }
    #endregion

    #region 辅助
    private McpServerConfig? FindConfig(Int32 id) => ConfigFinder != null ? ConfigFinder(id) : McpServerConfig.FindById(id);

    private IList<McpServerConfig> LoadConfigs() => ConfigsLoader != null ? ConfigsLoader() : McpServerConfig.FindAllWithCache();

    private void SaveConfig(McpServerConfig config)
    {
        if (ConfigSaver != null) ConfigSaver(config);
        else config.Update();
    }

    /// <summary>当前客户端只实现 Streamable HTTP。旧 Sse/Stdio 配置必须明确失败，不能静默按 HTTP POST 发送</summary>
    private static void EnsureSupportedTransport(McpServerConfig config)
    {
        if (config.TransportType != McpTransportType.Http)
            throw new InvalidOperationException(Localization.Translate("MCP transport type '{0}' is not supported by McpClientService. Only Streamable HTTP ('Http') is supported.", config.TransportType));
    }

    /// <summary>多服务同名工具加稳定前缀。单服务或未冲突时保持原名，避免破坏已有提示词与模型习惯</summary>
    private static void ResolveToolNames(List<McpToolInfo> tools)
    {
        foreach (var tool in tools)
            tool.OriginalName ??= tool.Name;

        for (var i = 0; i < 8; i++)
        {
            var duplicates = tools
                .GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1)
                .ToList();
            if (duplicates.Count == 0) break;

            var changed = false;
            foreach (var group in duplicates)
            {
                foreach (var tool in group)
                {
                    var name = $"mcp_{tool.ServerId}__{tool.OriginalName}";
                    if (String.Equals(tool.Name, name, StringComparison.Ordinal)) continue;

                    tool.Name = name;
                    changed = true;
                }
            }
            if (!changed) break;
        }
    }

    private Int32 NextRequestId() => Interlocked.Increment(ref _requestIdSeed);

    private HttpClient CreateClient()
    {
        // 使用 IHttpClientFactory 命名客户端：handler 由工厂管理，连接复用且自动刷新，避免 DNS 变更 / 连接陈旧
        var client = httpClientFactory.CreateClient("McpClient");
        client.Timeout = TimeSpan.FromSeconds(30);
        return client;
    }

    private static HttpRequestMessage BuildHttpRequest(McpServerConfig config, String json, String? sessionId, String? protocolVersion)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, config.Endpoint)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

        // 管理端保存时可能已加密，出站前必须解密后再写入认证头
        var authToken = SecretProtector.Unprotect(config.AuthToken);
        if (!authToken.IsNullOrEmpty())
        {
            if (config.AuthType.EqualIgnoreCase("Bearer"))
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authToken);
            else if (config.AuthType.EqualIgnoreCase("ApiKey"))
                request.Headers.TryAddWithoutValidation("X-Api-Key", authToken);
        }
        if (!sessionId.IsNullOrEmpty()) request.Headers.TryAddWithoutValidation("Mcp-Session-Id", sessionId);
        if (!protocolVersion.IsNullOrEmpty()) request.Headers.TryAddWithoutValidation("MCP-Protocol-Version", protocolVersion);

        return request;
    }

    private async Task<SessionSnapshot> EnsureInitializedAsync(McpServerConfig config, CancellationToken cancellationToken)
    {
        EnsureSupportedTransport(config);
        if (config.Endpoint.IsNullOrWhiteSpace())
            throw new InvalidOperationException(Localization.Translate("MCP server '{0}' has no endpoint configured", config.Name));

        var state = _sessions.GetOrAdd(config.Id, _ => new SessionState());
        await state.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!String.Equals(state.Endpoint, config.Endpoint, StringComparison.Ordinal))
            {
                state.Endpoint = config.Endpoint;
                state.SessionId = null;
                state.ProtocolVersion = null;
                state.Initialized = false;
            }
            if (!state.Initialized)
                await InitializeSessionAsync(config, state, cancellationToken).ConfigureAwait(false);

            return new SessionSnapshot(state.SessionId, state.ProtocolVersion);
        }
        finally
        {
            state.Gate.Release();
        }
    }

    private async Task InitializeSessionAsync(McpServerConfig config, SessionState state, CancellationToken cancellationToken)
    {
        var initParams = new InitializeParams("2025-06-18", new ClientInfo("NewLife.ChatAI", "1.0.0"));
        var request = new JsonRpcRequest("2.0", "initialize", initParams, NextRequestId());
        var (response, sessionId) = await PostRequestAsync(config, request, null, null, cancellationToken).ConfigureAwait(false);
        if (response.Error != null)
        {
            var error = response.Error.ToJson().ToJsonEntity<JsonRpcError>();
            throw new InvalidOperationException(Localization.Translate("MCP initialization failed: {0}", error?.Message));
        }

        var result = response.Result?.ToJson().ToJsonEntity<InitializeResult>();
        state.SessionId = sessionId;
        state.ProtocolVersion = result?.ProtocolVersion.IsNullOrEmpty() == false ? result.ProtocolVersion : "2025-06-18";
        state.Endpoint = config.Endpoint;

        // initialize 结果之后必须发送 initialized 通知，服务端才进入正常请求阶段
        await PostNotificationAsync(config, "notifications/initialized", state.SessionId, state.ProtocolVersion, cancellationToken).ConfigureAwait(false);
        state.Initialized = true;
    }

    private async Task PostNotificationAsync(McpServerConfig config, String method, String? sessionId, String? protocolVersion, CancellationToken cancellationToken)
    {
        // 通知不能带 id 字段；JsonRpcRequest 的 nullValue=true 会输出 "id":null，故单独构造
        var json = new { jsonrpc = "2.0", method }.ToJson(false, true, true);
        var client = CreateClient();
        using var request = BuildHttpRequest(config, json, sessionId, protocolVersion);
        using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
    }

    private static String? ReadSessionId(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("Mcp-Session-Id", out var values)) return null;

        foreach (var value in values)
        {
            if (!value.IsNullOrWhiteSpace()) return value.Trim();
        }
        return null;
    }

    private async Task<JsonRpcResponse> SendRequestAsync(McpServerConfig config, JsonRpcRequest request, CancellationToken cancellationToken)
    {
        EnsureSupportedTransport(config);
        for (var attempt = 0; ; attempt++)
        {
            var session = await EnsureInitializedAsync(config, cancellationToken).ConfigureAwait(false);
            try
            {
                var (response, _) = await PostRequestAsync(config, request, session.SessionId, session.ProtocolVersion, cancellationToken).ConfigureAwait(false);
                return response;
            }
            catch (McpSessionExpiredException) when (attempt == 0)
            {
                // 服务端会话过期后重新 initialize 并重试一次当前请求
                await InvalidateSessionAsync(config, session, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task InvalidateSessionAsync(McpServerConfig config, SessionSnapshot session, CancellationToken cancellationToken)
    {
        if (!_sessions.TryGetValue(config.Id, out var state)) return;

        await state.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!String.Equals(state.SessionId, session.SessionId, StringComparison.Ordinal)) return;

            state.SessionId = null;
            state.ProtocolVersion = null;
            state.Initialized = false;
        }
        finally
        {
            state.Gate.Release();
        }
    }

    private async Task<(JsonRpcResponse Response, String? SessionId)> PostRequestAsync(
        McpServerConfig config, JsonRpcRequest request, String? sessionId, String? protocolVersion, CancellationToken cancellationToken)
    {
        var client = CreateClient();
        var json = request.ToJson(false, true, true);
        using var httpRequest = BuildHttpRequest(config, json, sessionId, protocolVersion);
        using var httpResponse = await client.SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (httpResponse.StatusCode == HttpStatusCode.NotFound) throw new McpSessionExpiredException();

        httpResponse.EnsureSuccessStatusCode();

        var responseSessionId = ReadSessionId(httpResponse);
        var mediaType = httpResponse.Content.Headers.ContentType?.MediaType;
        JsonRpcResponse? response;
        if (String.Equals(mediaType, "text/event-stream", StringComparison.OrdinalIgnoreCase))
        {
            response = await ReadSseResponseAsync(httpResponse.Content, request.Id, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            var body = await httpResponse.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            response = body.IsNullOrEmpty() ? null : body.ToJsonEntity<JsonRpcResponse>();
        }

        if (response == null)
            throw new InvalidOperationException(Localization.Translate("MCP server returned an invalid JSON-RPC response"));

        return (response, responseSessionId);
    }

    /// <summary>读取 Streamable HTTP 的 SSE 响应，跳过进度等通知并返回与请求编号匹配的 JSON-RPC 响应</summary>
    private static async Task<JsonRpcResponse?> ReadSseResponseAsync(HttpContent content, Int32? expectedId, CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var data = new StringBuilder();
        while (true)
        {
            var line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            if (line == null || line.Length == 0)
            {
                if (data.Length > 0)
                {
                    var json = data.ToString().TrimEnd('\n');
                    data.Clear();
                    var response = json.ToJsonEntity<JsonRpcResponse>();
                    if (response != null && (expectedId == null || response.Id == expectedId)) return response;
                }
                if (line == null) break;
                continue;
            }

            if (line[0] == ':' || !line.StartsWith("data:", StringComparison.Ordinal)) continue;

            var value = line.Length > 5 ? line[5..] : String.Empty;
            if (value.StartsWith(' ')) value = value[1..];
            data.Append(value).Append('\n');
        }

        return null;
    }

    private static Boolean IsTriggered(String triggers, String? content) => TriggerMatcher.IsMatched(content, triggers);
    #endregion
}

/// <summary>MCP 工具信息。包含工具所属的 MCP Server 信息</summary>
public class McpToolInfo
{
    /// <summary>MCP 服务编号</summary>
    public Int32 ServerId { get; set; }

    /// <summary>MCP 服务名称</summary>
    public String ServerName { get; set; } = null!;

    /// <summary>对外工具名称。多服务重名时为 <c>mcp_{ServerId}__{OriginalName}</c>，否则保持原工具名</summary>
    public String Name { get; set; } = null!;

    /// <summary>远端原始工具名。单服务或未冲突时通常与 <see cref="Name"/> 相同</summary>
    public String? OriginalName { get; set; }

    /// <summary>工具描述</summary>
    public String? Description { get; set; }

    /// <summary>输入参数 Schema</summary>
    public Object? InputSchema { get; set; }
}
