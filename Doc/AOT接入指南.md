# NewLife.AI 下游 AOT 接入指南

> 面向**使用 NewLife.AI 的应用开发者**。库维护者视角的冒烟矩阵与保根原理见 [AOT兼容性分析](./AOT兼容性分析.md)。

---

## 1. 最简路径：什么都不用做

只要通过 NuGet 引用 `NewLife.AI`，应用执行 `dotnet publish -p:PublishAot=true` 即可：

- 随包 `buildTransitive/NewLife.AI.targets` 会自动把 `NewLife.AI` 加入 `TrimmerRootAssembly`；
- 内置 46 家服务商、协议报文、工具实现全部保留，不需要手工配置裁剪描述符。

```powershell
dotnet add package NewLife.AI
dotnet publish -c Release -r win-x64
```

> 代价：整程序集保根会让发布件包含全部服务商与协议适配。若应用只用到少数服务商，可参照第 5 节自行收紧。

---

## 2. 注册自己的服务商

有三种入口，AOT 就绪程度从高到低：

| 方式 | AOT | 说明 |
|------|-----|------|
| `Register<T>(opts => new T(opts))` | ✅ 首选 | 实例创建是编译期可见的委托，无反射、无 IL3050 |
| `Register(instance)` | ✅ | 直接注册已构造实例；工厂始终返回该实例，调用后**不要释放** |
| `Register<T>()` / `Register(type)` | ⚠️ | 通过构造函数反射创建实例，带 `RequiresDynamicCode`；AOT 下需对宿主程序集加裁剪根 |

```csharp
var registry = new AiClientRegistry();

// AOT 首选：工厂委托
registry.Register<MyChatClient>(opts => new MyChatClient(opts));

// 或注册无状态实例
registry.Register(new MyStatelessChatClient());
```

特性元数据（`[AiClient]` / `[AiClientModel]`）照常标注在类型上，AOT 下由特性直接读取，不受裁剪影响。

---

## 3. 工具返回自定义类型

工具方法签名里的参数与返回类型由反射读取，**裁剪后属性可能被移除**，序列化成 `{}`。

### 3.1 返回自定义 DTO

```csharp
public sealed class JobResult
{
    public String? Name { get; set; }
    public Int32 Steps { get; set; }
}

public sealed class MyTools
{
    // 关键：显式保留 DTO 的公共属性
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(JobResult))]
    [ToolDescription("describe_job")]
    public Task<JobResult> DescribeJobAsync(String name)
        => Task.FromResult(new JobResult { Name = name, Steps = 3 });
}
```

`[DynamicDependency]` 可以标在工具方法或工具类型上，放在工具类型上更省事。

### 3.2 更省事的做法：返回 `String` 或 `ToolResult`

```csharp
[ToolDescription("describe_job")]
public String DescribeJob(String name) => JsonSerializer.Serialize(new JobResult { Name = name });
```

- `Task<String>` / `Task<ToolResult>` 走 AOT 安全的模式匹配解包，不需要任何保根；
- 需要"前端渲染 + LLM 摘要"双受众时用 `ToolResult.ForAudiences(userContent, llmContent)`。

### 3.3 返回其它异步泛型

`Task<T>` 的 `T` 不在 AOT 安全白名单内（string/int/long/bool/double/float/decimal/byte[]/object/`ToolResult`/`IToolResult`）时：

- 注册工具时日志会提示该返回类型依赖反射；
- 裁剪后如果 `Result` 属性被移除，工具调用会抛出明确异常（不再静默返回 `null`），按第 3.1 节补 `[DynamicDependency]` 即可。

---

## 4. AOT 下不可用的能力

| 能力 | 替代方案 |
|------|----------|
| `AddToolsFromAssembly(assembly)` 程序集扫描 | 改用 `AddTools<T>()` 或 `AddTools(instance)` 显式注册 |
| `Register(Assembly)` 扫描整个程序集 | 改用 `Register<T>(factory)` / `Register(instance)` 逐个注册 |
| 工具参数使用**自定义** `IProgress<T>` | 改用 `IProgress<Int32>` 等常用类型（int/long/double/float/decimal/bool/string/object 已静态实现）；其它类型 AOT 下不可用 |
| 插件式动态加载程序集 | 与 AOT 静态分析根本冲突，需要动态插件请保留 JIT |
| MVC / 反射式最小 API 参数绑定 | ASP.NET Core 宿主请用 `WebApplication.CreateSlimBuilder` + 内置 MCP 端点（`AddMcp` / `MapMcp`），参考 `AotWebSmoke` |

---

## 5. 控制发布体积

整程序集保根是最省心的默认。如果体积敏感，可在应用项目中取消保根，然后**自行保证**用到的服务商类型被保留：

```xml
<ItemGroup>
  <TrimmerRootAssembly Remove="NewLife.AI" />
</ItemGroup>
```

取消后必须保证用到的服务商客户端类型与协议报文类型不被裁剪。最直接的做法是给宿主项目中直接使用的客户端类型加引用锚点：

```csharp
// 显式创建一个实例（或用委托工厂注册一次），让编译器看到这些类型
using var _ = new OpenAIChatClient(new AiClientOptions());
AiClientRegistry.Default.Register<AnthropicChatClient>(opts => new AnthropicChatClient(opts));
```

> 注意：协议报文（`ChatCompletionRequest`、`AnthropicResponse` 等）由 NewLife 序列化器按属性反射读写，裁剪只看静态引用。取消整程序集保根后若出现报文序列化成空对象，说明遗漏了保根；此时建议恢复 `<TrimmerRootAssembly Include="NewLife.AI" />`。目前库没有提供按服务商粒度保根的开关，体积与稳定性的取舍需要自行测量。

---

## 6. 验证清单

接入后至少确认三件事：

```powershell
# 1. 分析器无新增 IL 告警
dotnet build -c Release

# 2. 原生发布成功
dotnet publish -c Release -r win-x64

# 3. 启动后逐个验证：服务商可创建、工具可调用、JSON 往返正确
```

库自身冒烟可参照 `AotSmoke`：同一份代码 JIT 与 NativeAOT 双跑，便于区分"运行时行为变化"和"AOT 特有问题"。
