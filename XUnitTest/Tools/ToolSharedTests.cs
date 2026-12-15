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
    [DisplayName("switch按单一参数值选出整条SQL")]
    public void ResolveBranches_SwitchWholeSql()
    {
        var sql = "${#switch @level}${#case 'city'}select city as name, sum(amount) as amount from orders group by city${#case 'province'}select province as name, sum(amount) as amount from orders group by province${#default}select order_no, city, amount from orders${/switch}";

        Assert.Equal("select city as name, sum(amount) as amount from orders group by city", SqlGuard.ResolveBranches(sql, new Dictionary<String, Object?> { ["level"] = "city" }));
        Assert.Equal("select province as name, sum(amount) as amount from orders group by province", SqlGuard.ResolveBranches(sql, new Dictionary<String, Object?> { ["level"] = "province" }));
        Assert.Equal("select order_no, city, amount from orders", SqlGuard.ResolveBranches(sql, new Dictionary<String, Object?> { ["level"] = "detail" }));
    }

    [Fact]
    [DisplayName("if按条件选出整条SQL")]
    public void ResolveBranches_IfWholeSql()
    {
        var sql = "${#if @level == 'city'}select city as name from orders${#else if @level == 'province'}select province as name from orders${#else}select order_no from orders${/if}";

        Assert.Equal("select city as name from orders", SqlGuard.ResolveBranches(sql, new Dictionary<String, Object?> { ["level"] = "city" }));
        Assert.Equal("select province as name from orders", SqlGuard.ResolveBranches(sql, new Dictionary<String, Object?> { ["level"] = "province" }));
        Assert.Equal("select order_no from orders", SqlGuard.ResolveBranches(sql, new Dictionary<String, Object?> { ["level"] = "detail" }));
    }

    [Fact]
    [DisplayName("if支持in与not in集合判断")]
    public void ResolveBranches_InAndNotIn()
    {
        var sql = "${#if @level in ('city','town')}select 'city' as kind${#else if @level not in 'city,town'}select 'other' as kind${/if}";
        Assert.Contains("city", SqlGuard.ResolveBranches(sql, new Dictionary<String, Object?> { ["level"] = "town" }));
        Assert.Contains("other", SqlGuard.ResolveBranches(sql, new Dictionary<String, Object?> { ["level"] = "province" }));
        Assert.Contains("other", SqlGuard.ResolveBranches(sql, new Dictionary<String, Object?> { ["level"] = "city2" }));
    }

    [Fact]
    [DisplayName("if支持服务端变量真值与取反")]
    public void ResolveBranches_AdminAndNegation()
    {
        var sql = "${#if isAdmin}select 'admin' as role${#else}select 'user' as role${/if}";
        Assert.Contains("admin", SqlGuard.ResolveBranches(sql, null, new Dictionary<String, Object?> { ["isAdmin"] = true }));
        Assert.Contains("user", SqlGuard.ResolveBranches(sql, null, new Dictionary<String, Object?> { ["isAdmin"] = false }));

        var neg = "${#if !isAdmin}select 'limited' as role${/if}";
        Assert.Contains("limited", SqlGuard.ResolveBranches(neg, null, new Dictionary<String, Object?> { ["isAdmin"] = false }));
        Assert.Equal("", SqlGuard.ResolveBranches(neg, null, new Dictionary<String, Object?> { ["isAdmin"] = true }));
    }

    [Fact]
    [DisplayName("switch支持多值与变量作为case值")]
    public void ResolveBranches_SwitchMultiAndVariableCase()
    {
        var sql = "${#switch @level}${#case 'city','town'}select 'city' as kind${#case @alias}select 'alias' as kind${#default}select 'other' as kind${/switch}";
        Assert.Contains("city", SqlGuard.ResolveBranches(sql, new Dictionary<String, Object?> { ["level"] = "town" }));
        Assert.Contains("alias", SqlGuard.ResolveBranches(sql, new Dictionary<String, Object?> { ["level"] = "province", ["alias"] = "province" }));
        Assert.Contains("other", SqlGuard.ResolveBranches(sql, new Dictionary<String, Object?> { ["level"] = "x", ["alias"] = "y" }));
    }

    [Fact]
    [DisplayName("嵌套分支与局部语句分支不被支持")]
    public void ValidateBranches_RejectsNestedAndInline()
    {
        Assert.Throws<InvalidOperationException>(() => SqlGuard.ValidateBranches("select ${#if @level == 'city'}city${/if} from t"));
        Assert.Throws<InvalidOperationException>(() => SqlGuard.ValidateBranches("${#if a}${#if b}select 1${/if}${/if}"));
        Assert.Throws<InvalidOperationException>(() => SqlGuard.ValidateBranches("${#if a}select 1${/if}${#if b}select 2${/if}"));
    }

    [Fact]
    [DisplayName("分支指令不成对时报错")]
    public void ValidateBranches_RejectsUnbalanced()
    {
        SqlGuard.ValidateBranches("${#if @level == 'city'}select 1${/if}");
        Assert.Throws<InvalidOperationException>(() => SqlGuard.ValidateBranches("${#if @level == 'city'}select 1"));
        Assert.Throws<InvalidOperationException>(() => SqlGuard.ValidateBranches("select 1${/if}"));
        Assert.Throws<InvalidOperationException>(() => SqlGuard.ValidateBranches("${#switch @level}select 1"));
    }

    [Fact]
    [DisplayName("剥离分支指令保留全部分支SQL，供生成参数Schema")]
    public void StripBranches_KeepsAllBranchBodies()
    {
        var sql = "${#if @level == 'city'}select city, @cityFilter from t${#else}select province, @provinceFilter from t${/if}";

        var stripped = SqlGuard.StripBranches(sql);

        Assert.Contains("@cityFilter", stripped);
        Assert.Contains("@provinceFilter", stripped);
        Assert.DoesNotContain("${#if", stripped);
        Assert.DoesNotContain("${/if}", stripped);
    }

    [Fact]
    [DisplayName("FindAllBranchVariables覆盖if与switch指令")]
    public void FindAllBranchVariables_CoversBothKinds()
    {
        var sql = "${#if @flag}select 1${#else if @deptId == 1}select 2${/if}";
        var names = SqlGuard.FindAllBranchVariables(sql);
        Assert.Contains("flag", names);
        Assert.Contains("deptId", names);

        var sw = "${#switch @level}${#case 'city'}select 1${/switch}";
        Assert.Contains("level", SqlGuard.FindAllBranchVariables(sw));
    }

    [Fact]
    [DisplayName("整条SQL分支最后展开后仍通过只读校验")]
    public void WholeSqlBranch_IsReadOnly()
    {
        var sql = "${#switch @level}${#case 'city'}select city, sum(amount) as amount from orders group by city${#default}select order_no from orders${/switch}";
        var city = SqlGuard.ResolveBranches(sql, new Dictionary<String, Object?> { ["level"] = "city" });
        Assert.True(SqlGuard.IsReadOnlyQuery(city));

        var bad = "${#if @level == 'x'}delete from orders${/if}";
        var expanded = SqlGuard.ResolveBranches(bad, new Dictionary<String, Object?> { ["level"] = "x" });
        Assert.False(SqlGuard.IsReadOnlyQuery(expanded));
    }

    [Fact]
    [DisplayName("分支条件变量缺失时与空串不相等")]
    public void ResolveBranches_MissingVariableNotEqualToEmpty()
    {
        var sql = "${#if @level == ''}select 'empty' as v${#else if @level == 'city'}select 'city' as v${#else}select 'other' as v${/if}";
        Assert.Contains("other", SqlGuard.ResolveBranches(sql, new Dictionary<String, Object?>()));

        // switch 值是特殊标记字符串时不影响默认分支判断
        var sw = "${#switch @level}${#case '__default__'}select 'literal' as v${#default}select 'default' as v${/switch}";
        Assert.Contains("literal", SqlGuard.ResolveBranches(sw, new Dictionary<String, Object?> { ["level"] = "__default__" }));
        Assert.Contains("default", SqlGuard.ResolveBranches(sw, new Dictionary<String, Object?> { ["level"] = "x" }));
    }

    [Fact]
    [DisplayName("if缺少条件或switch缺少变量时校验报错")]
    public void ValidateBranches_RequiresCondition()
    {
        Assert.Throws<InvalidOperationException>(() => SqlGuard.ValidateBranches("${#if}select 1${/if}"));
        Assert.Throws<InvalidOperationException>(() => SqlGuard.ValidateBranches("${#switch}select 1${/switch}"));
        Assert.Throws<InvalidOperationException>(() => SqlGuard.ValidateBranches("${#if @a}select 1${#else if}select 2${/if}"));
    }

    [Fact]
    [DisplayName("FindBranchVariables包含条件与case中的变量")]
    public void FindBranchVariables_CoversElseIfAndCase()
    {
        var sql = "${#if @level == 'city'}select 1${#else if @flag}select 2${/if}";
        var names = SqlGuard.FindBranchVariables(sql);
        Assert.Contains("level", names);
        Assert.Contains("flag", names);

        var sw = "${#switch @level}${#case @alias}select 1${/switch}";
        Assert.Contains("level", SqlGuard.FindBranchVariables(sw));
        Assert.Contains("alias", SqlGuard.FindBranchVariables(sw));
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
