using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using NewLife;
using NewLife.AI.Tools;
using NewLife.Log;
using NewLife.Serialization;

namespace NewLife.ChatAI.Tools;

/// <summary>HTTP自定义工具执行器。调用外部WebAPI，负责占位替换、令牌注入、出站安全与结果归一</summary>
/// <remarks>
/// 占位语法：<c>{{name}}</c> 取模型参数，<c>{{auth}}</c> 取所属连接器的认证令牌。
/// 替换值按上下文转义（URL/JSON/请求头），模型无法通过参数值改变请求结构。
/// </remarks>
/// <param name="log">日志</param>
/// <param name="httpClientFactory">HTTP客户端工厂，为空时使用临时HttpClient</param>
public class HttpToolExecutor(ILog log, IHttpClientFactory? httpClientFactory = null)
{
    private static readonly Regex _placeholder = new(@"\{\{\s*([A-Za-z_]\w*)\s*\}\}", RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    /// <summary>执行HTTP工具</summary>
    /// <param name="tool">工具定义</param>
    /// <param name="argumentsJson">模型传入的参数JSON</param>
    /// <param name="safety">可选的URL安全校验器</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>格式化后的结果文本</returns>
    public async Task<String> ExecuteAsync(CustomTool tool, String? argumentsJson, IUrlSafetyValidator? safety = null, CancellationToken cancellationToken = default)
    {
        if (tool == null) throw new ArgumentNullException(nameof(tool));

        var op = CustomToolOperation.ParseHttp(tool.Operation);
        var args = SqlToolExecutor.ParseArguments(argumentsJson);

        var connector = HttpConnector.FindById(tool.ConnectorId);
        if (connector == null)
            throw new InvalidOperationException(Localization.Translate("HTTP connector #{0} does not exist; check the connector configuration", tool.ConnectorId));
        if (!connector.Enable)
            throw new InvalidOperationException(Localization.Translate("HTTP connector [{0}] is disabled", connector.Name));

        var authToken = SecretProtector.Unprotect(connector.AuthToken);

        var url = BuildUrl(connector.BaseUrl, op.Path);
        var uri = new Uri(url, UriKind.Absolute);

        // 出站安全：内置SSRF防护 + 可选的数据库策略
        if (connector.NetworkPolicy)
        {
            if (ToolHelper.IsSsrfRisk(uri.Host))
                throw new InvalidOperationException(Localization.Translate("Access to internal/loopback address {0} is denied", uri.Host));

            if (safety != null)
            {
                var (allowed, reason) = safety.ValidateUrl(uri.ToString());
                if (!allowed) throw new InvalidOperationException(reason ?? Localization.Translate("URL is denied by the security policy"));
            }
        }

        // 路径与查询参数替换
        var path = Substitute(op.Path, args, EscapeMode.Url, authToken);
        var query = new Dictionary<String, String>();
        if (op.QueryParams != null)
        {
            foreach (var kv in op.QueryParams)
                query[kv.Key] = Substitute(kv.Value, args, EscapeMode.Url, authToken);
        }

        var finalUrl = BuildUrl(connector.BaseUrl, path);
        if (query.Count > 0)
        {
            var queryText = String.Join('&', query.Select(e => $"{Uri.EscapeDataString(e.Key)}={e.Value}"));
            finalUrl += (finalUrl.Contains('?') ? "&" : "?") + queryText;
        }

        // 最终地址同样要复查（参数可能改变主机以外的部分，但路径注入需要防范）
        var finalUri = new Uri(finalUrl, UriKind.Absolute);
        if (connector.NetworkPolicy && !finalUri.Host.EqualIgnoreCase(uri.Host))
            throw new InvalidOperationException(Localization.Translate("URL host changed after parameter substitution, request denied"));

        var request = new HttpRequestMessage(new HttpMethod(op.Method!), finalUrl);

        // 请求头：连接器公共头 + 工具专属头 + 认证头
        var headers = new Dictionary<String, String>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in ParseHeaders(connector.Headers))
            headers[kv.Key] = Substitute(kv.Value, args, EscapeMode.Header, authToken);
        if (op.Headers != null)
        {
            foreach (var kv in op.Headers)
                headers[kv.Key] = Substitute(kv.Value, args, EscapeMode.Header, authToken);
        }
        ApplyAuth(headers, connector, authToken);

        foreach (var kv in headers)
        {
            if (kv.Key.EqualIgnoreCase("Content-Type")) continue;
            request.Headers.TryAddWithoutValidation(kv.Key, kv.Value);
        }

        // 请求体
        if (!op.BodyTemplate.IsNullOrEmpty() && op.Method is not ("GET" or "DELETE"))
        {
            var body = Substitute(op.BodyTemplate!, args, EscapeMode.Json, authToken);
            request.Content = new StringContent(body, Encoding.UTF8, op.ContentType ?? "application/json");
        }
        else if (headers.TryGetValue("Content-Type", out var ct) && request.Content == null && op.Method is not ("GET" or "DELETE"))
        {
            request.Content = new StringContent("", Encoding.UTF8, ct);
        }

        var timeout = connector.Timeout > 0 ? connector.Timeout : 15;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(timeout));

        var client = httpClientFactory?.CreateClient() ?? new HttpClient();
        var sw = Stopwatch.StartNew();
        try
        {
            using var response = await client.SendAsync(request, cts.Token).ConfigureAwait(false);
            var content = await response.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
            sw.Stop();

            log.Info("[CustomTool:{0}] {1} {2} -> {3} in {4}ms", tool.Name, op.Method, MaskUrl(finalUrl), (Int32)response.StatusCode, sw.ElapsedMilliseconds);

            if (!response.IsSuccessStatusCode)
            {
                var snippet = content.IsNullOrEmpty() ? "" : content.Length > 500 ? content[..500] + "..." : content;
                throw new InvalidOperationException(Localization.Translate("External service returned {0}: {1}", (Int32)response.StatusCode, snippet));
            }

            return ToolResultFormatter.FromJson(content, op.ResultPath, op.MaxChars);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            log.Error("[CustomTool:{0}] HTTP request timed out after {1}s", tool.Name, timeout);
            throw new InvalidOperationException(Localization.Translate("External service timed out after {0} seconds", timeout));
        }
        finally
        {
            sw.Stop();
            request.Dispose();
            if (httpClientFactory == null) client.Dispose();
        }
    }

    #region 辅助
    private enum EscapeMode
    {
        Url,
        Json,
        Header,
    }

    private static String BuildUrl(String? baseUrl, String? path)
    {
        if (baseUrl.IsNullOrWhiteSpace()) throw new InvalidOperationException(Localization.Translate("Connector BaseUrl is empty"));

        var bas = baseUrl!.Trim();
        if (path.IsNullOrWhiteSpace()) return bas;

        return bas.TrimEnd('/') + "/" + path.TrimStart('/');
    }

    private static IDictionary<String, String> ParseHeaders(String? json)
    {
        if (json.IsNullOrWhiteSpace()) return new Dictionary<String, String>();

        try
        {
            return json.ToJsonEntity<Dictionary<String, String>>() ?? [];
        }
        catch
        {
            return new Dictionary<String, String>();
        }
    }

    private static void ApplyAuth(IDictionary<String, String> headers, HttpConnector connector, String? token)
    {
        var type = connector.AuthType?.Trim();
        if (type.IsNullOrEmpty() || type.EqualIgnoreCase("None")) return;

        if (token.IsNullOrEmpty()) return;

        if (type.EqualIgnoreCase("Bearer"))
            headers["Authorization"] = "Bearer " + token;
        else if (type.EqualIgnoreCase("ApiKey"))
            headers["X-Api-Key"] = token;
        else if (type.EqualIgnoreCase("Basic"))
            headers["Authorization"] = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(token));
    }

    private static String Substitute(String? template, IDictionary<String, Object?> args, EscapeMode mode, String? authToken)
    {
        if (template.IsNullOrEmpty()) return "";

        var text = _placeholder.Replace(template, m =>
        {
            var name = m.Groups[1].Value;

            String? raw;
            if (name.EqualIgnoreCase("auth"))
            {
                if (authToken.IsNullOrEmpty())
                    throw new InvalidOperationException(Localization.Translate("Connector authentication token is not configured"));

                raw = authToken;
            }
            else if (args.TryGetValue(name, out var value))
                raw = value?.ToString();
            else
                throw new InvalidOperationException(Localization.Translate("Missing required parameter [{0}]", name));

            if (raw == null)
                throw new InvalidOperationException(Localization.Translate("Missing required parameter [{0}]", name));

            return Escape(raw, mode);
        });

        // 旧版 {{secret:name}} 等无法识别的占位不能原样发出去，直接报错便于发现配置问题
        if (text.Contains("{{"))
            throw new InvalidOperationException(Localization.Translate("Unrecognized placeholder in template; only parameter names and auth are supported"));

        return text;
    }

    private static String Escape(String value, EscapeMode mode) => mode switch
    {
        EscapeMode.Url => Uri.EscapeDataString(value),
        EscapeMode.Json => EscapeJson(value),
        _ => value.Replace("\r", "").Replace("\n", ""),
    };

    private static String EscapeJson(String value)
    {
        var sb = new StringBuilder(value.Length + 8);
        foreach (var ch in value)
        {
            switch (ch)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (ch < ' ') sb.Append("\\u").Append(((Int32)ch).ToString("x4"));
                    else sb.Append(ch);
                    break;
            }
        }

        return sb.ToString();
    }

    /// <summary>日志用URL，去掉查询串，避免密钥泄露</summary>
    private static String MaskUrl(String url)
    {
        var idx = url.IndexOf('?');
        return idx > 0 ? url[..idx] + "?..." : url;
    }
    #endregion
}
