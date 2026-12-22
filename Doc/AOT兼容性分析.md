# NewLife.AI AOT 兼容性分析

> 分析日期：2026-10-20
> 目标框架：net45 / netstandard2.0 / netstandard2.1 / net8.0 / net10.0 / net11.0
> AOT 标准：.NET NativeAOT（`PublishAot=true`）+ `IsAotCompatible` 裁剪分析器

---

## 1. 结论

NewLife.AI 内核的**主链路已支持 NativeAOT**：服务商注册、客户端创建、工具 Schema 与调用、ToolStepLoop 步骤循环、MCP 服务端、对话消息 JSON、Token 估算、哈希嵌入、限流、规划器、步骤请求整形与流式聚合等 42 个场景在 `win-x64` 原生发布件中全部通过。ASP.NET Core 集成层（`NewLife.AI.Extensions`）同样 AOT 就绪，由独立工程 `AotWebSmoke` 起真服务验证 MCP HTTP 全链路。

- `net8.0` / `net10.0` / `net11.0` 目标启用 `IsAotCompatible=true`，库自身裁剪/AOT 分析器告警为 0。
- 冒烟工程 `AotSmoke` 以同一份代码双跑 JIT 与 NativeAOT，便于区分"运行时行为变化"与"AOT 特有问题"。
- 少数动态能力按设计需要裁剪根或显式注册，边界见第 4 节。

---

## 2. 冒烟矩阵

| RID | 运行方式 | 状态 |
|-----|----------|------|
| win-x64 | 原生发布运行 | 阻断门禁 |
| win-arm64 | 原生发布运行 | 观察期 |
| linux-x64 | 原生发布运行 | 阻断门禁 |
| linux-arm64 | 原生发布运行 | 阻断门禁 |
| linux-musl-x64 / linux-musl-arm64 | alpine 容器内原生发布 | 观察期 |
| osx-x64 / osx-arm64 | 原生发布运行 | 观察期 |
| win-x86 | 交叉发布后运行 | 观察期 |
| linux-arm | QEMU 容器内 JIT 冒烟 + 交叉发布探索 | 观察期 |
| linux-loongarch64 | QEMU + 龙芯 SDK：JIT 冒烟 + 原生发布探索，人工触发 | 观察期 |
| linux-riscv64 | QEMU + 社区 SDK：JIT 冒烟 + 原生发布探索，人工触发 | 观察期 |

> 官方无 LA64 / RISC-V 的 runtime pack 与 NativeAOT 承诺，这两个 RID 只做"有产物才运行"的发布探索；主信号是同一份冒烟代码在该架构上的 JIT 行为一致性。

冒烟工程同时以 `net8.0` 与 `net10.0` 两个目标框架构建：x64 与 arm64 门禁（win-x64 / linux-x64 / linux-arm64）双框架各自原生发布运行，其余 RID 只跑 `net10.0` 以控制矩阵时长。

冒烟工程**不启用** `InvariantGlobalization`，因为要验证 31 种语言词表在原生发布件中真正生效；因此运行环境需要 ICU（Linux 安装 `libicu-dev`，`linux-musl` 容器装 `icu-libs`）。开启 invariant 的应用仍可正常运行，只是所有语言回退英文。

`AotWebSmoke`（ASP.NET Core 宿主 + `NewLife.AI.Extensions`）另在 win-x64 / linux-x64 原生发布运行（linux-arm64、win-arm64 为观察期），5 项检查：Kestrel 监听、MCP `initialize` 握手、`tools/list` 反射枚举、`tools/call` 经 DI 解析工具实例、未知方法返回 JSON-RPC 错误。

冒烟覆盖 42 个执行场景：

1. 基础类型转换
2. `ChatMessage` JSON 往返
3. `AiClientRegistry` 默认扫描
4. 服务商描述符元数据（模型/能力/价格）
5. 按编码创建客户端
6. `ChatClientBuilder` 管道装配
7. 工具 Schema 构建（基础类型/数组/嵌套对象）
8. 工具注册与参数类型转换
9. 工具别名与未知工具
10. `ToolChatClient` 多轮工具循环
11. Token 估算与预算截断
12. 哈希嵌入与向量相似度
13. MCP 工具管理器反射调用
14. MCP 服务器 JSON-RPC（initialize / tools/list）
15. 流式事件模型
16. 错误分类
17. 模型家族能力推断
18. 消息限流器
19. 内置工具（时间）
20. 编码计划 JSON 往返
21. `FunctionCallingPlanner` 解析
22. 本地化英文回退
23. OpenAI 请求体构建与 JSON 序列化
24. OpenAI 响应解析
25. Anthropic 请求/响应解析
26. Gemini 请求/响应解析
27. Ollama 响应解析
28. DashScope 请求构建与响应解析
29. MCP `tools/call` 完整 JSON-RPC
30. MCP `resources/read`
31. 内存向量库写入与检索
32. 显式注册服务商（自定义程序集场景）
32b. 委托工厂注册服务商（`Register<T>(opts => new T(opts))`，AOT 首选入口、无 IL3050）
33. 内置计算器（`DataTable.Compute` 在 AOT 下的行为）
34. `StepRequestChatClient` 与 `IStepRequestPolicy`：工具循环每步独立发送副本、策略与观察者顺序、共享历史不被改写
35. 流式步骤请求整形与观察者执行（每次模型调用前的策略和 `ITurnRequestObserver`）
36. 工具 `IProgress<T>` 参数注入（常用进度类型静态实例，AOT 安全）
37. 工具返回自定义 DTO（`Task<JobResult>` 解包 + DTO 属性保留后的序列化）
38. 本地化实际翻译（按名称取 `zh-Hans` 区域性并命中词表，证明 31 种语言表在原生发布件中生效）
39. 工具返回类型诊断（注册期判定 `Task<T>` 是否走 AOT 安全解包白名单，`string`/`ToolResult` 命中、自定义 DTO 未命中）
40. `ToolResult` 双受众内容建模（可视化/文档类工具统一返回形态，裁剪后 `ToolContent` 属性仍在）
42. 流式响应块序列化（`ChatCompletionResponse.FromChunk` + JSON，网关宿主写 SSE 响应体的必经路径）

> 场景编号沿用 `AotSmoke` 实际输出，共 42 个执行场景（含 32b）。

---

## 3. 关键改造

| 位置 | 改造 |
|------|------|
| `NewLife.AI.csproj` | 新增 net8.0/net10.0/net11.0 目标；net8+ 启用 `IsAotCompatible` |
| `AiClientRegistry` | `Register(Assembly)` 标记 `RequiresUnreferencedCode`/`RequiresDynamicCode`；`Register(Type)`/`Register<T>` 声明 `PublicConstructors` 保留要求；`Default` 的整程序集扫描由裁剪根兜底；新增 `Register<T>(Func<AiClientOptions, T>)` 委托工厂与 `Register(IChatClient)` 实例两个 AOT 首选重载（元数据仍读特性，实例创建不反射、无 IL3050） |
| `ToolRegistry` / `McpToolManager` | `AddTools<T>`/`GetToolMethods` 声明 `PublicMethods`；`AddToolsFromAssembly` 标记 `RequiresUnreferencedCode`；`Task<T>` 解包改为模式匹配（常用类型 + 库内 `ToolResult`/`IToolResult`），注册期对不在白名单的返回类型记录诊断日志，未命中类型回退反射时若 `Result` 被裁剪则抛明确异常（不再静默返回 null） |
| `ToolSchemaBuilder` | 递归 Schema 构建声明 `PublicProperties`，参数类型图由调用方保留 |
| `McpServer` / `McpToolManager` | 工具类型声明 `PublicMethods + PublicParameterlessConstructor + NonPublicConstructors`，`CreateInstance` 增加 `Activator` 非公构造回退；`Task<T>` 常用返回类型改模式匹配解包，避免 AOT 下反射读取 `Result` 失败；`IProgress<T>` 常用进度类型改为静态实例，避免 `MakeGenericType` 在 AOT 抛异常 |
| `AotSmoke` | 项目引用不会导入包内 targets，显式 `<Import Project="..\NewLife.AI\buildTransitive\NewLife.AI.targets" />`，验证的就是随包分发的那份保根配置 |
| `NewLife.AI.targets`（随包） | `buildTransitive` 目标：`PublishTrimmed` / `PublishAot` 时自动把 `NewLife.AI` 加入 `TrimmerRootAssembly`，下游应用无需手工保根；用 `.targets` 而非 `.props`，因为包内 props 在项目正文之前导入、取不到项目里设置的 `PublishAot` |
| `NewLife.AI.TrimmerRoots.xml`（随包） | Core 12.1 配置源生成器在裁剪/AOT 后需要 `SysConfig`/`Setting`/`SocketSetting` 的无参构造，随包描述符在 `PublishTrimmed` / `PublishAot` 时自动保根，避免模块初始化抛 `TypeLoadException`；上游 Core 修复后可移除 |
| `NewLife.AI.Extensions` | net8/net10 启用 `IsAotCompatible` + IL 告警 `WarningsAsErrors`；MCP 请求反序列化由 System.Text.Json 改走 `JsonHelper`（与 `HttpMcpServer`/`StdioMcpServer` 一致）；`MapMcp` 改为 `RequestDelegate` 重载注册端点（泛型 `Delegate` 重载带 `RequiresUnreferencedCode`/`RequiresDynamicCode`）；`AddMcp<T>` 与 `MapMcp<T>` 声明构造保留要求 |
| `AotWebSmoke` | ASP.NET Core 宿主冒烟：Kestrel 起真服务跑 MCP `initialize` / `tools/list` / `tools/call` / 未知方法错误四条往返，验证路由、DI 与反序列化在原生发布件中可用 |

---

## 4. 边界与不支持项

| 能力 | 状态 | 说明 |
|------|------|------|
| 内置 47 家服务商注册 | ✅ | 由随包 `buildTransitive/NewLife.AI.targets` 在 `PublishTrimmed`/`PublishAot` 时自动保根；自定义服务商放在独立程序集时，优先用 **AOT 首选重载** `Register<T>(opts => new T(opts))` 或 `Register(instance)`（元数据仍读特性，实例创建不反射、无 IL3050），也可 `Register<T>()` 显式注册并对宿主程序集加裁剪根 |
| `AddToolsFromAssembly` 程序集扫描 | ⚠️ | 标记 `RequiresUnreferencedCode`；AOT 下改用 `AddTools<T>()` / `AddTools(instance)` |
| 内置计算器 `DataTable.Compute` | ✅ | win-x64 NativeAOT 实测可用；其他 RID 由冒烟矩阵验证，若不可用会转为错误信息，不影响其余工具 |
| MCP 工具的 `IProgress<T>` 参数 | ✅ | 常用进度类型（int/long/double/float/decimal/bool/string/object）走静态实例，AOT 实测可用（冒烟 36）；其它泛型实参仍回退 `MakeGenericType`，AOT 下需宿主保留对应泛型实例 |
| 工具返回 `Task<T>` 与自定义 DTO | ⚠️ | 常用返回类型（string/int/long/bool/double/float/decimal/byte[]/object）与库内 `ToolResult`/`IToolResult` 走模式匹配，AOT 安全；其余返回类型注册期会记录诊断，运行时回退反射读 `Result`，**裁剪后若 `Result` 属性不存在会抛明确异常而不是静默返回 null**。返回的自定义 DTO 属性在裁剪后仍会被移除、序列化成 `{}`：需用 `[DynamicDependency(PublicProperties, typeof(Dto))]` 或裁剪描述符保留；同理适用于 `ToolChatClient` 的工具返回 |
| `NewLife.AI.Extensions`（ASP.NET Core 宿主） | ✅ | net8/net10 分析器 0 告警；`AotWebSmoke` 在 win-x64/linux-x64 原生发布件中跑通 MCP HTTP 往返。注意仍需 `InvariantGlobalization` 或随包 ICU，且不能用反射式 MVC/最小 API 参数绑定 |
| 插件式动态加载程序集 | ❌ | 与 AOT 静态分析根本冲突，按设计不支持 |
| 31 种运行时语言词表 | ✅ | 词表在编译期嵌入程序集，AOT 下按区域性名命中（冒烟 38 用 zh-Hans 实测）；`InvariantGlobalization=true` 时区域性名不可用，全部回退英文 |
| `NewLife.ChatAI` 宿主 AOT | ❌ | 依赖 MVC + NewLife.Cube/XCode，而 MVC 官方不支持 NativeAOT；待上游 XCode/Cube 优化后再评估。Gateway 协议体序列化可单独先行（见 `Doc/AOT接入指南.md`） |
| `NewLife.AI.VSCode` | — | VS Code 扩展程序集，不是 AOT 目标，不适用 |

---

## 5. 验证方式

```powershell
# 库自身分析器（0 告警）
dotnet build NewLife.AI\NewLife.AI.csproj -f net8.0 -c Release -p:WarningsAsErrors=IL2026,IL2067,IL2070,IL2072,IL2075,IL2091,IL3050

# JIT 对照（两个目标框架）
dotnet run -c Release -f net10.0 --project AotSmoke\AotSmoke.csproj
dotnet run -c Release -f net8.0 --project AotSmoke\AotSmoke.csproj

# NativeAOT 发布运行（-f 指定目标框架）
dotnet publish AotSmoke\AotSmoke.csproj -c Release -f net10.0 -r win-x64 -o AotSmoke\bin\aot-out
.\AotSmoke\bin\aot-out\AotSmoke.exe
dotnet publish AotSmoke\AotSmoke.csproj -c Release -f net8.0 -r win-x64 -o AotSmoke\bin\aot-out-net8
.\AotSmoke\bin\aot-out-net8\AotSmoke.exe

# ASP.NET Core 宿主（AotWebSmoke）：Kestrel 起真服务跑 MCP HTTP 往返
dotnet run -c Release --project AotWebSmoke\AotWebSmoke.csproj
dotnet publish AotWebSmoke\AotWebSmoke.csproj -c Release -r win-x64 -o AotWebSmoke\bin\aot-out
.\AotWebSmoke\bin\aot-out\AotWebSmoke.exe
```

CI 工作流 `.github/workflows/aot.yml` 执行分析器检查与多 RID 矩阵，任一阻断门禁失败即失败。`net8.0` 与 `net10.0` 两个目标框架在 x64/arm64 门禁（win-x64 / linux-x64 / linux-arm64）各自原生发布运行，其余 RID 只跑 `net10.0` 控制矩阵时长。

包消费侧另有 `check-package-consumer.ps1`：打包→临时项目仅用 `PackageReference` 断言服务商与词表→把 `PublishTrimmed` 写进应用项目正文后裁剪发布并运行，验证随包 `targets` 自动保根。

### 5.1 工程经验（踩过的坑）

- **NewLife.AI 自身的 XML 描述符不生效**：`TrimmerRootDescriptor` + `<assembly preserve="all" />` 会被 ILC 接受（响应文件里有 `--descriptor:`），但 NewLife.AI 的反射成员仍被裁剪——冒烟当场出现 13 个 JSON 序列化场景失败（`No parameterless constructor defined for type ...`）。NewLife.AI 自身必须用 `TrimmerRootAssembly` 整程序集保根。
- **具体类型描述符按需使用**：Core 配置源生成器的 `SysConfig`/`Setting`/`SocketSetting` 用 `<type preserve="all" />` 描述符即可，已在 `PublishTrimmed` 与 NativeAOT 下实测通过；比整程序集保根体积更小。
- **保根必须整程序集**：只保留 9 个服务商类型时，协议报文/模型（`CompletionChoice`、`OllamaChatMessage`、工具 Schema 等）的构造器与属性被裁掉，同样 13 个场景失败。
- **包内要用 `.targets` 不是 `.props`**：props 在项目正文之前导入，项目里写的 `<PublishAot>true</PublishAot>` 此时还没生效，条件判断落空；targets 在正文之后导入才是对的。
