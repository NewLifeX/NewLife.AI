namespace NewLife.ChatAI.Models;

/// <summary>ChatUI 登录请求</summary>
public class LoginRequest
{
    /// <summary>用户名 / 邮箱 / 手机 / 编码</summary>
    public String? Username { get; set; }

    /// <summary>密码。携带 ChallengeId 时为 RSA 加密后的密文</summary>
    public String? Password { get; set; }

    /// <summary>记住登录状态</summary>
    public Boolean Remember { get; set; }

    /// <summary>挑战标识。由 /Admin/User/GetLoginKey 获取后原样回传</summary>
    public String? ChallengeId { get; set; }

    /// <summary>图片验证码编号</summary>
    public String? CaptchaId { get; set; }

    /// <summary>图片验证码答案</summary>
    public String? CaptchaCode { get; set; }
}

/// <summary>ChatUI MFA 二步验证请求</summary>
public class MfaVerifyRequest
{
    /// <summary>登录接口下发的挂起令牌</summary>
    public String? MfaToken { get; set; }

    /// <summary>6 位 TOTP 验证码或一次性备用码</summary>
    public String? Code { get; set; }

    /// <summary>记住登录状态</summary>
    public Boolean Remember { get; set; }
}
