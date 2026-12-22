using System;
using System.ComponentModel;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Tools;
using Xunit;

namespace XUnitTest.Tools;

/// <summary>ToolRegistry 扩展注册方法及 AddToolsFromAssembly 测试</summary>
[DisplayName("工具注册表扩展测试")]
public class ToolRegistryExtendedTests
{
    // ── AddTool（委托注册）────────────────────────────────────────────────

    [Fact]
    [DisplayName("AddTool—名称为 null 抛出 ArgumentNullException")]
    public void AddTool_NullName_Throws()
    {
        var registry = new ToolRegistry();
        Assert.Throws<ArgumentNullException>(() =>
            registry.AddTool(null!, static (_, _, _) => Task.FromResult("ok")));
    }

    [Fact]
    [DisplayName("AddTool—委托为 null 抛出 ArgumentNullException")]
    public void AddTool_NullHandler_Throws()
    {
        var registry = new ToolRegistry();
        Assert.Throws<ArgumentNullException>(() =>
            registry.AddTool("tool", null!));
    }

    [Fact]
    [DisplayName("AddTool—注册后 Tools 列表包含该工具")]
    public void AddTool_RegisteredToolAppearsInList()
    {
        var registry = new ToolRegistry();
        registry.AddTool("my_tool", static (_, _, _) => Task.FromResult("result"), "描述");

        Assert.Single(registry.Tools);
        Assert.Equal("my_tool", registry.Tools[0].Function!.Name);
        Assert.Equal("描述", registry.Tools[0].Function!.Description);
    }

    // ── AddTools（实例注册）──────────────────────────────────────────────

    [Fact]
    [DisplayName("AddTools<T>—注册 BuiltinToolService 后包含 get_current_time 和 calculate")]
    public void AddTools_BuiltinToolService_RegistersBothTools()
    {
        var registry = new ToolRegistry();
        registry.AddTools(new BuiltinToolService());

        var names = new System.Collections.Generic.HashSet<String>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in registry.Tools)
            names.Add(t.Function!.Name);

        Assert.Contains("get_current_time", names);
        Assert.Contains("calculate", names);
    }

    [Fact]
    [DisplayName("AddTools(Object)—null 实例抛出 ArgumentNullException")]
    public void AddTools_NullInstance_Throws()
    {
        var registry = new ToolRegistry();
        Assert.Throws<ArgumentNullException>(() => registry.AddTools((Object)null!));
    }

    // ── AddToolsFromAssembly ──────────────────────────────────────────────

    [Fact]
    [DisplayName("AddToolsFromAssembly—null 程序集抛出 ArgumentNullException")]
    public void AddToolsFromAssembly_NullAssembly_Throws()
    {
        var registry = new ToolRegistry();
        Assert.Throws<ArgumentNullException>(() => registry.AddToolsFromAssembly(null!));
    }

    [Fact]
    [DisplayName("AddToolsFromAssembly—扫描 NewLife.AI 程序集注册 BuiltinToolService 方法")]
    public void AddToolsFromAssembly_NewLifeAiAssembly_RegistersBuiltinTools()
    {
        var registry = new ToolRegistry();
        var assembly = typeof(BuiltinToolService).Assembly;
        registry.AddToolsFromAssembly(assembly);

        var names = new System.Collections.Generic.HashSet<String>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in registry.Tools)
            names.Add(t.Function!.Name);

        Assert.Contains("get_current_time", names);
        Assert.Contains("calculate", names);
    }

    // ── InvokeAsync ────────────────────────────────────────────────────────

    [Fact]
    [DisplayName("InvokeAsync—未注册工具抛出 KeyNotFoundException")]
    public async Task InvokeAsync_UnknownTool_ThrowsKeyNotFoundException()
    {
        var registry = new ToolRegistry();
        await Assert.ThrowsAsync<System.Collections.Generic.KeyNotFoundException>(() =>
            registry.InvokeAsync("nonexistent", null));
    }

    // ── AddToolAlias（工具名别名）──────────────────────────────────────────

    [Fact]
    [DisplayName("AddToolAlias—别名可路由到目标工具")]
    public async Task AddToolAlias_RoutesToTarget()
    {
        var registry = new ToolRegistry();
        registry.AddTool("run_sql", static (_, _, _) => Task.FromResult("执行成功"));
        registry.AddToolAlias("query_sql", "run_sql");

        var result = await registry.InvokeAsync("query_sql", "{}");

        Assert.Equal("执行成功", result);
    }

    [Fact]
    [DisplayName("AddTools—特性 Aliases 自动注册别名")]
    public void AddTools_AttributeAliases_Registers()
    {
        var registry = new ToolRegistry();
        registry.AddTools(new AliasToolService());

        Assert.Equal("search_resources", registry.ResolveName("search_knowledge"));
        Assert.Contains("search_knowledge", registry.Aliases.Keys);
    }

    [Fact]
    [DisplayName("InvokeAsync—未注册工具错误信息含相近工具建议")]
    public async Task InvokeAsync_UnknownTool_MessageContainsSuggestion()
    {
        var registry = new ToolRegistry();
        registry.AddTool("run_sql", static (_, _, _) => Task.FromResult("ok"));

        var ex = await Assert.ThrowsAsync<System.Collections.Generic.KeyNotFoundException>(() =>
            registry.InvokeAsync("run_sqll", null));

        Assert.Contains("run_sql", ex.Message);
        Assert.Contains("可用工具", ex.Message);
    }

    [Fact]
    [DisplayName("InvokeAsync—调用 calculate 工具返回正确结果")]
    public async Task InvokeAsync_Calculate_ReturnsResult()
    {
        var registry = new ToolRegistry();
        registry.AddTools(new BuiltinToolService());

        var result = await registry.InvokeAsync("calculate", "{\"expression\":\"2+3\"}");

        Assert.NotNull(result);
        Assert.Contains("5", result);
    }

    [Fact]
    [DisplayName("InvokeAsync—调用 get_current_time 返回含 datetime 的字符串")]
    public async Task InvokeAsync_GetCurrentTime_ReturnsDatetime()
    {
        var registry = new ToolRegistry();
        registry.AddTools(new BuiltinToolService());

        var result = await registry.InvokeAsync("get_current_time", null);

        Assert.Contains("datetime:", result);
    }

    // ── TryInvokeAsync ─────────────────────────────────────────────────────

    [Fact]
    [DisplayName("TryInvokeAsync—未注册工具返回 error JSON（不抛异常）")]
    public async Task TryInvokeAsync_UnknownTool_ReturnsErrorJson()
    {
        var registry = new ToolRegistry();
        var result = await registry.TryInvokeAsync("ghost_tool", null);

        Assert.Contains("error", result);
        Assert.Contains("ghost_tool", result);
    }

    [Fact]
    [DisplayName("TryInvokeAsync—调用 calculate 工具返回正确结果")]
    public async Task TryInvokeAsync_Calculate_ReturnsResult()
    {
        var registry = new ToolRegistry();
        registry.AddTools(new BuiltinToolService());

        var result = await registry.TryInvokeAsync("calculate", "{\"expression\":\"10*10\"}");

        Assert.DoesNotContain("\"error\"", result);
        Assert.Contains("100", result);
    }

    // ── 异步返回类型解包 ──────────────────────────────────────────────────

    [Fact]
    [DisplayName("InvokeAsync—工具返回 Task<ToolResult> 时按 LLM 受众内容解包，而非反射读 Result")]
    public async Task InvokeAsync_TaskToolResult_UnwrapsByPatternMatch()
    {
        var registry = new ToolRegistry();
        registry.AddTools(new ToolResultToolService());
        Assert.True(ToolRegistry.IsResultTypeSupported(typeof(Task<ToolResult>)));

        var text = await registry.InvokeAsync("render_card", "{}");
        Assert.Contains("card", text);
    }

    [Fact]
    [DisplayName("InvokeAsync—工具返回 Task<自定义 DTO> 时回退反射读取 Result")]
    public async Task InvokeAsync_TaskCustomDto_FallsBackToReflection()
    {
        var registry = new ToolRegistry();
        registry.AddTools(new DtoToolService());

        var text = await registry.InvokeAsync("describe", "{}");

        Assert.Contains("demo", text);
        Assert.Contains("3", text);
    }

    [Fact]
    [DisplayName("InvokeAsync—async 方法返回自定义 DTO 时仍能解包并序列化")]
    public async Task InvokeAsync_AsyncCustomDto_FallsBackToReflection()
    {
        var registry = new ToolRegistry();
        registry.AddTools(new AsyncDtoToolService());

        var text = await registry.InvokeAsync("describe_async", "{}");

        Assert.Contains("demo", text);
        Assert.Contains("3", text);
    }

    [Fact]
    [DisplayName("GetTaskResult—非泛型 Task 返回 null（async Task 的 VoidTaskResult 不误判为业务结果）")]
    public void GetTaskResult_NonGenericTask_ReturnsNull()
    {
        Assert.Null(ToolRegistry.GetTaskResult(Task.CompletedTask));
        Assert.Null(ToolRegistry.GetTaskResult(new NoResultTask()));

        // async Task 的运行时类型是内部的 Task<VoidTaskResult>，同样不能当业务结果
        var asyncTask = NoResultAsync();
        asyncTask.GetAwaiter().GetResult();
        Assert.Null(ToolRegistry.GetTaskResult(asyncTask));
    }

    [Fact]
    [DisplayName("GetTaskResult—自定义 DTO 的 Task<T> 回退反射并保留字段")]
    public void GetTaskResult_CustomDto_ReturnsDtoFields()
    {
        var result = ToolRegistry.GetTaskResult(Task.FromResult(new DemoDto { Name = "demo", Steps = 3 }));

        var dto = Assert.IsType<DemoDto>(result);
        Assert.Equal("demo", dto.Name);
        Assert.Equal(3, dto.Steps);
    }

    [Fact]
    [DisplayName("GetTaskResult—async 自定义 DTO 的状态机任务按 Task<T> 读取字段")]
    public void GetTaskResult_AsyncCustomDto_ReturnsDtoFields()
    {
        var task = DescribeAsync();
        task.GetAwaiter().GetResult();

        var result = ToolRegistry.GetTaskResult(task);

        var dto = Assert.IsType<DemoDto>(result);
        Assert.Equal("demo", dto.Name);
        Assert.Equal(3, dto.Steps);
    }

    [Fact]
    [DisplayName("IsResultTypeSupported—常用类型与库内 ToolResult 判定为 AOT 安全")]
    public void IsResultTypeSupported_CommonTypes_ReturnsTrue()
    {
        Assert.True(ToolRegistry.IsResultTypeSupported(typeof(Task)));
        Assert.True(ToolRegistry.IsResultTypeSupported(typeof(Task<String>)));
        Assert.True(ToolRegistry.IsResultTypeSupported(typeof(ValueTask<Int32>)));
        Assert.True(ToolRegistry.IsResultTypeSupported(typeof(Task<ToolResult>)));
        Assert.False(ToolRegistry.IsResultTypeSupported(typeof(Task<DemoDto>)));
    }

    /// <summary>测试用工具：返回 ToolResult，验证模式匹配解包</summary>
    private sealed class ToolResultToolService    {
        /// <summary>返回双受众工具结果</summary>
        /// <returns>ToolResult</returns>
        [ToolDescription("render_card")]
        [DisplayName("渲染卡片")]
        [Description("返回 ToolResult 的测试工具")]
        public Task<ToolResult> RenderCardAsync() => Task.FromResult(ToolResult.ForAudiences("{\"card\":1}", "card rendered"));
    }

    /// <summary>测试用工具：返回自定义 DTO，验证反射回退路径</summary>
    private sealed class DtoToolService
    {
        /// <summary>返回自定义 DTO</summary>
        /// <returns>DTO</returns>
        [ToolDescription("describe")]
        [DisplayName("描述")]
        [Description("返回自定义 DTO 的测试工具")]
        public Task<DemoDto> DescribeAsync() => Task.FromResult(new DemoDto { Name = "demo", Steps = 3 });
    }

    /// <summary>测试用工具：async 方法返回自定义 DTO，验证运行时状态机盒子的反射回退路径</summary>
    private sealed class AsyncDtoToolService
    {
        /// <summary>异步返回自定义 DTO</summary>
        /// <returns>DTO</returns>
        [ToolDescription("describe_async")]
        [DisplayName("异步描述")]
        [Description("异步返回自定义 DTO 的测试工具")]
        public async Task<DemoDto> DescribeAsync()
        {
            await Task.Yield();
            return new DemoDto { Name = "demo", Steps = 3 };
        }
    }

    /// <summary>自定义 DTO</summary>
    public sealed class DemoDto
    {
        /// <summary>名称</summary>
        public String? Name { get; set; }

        /// <summary>步骤数</summary>
        public Int32 Steps { get; set; }
    }

    /// <summary>伪 Task 类型：非泛型任务，用于验证 async Task 的 VoidTaskResult 不会被误认为业务结果</summary>
    private sealed class NoResultTask : Task
    {
        public NoResultTask() : base(() => { }) { }
    }

    /// <summary>直接返回自定义 DTO 的 async 方法（运行时任务类型为状态机盒子）</summary>
    private static async Task<DemoDto> DescribeAsync()
    {
        await Task.Yield();
        return new DemoDto { Name = "demo", Steps = 3 };
    }

    /// <summary>无返回值的 async 方法（运行时任务类型为 Task&lt;VoidTaskResult&gt;）</summary>
    private static async Task NoResultAsync()
    {
        await Task.Yield();
    }

    // ── 重复注册不覆盖原工具 ──────────────────────────────────────────────

    [Fact]
    [DisplayName("AddTools—重复注册同名工具不覆盖，注册表数量不增加")]
    public void AddTools_DuplicateTool_NotOverwritten()
    {
        var registry = new ToolRegistry();
        registry.AddTools(new BuiltinToolService());
        var countBefore = registry.Tools.Count;

        // 再次注册同一实例，不应增加重复条目
        registry.AddTools(new BuiltinToolService());
        Assert.Equal(countBefore, registry.Tools.Count);
    }

    // ── LLM 数组参数兼容 ──────────────────────────────────────────────────

    /// <summary>测试用别名工具服务，验证 ToolDescription.Aliases 自动注册</summary>
    private sealed class AliasToolService
    {
        /// <summary>正式名 search_resources，历史别名 search_knowledge</summary>
        [ToolDescription("search_resources", Aliases = "search_knowledge")]
        [DisplayName("资源检索")]
        [Description("测试用资源检索工具")]
        public String SearchResources() => "ok";
    }

    /// <summary>测试用数组参数工具服务，验证 LLM 将 String[] 以 JSON 字符串形式传递时的兼容性</summary>
    private sealed class ArrayParamToolService
    {
        /// <summary>接收两个字符串数组参数，返回合并结果</summary>
        /// <param name="firsts">第一个城市列表</param>
        /// <param name="lasts">第二个城市列表</param>
        [ToolDescription("merge_cities")]
        [DisplayName("合并城市列表")]
        [Description("将两个城市列表合并为一个")]
        public String MergeCities(
            [Description("第一个城市列表")] String[] firsts,
            [Description("第二个城市列表")] String[] lasts)
        {
            return String.Join(",", firsts) + "|" + String.Join(",", lasts);
        }

        /// <summary>接收一个整型数组参数</summary>
        [ToolDescription("sum_numbers")]
        [DisplayName("数组求和")]
        [Description("对整型数组求和")]
        public Int32 SumNumbers([Description("数值列表")] Int32[] numbers)
        {
            var sum = 0;
            foreach (var n in numbers) sum += n;
            return sum;
        }

        /// <summary>接收一个 List 参数</summary>
        [ToolDescription("concat_tags")]
        [DisplayName("连接标签")]
        [Description("将标签列表连接成字符串")]
        public String ConcatTags([Description("标签列表")] System.Collections.Generic.List<String> tags)
        {
            return String.Join(",", tags);
        }
    }

    [Fact]
    [DisplayName("String[] 参数—JSON 数组字符串兼容（如 \"[\"上海\"]\"）")]
    public async Task StringArray_FromJsonString_Works()
    {
        var registry = new ToolRegistry();
        registry.AddTools(new ArrayParamToolService());

        // LLM 将 String[] 参数传成 JSON 字符串（外层 JSON 值被解析为字符串）
        var result = await registry.InvokeAsync("merge_cities",
            "{\"firsts\":\"[\\\"上海\\\"]\",\"lasts\":\"[\\\"武汉\\\",\\\"济南\\\"]\"}");

        Assert.Equal("上海|武汉,济南", result);
    }

    [Fact]
    [DisplayName("String[] 参数—正常 JSON 数组（非字符串）保持正常")]
    public async Task StringArray_FromNormalArray_Works()
    {
        var registry = new ToolRegistry();
        registry.AddTools(new ArrayParamToolService());

        // 正常情况：LLM 正确传递数组
        var result = await registry.InvokeAsync("merge_cities",
            "{\"firsts\":[\"上海\"],\"lasts\":[\"武汉\",\"济南\"]}");

        Assert.Equal("上海|武汉,济南", result);
    }

    [Fact]
    [DisplayName("Int32[] 参数—JSON 数组字符串兼容")]
    public async Task Int32Array_FromJsonString_Works()
    {
        var registry = new ToolRegistry();
        registry.AddTools(new ArrayParamToolService());

        var result = await registry.InvokeAsync("sum_numbers",
            "{\"numbers\":\"[1, 2, 3, 4, 5]\"}");

        Assert.Equal("15", result);
    }

    [Fact]
    [DisplayName("List<String> 参数—JSON 数组字符串兼容")]
    public async Task ListString_FromJsonString_Works()
    {
        var registry = new ToolRegistry();
        registry.AddTools(new ArrayParamToolService());

        var result = await registry.InvokeAsync("concat_tags",
            "{\"tags\":\"[\\\"AI\\\",\\\"Chat\\\",\\\"Tool\\\"]\"}");

        Assert.Equal("AI,Chat,Tool", result);
    }

    [Fact]
    [DisplayName("Int32[] 参数—单个数字不是数组_抛参数异常")]
    public async Task Int32Array_FromScalar_ThrowsToolParameterException()
    {
        var registry = new ToolRegistry();
        registry.AddTools(new ArrayParamToolService());

        var ex = await Assert.ThrowsAsync<ToolParameterException>(() => registry.InvokeAsync("sum_numbers", "{\"numbers\":5}"));

        Assert.Equal("Int32[]", ex.TypeName);
    }

    // ── 工具特性继承（ToolDescriptionAttribute Inherited=true）────────────

    /// <summary>抽象工具基类：标注 ToolDescription，验证子类继承注册</summary>
    private abstract class BaseTool
    {
        [ToolDescription("base_tool")]
        [Description("基类工具")]
        public String BaseToolMethod(String input) => $"base:{input}";
    }

    /// <summary>继承基类的具体工具（非 override，直接复用基类方法）</summary>
    private sealed class DerivedTool : BaseTool
    {
        [ToolDescription("derived_tool")]
        [Description("子类工具")]
        public String DerivedToolMethod(Int32 count) => $"derived:{count}";
    }

    /// <summary>基类工具方法为 virtual，子类 override 自定义实现（不重复标注特性，依赖 inherit 解析）</summary>
    private abstract class OverrideBaseTool
    {
        [ToolDescription("shared_tool")]
        [Description("共享工具")]
        public virtual String CustomSharedTool(String input) => $"base:{input}";
    }

    /// <summary>override 基类工具方法</summary>
    private sealed class OverrideDerivedTool : OverrideBaseTool
    {
        public override String CustomSharedTool(String input) => $"derived:{input}";
    }

    [Fact]
    [DisplayName("继承—子类实例注册包含继承的基类工具方法")]
    public void AddTools_DerivedClass_InheritsBaseToolMethod()
    {
        var registry = new ToolRegistry();
        registry.AddTools(new DerivedTool());

        var names = new System.Collections.Generic.HashSet<String>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in registry.Tools)
            names.Add(t.Function!.Name);

        Assert.Contains("base_tool", names);
        Assert.Contains("derived_tool", names);
    }

    [Fact]
    [DisplayName("继承—override 方法通过 inherit:true 解析基类工具名")]
    public void BuildFromMethod_OverrideMethod_ResolvesBaseAttribute()
    {
        var method = typeof(OverrideDerivedTool).GetMethod("CustomSharedTool")!;
        var tool = ToolSchemaBuilder.BuildFromMethod(method);

        // 特性名 shared_tool 优先；若无 inherit:true 则回退为方法名 custom_shared_tool
        Assert.Equal("shared_tool", tool.Function!.Name);
    }

    [Fact]
    [DisplayName("继承—注册的继承工具调用子类 override 实现")]
    public async Task AddTools_OverrideDerived_InvokesDerivedImplementation()
    {
        var registry = new ToolRegistry();
        registry.AddTools(new OverrideDerivedTool());

        var result = await registry.InvokeAsync("shared_tool", "{\"input\":\"hi\"}");
        Assert.Equal("derived:hi", result);
    }
}
