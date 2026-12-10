# Copilot Chat 多服务商模型提供商扩展

> 本文档为正式设计文档；代码实现见 `NewLife.AI.VSCode/`。
> 命名：英文 `NewLife AI Provider`，中文 `新生命AI多模型`，扩展 ID `NewLife.newlife-ai-provider`。
> 编写日期：2026-12-06

---

## 1. 一句话结论

做一个 VS Code 扩展，把多家 OpenAI 兼容服务商接入 VS Code Chat / Copilot Chat：密钥填一次，尽可能自动获取并选择模型；服务商返回用量时，在状态栏、面板和对话内查看请求级统计。费用是估算，无法获取的数据明确显示未知。

**首版范围（已定）**：桌面 VS Code，接入 DeepSeek 官方、阿里云百炼、腾讯混元、火山引擎方舟、硅基流动、月之暗面、智谱，并提供 3 个自定义端点位；先打通文本、工具调用和请求级账本，再扩展界面与其余服务商。思考模式的工具回传、会话归属和多窗口存储须先验证，不能作为已实现能力承诺。

---

## 2. 目标与非目标

### 2.1 目标

| 编号 | 目标 | 判定方式 |
|---|---|---|
| G1 | 同一模型可从多个服务商接入 | 模型选择器里能同时看到"DeepSeek V4 Pro（官方）"和"DeepSeek V4 Pro（阿里云）" |
| G2 | 尽可能自动拉取模型清单，勾选即用 | 支持发现的端点无需手写模型 id；不支持时提供明确的手动添加入口 |
| G3 | 用量与成本可见 | 有真实用量的请求计入统计；缺失、估算及不同货币分别标明 |
| G4 | VS Code 升级不致命 | 非公开能力全部特性探测，失效只降级不影响对话 |
| G5 | 尽量减少运行时依赖 | 优先使用 VS Code 和 Node 内置能力；确需代理依赖时评估并随 VSIX 一起打包 |

### 2.2 非目标

- 不做独立聊天界面，不替换 Copilot Chat。
- 不做本地代理服务器；这类能力由独立的本地代理产品承担。
- 不做模型微调、提示词市场。
- 不内置任何 API Key，不代收费用。

---

## 3. 参考实现核验（已核实）

对一个 MIT 许可的开源参考插件（版本 0.9.6）核验如下：

| 事实 | 依据 |
|---|---|
| 它已经是标准模型提供商 | 扩展清单声明了模型提供商贡献点；实现类直接继承 `LanguageModelChatProvider` |
| 它没有申请提案 API | 扩展清单未声明提案 API |
| 它只支持一个 vendor | 静态声明单一 vendor |
| 它支持思考、工具回传和视觉代理 | 文档描述了视觉代理；流式实现输出思考和回传标记、回传用量并写日志 |
| 它有 4 处非公开字段 | `configurationSchema`、`infoText`/`priceCategory`、`LanguageModelThinkingPart`、`usage` DataPart |

**结论**：参考其接入和协议处理，但多服务商、用量账本、稳定降级仍需独立设计；本实现独立编写。来源信息只保留在 `.tmp/` 原稿，不进入正式文档。

**独立性**：本实现独立编写，代码与注释不引用同行或参考项目名称。

---

## 4. 核心设计：服务商与模型解耦

### 4.1 两层结构

```
服务商（Provider Instance）        模型（Model）
  deepseek-official      ──┬──  deepseek-v4-pro
  aliyun-bailian         ──┼──  deepseek-v4-pro     ← 同一个模型，三个来源
  volcengine-ark         ──┘    qwen3-max
  tencent-hunyuan        ────    hy4 / hy3
  custom-1               ────    （任意 OpenAI 兼容端点）
```

- **服务商**决定：Base URL、密钥、请求头、计价表、限流策略。
- **模型**决定：能力（视觉/工具）、上下文长度、思考强度、价格。
- 通用元数据可按模型族组织，但能力和价格按服务商及精确模型验证；同名模型不能默认具有相同配置。

### 4.2 为什么一个服务商一个 vendor

VS Code 的 `contributes.languageModelChatProviders` 是**静态声明**，模型选择器按 vendor 分组。因此：

- 每个服务商注册一个 vendor → 选择器里天然分组，用户一眼知道模型来自哪。
- VS Code 注册标识加 `newlife-ai-` 前缀，避免与其他扩展使用同名 vendor 冲突；配置、密钥和账本仍沿用原服务商标识。
- `isUserSelectable` 尚未进入 VS Code 公开类型；各版本判定为 `!== false`（undefined 也可选），仍显式声明 true 以避免语义漂移。
- 正式 Copilot 会话（agent-host）的模型来自 BYOK 桥：桥只读取 renderer **已解析**的模型缓存，因此扩展激活时按 vendor 预热（`newlife-ai-*` 与 `deepseek`，每个 5 秒超时），保证每个窗口都能把模型发布给桥。
- 模型显示名保持原名（"DeepSeek V4 Pro"），来源写在 `detail` 字段（"阿里云百炼"），`LanguageModelChatInformation.detail` 就是渲染在模型名旁边的说明。
- 未配置的服务商 `provideLanguageModelChatInformation` 返回空数组；空分组是否显示以目标 VS Code 版本实测为准。

**代价**：新增服务商需要发版（静态声明改不了）。对策是预置一批 vendor 占位 + 3 个 `custom-*` 通用位，用户自建端点不必等发版。

备选方案是只声明一个 vendor，模型名带服务商前缀：自定义实例数量不受静态 vendor 数量限制，但选择器失去天然分组。**推荐首版沿用多个静态 vendor**，每个 custom 位只对应一个实例；同一服务商需要多个账号时可使用空闲 custom 位，超过数量必须明确提示。自定义显示名是否能改变选择器分组名须实测，不能作为承诺。

### 4.3 预置服务商清单

| vendor id | 显示名 | 默认 Base URL | 备注 |
|---|---|---|---|
| `deepseek` | DeepSeek 官方 | `https://api.deepseek.com` | 支持缓存命中计价 |
| `aliyun-bailian` | 阿里云百炼 | `https://dashscope.aliyuncs.com/compatible-mode/v1` | 模型名带 `qwen` / `deepseek` 前缀 |
| `volcengine-ark` | 火山引擎方舟 | `https://ark.cn-beijing.volces.com/api/v3` | 部分模型用 endpoint id（`ep-xxx`） |
| `tencent-hunyuan` | 腾讯混元 | `https://api.hunyuan.cloud.tencent.com/v1` | 混元 Hy4 / Hy3；价格取仓库 `AiClientModel` 注册 |
| `siliconflow` | 硅基流动 | `https://api.siliconflow.cn/v1` | 聚合多家开源模型 |
| `moonshot` | 月之暗面 | `https://api.moonshot.cn/v1` | |
| `zhipu` | 智谱 | `https://open.bigmodel.cn/api/paas/v4` | |
| `newlife-ai` | NewLife AI 网关 | `http://localhost:5080` | NewLife.ChatAI 自建网关，OpenAI 兼容；AppKey 可选；`/v1/models` 带 `context_length` 与 `support_*` 能力 |
| `openrouter` | OpenRouter | `https://openrouter.ai/api/v1` | 原生返回价格，见 §7.3 |
| `ollama` | 本地 Ollama | `http://localhost:11434/v1` | 无需密钥；列为后续版本 |
| `custom-1..3` | 自定义 | 空 | 任意 OpenAI 兼容端点 |

> 预设不等于已验证支持。Base URL、鉴权、发现、模型能力和计价须逐家实测；未通过验证的不在首版标记可用。实现时提供"一键恢复默认"。

---

## 5. 架构

```
src/
  extension.ts                 激活、注册全部已启用服务商、命令
  providers/
    registry.ts                vendor → provider 实例；配置变化时热重建
    preset.ts                  预置服务商表（§4.3）
    discovery.ts               GET /models 拉取 + 归一化
    catalog.ts                 内置模型族元数据（能力/上下文/价格）
    merge.ts                   元数据合并：catalog ← provider ← user 覆盖
    openai-compatible/
      provider.ts              LanguageModelChatProvider 实现（所有服务商共用）
      messages.ts              Copilot 消息 → OpenAI 消息
      stream.ts                SSE 解析、思考/工具增量、usage 抽取
      errors.ts                错误分类（鉴权/限流/超时/内容拦截）
  usage/
    recorder.ts                请求级记录
    store.ts                   JSONL 按月持久化 + 内存聚合
    cost.ts                    计价（按 vendor+model 查表，按时段算）
    budget.ts                  日/月预算告警
  ui/
    manageModels.ts            Manage Models 主界面（Webview）
    statusBar.ts               状态栏 + 请求结束闪提示
    dashboard.ts               仪表盘 Webview
    chatParticipant.ts         @usage
  shared/
    featureProbe.ts            非公开字段探测与降级
    secrets.ts                 SecretStorage 多服务商密钥
    jsonFile.ts                原子读写
    logger.ts
```

首版运行在桌面 VS Code 的本地扩展宿主；`extensionKind`、最低 VS Code 版本和 Copilot 版本以最小原型实测后固定。远程 SSH/容器、浏览器版暂不承诺：网络出口、localhost、密钥和存储位置均随宿主变化。VS Code 官方说明 BYOK 可不登录 GitHub 使用；组织用户仍可能受管理员策略限制。

### 5.1 模块职责

| 模块 | 职责 | 不该做什么 |
|---|---|---|
| `registry` | 读配置、造实例、监听变化 | 不碰网络 |
| `discovery` | 只负责"问服务商有哪些模型"并归一化 | 不做 UI、不写盘 |
| `catalog` | 内置的模型知识库 | 不写死服务商 |
| `merge` | 三方合并，出最终 `LanguageModelChatInformation` | 不发请求 |
| `provider` | 一次请求的完整生命周期 | 不管模型来自哪家、价格多少 |
| `store` | 落盘与聚合 | 不算钱 |
| `cost` | 纯函数算钱 | 不读文件 |

---

## 6. 关键流程

### 6.1 首次配置（目标：三步完成）

```
① 打开 Manage Models → 左侧选服务商 → 填密钥 → 点"保存并拉取"
② 自动 GET /models → 右侧出现模型复选框列表（带搜索、能力标签、上下文长度）
③ 勾选想要的 → 关闭页面 → Copilot 模型选择器出现这些模型
```

细节：
- 保存密钥后自动触发拉取，无需额外点击；拉取失败才显示"重试"按钮和错误原因。
- 列表默认全不选（避免几百个模型刷屏），支持"全选当前筛选结果"。
- 每个模型显示：名称、id、上下文窗口、能力标签（视觉/工具/思考）、是否有计价数据。
- 能力或上下文未知时不猜测支持工具或视觉；标记未知，用户确认上下文和输出上限后才能启用。不能用模型名称前缀推断支持。
- 提供"测试连接"：区分模型列表和实际推理测试；后者可能产生费用，执行前提示并由用户确认。

### 6.2 一次对话请求

```
Copilot 调用 provideLanguageModelChatResponse
  → registry 找到 vendor 对应的 provider 实例
  → messages.ts 转 OpenAI 格式（含工具调用/工具结果/图片）
  → stream.ts 发请求、逐块上报 text / toolCall；思考展示按能力降级
  → 收到 usage 则记录真实用量；缺失则记录未知
  → 状态栏更新 + 5 秒临时提示
```

### 6.3 服务商配置变化

配置经扩展保存后 → 更新对应 provider 快照 → 触发 `onDidChangeLanguageModelChatInformation` → VS Code 重新拉取模型列表；SecretStorage 变化也触发刷新。已开始的请求使用原快照，后续请求使用新配置；跨窗口同步须实测。

---

## 7. 模型清单自动拉取

### 7.1 拉取协议

优先使用 OpenAI 兼容的 `GET {baseUrl}/models`；路径统一拼接，避免重复 `/v1`，不可对未知端点盲目替换路径：

```http
GET /v1/models
Authorization: Bearer sk-xxx
```

期望返回 `{ "data": [ { "id": "deepseek-v4-pro", ... } ] }`。服务商特定响应由已验证适配器处理，不将所有形状当成通用协议；Ollama `/v1/models` 与原生 `/api/tags` 是不同端点。失败时保留已选列表、展示错误，并允许手动添加模型 id。额外元数据经字段校验后可用，缺失仍为未知。

### 7.2 元数据三源合并

模型要在选择器里正确显示，至少需要 `maxInputTokens`、`maxOutputTokens`、`imageInput`、`toolCalling`，而 `/models` 通常只有 id。

| 优先级 | 来源 | 提供 |
|---|---|---|
| 1（最高） | 用户手动覆盖 | 任意字段 |
| 2 | 服务商返回值 | 经适配器验证的能力、上下文和价格 |
| 3 | 内置目录 `catalog.ts` | 精确匹配的服务商 + 模型元数据及适用版本 |
| 4（兜底） | 未知 | 不推断能力和上下文，要求用户确认必要字段 |

匹配规则：服务商内精确 id 优先；别名和版本后缀仅使用已验证映射，禁止把相似名称自动视为同一模型。来源按字段分别记录，避免混合来源被一个标签掩盖。

**设计要点**：模型目录是"知识库"，服务商是"渠道"；通用协议可复用，但新增服务商仍须验证鉴权、发现、模型能力及计价，必要时新增适配器。

### 7.3 价格来源

| 来源 | 说明 |
|---|---|
| 内置计价表 | 按服务商、精确模型及生效区间存储，包含单位、币种和缓存价格 |
| 服务商返回 | OpenRouter 等返回价格时，按其文档转换单位和币种后采用 |
| 用户覆盖 | `pricing.json` 覆盖任意条目 |
| 无数据 | 面板显示"未知价格"，只统计 token 不算钱 |

---

## 8. 交互设计

### 8.1 Manage Models 页面

```
┌──────────────────────────────────────────────────────────────┐
│ 模型服务商                                          [刷新全部] │
├────────────────┬─────────────────────────────────────────────┤
│ ● DeepSeek 官方 │  Base URL  [https://api.deepseek.com     ]  │
│ ○ 阿里云百炼    │  API Key   [••••••••••••••] [保存并拉取]     │
│ ○ 火山引擎方舟  │  [测试连接]  ✓ 12 个模型 · 已选 3 个          │
│ ○ 腾讯混元      │  ┌─────────────────────────────────────────┐ │
│ ○ 硅基流动      │  │ 🔍 搜索…        [全选] [反选] [仅已选]   │ │
│ ○ 自定义 1      │  ├─────────────────────────────────────────┤ │
│                │  │ ☑ DeepSeek V4 Pro   1M  视觉 工具  ¥    │ │
│                │  │ ☑ DeepSeek V4 Flash 1M  视觉 工具  ¥    │ │
│                │  │ ☐ DeepSeek V3.2     64k  —    工具  ¥    │ │
│                │  └─────────────────────────────────────────┘ │
└────────────────┴─────────────────────────────────────────────┘
```

示意图中的模型能力和上下文数字仅用于展示布局，不是已核实参数。行为：
- 左侧未配置的服务商显示空心圆；配置且拉取成功的显示实心圆 + 模型数。
- 勾选立即生效并持久化，不需要"应用"按钮。
- 搜索按 id 与显示名同时匹配；支持 `-` 排除（可选）。
- 顶部横幅提示："勾选的模型会立即出现在 Copilot Chat 的模型选择器中"。

### 8.2 状态栏

```
$(chip) ¥1.23 · 128k · 缓存 76%
       ↑今日    ↑今日  ↑今日缓存命中率
```

- 点击打开仪表盘。
- 仅在获得可靠的当前请求输入量与模型上限时显示占用估计，不称为当前对话的精确占用；后台请求不应覆盖用户可见状态。
- 请求完成后可短暂提示本次用量；缺失显示"未知"，不同货币分开展示。

### 8.3 仪表盘

| 区块 | 内容 |
|---|---|
| 汇总卡片 | 今日 / 本周 / 本月 / 累计：token、花费、请求数、平均缓存命中率 |
| 趋势图 | 按天柱状（token）+ 折线（缓存命中率），内联 SVG |
| 分组表 | 按服务商 / 按模型；工作区归属仅在可靠获取时显示，否则标未知 |
| 明细表 | 时间、服务商、模型、输入(命中/未命中)、输出、思考、估算花费、耗时、TTFT；未知字段显示未知 |
| 操作 | 导出 CSV（UTF-8 BOM）、清空本月、设置预算 |

### 8.4 对话内查询 `@usage`

用稳定的 `vscode.chat.createChatParticipant` 注册，不调用任何模型，直接回 Markdown：

| 命令 | 输出 |
|---|---|
| `@usage /today` | 今日汇总表 + 各模型占比 |
| `@usage /session` | 暂缓：没有可靠的跨 provider 与 participant 会话关联前不提供 |
| `@usage /export` | 用户选择保存位置后导出 CSV |
| 回答反馈 | 宿主提供 `onDidReceiveFeedback` 时，把“好用/不好用/内容有问题”变成预填模板的 GitHub 新建 issue；不自动提交，未提供该能力时静默跳过 |

> 对话内查询先提供总账，不声称可以稳定识别当前会话；回复气泡内的非公开展示能力不作为首版依赖。

---

## 9. 用量与成本

### 9.1 采集

从流末块的 `usage` 归一化：

```ts
interface NormalizedUsage {
  prompt?: number;        // 输入总量；缺失不等于 0
  cacheHit?: number;      // 缓存命中输入
  cacheMiss?: number;     // 服务商提供，或命中与总量均已知时计算
  completion?: number;    // 输出总量；是否包含思考由适配器确定
  reasoning?: number;     // 思考 token；是否另计由价格规则确定
}
```

字段映射：

| 服务商 | 命中字段 |
|---|---|
| DeepSeek | `prompt_cache_hit_tokens` / `prompt_cache_miss_tokens` |
| OpenAI 兼容 | `prompt_tokens_details.cached_tokens` |
| 其它 | 无 → 缓存命中、未命中均为未知；只能在明确标注假设的情况下估算，不能当作真实账单 |

按服务商决定是否发送 `stream_options.include_usage`，不要假设所有兼容端点支持。流中断、取消或服务商未返回用量时，记录状态和请求 id，但 token/费用标未知；不能假定取消前的 usage 一定可取到。总计同时展示已知金额、未知请求数，避免把部分账单当成完整账单。

### 9.2 存储

```
globalStorage/usage/
  2026-12-{windowId}.jsonl  每个窗口独立追加，一行一次请求
  totals.json              可重建的聚合缓存
```

单行结构：

```json
{"ts":1765030000123,"vendor":"aliyun-bailian","model":"deepseek-v4-pro",
 "req":"r-8f2","kind":"unknown",
 "usage":{"prompt":8123,"cacheHit":7290,"cacheMiss":833,"completion":412,"reasoning":180},
 "ms":2840,"ttft":620,"cost":0.00231,"cur":"CNY","status":"complete"}
```

- 按月、窗口分文件，单窗口串行写入；读取时按请求唯一 id 去重，尾部不完整行提示并跳过，其他损坏不得静默忽略。聚合缓存可从明细重建，失败不得丢弃原账本。
- provider 接口未保证提供稳定会话 id：首条消息哈希可能碰撞、受摘要和历史裁剪影响，也不能关联 `@usage`；不靠它计算会话数。
- 请求类型仅在有可靠依据时标注，否则为 `unknown`；后台请求也可能计费，默认纳入总账，不能为了美观排除。
- 保留期限和清理需用户选择；清空前确认并处理其他窗口的并发写入。多窗口读取、清理及崩溃恢复必须通过集成测试。

### 9.3 计价

```
cost = (cacheHit × 命中价 + cacheMiss × 未命中价 + completion × 输出价) / 价格单位
```

- 此公式仅适用于服务商分别对缓存命中、未命中和含思考的全部输出定价的情形；其他计费规则由适配器定义，不重复计算思考 token。
- 价格及计量单位按请求时刻、生效区间和服务商时区匹配；记录费率快照、来源及估算状态，价格变化不改写历史。
- 缓存明细、价格或用量缺失时，费用默认未知；若提供按未命中价估算，须另行标注假设，不混入已知金额。
- 不同币种默认分开汇总；可选手动汇率折算并记录汇率、时间，明确"仅供参考"。金额计算避免浮点累积误差，导出与显示统一舍入规则。

### 9.4 预算

- 日预算 / 月预算，可设多条，并明确币种、时区及统计范围；未知费用提示预算可能低估。
- 到 80% 提醒一次，到 100% 再提醒一次，**不拦截请求**（拦截会在关键时刻让对话直接失败，损失大于多花的钱）。
- 提醒通过状态栏变色 + `showWarningMessage` 一次性弹窗。

---

## 10. VS Code API 使用清单

| 能力 | API | 稳定性 | 失效时的降级 |
|---|---|---|---|
| 提供商注册 | `contributes.languageModelChatProviders` + `lm.registerLanguageModelChatProvider` | 稳定 | — |
| 对话流 | `provideLanguageModelChatResponse` + `progress.report` | 稳定 | — |
| 模型元数据 | `LanguageModelChatInformation`（`id/name/family/version/maxInputTokens/maxOutputTokens/capabilities/detail/tooltip`） | 稳定 | — |
| 令牌估算 | `provideTokenCount` | 稳定 | 估算需覆盖文本、工具及多模态内容；未知部分不能当零 |
| 对话内查询 | `chat.createChatParticipant` | 稳定 | 命令面板兜底 |
| 密钥 | `context.secrets`（SecretStorage） | 稳定 | — |
| 每模型配置控件 | `configurationSchema` | **非公开** | 不显示思考强度菜单，固定用默认值 |
| 选择器价格提示 | `infoText` / `priceCategory` | **非公开**，版本兼容性待验证 | 不显示价格，仪表盘里看 |
| 思考折叠 | `LanguageModelThinkingPart` | **提案** | 不混入最终正文；工具回传方案未通过验证时禁用该模型思考模式 |
| 用量回传给 Copilot | `LanguageModelDataPart`（`mimeType='usage'`，内容为 OpenAI 原始 `usage` JSON） | **未文档化** | 探测不到 `LanguageModelDataPart.text` 时不上报，自己记账不受影响。宿主据此在“响应详情”显示输入/输出 token，并用 latestModelCall 的时长算 tokens/s；所以服务商没给 usage 时用本地估算兜底，不能报 0 |

### 10.1 硬约束：不要声明 proposed API

首版面向 Marketplace，不声明 `enabledApiProposals`；本地 `.d.ts` 只能解决编译类型，**不能**让提案 API 变成稳定 API，也不能保证运行或上架。对非公开能力须验证目标版本和平台，关闭后不影响已支持的基础能力。

### 10.2 特性探测写法

运行时先检查构造函数或方法是否存在且类型正确；没有可探测运行时符号的字段不能靠检查输入对象证明受支持。字段存在不代表语义可用；`try/catch` 也无法捕获被宿主静默忽略的情况。先通过受控的版本兼容测试验证，再以开关启用；失败记录一次警告，并在界面说明降级。

---

## 11. 可靠性

| 场景 | 处理 |
|---|---|
| 401/403 | 区分认证失败与权限不足，提示检查密钥、账号权限和模型授权 |
| 429 | 遵循 `Retry-After`；仅对明确拒绝且确认未执行的请求有限重试，其余提示用户手动重试 |
| 5xx / 超时 | 默认不自动重试可能已到达服务商的推理请求；即使尚未输出也可能产生费用 |
| 网络中断 | 保留已输出内容，报错可读，不崩 |
| 连接超时 30s / 空闲超时 60s | 主动中断并给出明确原因 |
| 用户取消 | 立即中止流；仅记录已收到的 usage，否则标未知（服务商仍可能计费） |
| 代理 | 尊重 VS Code / 宿主网络配置；Node 版本及 fetch 的代理支持须实测。若依赖第三方库，明确打包、许可和安全更新策略 |

SSE 按 UTF-8 字节增量解码，处理分片、CRLF、多行 data、心跳、`[DONE]` 与无 choices 的 usage 块；按 index 累积工具调用片段，完整后校验 id、名称和 JSON，不能把坏参数默默替换成 `{}`。停止原因、工具 schema、并发调用与取消均需测试。

---

## 12. 隐私与合规

- 提示词与文件内容只发往**用户自己配置的服务商**，扩展不做任何中转、不上报。
- 默认不落盘任何请求内容；`debug` 级别才写请求快照，且需用户显式开启并二次确认。
- 密钥只存 `SecretStorage`，不进 `settings.json`、不进日志、不进导出文件。
- 自定义请求头不得在普通配置保存密钥或凭据；敏感头单独存 SecretStorage，日志、错误和导出统一脱敏。禁止跨域重定向携带认证头。
- 默认仅允许 HTTPS；仅允许用户明确配置的本机 HTTP 开发端点，其他明文地址需显式风险确认。Webview 使用 CSP、限制资源来源并校验消息，不能把密钥回传页面。
- CSV 导出不含提示词内容。
- 导出时对以 `=`, `+`, `-`, `@` 等开头的文本做电子表格公式注入防护；不记录工作区路径、模型名之外的请求内容。
- README 与 Marketplace 页面必须写明："本扩展会将代码上下文发送至你配置的第三方 API"。

---

## 13. 切片计划

| 切片 | 内容 | 完成标准 |
|---|---|---|
| S1 | 可行性原型：固定 VS Code 版本 + DeepSeek 非思考模式 + 流式对话与工具调用 | 实机验证模型选择、工具往返、取消和企业策略；独立验证思考回传后再启用 |
| S2 | 配置与密钥体系 + registry 热重建 | 改配置不重启即生效 |
| S3 | Manage Models 页面 + 自动拉取 + 勾选 | 填 key → 拉取 → 勾选 → 选择器出现模型，全程零手写 |
| S4 | 用量采集 + 成本计算 + JSONL | 已知用量与请求响应一致；缺失及价格未知不伪造为零 |
| S5 | 状态栏 + 仪表盘 + `@usage` | 三处都能看到数字 |
| S6 | 多服务商预设 + 元数据合并 | 阿里云鉴权、发现、文本及工具调用各有真实环境验证；差异由适配器处理 |
| S7 | 非公开字段增强 + 探测降级 | 禁用非公开能力后，已支持的非思考文本与工具流程仍可用 |
| S8 | 可靠性 + 预算 + i18n + 上架 | 断网/429/慢响应三场景不漏气；干净机器装 vsix 可用 |

---

## 14. 验收标准

1. 选择官方与阿里云都实际支持的同一模型，选择器里是两个可区分条目，各自的账单分开统计；具体模型以实测为准。
2. 新装机器：装扩展 → 填一个 key → 勾选已验证服务商返回的模型 → 在 Chat 里对话成功；不支持发现的端点可手动添加。
3. 一次含 3 轮工具调用的对话产生 4 次上游请求；逐请求记录与真实 usage 一致，缺失显示未知。不以会话数或未经核实的控制台口径作为验收。
4. 断网、429、服务端挂起三种情况：报错可读、不崩、不静默重试。
5. 禁用非公开能力后重跑第 2 条和非思考工具调用；依赖回传的思考模式若无法可靠工作则明确禁用。
6. 性能目标：10 万条记录下仪表盘打开 < 1 秒；实施时先固定测试机器、数据分布、冷/热启动和计时方法，达不到则记录实测并调整设计。
7. 检查源码、打包产物、日志与存储：无测试密钥明文；默认不记录提示词；不声明非空 `enabledApiProposals`。
8. 模拟 SSE 分片、并发工具调用、无 usage、取消、重启及两个窗口同时写入；验证不重复执行工具、不丢账且未知不当作零。

---

## 15. 风险与对策

| 风险 | 影响 | 对策 |
|---|---|---|
| 各服务商 `/models` 形状不一、部分不支持 | 自动拉取失效 | 多形状容错 + 内置目录兜底 + 手动导入模型 id 的隐藏入口 |
| 同一模型不同服务商能力有差异（上下文、视觉） | 选择器信息不准 | 用户覆盖优先，其次经过验证的服务商数据、精确目录；未知不猜测 |
| 火山引擎使用 endpoint id | 用户不知道填什么 | Manage Models 页面给该服务商单独的说明与示例 |
| 非公开字段变化 | 价格/思考折叠或工具回传失效 | 版本兼容测试 + 明确降级；无法安全回传时禁用思考模式 |
| 名称含 "Copilot" 的商标风险 | 上架被拒 | 同类插件普遍以 Copilot 作为搜索关键词；显示名继续用 "NewLife AI Provider"，包名 `newlife-ai-provider` |
| 计价表过期 | 成本数字失真 | 面板显示"计价表版本 + 更新日期"；提供"发现价格异常"入口 |
| 代理需要额外依赖 | 包体与维护成本增加 | 先验证宿主能力，必要时随扩展打包并声明许可 |

---

## 16. 已定与待确认

已定：

1. 项目名：英文 `NewLife AI Provider`，中文 `新生命AI多模型`；仓库目录 `NewLife.AI.VSCode/`，扩展 ID `NewLife.newlife-ai-provider`。
2. 首版服务商：DeepSeek 官方、阿里云百炼、腾讯混元、火山引擎方舟、硅基流动、月之暗面、智谱、NewLife AI 网关 + 3 个自定义端点位；OpenRouter、Ollama 后续版本。
3. 文档：正式设计为本文件；原稿（含参考实现来源）保存在 `.tmp/VSC-多模型提供商-原稿.md`，不随仓库发布。

待确认：

1. 是否需要团队用量上报（默认关闭，需单独设计鉴权与脱敏）。
2. 目标 VS Code / Copilot Chat 最低版本，以 S1 原型实测后固定。
3. Marketplace publisher `NewLife` 已注册；`package.json` 的 `publisher` 与扩展 ID 以它为准。

---

## 附录 A：配置文件结构

密钥单独存 `SecretStorage`，键名 `provider.<vendorId>.apiKey`；其余全部落 `globalStorage`。

```jsonc
// globalStorage/providers.json
{
  "version": 1,
  "providers": {
    "deepseek": {
      "enabled": true,
      "baseUrl": "https://api.deepseek.com",
      "headers": {},                        // 仅非敏感请求头
      "models": ["deepseek-v4-pro", "deepseek-v4-flash"],  // 勾选结果
      "lastFetchedAt": 1765030000000
    },
    "custom-1": {
      "enabled": true,
      "displayName": "公司内网网关",          // 自定义位可改名
      "baseUrl": "https://gw.corp/v1",
      "models": ["internal-large"]
    }
  }
}
```

```jsonc
// globalStorage/state.json
{
  "dashboard": { "range": "month" },
  "budget": [{ "period": "month", "limit": 100, "currency": "CNY" }],
  "pricingOverrides": {
    "aliyun-bailian/deepseek-v4-pro": {
      "currency": "CNY", "perTokens": 1000000,
      "cacheHitInput": 0.2, "cacheMissInput": 1, "output": 2
    }
  }
}
```

**为什么不用 `settings.json`**：模型勾选是本机偏好，跟着设置同步到别的机器上会引起混乱；密钥更不可能进设置文件。`settings.json` 只留少量全局开关（是否显示状态栏、日志级别）。

---

## 附录 B：关键类型

```ts
/** 预置服务商（静态，写在代码里） */
interface ProviderPreset {
  vendor: string;
  displayName: string;
  baseUrl: string;
  requiresKey: boolean;
  quirks?: ('endpoint-id' | 'no-models-endpoint' | 'reasoning-field' | 'no-cache-usage')[];
}

/** 模型族知识库；具体适用服务商及版本须单独验证 */
interface ModelFamily {
  match: RegExp;                    // 仅匹配已验证的模型版本
  displayName: string;
  maxInputTokens: number;
  maxOutputTokens: number;
  imageInput: boolean;
  toolCalling: boolean;
  thinking?: { efforts: ('none' | 'low' | 'high' | 'max')[]; default: string };
}

/** 合并后的模型（喂给 Copilot） */
interface ResolvedModel {
  vendor: string;
  id: string;                       // 服务商侧模型 id
  name: string;                     // 显示名，如 "DeepSeek V4 Pro"
  detail: string;                   // 来源，如 "阿里云百炼"
  maxInputTokens: number;
  maxOutputTokens: number;
  capabilities: { imageInput: boolean; toolCalling: boolean };
  pricing?: ModelPricing;
  metaSources: Record<string, 'user' | 'catalog' | 'provider' | 'unknown'>;
}
```

---

## 附录 C：消息转换映射（最容易出错的一节）

| Copilot 侧 | OpenAI 兼容侧 |
|---|---|
| `LanguageModelTextPart`（user） | `{ role:'user', content:'...' }` |
| `LanguageModelTextPart`（assistant） | `{ role:'assistant', content:'...' }` |
| `LanguageModelToolCallPart` | assistant 的 `tool_calls[]`，`arguments` 序列化成字符串 |
| `LanguageModelToolResultPart` | `{ role:'tool', tool_call_id, content }`；结果里的图片另起一条 user 消息补发 |
| `LanguageModelDataPart(image/*)` | `content: [{ type:'image_url', image_url:{ url:'data:image/png;base64,...' } }]` |
| 思考内容（历史回灌时） | 按服务商和请求模式处理；DeepSeek 工具请求需要完整回传 |

三条硬规则：

1. **成对顺序**：assistant 的 `tool_calls` 必须紧跟同 `id` 的 `tool` 消息，顺序错大多数服务商直接 400。
2. **整轮转换**：转换 VS Code 本次提供的全部消息，不能只转最后一条；历史可能已被宿主裁剪或摘要，不假定它是完整原始对话。
3. **思考按协议回传**：DeepSeek 官方要求携带 `tools` 的后续请求完整回传历史 `reasoning_content`，否则 400；无 tools 时不要求回传。实现按工具调用 id（稳定）优先、助手正文兜底，在本进程内缓存模型返回的思考；历史中缺失思考的 assistant 消息一律回填空串占位（官方接受），实际捕获到的思考原样回传。只对 deepseek 模型且请求携带工具时启用，不向其它端点发送。

回传可行性是首版前置验证：检查 VS Code 能否可靠带回所需历史，包含连续工具调用、普通回答、历史截断、重启和多窗口。参考实现使用回传标记，但该机制并非稳定契约；不得依赖进程内按内容猜测会话归属。当前选择：工具请求默认关闭思考；客户端工具与 `deepseek_web_search` 同用时官方要求必须开启思考，此时按上述 id/正文匹配回传，匹配不到的历史用空串占位（不伪造内容）。若设计持久化或标记承载思考内容，须先确认数据位置、保留期和隐私提示。

### C.1 服务商差异清单

| 服务商 | 差异点 | 处理 |
|---|---|---|
| 火山引擎方舟 | 模型 id 可能是 `ep-xxx` 端点号 | Manage Models 页面给示例；id 原样透传，不做前缀判断 |
| Ollama | 无需密钥；`/models` 是 `/api/tags` 形状 | `requiresKey: false`；拉取时双形状兼容 |
| OpenRouter | `/models` 自带 `pricing` | 直接采用，覆盖内置表 |
| 智谱 / 混元 | 缓存字段及计费规则待验证 | 缺失标未知，不假定未命中 |
| 思考字段 | `reasoning_content`（DeepSeek）/ `reasoning`（部分网关） | 适配器按 `quirks` 映射，两者都认 |
| DeepSeek 联网工具 | 服务端工具 `deepseek_web_search` / `deepseek_read_url`，仅 `deepseek-flash`；声明后须 `tool_choice=auto` 且不能带采样参数；客户端工具与 `deepseek_web_search` 同用时必须处于思考模式 | 设置开关控制声明；注入时去重并删除 `temperature`/`top_p` 等参数；默认关闭思考，同用 `deepseek_web_search` 时强制开启并回填历史 `reasoning_content` |

## 参考资料与验证范围

- 参考实现的来源与链接保留在 `.tmp/VSC-多模型提供商-原稿.md`，不随仓库发布。
- [VS Code 模型提供商 API](https://code.visualstudio.com/api/extension-guides/ai/language-model-chat-provider)及 [BYOK 使用说明](https://code.visualstudio.com/docs/agent-customization/model-providers)：注册、能力声明和组织策略。
- [DeepSeek 思考模式](https://api-docs.deepseek.com/guides/thinking_mode/)及 [Chat Completions API](https://api-docs.deepseek.com/api/create-chat-completion/)：工具回传和流式用量。
- 上述资料于 2026-12-06 查阅。首版代码已落地，验证范围与未验证项见 §18；预置服务商不等于全部实测通过，也不代表已完成 Marketplace 上架。

---

## 17. 落地位置

| 内容 | 位置 |
|------|------|
| VS Code 扩展工程 | `NewLife.AI.VSCode/` |
| 编译输出 | `NewLife.AI.VSCode/Bin/extension.js`（与仓库其它项目一致） |
| 正式设计文档 | `Doc/Copilot多服务商模型提供商.md` |
| 原稿（含参考实现来源） | `.tmp/VSC-多模型提供商-原稿.md` |
| 首版服务商 | DeepSeek 官方、阿里云百炼、腾讯混元、火山引擎方舟、硅基流动、月之暗面、智谱、NewLife AI 网关 + 3 个自定义位 |
| 协议与计价基准 | 同仓库 `NewLife.AI/` 的 `AiClientModel` 与 DeepSeek 客户端实现（只对齐模型元数据、计价和请求形状，VSIX 无 .NET 运行时依赖） |

当前状态：S1–S8 代码已实现（模型提供商、用量账本、Manage Models、状态栏、仪表盘、`@usage`、预算与中英文案、DeepSeek 联网工具），0.1.2 在真实 VS Code 里验证；真实服务商仅 DeepSeek 官方完成联调；Marketplace 上架待完成。详见 §18。

---

## 18. 实现与验证记录（2026-12-06）

### 18.1 切片状态

| 切片 | 状态 | 说明 |
|---|---|---|
| S1 可行性原型 | 🟡 协议完成 | 真实 DeepSeek 流式对话、工具往返、usage 抽取已通过；VS Code 选择器与企业策略需人工实机复核 |
| S2 配置与密钥 | ✅ | `providers.json` + SecretStorage + registry 热重建；改配置不重启 |
| S3 Manage Models | ✅ | Webview 页面：保存并拉取、勾选、搜索、全选、手动添加、参数与价格覆盖、测试推理 |
| S4 用量与成本 | ✅ | 请求级 JSONL（按月光窗口分文件）、去重、损坏行/半行处理、分币种汇总、缓存计价 |
| S5 状态栏/仪表盘/`@usage` | ✅ | 状态栏摘要与请求后闪示（每分钟刷新）、仪表盘（真实日期范围卡片/四档刻度趋势/分组/明细/导出/预算）、`@usage /today`、`/export`、`/help` |
| S6 多服务商预设与合并 | 🟡 代码完成 | 8 个预置 + 3 个自定义位、三源合并、按服务商分价格；仅 DeepSeek 官方真实联调，腾讯混元待真实账号验证 |
| S7 非公开字段与降级 | ✅ | 非公开字段默认关闭；`LanguageModelThinkingPart` 仅探测不依赖；失效不影响文本与工具 |
| S8 可靠性/预算/i18n/上架 | 🟡 部分完成 | 错误分类、有限重试、超时、取消、预算提醒、中英文案、VSIX 打包已完成；安装与界面走查、Marketplace 上架未执行 |
| S9 四协议接入（2026-12-08） | 🟡 单测完成 | 在 Chat 之外新增 OpenAI Responses、Anthropic Messages、Gemini generateContent；服务商可单独选择协议，Chat/Responses 可自动回落。四套协议共享消息转换与流累积，均有单测；E2E 仍只覆盖 Chat |

### 18.2 与设计的实现差异

| 决策 | 原因 |
|---|---|
| 三套新协议统一按 `Retry-After` 重试一次 429，仅 `stream_options` / `thinking` 降级仍限 Chat | Chat 与 Responses/Anthropic/Gemini 的限流行为对齐；后两者没有与 OpenAI 同名的可选参数，去掉参数重试无从下手 |
| Responses 写 `max_output_tokens` 与顶层 `reasoning_effort`；Anthropic 写 `thinking.budget_tokens`（必须小于 `max_tokens`）；Gemini 写 `generationConfig.maxOutputTokens` 与 `thinkingConfig`（预算压到输出上限的 1/4） | 三种协议都不接受 Chat 的 `max_tokens`/`temperature`，各自必填字段不同；不显式给上限时 Gemini 会按模型上限生成 |
| 思考档位只在 DeepSeek 官方展示 | 目前只有 DeepSeek 请求路径会读取 `reasoningEffort`；对其它服务商展示档位等于给出无效开关 |
| Anthropic/Gemini 拿不到思考签名时明确不回传思考块 | 回传无签名的思考块会被服务端拒绝，宁可少带上下文也不能让请求 400；代码里注明原因，避免被误认为漏接参数 |
| Gemini 工具 schema 剔除 `oneOf`/`anyOf`/`allOf`、注解键与 `additionalProperties` | Gemini 只接受 OpenAPI 子集，联合类型是常见 400 来源；取第一个分支近似表达，保住工具可调用 |
| DeepSeek 官方非 reasoner 模型默认 `thinking: {type:'disabled'}` | 未选推理档位时关闭思考；选档后仅在无工具请求中开启，工具请求仍关闭以控制回传开销；历史 assistant 一律回填 `reasoning_content`（捕获到的真实思考优先，缺失用空串），避免协议校验 400 |
| `configurationSchema` 提供推理档位（关闭/低/高/最高） | VS Code 通过非公开字段渲染档位，并在请求时以 `modelConfiguration.reasoningEffort` 回传；失效只影响档位，不影响对话 |
| 知识库存“总上下文”，合并时扣除输出上限得到 `maxInputTokens` | VS Code 显示的上下文 = 输入上限 + 输出上限；避免 DeepSeek 1M 显示成 1.4M |
| DeepSeek 联网工具以设置开关声明服务端工具，并强制 `tool_choice=auto`、去掉采样参数 | 官方服务端工具规则；客户端工具与 `deepseek_web_search` 同用时官方要求必须开启思考（否则 400），此时强制开启并回填/回传历史 `reasoning_content`；仅 `deepseek-flash` 支持 |
| 仪表盘趋势图用 4 档刻度并标注首尾日期，汇总卡显示真实日期范围 | 原单柱无刻度、卡片只写“今日/本周”容易与状态栏或实际数据误读 |
| 仪表盘与模型管理页共用页脚链接 | 统一 GitHub 新建 issue 与官网入口，避免各页面分别维护 URL |
| `@usage` 反馈按钮直接打开预填 issue，不搭建自家反馈服务 | 没有后端也不收集用户数据；反馈类型和 VS Code 版本写进正文，用户可先检查再提交 |
| 选择器 `isUserSelectable` 显式 true | 各版本判定为 `!== false`，显式声明避免语义漂移 |
| `stream_options.include_usage` 默认发送，收到 400 且错误文本包含 `stream_options`/`include_usage` 时自动去掉并在本会话记住 | 不同兼容端点支持程度不一；避免每次请求都失败一次 |
| 参数未知的模型不注册到选择器，Manage Models 标记“参数待补全” | 遵守“不猜测上下文与输出上限”；用户补全后才启用 |
| 内置价格取仓库已核对的 `AiClientModel` 注册（元/百万 token），并显示计价表版本 | 避免编造价格；用户可在页面或 `state.json` 覆盖 |
| token 计数使用字符估算（中文≈1 字 1 token、ASCII≈4 字符 1 token、图片 1024） | 不引入分词器依赖；估算值不当作真实用量 |
| 界面文案内置中英文，默认跟随 VS Code 语言 | 轻量 i18n，不引入 l10n 打包流程 |
| 不写 `totals.json` 聚合缓存，按需单遍聚合 | 10 万条单遍聚合约 60–130ms，缓存收益低且会与明细不一致 |

### 18.3 验证证据（本机 2026-12-06）

| 项目 | 命令/方式 | 结果 |
|---|---|---|
| 类型检查 | `pnpm run check` | 通过（源码 + 测试） |
| 单元 + 集成测试 | `pnpm test` | 25 个文件、142 个通过、0 跳过（含真实 DeepSeek 联网工具与推理档位） |
| 真实服务商 | DeepSeek 官方 `/models`、流式对话、工具调用、联网搜索、推理档位、401 分类 | 通过；usage 含真实 prompt/completion |
| 激活冒烟 | mock `vscode` 运行 `activate` | 11 个 vendor、7 个命令、状态栏与 `@usage` 注册成功；未配置密钥返回空模型列表 |
| 10 万条性能 | 22.7MB JSONL | 读取约 300–520ms；仪表盘单遍聚合 60–130ms；满足“打开 < 1 秒” |
| 打包安装 | `pnpm run package:vsix` + 临时扩展目录安装 | 7 个文件、135.92KB（含四叶草图标）；安装成功；产物无密钥、无 `enabledApiProposals`；界面走查待用户执行 |

### 18.4 未验证与已知缺口

- 图形界面人工走查（管理页、仪表盘、模型选择器、状态栏）未在本环境执行；界面与注册逻辑由 mock 激活冒烟覆盖。用户在另一台电脑安装 0.1.x 后确认 DeepSeek Flash 可对话；0.1.2 的仪表盘与联网工具仍待同一环境人工走查。
- 阿里云百炼、腾讯混元、火山引擎方舟、硅基流动、月之暗面、智谱未使用真实账号联调；若协议或鉴权有差异，需要新增适配器。腾讯混元已加入预置并内置 Hy4/Hy3 价格，`hunyuan-t1` 的上下文与输出上限待补全。
- 思考模式不承诺；`@usage /session` 按设计不提供。
- 代理、多窗口并发写入压测、Marketplace 上架未完成。
- 账本保留期限已实现（`newlife-ai-provider.usageRetentionDays`，默认 90 天，启动时清理过期整月）；CSV 导出仍只支持全部范围。
- 仓库根 `LICENSE` 已统一为 MIT，与各 `csproj` 和 README 一致。

### 18.5 会话分析与闲忙计价（2026-12-07）

- **会话标题来源**：读取本机 Copilot 会话库 `<globalStorage>/agent-host.db`（SQLite，只读）。
  - 标题：`chats_v2.metadata.data.summary`；会话时间：`sessions(start_time, modified_time)`，`provider='copilotcli'`。
  - 附加字段：`metadata.data.changes`（additions/deletions/files）、`provider_data(model.id, config.thinkingLevel, sdkSessionId)`。
  - 通过 Node 内置 `node:sqlite` 读取；宿主不支持或库结构变化时整体降级返回空，不影响仪表盘。
- **请求→会话归属**：
  - 账本记录带 `sdk` 且与会话 `sdkSessionId` 匹配时精确归属；否则按请求时间落在会话 `[start, end+5min]` 且 `start` 最近归属，并发重叠标注“近似”。
  - provider 在请求时防御式探测会话线索（官方类型未暴露 session 字段），能取到则写入账本 `sdk`；取不到退回时间窗。
  - 新增账本字段：`win`（窗口 id）、`sdk`、`thinkLevel`、`peak`。
- **闲忙分时段计价**（DeepSeek 官网 2026-12 核实）：
  - 高峰 = 北京时间工作日 09:00–12:00、14:00–18:00；其余含周末/节假日为空闲，空闲价 = 高峰一半。
  - flash 高峰 0.04/2/8、空闲 0.02/1/4；v4-pro 高峰 0.30/9/27、空闲 0.15/4.5/13.5（元/百万 token，命中/未命中/输出）。
  - `calculateCost(usage, pricing, at)` 按请求开始时刻选价；历史价格快照不回溯重算；首版不内置法定节假日表。
- **验证**：本机真实账本 225 条请求 100% 归属到会话，正确区分“VSCode 扩展改进与提交整理”与“皮肤功能补齐”两个会话；读到 changes 与思考档位。

---

## 19. 发布与本地验证（2026-12-06）

- 版本策略：`0.2.0` 起按 SemVer 递增，奇数 minor 与偶数 minor 分开用于预发布和正式版。当前版本 `0.4.0`。
- 扩展标识：Marketplace 发布者 `NewLife`，扩展 ID `NewLife.newlife-ai-provider`；`package.json` 的 `publisher` 必须与 Marketplace 一致。
- 0.1.1 → 0.1.5 迁移：旧 ID `NewLifeX.newlife-ai-provider` 与新 ID 被 VS Code 视为两个扩展，需手动卸载旧版；同 ID 后续版本可原地升级。
- 构建输出：esbuild 产物为 `Bin/extension.js`，`main` 指向 `./Bin/extension.js`；`.vscodeignore` 只打包该文件，不包含源码与旧 `dist`。
- 双通道发布：Marketplace 只接受 `major.minor.patch`，不支持 `-beta` 后缀，故约定偶数 minor 为正式版、奇数 minor 为预发布。`master` 每次推送由 CI 计算 `0.<下一个奇数 minor>.<GITHUB_RUN_NUMBER>`，以 `--pre-release` 自动发布；正式版由 `vscode-x.y.z` 标签或手动触发发布，CI 校验标签与版本一致且 minor 为偶数。beta 补丁号取运行号，仓库无需保存状态。
- 图标：`NewLife.AI.VSCode/media/leaf.png`（四叶草），`package.json` 的 `icon` 指向它。
- 许可证：仓库根与扩展目录统一 MIT；代码与注释不写同行或参考项目名称。
- 发布渠道：VS Code Marketplace，publisher `NewLife`；发布前需在 Marketplace 管理页核对 publisher。
- CI：`.github/workflows/vscode.yml`；tag 形如 `vscode-0.1.0`，与 `package.json` 版本一致；发布使用 `vsce publish --oidc`（Trusted Publishing），不保存 PAT。现有 `publish.yml` 的标签规则已收紧为 `v[0-9]*`，`vscode-0.1.0` 不会触发 NuGet 发布。
- Trusted Publishing 策略：已创建并 Active（Policy name `NewLife AI Provider release`，Repository owner `NewLifeX`、Repository `NewLife.AI`、Workflow `vscode.yml`，Environment 留空）。
- 首版真实联调：DeepSeek 官方；腾讯混元已加入预置并内置 Hy4/Hy3 价格，但仍需真实账号验证；其余预置服务商未联调。
- 本地验证：
  0. `pnpm run compile && pnpm run test:e2e`：用本机 VS Code 开独立实例（临时用户目录与扩展目录），连本地模拟服务，覆盖激活、模型列表、流式对话、用量落盘、工具往返、401、取消、管理页/仪表盘。
  1. `pnpm run test:e2e:real`：隔离实例 + 真实 DeepSeek 密钥，9 个用例（预热枚举、模型变更事件、真实流式与 token、工具往返、取消、401 恢复、账本、页面命令）全部通过；密钥不落盘。
  2. `pnpm exec vitest run test/integration/deepseek.test.ts`：真实 DeepSeek 6 个用例通过，含 `reasoning_effort: low` 思考模式与 `deepseek_web_search` 联网搜索。
  3. `pnpm run test:e2e`：本地模拟服务 10 个用例，覆盖 DeepSeek 工具请求强制关闭思考。
- 模型发布链路：正式 Copilot 会话经 BYOK 桥读取 renderer 缓存；启动预热后已用隔离实例验证 `lm.onDidChangeChatModels` 会触发，桥可据此刷新。
  1. 用 VS Code 打开 `NewLife.AI.VSCode`，`pnpm install` 后按 F5，在“扩展开发宿主”里走查管理页、模型选择器、对话、状态栏与仪表盘。
  2. 或执行 `pnpm run package:vsix`，用 `code --install-extension newlife-ai-provider-0.2.0.vsix --force` 安装后走查。
- Marketplace 上架前必须完成：图形界面人工走查、正式会话分组确认、README 隐私声明复核；Trusted Publishing 策略已就绪。
