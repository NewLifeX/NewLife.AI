using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Reflection;
using NewLife.AI.Interfaces;
using NewLife.AI.Tools;
using NewLife.ChatAI.Entity;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>ToolRegistry 工具同步辅助方法单元测试</summary>
[DisplayName("ToolRegistry 同步辅助方法测试")]
public class ToolSyncEngineTests
{
    [Fact]
    [DisplayName("NormalizeTriggers 去空白去重并统一分隔符")]
    public void NormalizeTriggers_ShouldTrimDistinctAndJoinByComma()
    {
        var value = ToolRegistry.NormalizeTriggers("天气, 天气，查询天气,查询天气 ,, ");

        Assert.Equal("天气,查询天气", value);
    }

    [Fact]
    [DisplayName("DescribeMethod 优先使用 DisplayNameAttribute 作为显示名")]
    public void DescribeMethod_ShouldUseDisplayNameAttribute()
    {
        var method = typeof(SampleToolService).GetMethod(nameof(SampleToolService.QueryWeather))!;
        INativeTool model = new SampleNativeTool();

        ToolRegistry.DescribeMethod(typeof(SampleToolService), method, model);

        Assert.Equal("天气查询", model.DisplayName);
        Assert.Equal("query_weather", model.Name);
        Assert.Equal("网络", model.Category);
        Assert.Equal("查询天气,看天气", model.Triggers);
        Assert.True(model.IsSystem);
        Assert.True(model.Enable);
    }

    [Fact]
    [DisplayName("ResolveDisplayName 描述首句超长时返回空")]
    public void ResolveDisplayName_LongDescription_ReturnsEmpty()
    {
        var method = typeof(LongDescriptionToolService).GetMethod(nameof(LongDescriptionToolService.GetCenterTimeAchievementRate))!;
        var description = method.GetCustomAttribute<DescriptionAttribute>()!.Description;

        var displayName = ToolRegistry.ResolveDisplayName(method, description, "get_center_time_achievement_rate");

        Assert.Equal(String.Empty, displayName);
    }

    [Fact]
    [DisplayName("ResolveDisplayName 描述首句可用时作为显示名")]
    public void ResolveDisplayName_ShortDescription_UsesFirstSentence()
    {
        var method = typeof(ShortDescriptionToolService).GetMethod(nameof(ShortDescriptionToolService.ShortDescriptionTool))!;
        var description = method.GetCustomAttribute<DescriptionAttribute>()!.Description;

        var displayName = ToolRegistry.ResolveDisplayName(method, description, "short_description_tool");

        Assert.Equal("查询天气概况", displayName);
    }

    [Fact]
    [DisplayName("ResolveDisplayName 缺少描述时返回空")]
    public void ResolveDisplayName_MissingDescription_ReturnsEmpty()
    {
        var method = typeof(ShortDescriptionToolService).GetMethod(nameof(ShortDescriptionToolService.ShortDescriptionTool))!;

        var displayName = ToolRegistry.ResolveDisplayName(method, null, "short_description_tool");

        Assert.Equal(String.Empty, displayName);
    }

    [Fact]
    [DisplayName("ResolveDisplayName 超长 DisplayName 标注截断到字段上限")]
    public void ResolveDisplayName_LongAttribute_TruncatesToMaxLength()
    {
        var method = typeof(LongNameToolService).GetMethod(nameof(LongNameToolService.LongNameTool))!;

        var displayName = ToolRegistry.ResolveDisplayName(method, null, "long_name_tool");

        Assert.Equal(ToolRegistry.MaxDisplayNameLength, displayName.Length);
    }

    [Fact]
    [DisplayName("SyncNativeTools 描述首句超长时显示名留空")]
    public void SyncNativeTools_LongDescription_SavesEmptyDisplayName()
    {
        var registry = new ToolRegistry();
        registry.AddTools<LongDescriptionToolService>();

        var saved = new List<SampleNativeTool>();
        var count = registry.SyncNativeTools<SampleNativeTool>(_ => null, saved.Add);

        Assert.Equal(1, count);
        var record = Assert.Single(saved);
        Assert.True(String.IsNullOrEmpty(record.DisplayName));
    }

    [Fact]
    [DisplayName("SyncNativeTools 新增记录时写入显示名源文")]
    public void SyncNativeTools_NewRecord_WritesDisplayName()
    {
        var registry = new ToolRegistry();
        registry.AddTools<SampleToolService>();

        var saved = new List<SampleNativeTool>();
        var count = registry.SyncNativeTools<SampleNativeTool>(_ => null, saved.Add);

        Assert.Equal(1, count);
        var record = Assert.Single(saved);
        Assert.Equal("query_weather", record.Name);
        Assert.Equal("天气查询", record.DisplayName);
        Assert.Equal("网络", record.Category);
    }

    [Fact]
    [DisplayName("SyncNativeTools 重扫时覆盖未锁定记录的分类")]
    public void SyncNativeTools_ExistingRecord_UpdatesCategory()
    {
        var registry = new ToolRegistry();
        registry.AddTools<SampleToolService>();

        var existing = new SampleNativeTool { Name = "query_weather", Category = "旧分类" };
        var saved = new List<SampleNativeTool>();

        registry.SyncNativeTools<SampleNativeTool>(_ => existing, saved.Add);

        Assert.Equal("网络", existing.Category);
        Assert.Single(saved);
    }

    [Fact]
    [DisplayName("SyncNativeTools 锁定记录仍同步代码声明的分类")]
    public void SyncNativeTools_LockedRecord_UpdatesCategory()
    {
        var registry = new ToolRegistry();
        registry.AddTools<SampleToolService>();

        var existing = new SampleNativeTool { Name = "query_weather", Category = "手工分类", IsLocked = true };
        var saved = new List<SampleNativeTool>();

        registry.SyncNativeTools<SampleNativeTool>(_ => existing, saved.Add);

        Assert.Equal("网络", existing.Category);
        Assert.Single(saved);
    }

    [Fact]
    [DisplayName("SyncNativeTools 锁定记录仍同步会决定模型行为的说明和触发词")]
    public void SyncNativeTools_LockedRecord_UpdatesBehaviorMetadata()
    {
        var registry = new ToolRegistry();
        registry.AddTools<SampleToolService>();

        var existing = new SampleNativeTool
        {
            Name = "query_weather",
            Description = "旧说明声称能搜技能",
            Triggers = "旧触发词",
            IsLocked = true,
        };
        var saved = new List<SampleNativeTool>();

        registry.SyncNativeTools<SampleNativeTool>(_ => existing, saved.Add);

        Assert.Contains("查询天气", existing.Description);
        Assert.Contains("查询天气", existing.Triggers);
        Assert.DoesNotContain("旧说明", existing.Description);
        Assert.Single(saved);
    }

    [Fact]
    [DisplayName("SyncNativeTools 代码未声明分类时保留手工分类")]
    public void SyncNativeTools_UndeclaredCategory_KeepsManualValue()
    {
        var registry = new ToolRegistry();
        registry.AddTools<NoCategoryToolService>();

        var existing = new SampleNativeTool { Name = "no_category_tool", Category = "手工分类" };
        var saved = new List<SampleNativeTool>();

        registry.SyncNativeTools<SampleNativeTool>(_ => existing, saved.Add);

        Assert.Equal("手工分类", existing.Category);
        Assert.Single(saved);
    }

    [Fact]
    [DisplayName("SyncNativeTools 重扫时用源文覆盖未锁定的旧显示名")]
    public void SyncNativeTools_ExistingRecord_UpdatesDisplayName()
    {
        var registry = new ToolRegistry();
        registry.AddTools<SampleToolService>();

        // 模拟历史数据：显示名停留在旧的中文源文
        var existing = new SampleNativeTool { Name = "query_weather", DisplayName = "天气查询（旧）" };
        var saved = new List<SampleNativeTool>();

        registry.SyncNativeTools<SampleNativeTool>(_ => existing, saved.Add);

        Assert.Equal("天气查询", existing.DisplayName);
        Assert.Single(saved);
    }

    [Fact]
    [DisplayName("SyncNativeTools 不改动已锁定记录的显示名")]
    public void SyncNativeTools_LockedRecord_KeepsDisplayName()
    {
        var registry = new ToolRegistry();
        registry.AddTools<SampleToolService>();

        var existing = new SampleNativeTool { Name = "query_weather", DisplayName = "手工改名", IsLocked = true };
        var saved = new List<SampleNativeTool>();

        registry.SyncNativeTools<SampleNativeTool>(_ => existing, saved.Add);

        Assert.Equal("手工改名", existing.DisplayName);
        Assert.Single(saved);
    }

    private class SampleNativeTool : INativeTool
    {
        public Int32 Id { get; set; }
        public String? Name { get; set; }
        public String? DisplayName { get; set; }
        public String? Category { get; set; }
        public String? ClassName { get; set; }
        public String? MethodName { get; set; }
        public String? Description { get; set; }
        public String? Parameters { get; set; }
        public String? Triggers { get; set; }
        public String? AssistantTriggers { get; set; }
        public Boolean Enable { get; set; }
        public Boolean IsSystem { get; set; }
        public Boolean IsLocked { get; set; }
        // ToolResponseRouting 已移除，路由由 IToolResult.Contents.Audience 替代
        public String? Providers { get; set; }
        public String? Endpoint { get; set; }
        public String? ApiKey { get; set; }
        public Int32 Sort { get; set; }
        public String? Remark { get; set; }
    }

    private class SampleToolService
    {
        [DisplayName("天气查询")]
        [Description("查询天气。用于根据城市查看天气")]
        [ToolDescription("query_weather", IsSystem = true, Category = "网络", Triggers = "查询天气， 看天气,查询天气")]
        public String QueryWeather([Description("城市名称")] String city) => city;
    }

    private class NoCategoryToolService
    {
        [DisplayName("无分类工具")]
        [Description("用于验证未声明分类时的同步行为")]
        [ToolDescription("no_category_tool")]
        public String NoCategory() => "ok";
    }

    private class LongDescriptionToolService
    {
        [ToolDescription("get_center_time_achievement_rate")]
        [Description("Get the percentage of scheduled center time that was actually achieved across all production lines during the current reporting period, including overtime and downtime adjustments")]
        public String GetCenterTimeAchievementRate() => "ok";
    }

    private class LongNameToolService
    {
        [DisplayName("这是一个用于验证显示名称超长时会被自动截断的测试工具，名称故意写得非常长以确保明显超过五十个字符的长度限制")]
        [ToolDescription("long_name_tool")]
        public String LongNameTool() => "ok";
    }

    private class ShortDescriptionToolService
    {
        [ToolDescription("short_description_tool")]
        [Description("查询天气概况。支持多城市")]
        public String ShortDescriptionTool() => "ok";
    }
}
