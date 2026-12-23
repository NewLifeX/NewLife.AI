namespace NewLife.AI.Channels;

/// <summary>渠道插件契约。一个实现对应一种渠道类型</summary>
/// <remarks>
/// 内置渠道和外部插件使用同一套契约。宿主只认识本接口，
/// 平台差异（验签、解密、报文解析、消息格式）全部由插件自己处理。
/// </remarks>
public interface IChannelProvider
{
    /// <summary>渠道类型描述</summary>
    ChannelTypeDescriptor Descriptor { get; }

    /// <summary>发送消息</summary>
    /// <param name="context">渠道上下文（含配置）</param>
    /// <param name="message">待发送消息</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>发送结果</returns>
    Task<ChannelSendResult> SendAsync(ChannelContext context, OutboundMessage message, CancellationToken cancellationToken = default);

    /// <summary>处理平台回调。验签、解析、challenge 应答都在这里完成</summary>
    /// <param name="context">回调上下文（原始报文 + 请求头 + 查询串）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>直接应答或标准化后的入站消息</returns>
    Task<ChannelCallbackResult> HandleCallbackAsync(ChannelCallbackContext context, CancellationToken cancellationToken = default);

    /// <summary>测试连接。可以只校验凭据，也可以真实发送一条测试消息</summary>
    /// <param name="context">渠道上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>测试结果</returns>
    Task<ChannelTestResult> TestAsync(ChannelContext context, CancellationToken cancellationToken = default);

    /// <summary>校验配置。返回字段级错误，空表示通过</summary>
    /// <param name="context">渠道上下文</param>
    /// <returns>校验结果</returns>
    ChannelValidateResult Validate(ChannelContext context);
}

/// <summary>渠道实例信息。对应 MessageChannel 实体，避免抽象层依赖 XCode 实体</summary>
public sealed class ChannelInfo
{
    /// <summary>编号</summary>
    public Int32 Id { get; set; }

    /// <summary>编码。回调路由使用</summary>
    public String Code { get; set; } = "";

    /// <summary>名称</summary>
    public String Name { get; set; } = "";

    /// <summary>渠道类型</summary>
    public String ChannelType { get; set; } = "";

    /// <summary>接口地址</summary>
    public String? Endpoint { get; set; }

    /// <summary>应用标识</summary>
    public String? AppKey { get; set; }

    /// <summary>密钥。仅用于宿主内部判断渠道形态，不对外返回</summary>
    public String? Secret { get; set; }

    /// <summary>扩展配置 JSON。长连接宿主据此判断接收方式</summary>
    public String? Extra { get; set; }

    /// <summary>是否启用</summary>
    public Boolean Enable { get; set; }

    /// <summary>推送精简提示词</summary>
    public String? DigestPrompt { get; set; }
}

/// <summary>渠道上下文。配置值已把 Endpoint/AppKey/Secret 与 Extra 合并成统一字典</summary>
public sealed class ChannelContext
{
    /// <summary>渠道实例</summary>
    public ChannelInfo Channel { get; set; } = new();

    /// <summary>配置值。敏感字段已经解密并放在这里，插件可直接使用</summary>
    public IReadOnlyDictionary<String, String?> Config { get; set; } = new Dictionary<String, String?>(StringComparer.OrdinalIgnoreCase);

    /// <summary>服务提供者。插件可以按需解析日志、HttpClient 工厂等</summary>
    public IServiceProvider? Services { get; set; }

    /// <summary>读取字符串配置</summary>
    /// <param name="key">字段名</param>
    /// <param name="defaultValue">默认值</param>
    /// <returns>配置值</returns>
    public String GetString(String key, String defaultValue = "")
        => Config.TryGetValue(key, out var value) && !String.IsNullOrEmpty(value) ? value! : defaultValue;

    /// <summary>读取布尔配置</summary>
    /// <param name="key">字段名</param>
    /// <param name="defaultValue">默认值</param>
    /// <returns>配置值</returns>
    public Boolean GetBoolean(String key, Boolean defaultValue = false)
        => Config.TryGetValue(key, out var value) && Boolean.TryParse(value, out var result) ? result : defaultValue;

    /// <summary>读取整数配置</summary>
    /// <param name="key">字段名</param>
    /// <param name="defaultValue">默认值</param>
    /// <returns>配置值</returns>
    public Int32 GetInt32(String key, Int32 defaultValue = 0)
        => Config.TryGetValue(key, out var value) && Int32.TryParse(value, out var result) ? result : defaultValue;
}

/// <summary>平台回调上下文</summary>
public sealed class ChannelCallbackContext
{
    /// <summary>渠道实例</summary>
    public ChannelInfo Channel { get; set; } = new();

    /// <summary>配置值</summary>
    public IReadOnlyDictionary<String, String?> Config { get; set; } = new Dictionary<String, String?>(StringComparer.OrdinalIgnoreCase);

    /// <summary>原始请求体</summary>
    public String RawBody { get; set; } = "";

    /// <summary>请求方法</summary>
    public String Method { get; set; } = "POST";

    /// <summary>请求头。键忽略大小写</summary>
    public IReadOnlyDictionary<String, String> Headers { get; set; } = new Dictionary<String, String>(StringComparer.OrdinalIgnoreCase);

    /// <summary>查询串</summary>
    public IReadOnlyDictionary<String, String> Query { get; set; } = new Dictionary<String, String>(StringComparer.OrdinalIgnoreCase);

    /// <summary>内容类型</summary>
    public String? ContentType { get; set; }

    /// <summary>来源地址</summary>
    public String? RemoteIp { get; set; }

    /// <summary>服务提供者</summary>
    public IServiceProvider? Services { get; set; }
}

/// <summary>出站消息</summary>
public sealed class OutboundMessage
{
    /// <summary>目标。群编号、用户编号或渠道自定义目标</summary>
    public String? Target { get; set; }

    /// <summary>正文</summary>
    public String Content { get; set; } = "";

    /// <summary>内容类型。text/markdown/card/image/file</summary>
    public String ContentType { get; set; } = "text";

    /// <summary>标题。markdown/卡片使用</summary>
    public String? Title { get; set; }

    /// <summary>平台原始载荷。高级场景可选</summary>
    public String? Raw { get; set; }
}

/// <summary>回调处理结果。Reply 和 Message 二选一；开启 AcknowledgeImmediately 时两者可同时使用</summary>
public sealed class ChannelCallbackResult
{
    /// <summary>直接返回给平台的原样应答。用于 challenge、GET 验证、纯 ACK</summary>
    public ChannelHttpReply? Reply { get; set; }

    /// <summary>标准化后的入站消息。由宿主交给统一消息流处理</summary>
    public ChannelInboundMessage? Message { get; set; }

    /// <summary>立即返回 Reply 并在后台处理 Message。用于回调超时很短、必须快速应答的平台</summary>
    public Boolean AcknowledgeImmediately { get; set; }

    /// <summary>创建"直接应答"结果</summary>
    /// <param name="statusCode">状态码</param>
    /// <param name="body">响应体</param>
    /// <param name="contentType">内容类型</param>
    /// <returns>回调结果</returns>
    public static ChannelCallbackResult FromReply(Int32 statusCode = 200, String? body = null, String? contentType = null)
        => new() { Reply = new ChannelHttpReply { StatusCode = statusCode, Body = body, ContentType = contentType } };

    /// <summary>创建"转交消息流"结果</summary>
    /// <param name="message">入站消息</param>
    /// <param name="acknowledgeImmediately">是否先应答再异步处理。为 true 时可同时传 reply</param>
    /// <param name="reply">立即返回给平台的原样应答</param>
    /// <returns>回调结果</returns>
    public static ChannelCallbackResult FromMessage(ChannelInboundMessage message, Boolean acknowledgeImmediately = false, ChannelHttpReply? reply = null)
        => new() { Message = message, AcknowledgeImmediately = acknowledgeImmediately, Reply = reply };
}

/// <summary>平台原样应答</summary>
public sealed class ChannelHttpReply
{
    /// <summary>状态码</summary>
    public Int32 StatusCode { get; set; } = 200;

    /// <summary>响应体</summary>
    public String? Body { get; set; }

    /// <summary>内容类型</summary>
    public String? ContentType { get; set; }
}

/// <summary>标准化入站消息</summary>
public sealed class ChannelInboundMessage
{
    /// <summary>发送者标识。用于白名单与会话隔离</summary>
    public String Sender { get; set; } = "";

    /// <summary>消息正文</summary>
    public String Content { get; set; } = "";

    /// <summary>回复目标。为空时使用发送者</summary>
    public String? Target { get; set; }

    /// <summary>会话标题。群聊可填群名</summary>
    public String? ConversationTitle { get; set; }

    /// <summary>临时回复令牌。平台要求带令牌回复时使用</summary>
    public String? ReplyToken { get; set; }

    /// <summary>是否群聊</summary>
    public Boolean IsGroup { get; set; }
}

/// <summary>发送结果</summary>
public sealed class ChannelSendResult
{
    /// <summary>是否成功</summary>
    public Boolean Success { get; set; }

    /// <summary>平台错误信息或说明</summary>
    public String? Message { get; set; }

    /// <summary>是否真实发出了消息。用于测试连接时区分"凭据有效但未发送"</summary>
    public Boolean Sent { get; set; }

    /// <summary>创建成功结果</summary>
    /// <param name="sent">是否真实发送</param>
    /// <param name="message">说明</param>
    /// <returns>发送结果</returns>
    public static ChannelSendResult Ok(Boolean sent = true, String? message = null) => new() { Success = true, Sent = sent, Message = message };

    /// <summary>创建失败结果</summary>
    /// <param name="message">错误信息</param>
    /// <returns>发送结果</returns>
    public static ChannelSendResult Fail(String message) => new() { Success = false, Message = message };
}

/// <summary>连接测试结果</summary>
public sealed class ChannelTestResult
{
    /// <summary>是否成功</summary>
    public Boolean Success { get; set; }

    /// <summary>结果说明</summary>
    public String? Message { get; set; }

    /// <summary>是否真实发送了测试消息</summary>
    public Boolean Sent { get; set; }
}
