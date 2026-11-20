using System.Security.Cryptography;
using System.Text;
using NewLife;

namespace NewLife.ChatAI.Tools;

/// <summary>密钥加解密。连接器认证令牌等敏感值入库前加密，运行期解密注入，日志与界面均打码</summary>
/// <remarks>
/// 加密密钥取自环境变量 <c>STARCHAT_TOOL_SECRET_KEY</c>。未配置时按明文存储，
/// 此时安全边界退化为数据库访问控制；生产环境建议配置该变量。
/// 密文格式：<c>enc:v1:{salt}:{iv}:{cipher}</c>，全部为 Base64。
/// </remarks>
public static class SecretProtector
{
    /// <summary>环境变量名</summary>
    public const String KeyVariable = "STARCHAT_TOOL_SECRET_KEY";

    private const String Prefix = "enc:v1:";
    private const Int32 Iterations = 10_000;

    /// <summary>加密密钥明文。未配置环境变量时原样返回</summary>
    /// <param name="plain">明文</param>
    /// <returns>存储值</returns>
    public static String? Protect(String? plain)
    {
        if (plain.IsNullOrEmpty()) return plain;
        if (plain.StartsWith(Prefix)) return plain;

        var key = GetKey();
        if (key.IsNullOrEmpty()) return plain;

        var salt = RandomNumberGenerator.GetBytes(16);
        var iv = RandomNumberGenerator.GetBytes(16);
        var buffer = Encoding.UTF8.GetBytes(plain);

        using var aes = Aes.Create();
        aes.Key = DeriveKey(key!, salt);
        aes.IV = iv;
        var cipher = aes.CreateEncryptor().TransformFinalBlock(buffer, 0, buffer.Length);

        return Prefix + String.Join(':', Convert.ToBase64String(salt), Convert.ToBase64String(iv), Convert.ToBase64String(cipher));
    }

    /// <summary>解密存储值。未加密的值原样返回</summary>
    /// <param name="stored">存储值</param>
    /// <returns>明文</returns>
    public static String? Unprotect(String? stored)
    {
        if (stored.IsNullOrEmpty()) return stored;
        if (!stored.StartsWith(Prefix)) return stored;

        var key = GetKey();
        if (key.IsNullOrEmpty()) return null;

        var parts = stored[Prefix.Length..].Split(':');
        if (parts.Length != 3) return null;

        try
        {
            var salt = Convert.FromBase64String(parts[0]);
            var iv = Convert.FromBase64String(parts[1]);
            var cipher = Convert.FromBase64String(parts[2]);

            using var aes = Aes.Create();
            aes.Key = DeriveKey(key!, salt);
            aes.IV = iv;
            var buffer = aes.CreateDecryptor().TransformFinalBlock(cipher, 0, cipher.Length);

            return Encoding.UTF8.GetString(buffer);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>打码显示。仅保留末4位，便于人工核对而不泄露</summary>
    /// <param name="value">原文</param>
    /// <returns>打码文本</returns>
    public static String Mask(String? value)
    {
        if (value.IsNullOrEmpty()) return "";

        return value.Length <= 4 ? "****" : "****" + value[^4..];
    }

    private static String? GetKey() => Environment.GetEnvironmentVariable(KeyVariable);

    private static Byte[] DeriveKey(String key, Byte[] salt)
    {
        using var kdf = new Rfc2898DeriveBytes(key, salt, Iterations, HashAlgorithmName.SHA256);
        return kdf.GetBytes(32);
    }
}
