using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NewLife;
using NewLife.ChatAI.Services;
using NewLife.Cube;
using NewLife.Cube.Areas.Admin.Models;
using NewLife.Cube.Services;
using XCode.Membership;

namespace NewLife.ChatAI.Controllers;

/// <summary>ChatUI 登录认证接口。对齐魔方登录页能力：账号密码（RSA 挑战加密）、图片验证码、MFA 二步验证</summary>
/// <remarks>魔方 MVC 版（NewLife.Cube.Core）没有 WebAPI 版的验证码/MFA 端点，这里复用其 UserService/IMfaService 补齐。</remarks>
[Route("api/auth")]
public class AuthController(UserService userService, IMfaService mfaService, CaptchaService captchaService) : ChatApiControllerBase
{
    /// <summary>获取图片验证码</summary>
    [AllowAnonymous]
    [HttpGet("captcha")]
    public ActionResult GetCaptcha()
    {
        var (id, image) = captchaService.Generate();
        return Ok(new { captchaId = id, image });
    }

    /// <summary>账号密码登录。成功时由服务端下发会话 Cookie；开启 MFA 的用户返回二次验证令牌</summary>
    [AllowAnonymous]
    [HttpPost("login")]
    public ActionResult Login([FromBody] LoginRequest? request)
    {
        if (request == null) return BadRequest(new { code = "LOGIN_FAILED", message = "请求参数不能为空" });

        // 登录场景图片验证码（CaptchaScene 第 1 位），与 LoginConfigModel.Login.Captcha 口径一致
        if ((CubeSetting.Current.CaptchaScene & 1) != 0 && !captchaService.Validate(request.CaptchaId, request.CaptchaCode))
            return BadRequest(new { code = "CAPTCHA_FAILED", message = "验证码错误或已过期，请重新输入" });

        try
        {
            var result = userService.Login(new LoginModel
            {
                Username = request.Username,
                Password = request.Password,
                Remember = request.Remember,
                ChallengeId = request.ChallengeId,
                CaptchaId = request.CaptchaId,
                CaptchaCode = request.CaptchaCode,
            }, HttpContext);

            if (result == null || !result.IsSuccess)
                return BadRequest(new { code = "LOGIN_FAILED", message = result?.Message ?? "登录失败" });

            if (!result.MfaToken.IsNullOrEmpty())
                return Ok(new { code = "MFA_REQUIRED", message = "请输入动态验证码完成二次验证", mfaToken = result.MfaToken });

            if (result.Data == null || result.Data.AccessToken.IsNullOrEmpty())
                return BadRequest(new { code = "LOGIN_FAILED", message = result.Message.IsNullOrEmpty() ? "登录失败" : result.Message });

            return Ok(new { code = "OK", message = "登录成功" });
        }
        catch (Exception ex)
        {
            return BadRequest(new { code = "LOGIN_FAILED", message = ex.GetTrue().Message });
        }
    }

    /// <summary>MFA 二步验证。校验 TOTP/备用码通过后下发会话 Cookie</summary>
    [AllowAnonymous]
    [HttpPost("mfa/verify")]
    public ActionResult VerifyMfa([FromBody] MfaVerifyRequest? request)
    {
        if (request == null || request.MfaToken.IsNullOrEmpty())
            return BadRequest(new { code = "MFA_FAILED", message = "二次验证令牌不能为空" });
        if (request.Code.IsNullOrEmpty())
            return BadRequest(new { code = "MFA_FAILED", message = "验证码不能为空" });

        var userId = mfaService.ConsumePendingToken(request.MfaToken);
        if (userId <= 0)
            return BadRequest(new { code = "MFA_FAILED", message = "二次验证已过期，请重新登录" });

        var user = XCode.Membership.User.FindByID(userId);
        if (user == null) return BadRequest(new { code = "MFA_FAILED", message = "用户不存在" });
        if (!user.Enable) return BadRequest(new { code = "MFA_FAILED", message = "用户已禁用" });

        if (!mfaService.Verify(user, request.Code))
            return BadRequest(new { code = "MFA_FAILED", message = "动态验证码错误" });

        // 与 UserService.CompleteLogin 一致：先颁发令牌（含 jti），再写会话 Cookie
        var set = CubeSetting.Current;
        var expire = request.Remember
            ? TimeSpan.FromDays(365)
            : set.SessionTimeout > 0 ? TimeSpan.FromSeconds(set.SessionTimeout) : TimeSpan.Zero;
        HttpContext.IssueLoginToken(user, request.Remember ? TimeSpan.FromDays(365) : TimeSpan.FromSeconds(set.TokenExpire));
        ManageProvider.Provider.SaveCookie(user, expire, HttpContext);

        return Ok(new { code = "OK", message = "登录成功" });
    }
}
