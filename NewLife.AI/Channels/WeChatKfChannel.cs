using System.Collections.Concurrent;
using System.Runtime.Serialization;
using System.Text;
using NewLife.Log;
using NewLife.Serialization;

namespace NewLife.AI.Channels;

/// <summary>微信客服消息渠道。对接微信客服 API 实现消息收发</summary>
/// <remarks>
/// 微信客服（WeChat Customer Service / KF）是微信生态中独立的客服消息系统，
/// 与公众号/服务号使用不同的 API 体系和权限管理。
/// 
/// 配置格式：
/// - target: {corpId}:{OpenId}，内部用户 external_userid
/// - AppKey: 企业微信 corpid
/// - Secret/AppSecret: 微信客服 corpsecret
/// - OpenKfId: 客服账号 ID（必填）
/// 
/// 微信客服 API 文档：https://developer.work.weixin.qq.com/document/path/94669
/// </remarks>
public class WeChatKfChannel : IMessageChannel, ILogFeature
{
    #region 属性
    /// <summary>渠道类型</summary>
    public String ChannelType => "WeChatKF";

    /// <summary>日志</summary>
    public ILog Log { get; set; } = Logger.Null;

    /// <summary>客服 Secret。由外部配置注入（如渠道管理配置），发送前必须设置，否则无法获取 access_token</summary>
    public String? AppSecret { get; set; }

    /// <summary>微信客服账号 ID（open_kfid）</summary>
    public String? OpenKfId { get; set; }

    /// <summary>企业微信 API 基地址。测试可指向本地 HTTP 桩</summary>
    internal String ApiBaseUrl { get; set; } = "https://qyapi.weixin.qq.com";

    private readonly ConcurrentDictionary<String, HttpClient> _clients = new();

    // token 缓存：key=corpid, value=(Token, ExpireTime)
    private static readonly ConcurrentDictionary<String, TokenCache> _tokenCache = new();

    private sealed class TokenCache
    {
        public String? Token { get; set; }
        public DateTime ExpireTime { get; set; }
        public Boolean IsValid => Token != null && DateTime.UtcNow < ExpireTime;
    }
    #endregion

    private HttpClient GetClient(String baseUrl)
        => _clients.GetOrAdd(baseUrl, _ => new HttpClient { Timeout = TimeSpan.FromSeconds(30) });

    /// <summary>获取 access_token（带缓存）</summary>
    /// <param name="appId">企业微信 corpid</param>
    /// <param name="secret">Secret</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>access_token，获取失败时返回 null</returns>
    private async Task<String?> GetAccessTokenAsync(String appId, String secret, CancellationToken cancellationToken)
    {
        if (_tokenCache.TryGetValue(appId, out var cache) && cache.IsValid)
            return cache.Token;

        var baseUrl = ApiBaseUrl.TrimEnd('/');
        var client = GetClient(baseUrl);
        try
        {
            var url = $"{baseUrl}/cgi-bin/gettoken?corpid={Uri.EscapeDataString(appId)}&corpsecret={Uri.EscapeDataString(secret)}";
            using var response = await client.GetAsync(url, cancellationToken).ConfigureAwait(false);
#if NET5_0_OR_GREATER
            var result = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
#else
            var result = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
#endif
            if (!response.IsSuccessStatusCode)
            {
                Log.Error("WeChat Kf token request failed: HTTP {0} - {1}", (Int32)response.StatusCode, result);
                return null;
            }
            if (result.IsNullOrWhiteSpace()) return null;

            // 结构化解析 JSON 响应（A-09：原实现用字符串搜索 IndexOf 脆弱易错）
            var token = result.ToJsonEntity<WxTokenResponse>();
            if (token == null || token.Errcode != 0 || token.AccessToken.IsNullOrWhiteSpace())
            {
                Log.Error("WeChat Kf access_token request failed: {0}", result);
                return null;
            }

            // 微信 token 有效期为 7200 秒，缓存提前 200 秒刷新
            var expiresIn = token.ExpiresIn > 0 ? token.ExpiresIn - 200 : 7000;
            _tokenCache[appId] = new TokenCache
            {
                Token = token.AccessToken,
                ExpireTime = DateTime.UtcNow.AddSeconds(expiresIn > 0 ? expiresIn : 7000),
            };

            return token.AccessToken;
        }
        catch (Exception ex)
        {
            Log.Error("WeChat Kf access_token request error: {0}", ex.Message);
            return null;
        }
    }

    /// <summary>微信 access_token 接口响应</summary>
    private class WxTokenResponse
    {
        /// <summary>访问令牌</summary>
        [DataMember(Name = "access_token")]
        public String? AccessToken { get; set; }

        /// <summary>有效期（秒）</summary>
        [DataMember(Name = "expires_in")]
        public Int32 ExpiresIn { get; set; }

        /// <summary>返回码</summary>
        [DataMember(Name = "errcode")]
        public Int32 Errcode { get; set; }

        /// <summary>错误信息</summary>
        [DataMember(Name = "errmsg")]
        public String? Errmsg { get; set; }
    }

    /// <summary>微信客服发送消息接口响应</summary>
    private class WxSendResponse
    {
        /// <summary>返回码。0 表示成功</summary>
        [DataMember(Name = "errcode")]
        public Int32 Errcode { get; set; }

        /// <summary>错误信息</summary>
        [DataMember(Name = "errmsg")]
        public String? Errmsg { get; set; }
    }

    /// <summary>发送消息到微信客服用户</summary>
    /// <param name="target">目标。内部用户 OpenId（格式：{corpId}:{OpenId}）</param>
    /// <param name="content">消息内容（支持文本格式）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>是否发送成功</returns>
    public async Task<Boolean> SendMessageAsync(String target, String content, CancellationToken cancellationToken = default)
    {
        if (String.IsNullOrWhiteSpace(target)) throw new ArgumentNullException(nameof(target));

        // target 格式：{corpId}:{OpenId}
        var parts = target.Split(new[] { ':' }, 2);
        if (parts.Length != 2 || parts[0].IsNullOrWhiteSpace() || parts[1].IsNullOrWhiteSpace())
        {
            Log.Error("WeChat Kf send failed: invalid target '{0}'. Expected {{corpId}}:{{OpenId}}", target);
            return false;
        }
        var corpId = parts[0];
        var openId = parts[1];

        // AppSecret 由外部通过 AppSecret 属性注入（渠道管理配置），不允许硬编码空串导致必然失败
        if (AppSecret.IsNullOrWhiteSpace())
        {
            Log.Error("WeChat Kf send failed: AppSecret is not configured, access_token unavailable. Inject it via {0}.AppSecret", nameof(WeChatKfChannel));
            return false;
        }

        if (OpenKfId.IsNullOrWhiteSpace())
        {
            Log.Error("WeChat Kf send failed: OpenKfId is not configured. Inject it via {0}.OpenKfId", nameof(WeChatKfChannel));
            return false;
        }

        var token = await GetAccessTokenAsync(corpId, AppSecret!, cancellationToken).ConfigureAwait(false);
        if (token == null) return false;

        // 微信客服消息（JSON 格式）
        var payload = new
        {
            touser = openId,
            open_kfid = OpenKfId,
            msgtype = "text",
            text = new
            {
                content,
            }
        };

        var baseUrl = ApiBaseUrl.TrimEnd('/');
        var client = GetClient(baseUrl);
        try
        {
            var url = $"{baseUrl}/cgi-bin/kf/send_msg?access_token={Uri.EscapeDataString(token)}";
            var json = NewLife.Serialization.JsonHelper.ToJson(payload);
            using var requestContent = new StringContent(json, Encoding.UTF8, "application/json");
            using var response = await client.PostAsync(url, requestContent, cancellationToken).ConfigureAwait(false);
#if NET5_0_OR_GREATER
            var result = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
#else
            var result = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
#endif
            if (!response.IsSuccessStatusCode)
            {
                Log.Error("WeChat Kf send failed: HTTP {0} - {1}", (Int32)response.StatusCode, result);
                return false;
            }

            var send = result.ToJsonEntity<WxSendResponse>();
            if (send == null || send.Errcode != 0)
            {
                Log.Error("WeChat Kf send failed: {0}", result);
                return false;
            }

            Log.Debug("WeChat Kf message sent: {0}", result);
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("WeChat Kf send failed: {0}", ex.Message);
            return false;
        }
    }

    /// <summary>验证配置是否有效</summary>
    /// <param name="config">JSON 格式配置，需包含 appId 和 secret</param>
    /// <returns>是否有效</returns>
    public Task<Boolean> ValidateConfigAsync(String config)
    {
        if (String.IsNullOrWhiteSpace(config)) return Task.FromResult(false);
        return Task.FromResult(config.Contains("appId") && config.Contains("secret"));
    }
}
