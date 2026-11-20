namespace NewLife.AI.Tools;

/// <summary>URL安全校验抽象。由应用层实现（如数据库策略白/黑名单），SDK内置SSRF防护不依赖该接口</summary>
public interface IUrlSafetyValidator
{
    /// <summary>校验URL是否允许访问</summary>
    /// <param name="url">待校验URL</param>
    /// <returns>允许返回true与空原因；拒绝返回false与原因</returns>
    (Boolean Allowed, String? Reason) ValidateUrl(String? url);
}
