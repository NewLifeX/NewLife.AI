using System.Text;
using NewLife;
using NewLife.Caching;

namespace NewLife.ChatAI.Services;

/// <summary>图形验证码服务。生成 SVG 验证码图片并缓存答案，供 ChatUI 登录页使用</summary>
/// <remarks>MVC 版魔方未内置图片验证码服务，这里是 ChatUI 登录页的轻量替代实现；答案缓存 5 分钟，校验成功即失效。</remarks>
/// <param name="cacheProvider">缓存提供者</param>
public class CaptchaService(ICacheProvider cacheProvider)
{
    private const String CachePrefix = "chatui:captcha:";
    private const Int32 ExpireSeconds = 300;
    private const String Chars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private readonly ICache _cache = cacheProvider.Cache;

    /// <summary>生成新的验证码。返回编号与可直接用于 img 的 SVG Data URI</summary>
    public (String Id, String Image) Generate()
    {
        var code = new String(Enumerable.Range(0, 4).Select(_ => Chars[Random.Shared.Next(Chars.Length)]).ToArray());
        var id = Guid.NewGuid().ToString("N");
        _cache.Set(CachePrefix + id, code, ExpireSeconds);

        var svg = BuildSvg(code);
        var image = "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(svg));
        return (id, image);
    }

    /// <summary>校验验证码。忽略大小写，校验后立即失效</summary>
    /// <param name="id">验证码编号</param>
    /// <param name="code">用户输入</param>
    public Boolean Validate(String? id, String? code)
    {
        if (id.IsNullOrEmpty() || code.IsNullOrEmpty()) return false;

        var key = CachePrefix + id;
        var expected = _cache.Get<String>(key);
        if (expected.IsNullOrEmpty()) return false;

        _cache.Remove(key);
        return expected.EqualIgnoreCase(code.Trim());
    }

    private static String BuildSvg(String code)
    {
        var sb = new StringBuilder();
        sb.Append("<svg xmlns='http://www.w3.org/2000/svg' width='120' height='40' viewBox='0 0 120 40'>");
        sb.Append("<rect width='120' height='40' fill='#f5f7fa'/>");

        // 干扰线
        for (var i = 0; i < 3; i++)
        {
            var x1 = Random.Shared.Next(0, 120);
            var y1 = Random.Shared.Next(0, 40);
            var x2 = Random.Shared.Next(0, 120);
            var y2 = Random.Shared.Next(0, 40);
            sb.Append($"<line x1='{x1}' y1='{y1}' x2='{x2}' y2='{y2}' stroke='{RandomColor(120)}' stroke-width='1'/>");
        }

        // 字符
        for (var i = 0; i < code.Length; i++)
        {
            var x = 16 + i * 26;
            var rotate = Random.Shared.Next(-18, 19);
            sb.Append($"<text x='{x}' y='28' font-family='Arial,Helvetica,sans-serif' font-size='24' font-weight='bold' fill='{RandomColor(80)}' transform='rotate({rotate} {x + 8} 20)'>{code[i]}</text>");
        }

        sb.Append("</svg>");
        return sb.ToString();
    }

    private static String RandomColor(Int32 max)
    {
        var r = Random.Shared.Next(max);
        var g = Random.Shared.Next(max);
        var b = Random.Shared.Next(max);
        return $"#{r:X2}{g:X2}{b:X2}";
    }
}
