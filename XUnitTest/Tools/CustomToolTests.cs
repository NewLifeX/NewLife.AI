using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using NewLife.ChatAI;
using NewLife.ChatAI.Entity;
using NewLife.ChatAI.Services;
using NewLife.ChatAI.Tools;
using NewLife.Data;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>SQL只读校验测试</summary>
[DisplayName("自定义工具-SQL只读校验")]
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
    [DisplayName("参数提取忽略字面量与系统变量")]
    public void ExtractParameters()
    {
        var names = SqlGuard.FindParameters("SELECT * FROM Orders WHERE Month = @month AND Owner = @owner AND Note = '@fake' AND @@ROWCOUNT > 0");

        Assert.Contains("month", names);
        Assert.Contains("owner", names);
        Assert.DoesNotContain("fake", names);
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

/// <summary>结果格式化测试</summary>
[DisplayName("自定义工具-结果格式化")]
public class ToolResultFormatterTests
{
    private static DbTable CreateTable(Int32 rows)
    {
        var dt = new DataTable();
        dt.Columns.Add("Month", typeof(String));
        dt.Columns.Add("Total", typeof(Int32));
        for (var i = 0; i < rows; i++) dt.Rows.Add($"2026-{i + 1:00}", (i + 1) * 100);

        var table = new DbTable();
        table.Read(dt);
        return table;
    }

    [Fact]
    [DisplayName("Markdown表格包含表头与总行数")]
    public void BuildMarkdownTable()
    {
        var text = ToolResultFormatter.ToMarkdownTable(CreateTable(3), 10);

        Assert.Contains("共 3 行", text);
        Assert.Contains("| Month | Total |", text);
        Assert.Contains("2026-01", text);
        Assert.DoesNotContain("已截断", text);
    }

    [Fact]
    [DisplayName("超过最大行数时截断并提示")]
    public void TruncateByRows()
    {
        var text = ToolResultFormatter.ToMarkdownTable(CreateTable(5), 2);

        Assert.Contains("共 5 行", text);
        Assert.Contains("返回前 2 行（已截断）", text);
        Assert.DoesNotContain("2026-05", text);
    }

    [Fact]
    [DisplayName("空结果返回0行")]
    public void EmptyResult()
    {
        var text = ToolResultFormatter.ToMarkdownTable(null, 10);

        Assert.Contains("共 0 行", text);
    }

    [Fact]
    [DisplayName("单元格中的竖线与换行被转义")]
    public void EscapeCells()
    {
        var dt = new DataTable();
        dt.Columns.Add("Note", typeof(String));
        dt.Rows.Add("a|b\r\nc");

        var table = new DbTable();
        table.Read(dt);
        var text = ToolResultFormatter.ToMarkdownTable(table, 10);

        Assert.Contains("a\\|b  c", text);
    }

    [Fact]
    [DisplayName("JSON结果按路径提取")]
    public void ExtractJsonPath()
    {
        var json = """{"data":{"items":[{"id":1}]}}""";
        var text = ToolResultFormatter.FromJson(json, "data.items", 8000);

        Assert.Contains("\"id\":1", text.Replace(" ", ""));
    }

    [Fact]
    [DisplayName("超长文本被截断")]
    public void TruncateJsonText()
    {
        var text = ToolResultFormatter.FromJson(new String('x', 200), null, 50);

        Assert.Contains("已达字符上限", text);
        Assert.True(text.Length < 200);
    }
}

/// <summary>执行配置解析测试</summary>
[DisplayName("自定义工具-执行配置解析")]
public class CustomToolOperationTests
{
    [Fact]
    [DisplayName("SQL配置解析并补默认值")]
    public void ParseSqlDefaults()
    {
        var op = CustomToolOperation.ParseSql("""{"sql":"SELECT 1"}""");

        Assert.Equal(200, op.MaxRows);
        Assert.Equal(30, op.Timeout);
    }

    [Fact]
    [DisplayName("SQL配置含写操作时拒绝")]
    public void SqlRejectsWrite()
    {
        Assert.Throws<InvalidOperationException>(() => CustomToolOperation.ParseSql("""{"sql":"DELETE FROM t"}"""));
    }

    [Fact]
    [DisplayName("空SQL被拒绝")]
    public void SqlRejectsEmpty()
    {
        Assert.Throws<InvalidOperationException>(() => CustomToolOperation.ParseSql("""{"maxRows":10}"""));
        Assert.Throws<InvalidOperationException>(() => CustomToolOperation.ParseSql(""));
    }

    [Fact]
    [DisplayName("非法JSON被拒绝")]
    public void RejectBrokenJson()
    {
        Assert.Throws<InvalidOperationException>(() => CustomToolOperation.ParseSql("{not json"));
    }

    [Fact]
    [DisplayName("HTTP方法白名单校验")]
    public void HttpMethodValidation()
    {
        var op = CustomToolOperation.ParseHttp("""{"method":"post","path":"/orders"}""");
        Assert.Equal("POST", op.Method);
        Assert.Equal("application/json", op.ContentType);

        Assert.Throws<InvalidOperationException>(() => CustomToolOperation.ParseHttp("""{"method":"TRACE"}"""));
    }
}

/// <summary>密钥加解密测试</summary>
[DisplayName("自定义工具-密钥加解密")]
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

/// <summary>自定义工具触发词链路测试。验证 SkillService 把匹配到的自定义工具并入本轮工具集合</summary>
[DisplayName("自定义工具-触发词链路")]
public class CustomToolTriggerTests
{
    private sealed class StubSkillService : SkillService
    {
        public IList<NativeTool> NativeTools { get; } = [];
        public IList<CustomTool> CustomTools { get; } = [];

        public StubSkillService() : base(new ChatSetting(), null!) { }

        protected override IList<NativeTool> GetNativeToolsForTriggerMatch() => NativeTools;
        protected override IList<CustomTool> GetCustomToolsForTriggerMatch() => CustomTools;
    }

    [Fact]
    [DisplayName("用户消息命中自定义工具触发词时并入工具集合")]
    public void UserContent_MatchesCustomToolTriggers()
    {
        var service = new StubSkillService();
        service.NativeTools.Add(new NativeTool { Name = "get_time", Triggers = "几点,时间" });
        service.CustomTools.Add(new CustomTool
        {
            Name = "sales_query",
            Triggers = "销售额,营业额",
            AssistantTriggers = "报表已生成",
        });

        var names = service.MatchNativeToolNamesByContent("帮我查一下本月销售额");

        Assert.Contains("sales_query", names);
        Assert.DoesNotContain("get_time", names);
    }

    [Fact]
    [DisplayName("助手回复命中自定义工具助手触发词时并入工具集合")]
    public void AssistantContent_MatchesCustomToolAssistantTriggers()
    {
        var service = new StubSkillService();
        service.CustomTools.Add(new CustomTool
        {
            Name = "sales_query",
            Triggers = "销售额",
            AssistantTriggers = "报表已生成",
        });

        var names = service.MatchNativeToolNamesByAssistantContent("报表已生成，请查看");

        Assert.Contains("sales_query", names);
    }

    [Fact]
    [DisplayName("未命中或未配置触发词时不返回自定义工具")]
    public void NoMatch_ReturnsEmpty()
    {
        var service = new StubSkillService();
        service.CustomTools.Add(new CustomTool { Name = "no_trigger" });
        service.CustomTools.Add(new CustomTool { Name = "sales_query", Triggers = "销售额" });

        Assert.DoesNotContain("no_trigger", service.MatchNativeToolNamesByContent("随便聊聊"));
        Assert.DoesNotContain("sales_query", service.MatchNativeToolNamesByContent("随便聊聊"));
    }
}

/// <summary>自定义工具AI起草解析测试。验证草稿 JSON/代码块提取与非法输出拒绝</summary>
[DisplayName("自定义工具-AI起草解析")]
public class CustomToolDraftParseTests
{
    [Fact]
    [DisplayName("纯JSON草稿解析为工具配置")]
    public void Parse_RawJson()
    {
        const String text = """{"name":"sales_query","displayName":"销售查询","description":"查销售","parameters":{"type":"object"},"operation":{"sql":"select 1"}}""";

        var draft = CustomToolDraftService.ParseDraft(text);

        Assert.Equal("sales_query", draft.Name);
        Assert.Equal("销售查询", draft.DisplayName);
        Assert.Equal("查销售", draft.Description);
        Assert.NotNull(draft.Parameters);
        Assert.NotNull(draft.Operation);
    }

    [Fact]
    [DisplayName("Markdown代码块与前后说明中的JSON可提取")]
    public void Parse_MarkdownFence()
    {
        const String text = """
说明如下：
```json
{"name":"http_query","displayName":"接口查询","parameters":{},"operation":{"method":"GET","path":"/x"}}
```
以上。
""";

        var draft = CustomToolDraftService.ParseDraft(text);

        Assert.Equal("http_query", draft.Name);
        Assert.NotNull(draft.Operation);
    }

    [Fact]
    [DisplayName("空输出或非JSON输出被拒绝")]
    public void Parse_Invalid_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => CustomToolDraftService.ParseDraft(" "));
        Assert.Throws<InvalidOperationException>(() => CustomToolDraftService.ParseDraft("没有JSON"));
        Assert.Throws<InvalidOperationException>(() => CustomToolDraftService.ParseDraft("{bad json}"));
    }
}
