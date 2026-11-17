using System;
using System.ComponentModel;
using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using NewLife.ChatAI;
using NewLife.ChatAI.Controllers;
using NewLife.ChatAI.Models;
using NewLife.Model;
using XCode.Membership;
using Xunit;
using XUnitTest.Gateway;

namespace XUnitTest.Controllers;

/// <summary>系统设置控制器测试。覆盖系统管理员权限守卫与读写映射</summary>
[DisplayName("系统设置控制器测试")]
public class SystemSettingsControllerTests : IClassFixture<ChatAIWebAppFactory>
{
    private readonly ChatSetting _setting;

    public SystemSettingsControllerTests(ChatAIWebAppFactory factory)
        => _setting = (ChatSetting)factory.Services.GetService(typeof(ChatSetting))!;

    [Fact]
    [DisplayName("未登录访问设置返回 403")]
    public void Get_Anonymous_Returns403()
    {
        var old = ManageProvider.Provider;
        try
        {
            ManageProvider.Provider = null!;
            var result = new SystemSettingsController(_setting).Get();

            Assert.Equal(403, Assert.IsType<ObjectResult>(result.Result).StatusCode);
        }
        finally
        {
            ManageProvider.Provider = old;
        }
    }

    [Fact]
    [DisplayName("非系统角色用户访问设置返回 403")]
    public void Get_NonSystemUser_Returns403()
    {
        var old = ManageProvider.Provider;
        try
        {
            SetCurrentUser(isSystem: false);
            var result = new SystemSettingsController(_setting).Get();

            Assert.Equal(403, Assert.IsType<ObjectResult>(result.Result).StatusCode);
        }
        finally
        {
            ManageProvider.Provider = old;
        }
    }

    [Fact]
    [DisplayName("系统管理员读取设置返回完整 DTO")]
    public void Get_SystemUser_ReturnsSettings()
    {
        var old = ManageProvider.Provider;
        try
        {
            SetCurrentUser(isSystem: true);
            var result = new SystemSettingsController(_setting).Get();

            var dto = Assert.IsType<SystemSettingsDto>(Assert.IsType<OkObjectResult>(result.Result).Value);
            Assert.Equal(_setting.SiteTitle, dto.SiteTitle);
            Assert.Equal(_setting.EnableGateway, dto.EnableGateway);
            Assert.NotNull(dto.Models);
        }
        finally
        {
            ManageProvider.Provider = old;
        }
    }

    [Fact]
    [DisplayName("系统管理员保存设置时仅更新非空字段")]
    public void Save_SystemUser_UpdatesProvidedFields()
    {
        var old = ManageProvider.Provider;
        var originalTitle = _setting.SiteTitle;
        var originalGateway = _setting.EnableGateway;
        try
        {
            SetCurrentUser(isSystem: true);
            var controller = new SystemSettingsController(_setting);

            var result = controller.Save(new SystemSettingsUpdateDto { SiteTitle = "E2E 标题" });

            Assert.IsType<NoContentResult>(result);
            Assert.Equal("E2E 标题", _setting.SiteTitle);
            Assert.Equal(originalGateway, _setting.EnableGateway);
        }
        finally
        {
            _setting.SiteTitle = originalTitle;
            _setting.Save();
            ManageProvider.Provider = old;
        }
    }

    #region 辅助
    /// <summary>构造带系统/非系统角色的当前用户，并挂到当前管理提供者上</summary>
    private static void SetCurrentUser(Boolean isSystem)
    {
        var role = Proxy<IRole>();
        role.Handler = (method, _) => method.Name == "get_IsSystem" ? isSystem : DefaultValue(method.ReturnType);

        var user = Proxy<ITestUser>();
        user.Handler = (method, _) => method.Name == "get_Roles" ? new[] { (IRole)role } : DefaultValue(method.ReturnType);

        var provider = Proxy<IManageProvider>();
        provider.Handler = (method, _) => method.Name == "get_Current" ? user : DefaultValue(method.ReturnType);
        ManageProvider.Provider = (IManageProvider)provider;
    }

    private static StubProxy<T> Proxy<T>() where T : class
    {
        var proxy = DispatchProxy.Create<T, StubProxy<T>>();
        return (StubProxy<T>)(Object)proxy;
    }

    private static Object? DefaultValue(Type type)
    {
        if (type == typeof(String)) return null;
        return type.IsValueType ? Activator.CreateInstance(type) : null;
    }
    #endregion

    /// <summary>同时实现 IUser 与 IManageUser 的测试用户接口，满足 ManageProvider.Current 的类型要求</summary>
    public interface ITestUser : IUser, IManageUser { }

    /// <summary>按方法名返回预设值的通用接口替身</summary>
    public class StubProxy<T> : DispatchProxy where T : class
    {
        public Func<MethodInfo, Object?[]?, Object?>? Handler { get; set; }

        protected override Object? Invoke(MethodInfo? targetMethod, Object?[]? args)
            => Handler?.Invoke(targetMethod!, args);
    }
}
