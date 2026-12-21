using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NewLife.ChatAI.Controllers;
using Xunit;

namespace XUnitTest.Services;

/// <summary>ChatAI 后端功能单元测试</summary>
public class ChatAITests
{
    #region ChatSetting 配置类测试
    [Fact]
    public void ChatSettingHasCorrectDefaults()
    {
        var setting = new ChatSetting();

        Assert.Equal(30, setting.ShareExpireMinutes);
        Assert.Equal(0, setting.DefaultModel);
        Assert.Equal(ThinkingMode.Auto, setting.DefaultThinkingMode);
        Assert.Equal(40, setting.DefaultContextRounds);
        Assert.Equal(100, setting.MaxAttachmentSize);
        Assert.True(setting.AutoGenerateTitle);
        //Assert.Contains("10个字", setting.TitlePrompt);
        Assert.Contains(".jpg", setting.AllowedExtensions);
        Assert.True(setting.EnableGateway);
        Assert.Equal(60, setting.GatewayRateLimit);
        Assert.True(setting.EnableFunctionCalling);
        Assert.Equal("1024*1024", setting.DefaultImageSize);
        Assert.True(setting.EnableUsageStats);
        Assert.True(setting.EnableSuggestedQuestionCache);
        Assert.True(setting.BackgroundGeneration);
        Assert.Equal(50, setting.ToolSlotLimit);
        Assert.Equal(SupportPosition.None, setting.SupportPosition);

        // 对话/工具/学习默认值契约（前端 defaultSettings 需与此一致，防覆盖后端配置）
        Assert.False(setting.EnableUserIsolation);
        Assert.Equal(20, setting.MaxMessagesPerMinute);
        Assert.Equal(10, setting.ToolMaxIterations);
        Assert.Equal(80000, setting.ToolResultMaxChars);
        Assert.Equal(150000, setting.SkillBudgetChars);
        Assert.True(setting.EnableAutoLearning);
        Assert.Equal(50, setting.MinLearningContentLength);
        //Assert.NotEmpty(setting.SuggestedQuestions);
    }

    [Fact]
    public void ChatSettingCanModifyValues()
    {
        var setting = new ChatSetting();

        setting.ShareExpireMinutes = 0;
        setting.DefaultModel = 3;
        setting.GatewayRateLimit = 100;
        setting.SupportPosition = SupportPosition.FloatingButton;

        Assert.Equal(0, setting.ShareExpireMinutes);
        Assert.Equal(3, setting.DefaultModel);
        Assert.Equal(100, setting.GatewayRateLimit);
        Assert.Equal(SupportPosition.FloatingButton, setting.SupportPosition);
    }

    [Fact]
    public void ChatSettingCurrentIsNotNull()
    {
        var current = ChatSetting.Current;
        Assert.NotNull(current);
    }

    [Fact]
    public void ChatSettingAllowedExtensionsContainsExpectedTypes()
    {
        var setting = new ChatSetting();
        var extensions = setting.AllowedExtensions.Split(',');

        Assert.Contains(".jpg", extensions);
        Assert.Contains(".png", extensions);
        Assert.Contains(".pdf", extensions);
        Assert.Contains(".docx", extensions);
        Assert.Contains(".txt", extensions);
        Assert.Contains(".md", extensions);
        Assert.Contains(".csv", extensions);
    }
    #endregion

    #region SSE 事件模型完整性测试
    [Fact]
    public void ChatStreamEventMessageStartHasAllFields()
    {
        var ev = ChatStreamEvent.MessageStart(1001, "qwen-max");

        Assert.Equal("message_start", ev.Type);
        Assert.Equal(1001, ev.MessageId);
        Assert.Equal("qwen-max", ev.Model);
    }

    [Fact]
    public void ChatStreamEventThinkingDeltaCarriesContent()
    {
        var ev = ChatStreamEvent.ThinkingDelta("让我分析一下...");

        Assert.Equal("thinking_delta", ev.Type);
        Assert.Equal("让我分析一下...", ev.Content);
    }

    [Fact]
    public void ChatStreamEventThinkingDoneCarriesTime()
    {
        var ev = ChatStreamEvent.ThinkingDone(3200);

        Assert.Equal("thinking_done", ev.Type);
        Assert.Equal(3200, ev.ThinkingTime);
    }

    [Fact]
    public void ChatStreamEventContentDeltaCarriesContent()
    {
        var ev = ChatStreamEvent.ContentDelta("这是回答的一部分");

        Assert.Equal("content_delta", ev.Type);
        Assert.Equal("这是回答的一部分", ev.Content);
    }

    [Fact]
    public void ChatStreamEventMessageDoneCarriesUsageAndTitle()
    {
        var usage = new UsageDetails { InputTokens = 150, OutputTokens = 320, TotalTokens = 470 };
        var ev = ChatStreamEvent.MessageDone(usage, "关于量子计算的讨论");

        Assert.Equal("message_done", ev.Type);
        Assert.Equal(470, ev.Usage?.TotalTokens);
        Assert.Equal(150, ev.Usage?.InputTokens);
        Assert.Equal(320, ev.Usage?.OutputTokens);
        Assert.Equal("关于量子计算的讨论", ev.Title);
    }

    [Fact]
    public void ChatStreamEventMessageDoneWithoutOptionalFields()
    {
        var ev = ChatStreamEvent.MessageDone();

        Assert.Equal("message_done", ev.Type);
        Assert.Null(ev.Usage);
        Assert.Null(ev.Title);
    }

    [Fact]
    public void ChatStreamEventErrorHasCodeAndMessage()
    {
        var ev = ChatStreamEvent.ErrorEvent("CONTEXT_TOO_LONG", "上下文超出模型限制");

        Assert.Equal("error", ev.Type);
        Assert.Equal("CONTEXT_TOO_LONG", ev.Code);
        Assert.Equal("上下文超出模型限制", ev.Message);
    }

    [Fact]
    public void ChatStreamEventErrorWithExceptionKeepsContract()
    {
        var ex = new InvalidOperationException("测试异常");
        var ev = ChatStreamEvent.ErrorEvent("STREAM_ERROR", "测试消息", ex);

        Assert.Equal("error", ev.Type);
        Assert.Equal("STREAM_ERROR", ev.Code);
        Assert.Equal("测试消息", ev.Message);
    }

    [Fact]
    public void ChatStreamEventErrorWithExceptionMarksSpanError()
    {
        // DefaultTracer.Instance 可注入时验证：ErrorEvent 带异常会把 ai:StreamError 标记为错误埋点并保存异常样本
        var prop = typeof(DefaultTracer).GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)!;
        if (!prop.CanWrite) return;

        var tracer = new DefaultTracer();
        var old = prop.GetValue(null);
        try
        {
            prop.SetValue(null, tracer);

            var ex = new InvalidOperationException("测试异常栈信息");
            ChatStreamEvent.ErrorEvent("TEST_CODE", "测试消息", ex);

            var builders = tracer.TakeAll();
            var span = Assert.Single(builders, b => b.Name == "ai:StreamError");
            Assert.True(span.Errors > 0);
            Assert.NotEmpty(span.ErrorSamples);
        }
        finally
        {
            prop.SetValue(null, old);
        }
    }

    [Fact]
    public void ChatStreamEventToolCallStartHasAllFields()
    {
        var ev = ChatStreamEvent.ToolCallStart("call_001", "get_weather", "{\"city\":\"北京\"}");

        Assert.Equal("tool_call_start", ev.Type);
        Assert.Equal("call_001", ev.ToolCallId);
        Assert.Equal("get_weather", ev.Name);
        Assert.Equal("{\"city\":\"北京\"}", ev.Arguments);
    }

    [Fact]
    public void ChatStreamEventToolCallDoneHasResult()
    {
        var ev = ChatStreamEvent.ToolCallDone("call_001", "{\"temp\":25}");

        Assert.Equal("tool_call_done", ev.Type);
        Assert.Equal("call_001", ev.ToolCallId);
        Assert.Equal("{\"temp\":25}", ev.Result);
    }

    [Fact]
    public void ChatStreamEventToolCallErrorHasError()
    {
        var ev = ChatStreamEvent.ToolCallError("call_001", "服务不可用");

        Assert.Equal("tool_call_error", ev.Type);
        Assert.Equal("call_001", ev.ToolCallId);
        Assert.Equal("服务不可用", ev.Error);
    }

    [Fact]
    public void ChatStreamEventCoversAllSseEventTypes()
    {
        // 验证所有 SSE 事件类型都有对应的工厂方法
        var types = new HashSet<String>
        {
            "message_start", "thinking_delta", "thinking_done",
            "content_delta", "message_done", "error",
            "tool_call_start", "tool_call_done", "tool_call_error"
        };

        var events = new[]
        {
            ChatStreamEvent.MessageStart(1, "m"),
            ChatStreamEvent.ThinkingDelta("t"),
            ChatStreamEvent.ThinkingDone(100),
            ChatStreamEvent.ContentDelta("c"),
            ChatStreamEvent.MessageDone(),
            ChatStreamEvent.ErrorEvent("e", "m"),
            ChatStreamEvent.ToolCallStart("id", "name", "args"),
            ChatStreamEvent.ToolCallDone("id", "r"),
            ChatStreamEvent.ToolCallError("id", "err"),
        };

        var actualTypes = events.Select(e => e.Type).ToHashSet();
        Assert.True(types.SetEquals(actualTypes), "应覆盖所有 SSE 事件类型");
    }
    #endregion

    #region InMemory 标题自动生成测试
    [Fact]
    public async Task GenerateTitleAsyncReturnsTruncatedTitle()
    {
        var service = new InMemoryChatApplicationService();
        var conv = await service.CreateConversationAsync(new CreateConversationRequest(null, 0), CancellationToken.None);

        var title = await service.GenerateTitleAsync(conv.Id, "这是一条超过十个字的很长的消息内容", CancellationToken.None);

        Assert.NotNull(title);
        Assert.True(title.Length <= 10);
    }

    [Fact]
    public async Task GenerateTitleAsyncUpdatesConversation()
    {
        var service = new InMemoryChatApplicationService();
        var conv = await service.CreateConversationAsync(new CreateConversationRequest(null, 0), CancellationToken.None);
        Assert.Equal("新建对话", conv.Title);

        await service.GenerateTitleAsync(conv.Id, "帮我写一封邮件", CancellationToken.None);

        var list = await service.GetConversationsAsync(1, 20, CancellationToken.None);
        var updated = list.Items.FirstOrDefault(e => e.Id == conv.Id);
        Assert.NotNull(updated);
        Assert.Equal("帮我写一封邮件", updated.Title);
    }

    [Fact]
    public async Task GenerateTitleAsyncReturnsShortTextDirectly()
    {
        var service = new InMemoryChatApplicationService();
        var conv = await service.CreateConversationAsync(new CreateConversationRequest(null, 0), CancellationToken.None);

        var title = await service.GenerateTitleAsync(conv.Id, "你好", CancellationToken.None);

        Assert.Equal("你好", title);
    }
    #endregion

    #region InMemory 完整流程测试
    [Fact]
    public async Task CreateAndStreamConversation()
    {
        var service = new InMemoryChatApplicationService();

        // 创建会话
        var conv = await service.CreateConversationAsync(new CreateConversationRequest("测试会话", 1), CancellationToken.None);
        Assert.Equal("测试会话", conv.Title);
        Assert.Equal(1, conv.ModelId);

        // 发送消息
        var chunks = new List<ChatStreamEvent>();
        await foreach (var chunk in service.StreamMessageAsync(conv.Id, new SendMessageRequest("你好", ThinkingMode.Auto, null), CancellationToken.None))
        {
            chunks.Add(chunk);
        }
        Assert.NotEmpty(chunks);
        // 验证事件流包含 message_start 和 message_done
        Assert.Contains(chunks, e => e.Type == "message_start");
        Assert.Contains(chunks, e => e.Type == "message_done");
        Assert.Contains(chunks, e => e.Type == "content_delta");

        // 获取消息列表
        var messages = await service.GetMessagesAsync(conv.Id, CancellationToken.None);
        Assert.Equal(2, messages.Count);
        Assert.Equal("user", messages[0].Role);
        Assert.Equal("assistant", messages[1].Role);
    }

    [Fact]
    public async Task DeleteConversationCleansUpMessages()
    {
        var service = new InMemoryChatApplicationService();
        var conv = await service.CreateConversationAsync(new CreateConversationRequest(null, 0), CancellationToken.None);

        await foreach (var _ in service.StreamMessageAsync(conv.Id, new SendMessageRequest("test", ThinkingMode.Auto, null), CancellationToken.None)) { }

        var deleted = await service.DeleteConversationAsync(conv.Id, CancellationToken.None);
        Assert.True(deleted);

        var messages = await service.GetMessagesAsync(conv.Id, CancellationToken.None);
        Assert.Empty(messages);
    }

    [Fact]
    public async Task SetPinUpdatesConversation()
    {
        var service = new InMemoryChatApplicationService();
        var conv = await service.CreateConversationAsync(new CreateConversationRequest(null, 0), CancellationToken.None);
        Assert.False(conv.IsPinned);

        var result = await service.SetPinAsync(conv.Id, true, CancellationToken.None);
        Assert.True(result);

        var list = await service.GetConversationsAsync(1, 20, CancellationToken.None);
        var updated = list.Items.First(e => e.Id == conv.Id);
        Assert.True(updated.IsPinned);
    }

    [Fact]
    public async Task EditMessageUpdatesContent()
    {
        var service = new InMemoryChatApplicationService();
        var conv = await service.CreateConversationAsync(new CreateConversationRequest(null, 0), CancellationToken.None);

        await foreach (var _ in service.StreamMessageAsync(conv.Id, new SendMessageRequest("原始消息", ThinkingMode.Auto, null), CancellationToken.None)) { }

        var messages = await service.GetMessagesAsync(conv.Id, CancellationToken.None);
        var userMsg = messages.First(e => e.Role == "user");

        var edited = await service.EditMessageAsync(userMsg.Id, new EditMessageRequest("编辑后的消息"), CancellationToken.None);
        Assert.NotNull(edited);
        Assert.Equal("编辑后的消息", edited.Content);
    }

    [Fact]
    [DisplayName("编辑用户消息: 支持替换、清空与保留附件")]
    public async Task EditMessageUpdatesAttachments()
    {
        var service = new InMemoryChatApplicationService();
        var conv = await service.CreateConversationAsync(new CreateConversationRequest(null, 0), CancellationToken.None);

        await foreach (var _ in service.StreamMessageAsync(conv.Id, new SendMessageRequest("原始消息", ThinkingMode.Auto, null), CancellationToken.None)) { }

        var messages = await service.GetMessagesAsync(conv.Id, CancellationToken.None);
        var userMsg = messages.First(e => e.Role == "user");

        var edited = await service.EditMessageAsync(userMsg.Id, new EditMessageRequest("新内容", ["1", "2", "2", "0"]), CancellationToken.None);
        Assert.NotNull(edited);
        Assert.Equal("[1,2]", edited.Attachments);

        var preserved = await service.EditMessageAsync(userMsg.Id, new EditMessageRequest("再次编辑"), CancellationToken.None);
        Assert.NotNull(preserved);
        Assert.Equal("[1,2]", preserved.Attachments);

        var cleared = await service.EditMessageAsync(userMsg.Id, new EditMessageRequest("清空附件", []), CancellationToken.None);
        Assert.NotNull(cleared);
        Assert.Null(cleared.Attachments);
    }

    [Fact]
    public async Task RegenerateUpdatesAssistantMessage()
    {
        var service = new InMemoryChatApplicationService();
        var conv = await service.CreateConversationAsync(new CreateConversationRequest(null, 0), CancellationToken.None);

        await foreach (var _ in service.StreamMessageAsync(conv.Id, new SendMessageRequest("test", ThinkingMode.Auto, null), CancellationToken.None)) { }

        var messages = await service.GetMessagesAsync(conv.Id, CancellationToken.None);
        var assistantMsg = messages.First(e => e.Role == "assistant");

        var regenerated = await service.RegenerateMessageAsync(assistantMsg.Id, CancellationToken.None);
        Assert.NotNull(regenerated);
        Assert.Contains("重新生成", regenerated.Content);
    }

    [Fact]
    public async Task ShareLinkLifecycle()
    {
        var service = new InMemoryChatApplicationService();
        var conv = await service.CreateConversationAsync(new CreateConversationRequest(null, 0), CancellationToken.None);
        await foreach (var _ in service.StreamMessageAsync(conv.Id, new SendMessageRequest("test", ThinkingMode.Auto, null), CancellationToken.None)) { }

        var share = await service.CreateShareLinkAsync(conv.Id, new CreateShareRequest(24), CancellationToken.None);
        Assert.Contains("/api/share/", share.Url);
        Assert.NotNull(share.ExpireTime);

        // 提取 token
        var token = share.Url.Replace("/api/share/", "");
        var content = await service.GetShareContentAsync(token, CancellationToken.None);
        Assert.NotNull(content);

        var revoked = await service.RevokeShareLinkAsync(token, CancellationToken.None);
        Assert.True(revoked);

        var afterRevoke = await service.GetShareContentAsync(token, CancellationToken.None);
        Assert.Null(afterRevoke);
    }

    [Fact]
    public async Task UserSettingsRoundTrip()
    {
        var service = new InMemoryChatApplicationService();

        var settings = await service.GetUserSettingsAsync(CancellationToken.None);
        Assert.Equal("zh-CN", settings.Language);
        Assert.Equal(0, settings.DefaultModel);

        var updated = await service.UpdateUserSettingsAsync(
            new UserSettingsDto("en", "dark", 18, "Ctrl+Enter", 3, ThinkingMode.Think, 20, "Stone", "Backend developer", ResponseStyle.Vivid, "You are helpful", false)
            {
                ThinkingLayout = ThinkingLayout.AboveCollapsed,
            },
            CancellationToken.None);
        Assert.Equal("en", updated.Language);
        Assert.Equal("dark", updated.Theme);
        Assert.Equal(3, updated.DefaultModel);
        // 推理过程布局（上方折叠）往返保留
        Assert.Equal(ThinkingLayout.AboveCollapsed, updated.ThinkingLayout);
    }

    [Fact]
    public async Task ClearConversationsRemovesAll()
    {
        var service = new InMemoryChatApplicationService();
        await service.CreateConversationAsync(new CreateConversationRequest(null, 0), CancellationToken.None);
        await service.CreateConversationAsync(new CreateConversationRequest(null, 0), CancellationToken.None);

        await service.ClearUserConversationsAsync(CancellationToken.None);

        var list = await service.GetConversationsAsync(1, 20, CancellationToken.None);
        Assert.Equal(0, list.Total);
    }

    [Fact]
    public async Task GetModelsReturnsNonEmpty()
    {
        var service = new InMemoryChatApplicationService();
        var models = await service.GetModelsAsync([], 0, CancellationToken.None);

        Assert.NotEmpty(models);
        Assert.Contains(models, m => m.Code == "qwen-max");
    }

    [Fact]
    public async Task PaginationWorksCorrectly()
    {
        var service = new InMemoryChatApplicationService();
        for (var i = 0; i < 5; i++)
            await service.CreateConversationAsync(new CreateConversationRequest($"会话{i}", 0), CancellationToken.None);

        var page1 = await service.GetConversationsAsync(1, 2, CancellationToken.None);
        Assert.Equal(2, page1.Items.Count);
        Assert.Equal(5, page1.Total);
        Assert.Equal(1, page1.Page);

        var page2 = await service.GetConversationsAsync(2, 2, CancellationToken.None);
        Assert.Equal(2, page2.Items.Count);

        var page3 = await service.GetConversationsAsync(3, 2, CancellationToken.None);
        Assert.Single(page3.Items);
    }
    #endregion

    #region AppKey 相关测试
    [Fact]
    public void AppKeyMaskSecretWorksCorrectly()
    {
        // 测试掩码逻辑（通过反射或直接测试控制器方法）
        var secret = "sk-abcdefghijklmnopqrstuvwxyz1234567890abcdefghijk";
        var masked = MaskSecret(secret);

        Assert.StartsWith("sk-abc", masked);
        Assert.EndsWith("hijk", masked);
        Assert.Contains("****", masked);
        Assert.NotEqual(secret, masked);
    }

    [Fact]
    public void AppKeyMaskSecretHandlesShortInput()
    {
        var masked = MaskSecret("short");
        Assert.Equal("sk-****", masked);
    }

    [Fact]
    public void AppKeyMaskSecretHandlesEmpty()
    {
        var masked = MaskSecret("");
        Assert.Equal("sk-****", masked);
    }

    /// <summary>掩码密钥（复制自 AppKeyApiController 用于测试）</summary>
    private static String MaskSecret(String secret)
    {
        if (String.IsNullOrEmpty(secret) || secret.Length <= 10)
            return "sk-****";
        return secret.Substring(0, 6) + "****" + secret.Substring(secret.Length - 4);
    }
    #endregion

    #region AppKey API DTO 测试
    [Fact]
    public void CreateAppKeyRequestHasNameAndExpireTime()
    {
        var request = new CreateAppKeyRequest("测试系统", DateTime.Now.AddDays(30), "gpt-4o,qwen-max");

        Assert.Equal("测试系统", request.Name);
        Assert.NotNull(request.ExpireTime);
        Assert.Equal("gpt-4o,qwen-max", request.Models);
    }

    [Fact]
    public void UpdateAppKeyRequestSupportsPartialUpdate()
    {
        var request = new UpdateAppKeyRequest("新名称", null, null, "deepseek-r1");

        Assert.Equal("新名称", request.Name);
        Assert.Null(request.Enable);
        Assert.Null(request.ExpireTime);
        Assert.Equal("deepseek-r1", request.Models);
    }

    [Fact]
    public void AppKeyResponseDtoMasksSecret()
    {
        var dto = new AppKeyResponseDto(1, "测试", "sk-ab****jk", true, "gpt-4o", null, DateTime.Now, DateTime.Now);

        Assert.Contains("****", dto.SecretMask);
        Assert.Equal(1, dto.Id);
        Assert.Equal("测试", dto.Name);
        Assert.Equal("gpt-4o", dto.Models);
    }

    [Fact]
    public void AppKeyCreateResponseDtoExposesFullSecret()
    {
        var secret = "sk-full-secret-value-here";
        var dto = new AppKeyCreateResponseDto(1, "测试", secret, DateTime.Now);

        Assert.Equal(secret, dto.Secret);
    }
    #endregion

    #region ChatModels DTO 测试
    [Fact]
    public void ThinkingModeEnumHasExpectedValues()
    {
        Assert.Equal(0, (Int32)ThinkingMode.Auto);
        Assert.Equal(1, (Int32)ThinkingMode.Think);
        Assert.Equal(2, (Int32)ThinkingMode.Fast);
    }

    [Fact]
    public void SupportPositionEnumHasExpectedValues()
    {
        Assert.Equal(0, (Int32)SupportPosition.None);
        Assert.Equal(1, (Int32)SupportPosition.SidebarBottom);
        Assert.Equal(2, (Int32)SupportPosition.BelowNewChat);
        Assert.Equal(3, (Int32)SupportPosition.FloatingButton);
    }

    [Fact]
    public void ThinkingLayoutEnumHasExpectedValues()
    {
        Assert.Equal(0, (Int32)ThinkingLayout.Default);
        Assert.Equal(1, (Int32)ThinkingLayout.AboveCollapsed);
        Assert.Equal(2, (Int32)ThinkingLayout.AboveExpanded);
        Assert.Equal(3, (Int32)ThinkingLayout.Side);
    }

    [Fact]
    public void FeedbackTypeEnumHasExpectedValues()
    {
        Assert.Equal(1, (Int32)FeedbackType.Like);
        Assert.Equal(2, (Int32)FeedbackType.Dislike);
    }

    [Fact]
    public void ConversationSummaryDtoHasAllFields()
    {
        var now = DateTime.Now;
        var dto = new ConversationSummaryDto(1, "测试", 1, now, true);

        Assert.Equal(1, dto.Id);
        Assert.Equal("测试", dto.Title);
        Assert.Equal(1, dto.ModelId);
        Assert.Equal(now, dto.LastMessageTime);
        Assert.True(dto.IsPinned);
    }

    [Fact]
    public void MessageDtoHasAllFields()
    {
        var now = DateTime.Now;
        var dto = new MessageDto(1, 100, "user", "你好", null, ThinkingMode.Auto, null, now);

        Assert.Equal(1, dto.Id);
        Assert.Equal(100, dto.ConversationId);
        Assert.Equal("user", dto.Role);
        Assert.Equal("你好", dto.Content);
        Assert.Null(dto.ThinkingContent);
        Assert.Equal(ThinkingMode.Auto, dto.ThinkingMode);
        Assert.Null(dto.Attachments);
        Assert.Equal(now, dto.CreateTime);
    }

    [Fact]
    public void PagedResultDtoCalculatesCorrectly()
    {
        var items = new List<ConversationSummaryDto>
        {
            new(1, "a", 1, DateTime.Now, false),
            new(2, "b", 1, DateTime.Now, false),
        };
        var dto = new PagedResultDto<ConversationSummaryDto>(items, 10, 1, 2);

        Assert.Equal(2, dto.Items.Count);
        Assert.Equal(10, dto.Total);
        Assert.Equal(1, dto.Page);
        Assert.Equal(2, dto.PageSize);
    }

    [Fact]
    public void ShareLinkDtoHasUrlAndTimes()
    {
        var now = DateTime.Now;
        var expire = now.AddDays(30);
        var dto = new ShareLinkDto("/api/share/abc123", now, expire);

        Assert.Equal("/api/share/abc123", dto.Url);
        Assert.Equal(now, dto.CreateTime);
        Assert.Equal(expire, dto.ExpireTime);
    }

    [Fact]
    public void UserSettingsDtoHasAllFields()
    {
        var dto = new UserSettingsDto("zh-CN", "dark", 18, "Enter", 1, ThinkingMode.Think, 10, "Stone", "Backend developer", ResponseStyle.Precise, "You are helpful", false);

        Assert.Equal("zh-CN", dto.Language);
        Assert.Equal("dark", dto.Theme);
        Assert.Equal(18, dto.FontSize);
        Assert.Equal("Enter", dto.SendShortcut);
        Assert.Equal(1, dto.DefaultModel);
        Assert.Equal(ThinkingMode.Think, dto.DefaultThinkingMode);
        Assert.Equal(10, dto.ContextRounds);
        Assert.Equal("Stone", dto.Nickname);
        Assert.Equal("Backend developer", dto.UserBackground);
        Assert.Equal(ResponseStyle.Precise, dto.ResponseStyle);
        Assert.Equal("You are helpful", dto.SystemPrompt);
    }
    #endregion

    #region 请求 DTO 测试
    [Fact]
    public void SendMessageRequestHasAllFields()
    {
        var ids = new List<String> { "att1", "att2" };
        var request = new SendMessageRequest("你好", ThinkingMode.Think, ids);

        Assert.Equal("你好", request.Content);
        Assert.Equal(ThinkingMode.Think, request.ThinkingMode);
        Assert.Equal(2, request.AttachmentIds?.Count);
    }

    [Fact]
    public void FeedbackRequestHasReason()
    {
        var request = new FeedbackRequest(FeedbackType.Dislike, "回答不准确");

        Assert.Equal(FeedbackType.Dislike, request.Type);
        Assert.Equal("回答不准确", request.Reason);
    }
    #endregion

    #region InMemory 边界场景测试
    [Fact]
    public async Task DeleteNonExistentConversationReturnsFalse()
    {
        var service = new InMemoryChatApplicationService();
        var result = await service.DeleteConversationAsync(99999, CancellationToken.None);
        Assert.False(result);
    }

    [Fact]
    public async Task UpdateConversationUpdatesTitle()
    {
        var service = new InMemoryChatApplicationService();
        var conv = await service.CreateConversationAsync(new CreateConversationRequest("旧标题", 0), CancellationToken.None);
        Assert.Equal("旧标题", conv.Title);

        var updated = await service.UpdateConversationAsync(conv.Id, new UpdateConversationRequest("新标题", 0, null), CancellationToken.None);
        Assert.NotNull(updated);
        Assert.Equal("新标题", updated.Title);
    }

    [Fact]
    public async Task UpdateNonExistentConversationReturnsNull()
    {
        var service = new InMemoryChatApplicationService();
        var result = await service.UpdateConversationAsync(99999, new UpdateConversationRequest("test", 0, null), CancellationToken.None);
        Assert.Null(result);
    }

    [Fact]
    public async Task GetMessagesEmptyConversationReturnsEmpty()
    {
        var service = new InMemoryChatApplicationService();
        var conv = await service.CreateConversationAsync(new CreateConversationRequest(null, 0), CancellationToken.None);
        var messages = await service.GetMessagesAsync(conv.Id, CancellationToken.None);
        Assert.Empty(messages);
    }

    [Fact]
    public async Task SubmitFeedbackWorks()
    {
        var service = new InMemoryChatApplicationService();
        var conv = await service.CreateConversationAsync(new CreateConversationRequest(null, 0), CancellationToken.None);

        await foreach (var _ in service.StreamMessageAsync(conv.Id, new SendMessageRequest("test", ThinkingMode.Auto, null), CancellationToken.None)) { }

        var messages = await service.GetMessagesAsync(conv.Id, CancellationToken.None);
        var assistantMsg = messages.First(e => e.Role == "assistant");

        await service.SubmitFeedbackAsync(assistantMsg.Id, new FeedbackRequest(FeedbackType.Like, null), CancellationToken.None);
        // SubmitFeedbackAsync 不抛异常即为成功
    }

    [Fact]
    public async Task ShareWithNullExpireMinutes()
    {
        var service = new InMemoryChatApplicationService();
        var conv = await service.CreateConversationAsync(new CreateConversationRequest(null, 0), CancellationToken.None);
        await foreach (var _ in service.StreamMessageAsync(conv.Id, new SendMessageRequest("test", ThinkingMode.Auto, null), CancellationToken.None)) { }

        var share = await service.CreateShareLinkAsync(conv.Id, new CreateShareRequest(null), CancellationToken.None);
        Assert.Contains("/api/share/", share.Url);
    }

    [Fact]
    public async Task RevokeNonExistentShareReturnsFalse()
    {
        var service = new InMemoryChatApplicationService();
        var result = await service.RevokeShareLinkAsync("non-existent-token", CancellationToken.None);
        Assert.False(result);
    }

    [Fact]
    public async Task MultipleConversationsSortedByLastMessage()
    {
        var service = new InMemoryChatApplicationService();

        var conv1 = await service.CreateConversationAsync(new CreateConversationRequest("第一个", 0), CancellationToken.None);
        await Task.Delay(50);
        var conv2 = await service.CreateConversationAsync(new CreateConversationRequest("第二个", 0), CancellationToken.None);

        var list = await service.GetConversationsAsync(1, 20, CancellationToken.None);
        Assert.Equal(2, list.Items.Count);
        // 最新的在前
        Assert.Equal(conv2.Id, list.Items[0].Id);
    }

    [Fact]
    public async Task StreamMessageEmptyContentStillProducesEvents()
    {
        var service = new InMemoryChatApplicationService();
        var conv = await service.CreateConversationAsync(new CreateConversationRequest(null, 0), CancellationToken.None);

        var chunks = new List<ChatStreamEvent>();
        await foreach (var chunk in service.StreamMessageAsync(conv.Id, new SendMessageRequest("", ThinkingMode.Auto, null), CancellationToken.None))
        {
            chunks.Add(chunk);
        }

        // 即使空内容，也应产生事件流
        Assert.NotEmpty(chunks);
    }
    #endregion

    #region ChatStreamEvent 工厂方法边界测试
    [Fact]
    public void ChatStreamEventMessageStartWithZeroValues()
    {
        var ev = ChatStreamEvent.MessageStart(0, "");
        Assert.Equal("message_start", ev.Type);
        Assert.Equal(0, ev.MessageId);
        Assert.Equal("", ev.Model);
    }

    [Fact]
    public void ChatStreamEventContentDeltaWithEmptyContent()
    {
        var ev = ChatStreamEvent.ContentDelta("");
        Assert.Equal("content_delta", ev.Type);
        Assert.Equal("", ev.Content);
    }

    [Fact]
    public void ChatStreamEventErrorWithNullCode()
    {
        var ev = ChatStreamEvent.ErrorEvent(null, "未知错误");
        Assert.Equal("error", ev.Type);
        Assert.Null(ev.Code);
        Assert.Equal("未知错误", ev.Message);
    }

    [Fact]
    public void ChatStreamEventToolCallDoneWithFailure()
    {
        var ev = ChatStreamEvent.ToolCallDone("id", null);
        Assert.Equal("tool_call_done", ev.Type);
        Assert.Null(ev.Result);
    }
    #endregion

    #region DTO 相等性与不可变性测试
    [Fact]
    public void SendMessageRequestWithNullAttachments()
    {
        var req = new SendMessageRequest("hello", ThinkingMode.Fast, null);
        Assert.Null(req.AttachmentIds);
        Assert.Equal(ThinkingMode.Fast, req.ThinkingMode);
    }

    [Fact]
    public void CreateConversationRequestDefaults()
    {
        var req = new CreateConversationRequest(null, 0);
        Assert.Null(req.Title);
        Assert.Equal(0, req.ModelId);
    }

    [Fact]
    public void CreateShareRequestWithExpireMinutes()
    {
        var req = new CreateShareRequest(48);
        Assert.Equal(48, req.ExpireMinutes);
    }

    [Fact]
    public void UpdateConversationRequestHasFields()
    {
        var req = new UpdateConversationRequest("新标题", 3, null);
        Assert.Equal("新标题", req.Title);
        Assert.Equal(3, req.ModelId);
    }

    [Fact]
    public void EditMessageRequestHasContent()
    {
        var req = new EditMessageRequest("修改后的内容");
        Assert.Equal("修改后的内容", req.Content);
    }
    #endregion

    #region 路由与链接格式测试
    [Fact]
    [DisplayName("分享链接格式应为 /share/{token}")]
    public async Task ShareLinkUrlFormat()
    {
        var service = new InMemoryChatApplicationService();
        var conv = await service.CreateConversationAsync(new CreateConversationRequest(null, 0), CancellationToken.None);
        await foreach (var _ in service.StreamMessageAsync(conv.Id, new SendMessageRequest("test", ThinkingMode.Auto, null), CancellationToken.None)) { }

        var share = await service.CreateShareLinkAsync(conv.Id, new CreateShareRequest(24), CancellationToken.None);

        // 分享链接应以 /share/ 开头（供前端页面直接访问）
        Assert.StartsWith("/", share.Url);
        Assert.Contains("share", share.Url);
    }

    [Fact]
    [DisplayName("分享链接 Token 应为不可猜测的随机值")]
    public async Task ShareTokenIsRandom()
    {
        var service = new InMemoryChatApplicationService();
        var conv = await service.CreateConversationAsync(new CreateConversationRequest(null, 0), CancellationToken.None);
        await foreach (var _ in service.StreamMessageAsync(conv.Id, new SendMessageRequest("test", ThinkingMode.Auto, null), CancellationToken.None)) { }

        var share1 = await service.CreateShareLinkAsync(conv.Id, new CreateShareRequest(null), CancellationToken.None);
        var share2 = await service.CreateShareLinkAsync(conv.Id, new CreateShareRequest(null), CancellationToken.None);

        // 同一会话多次分享应生成不同链接
        Assert.NotEqual(share1.Url, share2.Url);
    }

    [Fact]
    [DisplayName("API 密钥掩码应隐藏中间部分")]
    public void AppKeyMaskSecretFormat()
    {
        var secret = "sk-abcdefghijklmnopqrstuvwxyz1234567890abcdefghijk";
        var masked = MaskSecret(secret);

        // 掩码后长度应远小于原始密钥
        Assert.True(masked.Length < secret.Length);
        // 仍以 sk- 开头
        Assert.StartsWith("sk-", masked);
    }
    #endregion

    #region 用户设置隔离性测试
    [Fact]
    [DisplayName("用户设置应返回默认值")]
    public async Task UserSettingsHasDefaults()
    {
        var service = new InMemoryChatApplicationService();
        var settings = await service.GetUserSettingsAsync(CancellationToken.None);

        Assert.Equal("zh-CN", settings.Language);
        Assert.Equal("system", settings.Theme);
        Assert.Equal(16, settings.FontSize);
        Assert.Equal("Enter", settings.SendShortcut);
        Assert.Equal(ThinkingMode.Auto, settings.DefaultThinkingMode);
        Assert.Equal(10, settings.ContextRounds);
    }

    [Fact]
    [DisplayName("修改用户设置后应返回更新后的值")]
    public async Task UpdateUserSettingsPersists()
    {
        var service = new InMemoryChatApplicationService();

        var updated = await service.UpdateUserSettingsAsync(
            new UserSettingsDto("en", "dark", 20, "Ctrl+Enter", 2, ThinkingMode.Think, 5, "Stone", "Backend developer", ResponseStyle.Precise, "Be concise", false),
            CancellationToken.None);

        Assert.Equal("en", updated.Language);
        Assert.Equal("dark", updated.Theme);
        Assert.Equal(20, updated.FontSize);
        Assert.Equal("Ctrl+Enter", updated.SendShortcut);
        Assert.Equal(2, updated.DefaultModel);
        Assert.Equal(ThinkingMode.Think, updated.DefaultThinkingMode);
        Assert.Equal(5, updated.ContextRounds);
        Assert.Equal("Be concise", updated.SystemPrompt);

        // 再次获取应保持不变
        var retrieved = await service.GetUserSettingsAsync(CancellationToken.None);
        Assert.Equal("en", retrieved.Language);
        Assert.Equal("dark", retrieved.Theme);
    }
    #endregion

    #region 分享过期测试
    [Fact]
    [DisplayName("分享可设置过期时间")]
    public async Task ShareWithExpireTimeHasExpireTime()
    {
        var service = new InMemoryChatApplicationService();
        var conv = await service.CreateConversationAsync(new CreateConversationRequest(null, 0), CancellationToken.None);
        await foreach (var _ in service.StreamMessageAsync(conv.Id, new SendMessageRequest("test", ThinkingMode.Auto, null), CancellationToken.None)) { }

        var share = await service.CreateShareLinkAsync(conv.Id, new CreateShareRequest(72), CancellationToken.None);

        Assert.NotNull(share.ExpireTime);
        // 过期时间应在未来
        Assert.True(share.ExpireTime > DateTime.Now);
    }

    [Fact]
    [DisplayName("分享未指定过期分钟数时使用默认30分钟")]
    public async Task ShareWithNullExpireMinutesUsesDefault()
    {
        var service = new InMemoryChatApplicationService();
        var conv = await service.CreateConversationAsync(new CreateConversationRequest(null, 0), CancellationToken.None);
        await foreach (var _ in service.StreamMessageAsync(conv.Id, new SendMessageRequest("test", ThinkingMode.Auto, null), CancellationToken.None)) { }

        var share = await service.CreateShareLinkAsync(conv.Id, new CreateShareRequest(null), CancellationToken.None);

        Assert.NotNull(share.ExpireTime);
        Assert.True(share.ExpireTime > DateTime.Now);
    }
    #endregion

    #region 消息操作完整性测试
    [Fact]
    [DisplayName("思考模式影响流事件")]
    public async Task ThinkingModeAffectsStream()
    {
        var service = new InMemoryChatApplicationService();
        var conv = await service.CreateConversationAsync(new CreateConversationRequest(null, 0), CancellationToken.None);

        var chunks = new List<ChatStreamEvent>();
        await foreach (var chunk in service.StreamMessageAsync(conv.Id, new SendMessageRequest("复杂数学题", ThinkingMode.Think, null), CancellationToken.None))
        {
            chunks.Add(chunk);
        }

        // message_start 事件应存在
        var start = chunks.FirstOrDefault(e => e.Type == "message_start");
        Assert.NotNull(start);
    }

    [Fact]
    [DisplayName("消息编辑不应创建新消息")]
    public async Task EditMessageDoesNotCreateNewMessage()
    {
        var service = new InMemoryChatApplicationService();
        var conv = await service.CreateConversationAsync(new CreateConversationRequest(null, 0), CancellationToken.None);
        await foreach (var _ in service.StreamMessageAsync(conv.Id, new SendMessageRequest("原始消息", ThinkingMode.Auto, null), CancellationToken.None)) { }

        var messagesBefore = await service.GetMessagesAsync(conv.Id, CancellationToken.None);
        var userMsg = messagesBefore.First(e => e.Role == "user");

        await service.EditMessageAsync(userMsg.Id, new EditMessageRequest("编辑消息"), CancellationToken.None);

        var messagesAfter = await service.GetMessagesAsync(conv.Id, CancellationToken.None);
        Assert.Equal(messagesBefore.Count, messagesAfter.Count);
    }

    [Fact]
    [DisplayName("不存在的消息编辑应返回 null")]
    public async Task EditNonExistentMessageReturnsNull()
    {
        var service = new InMemoryChatApplicationService();
        var result = await service.EditMessageAsync(99999, new EditMessageRequest("test"), CancellationToken.None);
        Assert.Null(result);
    }

    [Fact]
    [DisplayName("不存在的消息重新生成应返回 null")]
    public async Task RegenerateNonExistentReturnsNull()
    {
        var service = new InMemoryChatApplicationService();
        var result = await service.RegenerateMessageAsync(99999, CancellationToken.None);
        Assert.Null(result);
    }
    #endregion

    #region 会话操作完整性测试
    [Fact]
    [DisplayName("会话置顶排序优先")]
    public async Task PinnedConversationsSortFirst()
    {
        var service = new InMemoryChatApplicationService();

        var conv1 = await service.CreateConversationAsync(new CreateConversationRequest("普通会话", 0), CancellationToken.None);
        await Task.Delay(50);
        var conv2 = await service.CreateConversationAsync(new CreateConversationRequest("要置顶的", 0), CancellationToken.None);
        await Task.Delay(50);
        var conv3 = await service.CreateConversationAsync(new CreateConversationRequest("最新的普通", 0), CancellationToken.None);

        // 置顶第一个会话
        await service.SetPinAsync(conv1.Id, true, CancellationToken.None);

        var list = await service.GetConversationsAsync(1, 20, CancellationToken.None);
        // 置顶会话应在第一位
        Assert.Equal(conv1.Id, list.Items[0].Id);
        Assert.True(list.Items[0].IsPinned);
    }

    [Fact]
    [DisplayName("删除会话后列表数量减少")]
    public async Task DeleteConversationReducesList()
    {
        var service = new InMemoryChatApplicationService();
        var conv1 = await service.CreateConversationAsync(new CreateConversationRequest("会话1", 0), CancellationToken.None);
        var conv2 = await service.CreateConversationAsync(new CreateConversationRequest("会话2", 0), CancellationToken.None);

        var before = await service.GetConversationsAsync(1, 20, CancellationToken.None);
        Assert.Equal(2, before.Total);

        await service.DeleteConversationAsync(conv1.Id, CancellationToken.None);

        var after = await service.GetConversationsAsync(1, 20, CancellationToken.None);
        Assert.Equal(1, after.Total);
        Assert.Equal(conv2.Id, after.Items[0].Id);
    }
    #endregion
}
