#nullable enable
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NewLife.AI.Clients;
using NewLife.AI.Models;
using NewLife.ChatAI.Entity;

namespace XUnitTest.Gateway;

/// <summary>在真实 Kestrel 随机端口上启动 ChatAI 的测试工厂，并将网关流替换为固定失败事件序列。</summary>
/// <remarks>
/// 只替换 <see cref="MessageFlowForGateway"/>，认证、模型路由、控制器和协议编码器均保持生产实现，
/// 用于验证真实 HTTP 连接上的五协议失败收尾。
/// </remarks>
public class KestrelFailureWebAppFactory : ChatAIWebAppFactory
{
    internal const String PartialContent = "正文";
    internal const String LateContent = "晚到";
    internal const String ErrorCode = "STREAM_ERROR";
    internal const String ErrorMessage = "上游中断";

    /// <summary>初始化测试工厂，在宿主首次启动前启用 Kestrel 随机端口。</summary>
    public KestrelFailureWebAppFactory()
    {
        // UseKestrel 必须在首次 CreateClient/StartServer 之前调用；端口 0 由操作系统动态分配。
        UseKestrel(0);
    }

    /// <inheritdoc/>
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureServices(services =>
        {
            // 只替换网关流入口，保留控制器 → 协议编码器 → 真实 HTTP 的完整链路。
            services.RemoveAll<MessageFlowForGateway>();
            services.AddSingleton<MessageFlowForGateway>(sp => new FixedFailureGatewayFlow(
                sp.GetRequiredService<ModelService>(),
                sp.GetRequiredService<ChatSetting>(),
                null,
                sp.GetService<ILog>(),
                sp));
        });
    }

    /// <summary>按约定依次输出正文、错误、晚到正文和正常结束，验证错误成为唯一终态。</summary>
    private sealed class FixedFailureGatewayFlow : MessageFlowForGateway
    {
        public FixedFailureGatewayFlow(ModelService modelService, ChatSetting setting, ITracer? tracer, ILog? log, IServiceProvider? services)
            : base(modelService, setting, tracer, log, services)
        {
        }

        /// <inheritdoc/>
        protected override IChatClient? CreateClient(ModelConfig model) => new ThrowingChatClient();

        /// <inheritdoc/>
        public override async IAsyncEnumerable<ChatStreamEvent> StreamGatewayAsync(IList<AiChatMessage> messages, ModelConfig modelConfig, Int32 userId, Int64 conversationId, IChatRequest? request, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();

            yield return ChatStreamEvent.ContentDelta(PartialContent);
            yield return ChatStreamEvent.ErrorEvent(ErrorCode, ErrorMessage);
            yield return ChatStreamEvent.ContentDelta(LateContent);
            yield return ChatStreamEvent.MessageDone(finishReason: "stop");
        }

        /// <summary>非流式路径模拟上游异常，验证控制器不会伪装 200 成功。</summary>
        private sealed class ThrowingChatClient : IChatClient
        {
            public Task<IChatResponse> GetResponseAsync(IChatRequest request, CancellationToken cancellationToken = default)
                => throw new InvalidOperationException(ErrorMessage);

            public async IAsyncEnumerable<IChatResponse> GetStreamingResponseAsync(IChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
            {
                await Task.CompletedTask;
                yield break;
            }

            public void Dispose() { }
        }
    }
}
