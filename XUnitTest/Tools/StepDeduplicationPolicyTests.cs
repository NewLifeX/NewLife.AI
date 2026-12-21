using System;
using System.Collections.Generic;
using System.ComponentModel;
using NewLife.AI.Tools;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>步骤去重判定策略单元测试</summary>
[DisplayName("步骤去重判定策略测试")]
public class StepDeduplicationPolicyTests
{
    private readonly StepDeduplicationPolicy _policy = new();

    [Fact]
    [DisplayName("普通工具同轮同名同参第二次判为同轮重复，换参数放行")]
    public void SameRound_SecondIsDuplicate()
    {
        var round = new HashSet<String>(StringComparer.Ordinal);
        var session = new HashSet<String>(StringComparer.Ordinal);

        Assert.Equal(StepDuplicateKind.None, _policy.CheckDuplicate("search_web", "{\"q\":\"a\"}", round, session));
        Assert.Equal(StepDuplicateKind.SameRound, _policy.CheckDuplicate("search_web", "{\"q\":\"a\"}", round, session));
        Assert.Equal(StepDuplicateKind.None, _policy.CheckDuplicate("search_web", "{\"q\":\"b\"}", round, session));
    }

    [Fact]
    [DisplayName("show_* 调用首次登记本轮，此后同轮重复")]
    public void Show_FirstNoneThenSameRound()
    {
        var round = new HashSet<String>(StringComparer.Ordinal);
        var session = new HashSet<String>(StringComparer.Ordinal);

        Assert.Equal(StepDuplicateKind.None, _policy.CheckDuplicate("show_chart", "{\"id\":1}", round, session));
        Assert.Equal(StepDuplicateKind.SameRound, _policy.CheckDuplicate("show_chart", "{\"id\":1}", round, session));
    }

    [Fact]
    [DisplayName("show_* 已在本请求成功执行过时，下一轮判为跨轮重复且不再登记本轮")]
    public void Show_SessionHit_IsPreviousRound()
    {
        var round = new HashSet<String>(StringComparer.Ordinal);
        var session = new HashSet<String>(StringComparer.Ordinal) { "show_chart|{\"id\":1}" };

        Assert.Equal(StepDuplicateKind.PreviousRound, _policy.CheckDuplicate("show_chart", "{\"id\":1}", round, session));
        Assert.Empty(round);
    }

    [Fact]
    [DisplayName("ask_user 豁免去重，重复提问仍放行")]
    public void AskUser_IsExempt()
    {
        var round = new HashSet<String>(StringComparer.Ordinal) { "ask_user|{}" };
        var session = new HashSet<String>(StringComparer.Ordinal) { "ask_user|{}" };

        Assert.Equal(StepDuplicateKind.None, _policy.CheckDuplicate("ask_user", "{}", round, session));
    }
}
