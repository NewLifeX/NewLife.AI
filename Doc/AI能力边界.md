# NewLife.AI 能力边界

> 版本：v1.0 | 日期：2026-11-28
> 目的：给 NewLife.AI 定界，防止继续膨胀；明确哪些能力属于 AI、哪些属于兄弟项目。

---

## 1. 结论先行

**NewLife.AI 是"大模型接入与编排基座"，不是所有 AI 能力的容器。**

- 保留：`IChatClient`、协议适配、工具调用、MCP、Agent 原语。
- 外移：Web 聊天/AI 网关（ChatAI）、Skills/Handlers/Memory（Extensions）。
- 不进 AI：机器学习（NewLife.ML）、视觉/OCR（NewLife.Vision）、语音（NewLife.Audio.Speech）。
- 连接方式：能力项目定义契约；AI 只提供可选的 `*.AI` 适配包。

---

## 2. 现状盘点

当前 `NewLife.AI` 同时承担：

| 职责 | 典型内容 | 问题 |
|---|---|---|
| 模型接入 | 46 家提供商、6 种协议、多模态 | 核心测试矩阵过大 |
| 聊天内核 | `IChatClient`、流式、函数调用、MCP、Agent | 合理，但应保持精简 |
| 应用层 | Web 聊天、AI 网关、用户管理、Request Trace | 与库的发布节奏绑定 |
| 扩展层 | Skills、Handlers、Memory、轮次插件与步骤请求策略 | 可选能力，不应压在主包（SDK 保留 Turns / StepLoop 抽象） |
| 领域能力 | 部分 OCR/视觉/语音相关适配 | 边界模糊，容易继续膨胀 |

结果：依赖图大、发布慢、用户只想用 LLM 客户端却被拖入整个应用栈。

---

## 3. 目标分层

```text
NewLife.AI                 大模型接入 + 工具/Agent 原语（核心，定界）
NewLife.AI.Extensions      Skills / Handlers / Memory（可选）
NewLife.AI.Providers.*     Tier2 提供商适配（独立版本）
NewLife.ChatAI             Web 聊天 / AI 网关 / 用户管理（独立仓库）
NewLife.AI.All             元包，聚合核心 + 常用扩展（便利，不承载领域能力）

兄弟能力项目：
NewLife.ML                 表格机器学习（LightGBM 优先）
NewLife.Vision             视觉理解（OCR/条码/检测/人脸）
NewLife.Audio.Speech.*     语音识别/合成（Audio 子包）
```

依赖方向：

```text
ChatAI → NewLife.AI → NewLife.Core
NewLife.AI.Extensions → NewLife.AI
NewLife.AI.Providers.* → NewLife.AI
NewLife.Vision.AI → NewLife.Vision + NewLife.AI
NewLife.Audio.AI → NewLife.Audio + NewLife.AI
```

**规则：能力项目不依赖 AI；只有 `*.AI` 适配包反向依赖。**

---

## 4. 能力归属表

| 能力 | 归属 | 说明 |
|---|---|---|
| LLM 对话/流式/函数调用 | NewLife.AI | 核心 |
| MCP 客户端/服务端 | NewLife.AI | 核心 |
| Agent/多 Agent 编排 | NewLife.AI | 核心原语；复杂应用放 ChatAI |
| 技能/记忆/轮次插件/步骤请求策略 | NewLife.AI.Extensions | 可选扩展；Turns / StepLoop 抽象由 NewLife.AI 提供 |
| Web 聊天/网关/用户管理 | NewLife.ChatAI | 应用层，独立仓 |
| 云端 OCR/VLM 兜底 | NewLife.Vision.AI | Vision 定义契约，AI 提供适配 |
| 本地 OCR/条码/检测/人脸 | NewLife.Vision | 不在 AI |
| 表格分类/回归/评分 | NewLife.ML | 不在 AI |
| ASR/TTS | NewLife.Audio.Speech.* | Audio 定义契约 |
| 视频/音频编解码 | NewLife.Video / Audio | 不在 AI |

---

## 5. 提供商分层

| 层级 | 范围 | 维护方式 |
|---|---|---|
| **Tier1** | OpenAI、Anthropic、Gemini、DashScope、Ollama 等主力 | 核心仓库，AOT/多语言/测试齐全 |
| **Tier2** | 长尾提供商、实验性协议 | `NewLife.AI.Providers.{Name}` 独立包 |
| **Tier3** | 社区贡献 | 独立仓库或插件，核心不承诺 |

规则：

- 新提供商先进 Tier2，稳定后再评估进核心。
- Tier2 包不得改变核心公共 API。
- 提供商能力矩阵单独维护（已有 `Doc/模型供应商多模态能力矩阵.md`）。

---

## 6. 语言与测试策略

- 保留 31 种语言的运行时框架与回退机制。
- **冻结新增语言**，按客户需求增加；新增语言不再阻塞核心发布。
- 核心测试只覆盖 Tier1 + 协议契约；Tier2 由各自包测试。
- AOT 冒烟只覆盖核心与 Tier1。

---

## 7. 迁移步骤（不破坏现有用户）

1. **文档定界**：本文件 + 架构设计决策表 + 需求文档"不做什么"。
2. **包拆分**：先把 Extensions/Skills/Memory 拆成可选包；核心保留兼容转发。
3. **Provider 分层**：把长尾提供商移到 `NewLife.AI.Providers.*`，核心保留类型转发或适配。
4. **ChatAI 独立**：评估 Web/网关/用户管理的依赖，迁到独立仓库；核心不反向依赖。
5. **元包**：发布 `NewLife.AI.All`，保持"一行安装"体验。
6. **门禁**：新增领域能力（OCR/ML/语音）默认拒绝，必须走兄弟项目 + 适配包。

> 迁移以"先加后删、保留兼容"为原则；破坏性变更需单独版本与迁移指南。

---

## 8. 与兄弟项目的协作

| 场景 | 做法 |
|---|---|
| 云端 OCR 兜底 | `NewLife.Vision.Ocr.AI` 实现 Vision 的 `ITextRecognizer`，内部调用 AI 的多模态模型 |
| 图片描述/理解 | `NewLife.Vision.AI` 提供 caption/QA 适配，不改变 Vision 核心契约 |
| 语音转写后处理 | Audio 输出文本，业务层可调用 AI 做摘要/质检 |
| 文档结构化 | Office 解析 + Vision OCR + AI 抽取，编排在应用层，不进任一核心库 |
| 模型训练数据 | ML/XCode 产出数据，AI 可用于标注/增强，但不成为 ML 的依赖 |

---

## 9. 不做什么

- 不在 NewLife.AI 内实现 OCR、条码、检测、人脸、ASR/TTS、LightGBM。
- 不让 NewLife.AI 依赖 NewLife.Vision/ML/Audio/Video。
- 不为"AI 概念"增加没有场景的协议或提供商。
- 不把 ChatAI 的 Web/网关能力塞回核心包。

---

## 10. 验收

- 核心包依赖图只含 NewLife.Core 与协议必需库。
- Tier2 提供商可独立发布、独立测试。
- `NewLife.AI.All` 可一行安装核心 + 常用扩展。
- 新增领域能力提案必须引用本文件并说明为何不能放兄弟项目。
- 文档与架构决策表保持同步。

---

（完）
