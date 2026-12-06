using System;
using System.Runtime.InteropServices;
using Xunit;

namespace XUnitTest.Helpers;

/// <summary>需要外部上游服务（真实网络）的集成测试特性。arm64 桌面、关闭集成测试或未提供密钥时在发现阶段跳过</summary>
/// <remarks>
/// 进程内网关用例虽然通过 ChatAIWebAppFactory 启动，但请求会被转发到真实服务商，
/// CI 既没有上游密钥也不应依赖外网，因此与 RequiresApiKey* 一样在发现阶段跳过。
/// </remarks>
public class RequiresUpstreamFactAttribute : FactAttribute
{
    /// <summary>创建 RequiresUpstreamFact 特性</summary>
    /// <param name="environmentVariable">上游密钥环境变量，如 DASHSCOPE_API_KEY</param>
    public RequiresUpstreamFactAttribute(String environmentVariable)
    {
        if (RuntimeInformation.ProcessArchitecture is Architecture.Arm64 or Architecture.Arm &&
            (OperatingSystem.IsMacOS() || OperatingSystem.IsWindows()))
        {
            Skip = "arm64 桌面平台无法加载 SQLite 驱动，跳过 Web 宿主集成测试";
            return;
        }

        if (ApiKeyProbe.IsIntegrationDisabled())
        {
            Skip = $"已通过环境变量 {ApiKeyProbe.EnableVariable} 关闭集成测试";
            return;
        }

        if (!ApiKeyProbe.HasEnvironmentKey(environmentVariable))
            Skip = $"未提供环境变量 {environmentVariable}，跳过需要访问外网的集成测试";
    }
}
