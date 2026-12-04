using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Tools;
using NewLife.ChatAI;
using NewLife.ChatAI.Entity;
using NewLife.ChatAI.Services;
using NewLife.ChatAI.Tools;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>SQL只读校验测试</summary>
[DisplayName("工具-SQL只读校验")]
public class SqlGuardTests
{
    [Fact]
    [DisplayName("查询语句放行")]
    public void AllowSelectAndWith()
    {
        SqlGuard.EnsureReadOnly("SELECT * FROM Orders");
        SqlGuard.EnsureReadOnly("WITH t AS (SELECT 1 AS a) SELECT * FROM t");
        SqlGuard.EnsureReadOnly("select id from Orders where Month = @month");
    }

    [Fact]
    [DisplayName("写操作被拒绝")]
    public void RejectWriteStatements()
    {
        Assert.Throws<InvalidOperationException>(() => SqlGuard.EnsureReadOnly("UPDATE Orders SET Amount = 1"));
        Assert.Throws<InvalidOperationException>(() => SqlGuard.EnsureReadOnly("DELETE FROM Orders"));
        Assert.Throws<InvalidOperationException>(() => SqlGuard.EnsureReadOnly("DROP TABLE Orders"));
        Assert.Throws<InvalidOperationException>(() => SqlGuard.EnsureReadOnly("SELECT * INTO Backup FROM Orders"));
    }

    [Fact]
    [DisplayName("多语句被拒绝")]
    public void RejectMultipleStatements()
    {
        Assert.Throws<InvalidOperationException>(() => SqlGuard.EnsureReadOnly("SELECT 1; DELETE FROM Orders"));
    }

    [Fact]
    [DisplayName("字符串字面量中的关键字不误判")]
    public void IgnoreKeywordsInsideLiteral()
    {
        SqlGuard.EnsureReadOnly("SELECT 'delete from Orders' AS Note");
        SqlGuard.EnsureReadOnly("SELECT 'it''s update' AS Note");
    }

    [Fact]
    [DisplayName("可执行注释被拒绝")]
    public void RejectExecutableComments()
    {
        Assert.Throws<InvalidOperationException>(() => SqlGuard.EnsureReadOnly("SELECT 1 /*!50000 DROP TABLE Orders */"));
        Assert.Throws<InvalidOperationException>(() => SqlGuard.EnsureReadOnly("SELECT /*+ MAX_EXECUTION_TIME(1) */ 1"));
    }

    [Fact]
    [DisplayName("参数提取识别引号内整段占位符，忽略普通文本与系统变量")]
    public void ExtractParameters()
    {
        var names = SqlGuard.FindParameters("SELECT * FROM Orders WHERE Month = @month AND Owner = @owner AND Note = '@note' AND Mail LIKE '%@qq.com' AND @@ROWCOUNT > 0");

        Assert.Contains("month", names);
        Assert.Contains("owner", names);
        // 驱动绑定会跳过引号内容，整段占位符必须自己插值，否则 ds='@date' 会原样下发并静默查到 0 行
        Assert.Contains("note", names);
        Assert.DoesNotContain("qq", names);
        Assert.DoesNotContain("ROWCOUNT", names);
    }

    [Fact]
    [DisplayName("空语句被拒绝")]
    public void RejectEmpty()
    {
        Assert.Throws<InvalidOperationException>(() => SqlGuard.EnsureReadOnly("   "));
        Assert.Throws<InvalidOperationException>(() => SqlGuard.EnsureReadOnly(null));
    }
}

/// <summary>密钥加解密测试</summary>
[DisplayName("工具-密钥加解密")]
public class SecretProtectorTests
{
    [Fact]
    [DisplayName("未配置密钥时原样存储")]
    public void PlainWhenNoKey()
    {
        var old = Environment.GetEnvironmentVariable(SecretProtector.KeyVariable);
        try
        {
            Environment.SetEnvironmentVariable(SecretProtector.KeyVariable, null);

            var stored = SecretProtector.Protect("sk-123456");
            Assert.Equal("sk-123456", stored);
            Assert.Equal("sk-123456", SecretProtector.Unprotect(stored));
        }
        finally
        {
            Environment.SetEnvironmentVariable(SecretProtector.KeyVariable, old);
        }
    }

    [Fact]
    [DisplayName("配置密钥后加密并可解密")]
    public void EncryptAndDecrypt()
    {
        var old = Environment.GetEnvironmentVariable(SecretProtector.KeyVariable);
        try
        {
            Environment.SetEnvironmentVariable(SecretProtector.KeyVariable, "unit-test-key");

            var stored = SecretProtector.Protect("sk-abcdef");
            Assert.StartsWith("enc:v1:", stored);
            Assert.DoesNotContain("abcdef", stored!);
            Assert.Equal("sk-abcdef", SecretProtector.Unprotect(stored));
        }
        finally
        {
            Environment.SetEnvironmentVariable(SecretProtector.KeyVariable, old);
        }
    }

    [Fact]
    [DisplayName("重复加密不叠加")]
    public void ProtectIsIdempotent()
    {
        var old = Environment.GetEnvironmentVariable(SecretProtector.KeyVariable);
        try
        {
            Environment.SetEnvironmentVariable(SecretProtector.KeyVariable, "unit-test-key");

            var stored = SecretProtector.Protect("sk-abcdef");
            Assert.Equal(stored, SecretProtector.Protect(stored));
            Assert.Equal("sk-abcdef", SecretProtector.Unprotect(stored));
        }
        finally
        {
            Environment.SetEnvironmentVariable(SecretProtector.KeyVariable, old);
        }
    }

    [Fact]
    [DisplayName("打码仅保留末四位")]
    public void MaskKeepsTail()
    {
        Assert.Equal("****cdef", SecretProtector.Mask("sk-abcdef"));
        Assert.Equal("****", SecretProtector.Mask("abc"));
        Assert.Equal("", SecretProtector.Mask(null));
    }
}

/// <summary>外部工具触发词链路测试。验证 SkillService 把来源匹配到的工具并入本轮工具集合</summary>
[DisplayName("工具-触发词链路")]
public class ToolTriggerTests
{
    private sealed class StubSource : ICustomToolSource
    {
        public IList<ToolDescriptor> Tools { get; } = [];

        public IList<ToolDescriptor> GetEnabledTools() => Tools;

        public Boolean IsVisibleTo(ToolDescriptor tool, Int32 userId) => true;

        public Task<String> ExecuteAsync(ToolDescriptor tool, String? arguments, ToolCallContext? context, CancellationToken cancellationToken = default) => Task.FromResult("");
    }

    private sealed class StubSkillService(StubSource source) : SkillService(new ChatSetting(), null!, source)
    {
        public IList<NativeTool> NativeTools { get; } = [];

        protected override IList<NativeTool> GetNativeToolsForTriggerMatch() => NativeTools;
    }

    [Fact]
    [DisplayName("用户消息命中外部工具触发词时并入工具集合")]
    public void UserContent_MatchesCustomToolTriggers()
    {
        var source = new StubSource();
        source.Tools.Add(new ToolDescriptor
        {
            Name = "sales_query",
            Triggers = "销售额,营业额",
            AssistantTriggers = "报表已生成",
        });
        var service = new StubSkillService(source);
        service.NativeTools.Add(new NativeTool { Name = "get_time", Triggers = "几点,时间" });

        var names = service.MatchNativeToolNamesByContent("帮我查一下本月销售额");

        Assert.Contains("sales_query", names);
        Assert.DoesNotContain("get_time", names);
    }

    [Fact]
    [DisplayName("助手回复命中外部工具助手触发词时并入工具集合")]
    public void AssistantContent_MatchesCustomToolAssistantTriggers()
    {
        var source = new StubSource();
        source.Tools.Add(new ToolDescriptor
        {
            Name = "sales_query",
            Triggers = "销售额",
            AssistantTriggers = "报表已生成",
        });
        var service = new StubSkillService(source);

        var names = service.MatchNativeToolNamesByAssistantContent("报表已生成，请查看");

        Assert.Contains("sales_query", names);
    }

    [Fact]
    [DisplayName("未命中或未配置触发词时不返回外部工具")]
    public void NoMatch_ReturnsEmpty()
    {
        var source = new StubSource();
        source.Tools.Add(new ToolDescriptor { Name = "no_trigger" });
        source.Tools.Add(new ToolDescriptor { Name = "sales_query", Triggers = "销售额" });
        var service = new StubSkillService(source);

        Assert.DoesNotContain("no_trigger", service.MatchNativeToolNamesByContent("随便聊聊"));
        Assert.DoesNotContain("sales_query", service.MatchNativeToolNamesByContent("随便聊聊"));
    }
}
