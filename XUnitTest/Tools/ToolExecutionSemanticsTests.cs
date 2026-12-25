using System;
using System.ComponentModel;
using NewLife.AI.Tools;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>工具只读、破坏性与幂等语义从 ToolDescriptionAttribute 进入运行时策略</summary>
[DisplayName("工具执行语义测试")]
public class ToolExecutionSemanticsTests
{
    [Fact]
    [DisplayName("ToolRegistry 读取 ReadOnly、Destructive、Idempotent 并解析别名")]
    public void ToolRegistry_ReadsSemanticsFromAttribute()
    {
        var registry = new ToolRegistry();
        registry.AddTools(new Fixture());

        var read = registry.GetToolSemantics("semantics_read");
        Assert.NotNull(read);
        Assert.True(read!.ReadOnly);
        Assert.True(read.Idempotent);
        Assert.True(read.CanRetryAfterFailure);

        var send = registry.GetToolSemantics("semantics_send");
        Assert.NotNull(send);
        Assert.False(send!.Idempotent);
        Assert.False(send.CanRetryAfterFailure);
        Assert.Equal(send, registry.GetToolSemantics("semantics_send_alias"));

        var remove = registry.GetToolSemantics("semantics_remove");
        Assert.NotNull(remove);
        Assert.True(remove!.Destructive);
        Assert.False(remove.CanRetryAfterFailure);
    }

    private sealed class Fixture
    {
        [ToolDescription("semantics_read", ReadOnly = true)]
        public String Read(String path) => path;

        [ToolDescription("semantics_send", Idempotent = false, Aliases = "semantics_send_alias")]
        public String Send(String text) => text;

        [ToolDescription("semantics_remove", Destructive = true)]
        public String Remove(String path) => path;
    }
}
