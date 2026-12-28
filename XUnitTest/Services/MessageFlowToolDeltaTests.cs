using System;
using System.Collections.Generic;
using System.ComponentModel;
using NewLife.AI.Models;
using NewLife.ChatAI;
using NewLife.ChatAI.Services;
using Xunit;

namespace XUnitTest.Services;

/// <summary>MessageFlow 透传工具增量合并回归测试</summary>
[DisplayName("MessageFlow 工具增量合并测试")]
public class MessageFlowToolDeltaTests
{
    [Fact(DisplayName = "透传工具增量：每个参数分片重复完整工具名时不重复拼接")]
    public void MergeToolDelta_RepeatedFullName_DoesNotDuplicateName()
    {
        var calls = new List<ToolCall>();
        TestFlow.Merge(calls, Delta("call_1", 0, "get_page_context", "{"));
        TestFlow.Merge(calls, Delta("call_1", 0, "get_page_context", "}"));

        var call = Assert.Single(calls);
        Assert.Equal("get_page_context", call.Function!.Name);
        Assert.Equal("{}", call.Function.Arguments);
    }

    [Fact(DisplayName = "透传工具增量：首片缺 Id 也创建条目并按 index 续接")]
    public void MergeToolDelta_MissingId_CreatesAndMergesByIndex()
    {
        var calls = new List<ToolCall>();
        TestFlow.Merge(calls, Delta("", 0, "get_", "{\"v\":"));
        TestFlow.Merge(calls, Delta("", 0, "system_info", "1}"));

        var call = Assert.Single(calls);
        Assert.Equal("get_system_info", call.Function!.Name);
        Assert.Equal("{\"v\":1}", call.Function.Arguments);
    }

    [Fact(DisplayName = "透传工具增量：并行工具相同 index 但不同 id 不串线")]
    public void MergeToolDelta_ParallelSameIndexDistinctIds_StaySeparate()
    {
        var calls = new List<ToolCall>();
        TestFlow.Merge(calls, Delta("call_a", 0, "get_system_info", "{\"v\":"));
        TestFlow.Merge(calls, Delta("call_b", 0, "get_page_context", "{\"p\":"));
        TestFlow.Merge(calls, Delta("call_a", 0, "get_system_info", "1}"));
        TestFlow.Merge(calls, Delta("call_b", 0, "get_page_context", "2}"));

        Assert.Equal(2, calls.Count);
        Assert.Equal("get_system_info", calls[0].Function!.Name);
        Assert.Equal("{\"v\":1}", calls[0].Function.Arguments);
        Assert.Equal("get_page_context", calls[1].Function!.Name);
        Assert.Equal("{\"p\":2}", calls[1].Function.Arguments);
    }

    private static ToolCall Delta(String id, Int32 index, String name, String arguments) => new()
    {
        Id = id,
        Index = index,
        Type = "function",
        Function = new FunctionCall { Name = name, Arguments = arguments },
    };

    private sealed class TestFlow() : MessageFlow(null!, null, new ChatSetting(), null, null, null)
    {
        public static void Merge(List<ToolCall> calls, ToolCall delta) => MergeToolCallDelta(calls, delta);
    }
}
