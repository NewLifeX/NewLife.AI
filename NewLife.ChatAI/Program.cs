using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using NewLife;
using NewLife.ChatAI;
using NewLife.Cube;
using NewLife.Log;
using NewLife.Serialization;

XTrace.UseConsole();

// 日志与配置注释固定中文，界面/异常消息按请求语言识别
Localization.LogCulture = new CultureInfo("zh-CN");

var builder = WebApplication.CreateBuilder(args);
var services = builder.Services;

// 测试环境不连接星尘平台：测试工厂关闭本机代理探测并清空服务地址，
// 这里以 StarAgent 标识注册工厂，阻止 AddCube 因缺少 StarFactory 而自建默认工厂
if (builder.Environment.IsEnvironment("Testing"))
{
    var star = Stardust.StarSetting.Current;
    star.Server = null;
    star.AppKey = null;
    star.Secret = null;
    star.Save();

    services.AddStardust(null, "StarAgent", null);
}
else
    services.AddStardust();

// 注册 ChatAI 服务
services.AddChatAI();

// 附件上传硬上限与 AttachmentsController 的 500MB 保持一致；默认 128MB 会拒绝更大的附件
services.Configure<FormOptions>(options => options.MultipartBodyLengthLimit = 500L * 1024 * 1024);

services.AddControllersWithViews()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
        SystemJson.Apply(options.JsonSerializerOptions, true);
    });

// 当 [FromBody] JSON 解析失败时，返回网关统一错误格式 {code, message}，而非 ProblemDetails
services.Configure<ApiBehaviorOptions>(options =>
{
    options.InvalidModelStateResponseFactory = ctx =>
    {
        var firstError = ctx.ModelState.Values
            .SelectMany(v => v.Errors)
            .Select(e => e.ErrorMessage)
            .FirstOrDefault() ?? L.T("Invalid request body.");

        var body = new Dictionary<String, Object>
        {
            ["code"] = "INVALID_REQUEST",
            ["message"] = firstError,
        };
        return new ContentResult
        {
            StatusCode = 400,
            ContentType = "application/json",
            Content = JsonSerializer.Serialize(body),
        };
    };
});
services.AddCube();

var app = builder.Build();

// 请求语言：X-Language > ?lang= > Accept-Language
app.UseRequestLanguage();

app.UseCube(app.Environment);

// 一次性菜单迁移：旧区域菜单搬到新区域，并复制角色权限
if (!app.Environment.IsEnvironment("Testing"))
{
    MenuMigration.Run(typeof(Program).Assembly, "ChatAI.AreasV2");
    // 移除自定义工具与HTTP连接器后清理历史菜单
    MenuMigration.Run(typeof(Program).Assembly, "ChatAI.RemoveCustomTools");
}

app.MapDefaultControllerRoute();
app.MapControllers();

app.UseAuthorization();

// 启用 ChatAI 中间件：嵌入静态资源 + SPA 回退
// redirectToChat: true 表示独立运行，根路径 "/" 自动跳转 "/chat"
app.UseChatAI(redirectToChat: true);

app.Run();
