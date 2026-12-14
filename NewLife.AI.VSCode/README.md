# NewLife AI Provider

**简体中文** | [English](https://github.com/NewLifeX/NewLife.AI/blob/master/NewLife.AI.VSCode/README.en.md)

> 新生命AI多模型：把 DeepSeek、阿里云百炼、腾讯混元、火山引擎方舟、硅基流动、月之暗面、智谱、NewLife AI 和 3 个自定义 OpenAI 兼容端点接入 VS Code Chat，并在本机查看请求级用量与估算成本。

扩展 ID：`NewLife.newlife-ai-provider`。

## 截图

![用量仪表盘](https://raw.githubusercontent.com/NewLifeX/NewLife.AI/master/NewLife.AI.VSCode/media/dashboard.zh.png)

![模型服务商管理](https://raw.githubusercontent.com/NewLifeX/NewLife.AI/master/NewLife.AI.VSCode/media/manage-models.zh.png)

## 快速开始

1. 安装扩展（VSIX 或 Marketplace）。
2. 打开命令面板（`Ctrl+Shift+P`），执行 **NewLife AI: 管理模型服务商**。
3. 左侧选服务商 → 填写 API Key → 点 **保存并拉取** → 在模型列表里勾选需要的模型。
4. 打开 Copilot Chat，在模型选择器中选择刚勾选的模型，例如 “DeepSeek V4 Pro（DeepSeek 官方）”。

要求：桌面版 VS Code 1.104 及以上；使用 Copilot Chat 的 BYOK（自带密钥）能力。远程 SSH、容器与浏览器版不在首版承诺范围内。

## 主要功能

<details>
<summary><b>多服务商接入</b>（6 项）</summary>

| 功能点 | 一句话特点 |
| ------ | ---------- |
| 八个预置服务商 | 同一套 OpenAI 兼容协议，密钥填一次就能用（含 NewLife AI 公共网关） |
| 三个自定义端点 | 任意兼容端点，可改显示名与 Base URL |
| 服务商内模型分组 | 选择器里直接看出模型来自哪家 |
| 服务商热更新 | 改配置或换密钥后无需重启 VS Code |
| DeepSeek 联网工具 | 设置里勾选后由 DeepSeek 服务端搜索网页、读取引用页面 |
| 一键恢复默认 | 清空配置与密钥，回到出厂状态 |

</details>

<details>
<summary><b>模型发现与元数据</b>（6 项）</summary>

| 功能点 | 一句话特点 |
| ------ | ---------- |
| 自动拉取模型列表 | `GET /models`，支持 OpenAI / 裸数组 / Ollama 三种形状 |
| 勾选即生效 | 勾上就出现在 Copilot 模型选择器 |
| 三源元数据合并 | 用户覆盖 > 服务商返回 > 内置目录 > 未知 |
| 未知不猜测 | 上下文或输出上限未知时标记待补全，补全后才启用 |
| 参数与价格覆盖 | 每个模型可单独改显示名、上下文、输出、能力与价格 |
| DeepSeek 推理档位 | 关闭 / 低 / 高 / 最高，普通对话生效 |

</details>

<details>
<summary><b>用量与成本</b>（5 项）</summary>

| 功能点 | 一句话特点 |
| ------ | ---------- |
| 请求级账本 | 每次上游请求一行 JSONL，按月、按窗口分文件 |
| 真实用量优先 | 服务商返回多少就记多少，缺失显示未知而不是 0 |
| 缓存计价 | 命中 / 未命中 / 输出分别计价，支持 DeepSeek 缓存字段 |
| 多币种分开汇总 | 不会把 CNY 和 USD 加在一起 |
| 预算提醒 | 日 / 月预算到 80% 和 100% 各提醒一次，不拦截请求 |

</details>

<details>
<summary><b>界面</b>（5 项）</summary>

| 功能点 | 一句话特点 |
| ------ | ---------- |
| 状态栏摘要 | 今日花费、token、缓存命中率，请求结束闪本次用量 |
| 响应详情 token | 回传给 VS Code Chat，鼠标悬停模型名可看每次响应的输入/输出 token |
| 用量仪表盘 | 汇总卡片、30 天趋势图、按服务商 / 模型分组、请求明细 |
| `@usage` 对话查询 | 在 Chat 里输入 `@usage /today` 直接看账本 |
| CSV 导出 | UTF-8 BOM，Excel 打开不乱码，并防护公式注入 |
| 反馈与官网入口 | 仪表盘和模型管理页底部可跳 GitHub 新建 issue、访问新生命团队官网；`@usage` 回答的反馈按钮同样打开预填 issue |

</details>

<details>
<summary><b>可靠性</b>（6 项）</summary>

| 功能点 | 一句话特点 |
| ------ | ---------- |
| SSE 严格解析 | 分片、CRLF、多行 data、心跳、`[DONE]` 都有测试覆盖 |
| 工具调用校验 | 参数不是合法 JSON 时中止请求，不静默替换成 `{}` |
| 错误分类 | 401/403/429/5xx/超时分别给出可读说明 |
| 有限重试 | 只在 429 且未产生输出时按 Retry-After 重试一次 |
| 主动超时 | 连接 30 秒、空闲 60 秒中断并说明原因 |
| 特性降级 | 非公开能力全部运行时探测，失效不影响基础对话 |

</details>

## 支持的端点

| 服务商 | 默认 Base URL | 备注 |
| ------ | ------------- | ---- |
| DeepSeek 官方 | `https://api.deepseek.com` | 支持缓存命中计价；推理档位可选 |
| 阿里云百炼 | `https://dashscope.aliyuncs.com/compatible-mode/v1` | 托管 Qwen、DeepSeek、GLM、Kimi 等 |
| 腾讯混元 | `https://api.hunyuan.cloud.tencent.com/v1` | 混元 Hy4 / Hy3 系列 |
| 火山引擎方舟 | `https://ark.cn-beijing.volces.com/api/v3` | 部分模型使用 `ep-` 开头的接入点 ID |
| 硅基流动 | `https://api.siliconflow.cn/v1` | 聚合多家开源模型 |
| 月之暗面 | `https://api.moonshot.cn/v1` | Kimi 系列 |
| 智谱 | `https://open.bigmodel.cn/api/paas/v4` | GLM 系列 |
| NewLife AI | `https://ai.newlifex.com/v1` | NewLife AI 公共网关，OpenAI 兼容；API Key 可选（公共模型列表免登录）；模型列表带上下文与视觉/工具能力 |
| 自定义 1/2/3 | 留空，由用户填写 | 任意 OpenAI 兼容端点，密钥可留空（本机服务） |

预置不等于已验证支持：Base URL、鉴权、发现和计价以服务商实际返回为准；未收录的模型会按“未知”处理。

选择器里显示的上下文按“输入上限 + 输出上限”计算。DeepSeek Flash、V4 Pro 等按总上下文 1,048,576 注册，因此显示 **1M**，不是 1.4M。

### 接口协议

每个服务商都可以单独选择接口协议，默认“自动”（沿用上表的 OpenAI 兼容 Chat Completions）。网关只开放其它协议时，在管理页切换到对应协议即可，不需要改代码：

| 协议 | 对话端点 | 鉴权 | 说明 |
| ---- | -------- | ---- | ---- |
| OpenAI 兼容（Chat Completions） | `POST /v1/chat/completions` | `Authorization: Bearer` | 默认协议，覆盖上表全部预置服务商 |
| OpenAI Responses | `POST /v1/responses` | `Authorization: Bearer` | 系统提示走 `instructions`，正文与工具参数按 `response.*` 事件流式返回 |
| Anthropic Messages | `POST /v1/messages` | `x-api-key` + `anthropic-version` | `max_tokens` 必填；工具结果作为 `tool_result` 回传 |
| Gemini generateContent | `POST /v1beta/models/{id}:streamGenerateContent?alt=sse` | `x-goog-api-key` | 角色用 `user` / `model`，系统提示走 `systemInstruction` |

- Base URL 只写根地址时会按协议补版本段：Chat / Responses / Anthropic 补 `/v1`，Gemini 补 `/v1beta`；已经带版本段的保持原样。
- 首选的 Chat 或 Responses 被网关明确拒绝（例如 `请改用 /v1/responses`）时，扩展会自动换另一个协议重试一次，并把生效协议写回配置。
- Anthropic 与 Gemini 没有通用替代协议，需要手动选择；切换后“拉取模型列表”和“测试推理”都按所选协议执行。

## 使用说明

### 管理模型服务商

- 左侧是服务商列表：实心圆表示已配置，右侧数字是已勾选模型数。
- **保存并拉取**：保存 Base URL、密钥、显示名与接口协议，并立即请求模型列表。
- **接口协议**：默认“自动”，网关只开放 Responses / Anthropic / Gemini 时在此切换；下方会显示当前生效协议。
- **重新拉取**：只刷新模型列表；失败时保留已勾选模型并显示原因。
- **测试推理**：真实调用一次模型，可能产生费用，执行前会二次确认。
- **删除密钥**：只清空 SecretStorage 中的密钥；**恢复默认**会清空该服务商全部配置。
- 勾选立即持久化，不需要“应用”按钮；搜索框只过滤当前列表。
- 手动添加模型：填入模型 id 后回车；火山引擎的 `ep-xxx` 也走这里。
- 模型缺少上下文或输出上限时会显示“参数待补全”，在“参数与价格覆盖”里补全后才会注册到选择器。

### 参数与价格覆盖

每个模型可覆盖：显示名、上下文、输出上限、图片输入、工具调用、价格币种与三个单价。价格单位是“元/百万 token”，仅在需要修正内置表时填写。覆盖保存在 `globalStorage/state.json`，不会写进 `settings.json`。

### 推理强度

DeepSeek 官方模型（Flash、V4 Pro、V4 Flash、Vision、Chat）可以在模型配置里选择推理强度：关闭、低、高、最高。推理档位只对 DeepSeek 官方展示，其它服务商即使底层是 DeepSeek 模型也不显示。普通对话按所选档位请求；带工具请求默认关闭思考（开启思考需回传全部历史 `reasoning_content`，开销较大）。扩展会为历史助手消息回填 `reasoning_content`：能捕获到的真实思考原样回传，缺失时用空串占位。例外：联网搜索与宿主工具同时声明时必须开启思考（DeepSeek 官方要求），扩展会自动开启，所以这种情况下"工具请求关闭思考"不成立。

### DeepSeek 联网搜索与抓取

DeepSeek Flash（`deepseek-flash`）提供两个**服务端**工具，由 DeepSeek 执行，扩展只负责声明：

| 设置 | 工具 | 作用 |
| ---- | ---- | ---- |
| `newlife-ai-provider.deepseekWebSearch` | `deepseek_web_search` | 联网搜索并在回答中给出引用 |
| `newlife-ai-provider.deepseekWebFetch` | `deepseek_read_url` | 读取回答中引用的网页正文 |

两个开关默认关闭，可单独或同时打开。开启后扩展会让该请求使用 `tool_choice=auto` 并去掉采样类参数（DeepSeek 官方要求），同时关闭思考；但联网搜索与宿主工具同时使用时，按官方要求自动开启思考并补齐历史 `reasoning_content`（只有网页抓取时仍关闭思考）。搜索与抓取按 DeepSeek 官方规则计费；只有 `deepseek-flash` 生效，其它模型即使开关打开也不会声明工具。

### 状态栏、仪表盘与 `@usage`

- 状态栏显示今日花费、今日 token、今日缓存命中率，每分钟自动刷新；点击打开仪表盘。
- 仪表盘包含今日/本周/本月/累计汇总（标注真实日期范围）、按服务商/模型分组、最近 30 天趋势（可折叠，含刻度与首尾日期）、最近会话卡片和最近请求明细。
- **最近会话**：读取本机 Copilot 的会话库（`agent-host.db`，只读），显示真实会话标题、代码变更统计（+/-/文件数）与思考档位。请求按“会话时间窗 + 会话 id（能取到时精确匹配）”归属到会话，并发重叠时标注“近似”。读不到 Copilot 库时自动退回“窗口 + 模型 + 时间窗”分段，不影响使用。
- 最近请求明细含模型、输入/输出、缓存命中/未命中、**缓存命中率（一位小数）**、费用、耗时与 TTFT。
- 对话里输入 `@usage /today` 看今日汇总，`@usage /export` 导出 CSV，`@usage /help` 看帮助。

### 预算

日预算与月预算各可设多条，需指定币种。达到 80% 和 100% 时各提醒一次，**不会拦截请求**。币种不一致的规则不参与判断。

### 命令

| 命令 | 说明 |
| ---- | ---- |
| `NewLife AI: 管理模型服务商` | 打开管理页面 |
| `NewLife AI: 打开用量仪表盘` | 打开仪表盘 |
| `NewLife AI: 显示服务商状态` | 快速查看各服务商配置状态 |
| `NewLife AI: 打开诊断信息` | 在一个只读文档里列出扩展版本、生效协议、Base URL、模型数与账本保留天数 |
| `NewLife AI: 导出用量 CSV` | 导出全部记录 |
| `NewLife AI: 清空本月用量记录` | 二次确认后清空本月账本 |
| `NewLife AI: 设置用量预算` | 设置日/月预算 |
| `NewLife AI: 设置服务商请求头` | 为服务商设置自定义请求头（只存 SecretStorage） |

### 设置

| 设置 | 默认值 | 说明 |
| ---- | ------ | ---- |
| `newlife-ai-provider.showStatusBar` | `true` | 是否显示状态栏摘要 |
| `newlife-ai-provider.usageRetentionDays` | `90` | 用量账本保留天数，启动时清理更早的整月文件；`0` 永久保留 |
| `newlife-ai-provider.logLevel` | `info` | `off`/`error`/`warn`/`info`/`debug`；`debug` 会记录请求快照，可能含提示词 |
| `newlife-ai-provider.language` | `auto` | `auto` 跟随 VS Code 显示语言，也可固定 `zh-cn` / `en` |
| `newlife-ai-provider.allowInsecureHttp` | `false` | 是否允许非本机的明文 HTTP 端点；本机地址始终允许 |
| `newlife-ai-provider.pricingCurrency` | `CNY` | 内置价格的计价币种（`CNY` / `USD`）；模型选择器成本表统一按美元/百万 token 展示 |
| `newlife-ai-provider.usdToCnyRate` | `7.2` | 美元兑人民币汇率，用于把人民币单价换算成选择器里的美元/百万 token |
| `newlife-ai-provider.deepseekWebSearch` | `false` | DeepSeek 联网搜索（仅 `deepseek-flash`，服务端执行，按官方规则计费） |
| `newlife-ai-provider.deepseekWebFetch` | `false` | DeepSeek 网页抓取（仅 `deepseek-flash`，读取引用页面正文） |

## 隐私与安全

- 提示词与代码上下文**只发送到你自己配置的服务商**；扩展不做中转、不上报、不内置任何 API Key。
- 密钥只保存在 VS Code `SecretStorage`，不写入 `settings.json`、日志或导出文件；日志统一脱敏。
- 默认不落盘任何请求内容；只有把日志级别调到 `debug` 才会记录请求快照（设置项已明确提示风险）。
- 默认只允许 HTTPS；本机 `localhost`/`127.0.0.1` 可用 HTTP；其它明文地址需要显式开启 `allowInsecureHttp`。
- CSV 导出不含提示词内容，并对以 `=`、`+`、`-`、`@` 开头的文本做公式注入防护。
- **English:** This extension sends your prompts and code context directly to the third-party API endpoints you configure. It does not proxy, relay, or report any data anywhere else. API keys are stored only in VS Code SecretStorage.

## 计价说明

- 费用是**估算值**，不是服务商账单。内置价格单位：人民币元 / 每百万 token，计价表版本显示在仪表盘上。
- 公式：`cacheHit × 命中价 + cacheMiss × 未命中价 + completion × 输出价`。
- **DeepSeek 闲忙分时段计价**：北京时间工作日（周一至周五，不含法定节假日）09:00–12:00、14:00–18:00 为高峰，其余时段含周末/节假日全天为空闲，空闲价为高峰价的一半。扩展在新记录落账时按**请求发生的时刻**判断并选用对应价格；历史记录的价格快照不回溯重算。
- 缓存明细缺失时默认按未命中价估算并标注 `estimated`；价格或用量缺失时显示未知，不伪装成 0。
- 不同币种分开汇总；不做自动汇率折算。
- 价格可通过“参数与价格覆盖”或 `globalStorage/state.json` 的 `pricingOverrides` 修正。
- **模型选择器价格提示**：模型按 BYOK（自带 Key）声明，不再被当作 Copilot 套餐模型，也不会显示套餐额度；成本表按美元/百万 token 展示（人民币价格按 `usdToCnyRate` 换算），徽标显示成本档（低 / 中 / 高 / 很高）。这些都是展示用字段，账本计价仍按原币种。

## 已知限制

- **思考模式**：推理强度只对 DeepSeek 官方展示，可选关闭 / 低 / 高 / 最高。普通对话按所选档位开启思考；带工具请求默认关闭思考。扩展会为历史助手消息回填 `reasoning_content`（捕获到的真实思考优先，缺失时用空串）以满足 DeepSeek 校验；例外是联网搜索与宿主工具并用，此时官方要求必须开启思考，扩展会自动开启，不再遵循"工具请求关闭思考"。
- **联网工具**：`deepseek_web_search` / `deepseek_read_url` 只对 `deepseek-flash` 生效，由 DeepSeek 服务端执行并单独计费；开启后该请求不能使用“必选工具”模式（`tool_choice` 由扩展改为 `auto`）。
- **远程 / 浏览器版**：未验证，不承诺可用。
- **多窗口**：每个窗口写独立的 JSONL 文件，读取时按请求 id 去重；清空某月时其它窗口正在写入的记录可能一并被清理。
- **代理**：使用 Node 内置 `fetch`，不额外打包代理库；是否走代理取决于宿主网络能力。
- **非公开字段**：模型选择器的推理档位按钮与价格提示（`pricing` / `priceCategory` / `category`）都是可选字段，宿主不认识就忽略，不影响对话；`isBYOK` 与 `configuration` 声明遵循 VS Code 公开的提供方约定。
- **正式 Copilot 会话（agent-host）**：模型经 VS Code 的 BYOK 桥进入选择器，桥只读取已解析的模型缓存；扩展启动时会预热全部服务商（含原 DeepSeek 扩展），首次安装或升级后请重载一次窗口。
- **多协议**：Responses / Anthropic / Gemini 三套协议按服务商配置或自动回落启用；DeepSeek 联网工具、`stream_options` 与思考档位只对 Chat 协议生效。切换协议后需要重新确认模型参数（上下文与输出上限）。

## 开发

```bash
pnpm install
pnpm run check      # 类型检查（源码 + 测试）
pnpm test           # 单元测试 + 集成测试
pnpm run test:e2e   # 真实 VS Code 扩展宿主端到端测试（需先 pnpm run compile；本机已安装 VS Code）
pnpm run test:e2e:real # 隔离实例 + 真实 DeepSeek 密钥的全链路测试（不打印密钥）
pnpm run compile    # 开发构建
pnpm run package    # 生产构建（esbuild，压缩）
```

### 本地调试（F5）

1. 用 VS Code 打开 `NewLife.AI.VSCode` 文件夹。
2. 执行 `pnpm install`，修改源码后执行一次 `pnpm run compile`。
3. 按 `F5`，会打开“扩展开发宿主”窗口。
4. 在宿主窗口里按 `Ctrl+Shift+P` 执行 **NewLife AI: 管理模型服务商**，填入服务商密钥后“保存并拉取”。
5. 在 Copilot Chat 的模型选择器里选择刚勾选的模型并对话；状态栏和仪表盘会显示本次用量。

宿主窗口需要 GitHub Copilot Chat 已登录；不需要把扩展安装到日常使用的 VS Code。

### 打包并在本机安装 VSIX

```bash
pnpm run package:vsix
code --install-extension newlife-ai-provider-0.2.0.vsix --force
```

安装后重启 VS Code，在命令面板执行 **NewLife AI: 管理模型服务商** 做人工走查。

### 发布到 Marketplace

扩展 ID：`NewLife.newlife-ai-provider`，发布者 `NewLife`。CI 在 `.github/workflows/vscode.yml`，使用 GitHub Actions OIDC，不需要保存 PAT。

Marketplace 只接受 `major.minor.patch`（不支持 `-beta` 这类后缀），预发布与正式版必须是不同版本号。因此约定：**偶数 minor 是正式版，奇数 minor 是预发布**。

| 通道 | 触发方式 | 版本号 | 用户可见性 |
| ---- | ---- | ---- | ---- |
| 预发布（beta） | 推送到 master 自动发布 | `0.3.<运行号>`，`--pre-release` | 只有手动“切换到预发布版本”的用户 |
| 正式版（stable） | 打标签 `vscode-x.y.z` 或手动触发并勾选 publish | `package.json` 的版本，如 `0.2.0`、`0.4.0` | 所有用户 |

发正式版的步骤：

1. 把 `package.json` 的 `version` 改成目标正式版号（偶数 minor，例如 `0.4.0`）。
2. 提交并推送，然后打标签：`git tag vscode-0.4.0 && git push origin vscode-0.4.0`。
3. CI 校验标签与版本一致、且 minor 为偶数后发布正式版并创建 GitHub Release。

beta 的补丁号取 `GITHUB_RUN_NUMBER`，天然单调递增，仓库里不需要保存任何状态。因为 beta（`0.3.x`）高于同周期正式版（`0.2.x`），把 beta 内容转正式版时要把 minor 跳到下一个偶数（`0.4.0`），预发布用户才会自动切到正式版。

Marketplace 的 Trusted Publishing 策略已创建并处于 Active：Policy name `NewLife AI Provider release`、Repository owner `NewLifeX`、Repository `NewLife.AI`、Workflow `vscode.yml`、Environment 留空。

集成测试会读取 `DEEPSEEK_API_KEY` 环境变量，或下列位置的密钥文件（第一条非空即用）：

- `test/config/DeepSeek.key`
- `Bin/UnitTest/Config/DeepSeek.key`
- `../Bin/UnitTest/Config/DeepSeek.key`

设置 `NEWLIFE_AI_INTEGRATION=0` 可完全跳过联网测试。密钥文件不会随扩展打包。

## 故障排查

| 现象 | 处理 |
| ---- | ---- |
| 认证失败（401） | 检查密钥是否正确、是否过期；重新“保存并拉取” |
| 权限不足（403） | 检查账号是否开通该模型 |
| 请求过于频繁（429） | 扩展仅在未产生输出时重试一次；其余需要稍后手动重试 |
| 端点或模型不存在（404） | 检查 Base URL 是否包含正确的版本段，模型 id 是否正确 |
| 模型不出现 | 确认已勾选且参数已补全；打开输出面板查看 NewLife AI Provider 日志 |
| 正式 Copilot 会话没有分组 | 重载窗口让扩展重新预热；确认扩展已启用，并在模型管理里检查隐藏勾选 |
| 工具调用报“参数不是合法 JSON” | 模型返回了坏参数，扩展会中止本次请求并记录原因 |

## 许可证

MIT。

