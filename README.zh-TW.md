# NewLife.AI

![GitHub License](https://img.shields.io/github/license/NewLifeX/NewLife.AI?logo=github)
![NuGet Downloads](https://img.shields.io/nuget/dt/NewLife.AI?logo=nuget)
![NuGet](https://img.shields.io/nuget/v/NewLife.AI?logo=nuget)
![NuGet prerelease](https://img.shields.io/nuget/vpre/NewLife.AI?label=dev%20nuget&logo=nuget)
[![test](https://github.com/NewLifeX/NewLife.AI/actions/workflows/test.yml/badge.svg?branch=master)](https://github.com/NewLifeX/NewLife.AI/actions/workflows/test.yml)
[![NativeAOT](https://github.com/NewLifeX/NewLife.AI/actions/workflows/aot.yml/badge.svg?branch=master)](https://github.com/NewLifeX/NewLife.AI/actions/workflows/aot.yml)
<!-- metrics:start -->
[![AOT smoke](https://img.shields.io/badge/AOT%20smoke-42%2F42-brightgreen?logo=dotnet)](Doc/AOT兼容性分析.md)
[![TFM](https://img.shields.io/badge/TFM-6%20%28net45%20%E2%86%92%20net11.0%29-512BD4?logo=dotnet)](https://www.nuget.org/packages/NewLife.AI)
[![locales](https://img.shields.io/badge/locales-31-2ea44f?logo=dotnet)](Doc/多语言本地化.md)
<!-- metrics:end -->
![platform](https://img.shields.io/badge/platform-Windows%20%7C%20Linux%20%7C%20macOS%20%7C%20Android%20%7C%20iOS-blue)
![arch](https://img.shields.io/badge/arch-x64%20%7C%20x86%20%7C%20arm64%20%7C%20arm%20%7C%20loongarch64%20%7C%20riscv64%20%7C%20s390x-orange)
[![contributors](https://img.shields.io/github/contributors/NewLifeX/NewLife.AI?logo=github)](https://github.com/NewLifeX/NewLife.AI/graphs/contributors)

<!-- lang:start -->
🌐 [English](README.md) | [简体中文](README.zh-CN.md) | [Español](README.es.md) | [Deutsch](README.de.md) | [日本語](README.ja.md) | [Français](README.fr.md) | [Português](README.pt.md) | [Русский](README.ru.md) | [Italiano](README.it.md) | [Nederlands](README.nl.md) | [Polski](README.pl.md) | [Türkçe](README.tr.md) | [Bahasa Indonesia](README.id.md) | [فارسی](README.fa.md) | [한국어](README.ko.md) | [Tiếng Việt](README.vi.md) | [العربية](README.ar.md) | [ไทย](README.th.md) | [Bahasa Melayu](README.ms.md)
<!-- lang:end -->

> ⚠️ 本譯文可能落後於最新版本；以 [English README](README.md) 為準。

## 專案介紹

**NewLife.AI** 是面向 .NET 生態系的**開源 AI 基礎庫**，透過統一的 `IChatClient` 介面封裝 **46 個主流大型語言模型服務商**，內建函式呼叫、MCP 協定、串流輸出、多模態、多智慧代理等能力，可作為 NuGet 套件嵌入任意 .NET 專案（`net45 → net11.0`，原生 AOT 就緒）。

庫內建 **31 種執行階段語言**（英文為源文與後備語言），涵蓋 Windows / Linux / macOS / Android / iOS 與 x64 / x86 / arm64 / arm / loongarch64 / riscv64 / s390x。

**NewLife.ChatAI** 是建構於 NewLife.AI 之上的**完整 Web 對話應用程式**（ASP.NET Core），提供開箱即用的多模型對話前端、統一 AI 閘道與自動記憶演化，既可獨立部署，也可透過 NuGet 嵌入既有 ASP.NET Core 專案。

| 產品/專案 | 定位 | 說明 |
|-----------|------|------|
| `NewLife.AI` | 開源核心 AI 基礎設施 | 統一接入主流模型服務商，涵蓋底層 AI 能力 |
| `NewLife.ChatAI` | 開源標準 Web 對話系統 | 本儲存庫 —— 標準對話應用與 AI 閘道 |

---

## 核心特色

- **原生 AOT 就緒**：net8.0/net10.0/net11.0 啟用 `IsAotCompatible`，41 情境 NativeAOT 冒煙矩陣涵蓋 Windows / Linux / macOS 與 x64 / arm64 / loongarch64
- **31 種執行階段語言**：英文源文 + 編譯期語言表，缺少譯文時自動退回英文，新增語言無需修改程式碼
- **46 家 AI 服務商、6 種協定**：OpenAI / Anthropic / Gemini / 通義 DashScope / Ollama / AWS Bedrock，一行程式碼任意切換
- **統一 `IChatClient` 介面**：對齊 MEAI 規範，單輪、串流、函式呼叫、多模態全部統一 API
- **函式呼叫（工具）**：`[ToolDescription]` 特性自動產生 JSON Schema，`ToolStepLoop` 步驟迴圈（`ToolChatClient` 相容子類），內建搜尋 / 天氣 / 翻譯 / 網頁擷取 / IP 定位等工具
- **MCP 雙向支援**：用戶端對接外部 MCP Server（stdio / HTTP SSE），伺服器端將本系統工具暴露為標準 MCP 服務
- **輪次與步驟核心**：`TurnRun` / `ITurnHost` 管理輪次事件與續看，`TurnProfile` 裝配十類窄插件位，`ToolStepLoop` 配合 `IStepRequestPolicy` 做每步請求整形；舊 `IChatHandler` / `IChatFilter` 已刪除
- **使用者記憶演化**：自動從對話中擷取 10 類結構化記憶，越用越懂使用者
- **統一 AI 閘道**：相容 OpenAI / Anthropic / Gemini / Ollama 協定，snake_case/camelCase 自動適配，AppKey 多租戶，上游 429 指數退避重試
- **技能系統**：Markdown 提示詞重複使用，`@` 遞迴引用，觸發詞自動啟用
- **多智慧代理與規劃器**：`ConversableAgent` / `GroupChat` / `ParallelGroupChat` / `FunctionCallingPlanner` / 反思修正
- **React 19 Web 前端**：SSE 串流 + 對話預設 + 工具呼叫視覺化 + 推理展示 + 多模態輸入（圖片/文件）
- **內嵌/向量檢索**：內建 HashTextEmbedder v2 與向量儲存，支援語意搜尋
- **全域系統指令**：全域系統指令統一注入所有對話行為約束
- **工具呼叫增強**：ToolCallContext 內容傳遞、結構化錯誤回傳、工具漸進式探索
- **程式設計智慧代理 CodingAgent**：支援分析/唯讀與程式碼修改任務分流執行，自動選擇最佳工具鏈
- **人機決策檢查點**：人類可在 AI 多路徑中即時選擇，支援多問題組模式的決策檢查與人工介入
- **IM 多管道接入**：內建 11 個 IM 管道（企業微信/公眾號/微信客服/QQ/Discord/釘釘/飛書/Telegram/Slack 等），支援多管道對話接入
- **Docker 部署**：支援 ChatAI 一鍵 Docker 部署

---

## 支援的 AI 服務商

46 家服務商，**9 個獨立協定用戶端 + 37 個 OpenAI 相容適配**。

### 獨立協定實作（9 個）

| 服務商 | 協定 | 特性 |
|--------|------|------|
| OpenAI | ChatCompletions / Responses | 視覺 / 函式呼叫 / 影像產生 / o3 推理 |
| DeepSeek | DeepSeek API | reasoning_content / DeepSeek v4 專屬參數 |
| Anthropic | Messages | Claude 3.5 / Claude 4 |
| Google | Gemini | Gemini 1.5 / 2.0 / 2.5 |
| 阿里雲 | DashScope | qwen-plus / qwen-max / Omni 全模態 / Files API |
| Azure AI | Azure OpenAI | 部署名稱 URL + api-key |
| Ollama | Ollama API | 本機 llama / deepseek / qwen |
| AWS Bedrock | SigV4 簽章 | Claude / Llama / Titan / Mistral |
| NewLifeAI | 串接代理 | 彙整多服務商 |
| （其他） | OpenAI 相容 | 37 個相容平台 |

### OpenAI 相容家族（37 個）

豆包（火山引擎）、智譜清言（GLM）、文心一言、月之暗面（Kimi）、MiniMax、階躍星辰（StepFun）、百川、訊飛星火、零一萬物、Moonshot、Mistral、Perplexity、Cohere、Together AI、Fireworks、OpenRouter、SiliconCloud、DeepInfra、Groq、Cerebras、Hyperbolic、Nebius、Novita、Lepton、302.AI、xAI（Grok）……以及其他 OpenAI 相容平台。

所有服務商透過 `[AiClient]` 特性宣告，`AiClientRegistry` 啟動時自動掃描註冊，新增服務商零設定。

---

## 快速開始

### 1. 僅使用 AI 基礎庫（SDK）

```bash
dotnet add package NewLife.AI
```

```csharp
using NewLife.AI.Clients;

// 單輪問答
using var client = new DashScopeChatClient("your-api-key", "qwen-plus");
var reply = await client.ChatAsync("用三句話介紹一下大型語言模型");
Console.WriteLine(reply);

// 多角色訊息（元組陣列，無需手動建構 ChatMessage）
var reply2 = await client.ChatAsync([
    ("system", "你是一名專業的 C# 開發助理"),
    ("user", "解釋一下 ValueTask 和 Task 的差異"),
]);

// 串流輸出
await foreach (var chunk in client.GetStreamingResponseAsync([
    new ChatMessage { Role = "user", Content = "寫一首關於程式碼的短詩" }
], new ChatOptions()))
{
    Console.Write(chunk.Text);
}
```

### 2. ASP.NET Core 相依性注入

```bash
dotnet add package NewLife.AI.Extensions
```

```csharp
// 註冊服務
builder.Services.AddDashScope("your-api-key", "qwen-plus");

// Keyed 多服務商並存
builder.Services.AddOpenAI("openai-key", serviceKey: "openai");
builder.Services.AddAnthropic("anthropic-key", serviceKey: "anthropic");

// 注入使用
public class MyService(IChatClient chatClient)
{
    public Task<String> ChatAsync(String question)
        => chatClient.ChatAsync(question);
}
```

### 3. 函式呼叫（工具）

```csharp
public class MyTools
{
    /// <summary>取得指定城市的天氣</summary>
    [ToolDescription("get_weather")]
    public async Task<String> GetWeatherAsync(
        [Description("城市名")] String city)
        => $"{city} 今天晴，22°C";
}

// 註冊工具
var registry = new ToolRegistry();
registry.AddTools<MyTools>(new MyTools());

// 掛入管線，自動多輪迴圈工具呼叫
var client = rawClient.AsBuilder()
    .UseTools(registry)
    .Build();

// 模型自動呼叫 get_weather("北京")，回傳最終文字答案
var reply = await client.ChatAsync("北京今天天氣如何？");
```

### 4. 限制推理路徑（ReAct 模式）

當 AI 面對複雜問題容易猜測或走冤枉路時，在 System Prompt 中使用 **ReAct 格式**強制逐步推理。
`ToolChatClient` 已內建 `while` 大迴圈（`MaxIterations = 10`），無需手寫 Agent；
搭配 ReAct System Prompt 可進一步限制每一步的推理方向，避免跳步猜測。

```csharp
// UseTools 管線組裝：ToolChatClient 自動迴圈至模型不再發起工具呼叫為止
var client = rawClient.AsBuilder()
    .UseTools(registry)
    .Build();

// ReAct System Prompt：Thought → Action → Observation → Answer 強制逐步推理
var reply = await client.ChatAsync([
    ("system",
        "你必須依下列格式逐步推理，不允許跳過步驟或直接猜測：\n" +
        "Thought: <分析目前需要做什麼>\n" +
        "Action: <要呼叫哪個工具及參數>\n" +
        "Observation: <分析工具回傳結果>\n" +
        "（重複 Thought/Action/Observation 直到資訊充分）\n" +
        "Answer: <根據以上觀察得出最終結論>\n\n" +
        "規則：禁止在未呼叫工具的情況下直接給出 Answer。"),
    ("user", "北京今天天氣適合戶外運動嗎？"),
]);
```

### 5. 執行完整 Web 對話應用程式

```bash
git clone https://github.com/NewLifeX/NewLife.AI.git
cd NewLife.AI

# 建置前端（需要 Node.js + pnpm）
cd Web && pnpm install && pnpm build && cd ..

# 啟動
cd NewLife.ChatAI
dotnet run --framework net8.0
```

瀏覽器開啟 `http://localhost:5000`，預設 SQLite，開箱即用。首次啟動請透過 `/Admin` 設定服務商 API Key。

亦可將 `NewLife.ChatAI` 透過 NuGet 嵌入既有專案：

```bash
dotnet add package NewLife.ChatAI
```

```csharp
using NewLife.ChatAI;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddChatAI();

var app = builder.Build();
app.UseChatAI(redirectToChat: true);
app.Run();
```

---

## API 閘道

NewLife.ChatAI 內建多協定 AI 閘道，第三方系統無需改造即可接入。預設以**純淨轉發**模式執行（驗證 / 限流 / 配額 / 用量，不記錄對話）；開啟**閘道領域模式**（EnableGatewayDomainMode）後走完整處理器鏈，享受記憶注入與技能增強並自動記錄對話。

| 協定 | 路由 | 說明 |
|------|------|------|
| OpenAI ChatCompletions | `POST /v1/chat/completions` | 串流 / 非串流 / 函式呼叫 / 視覺 |
| OpenAI Responses | `POST /v1/responses` | o3 / gpt-5 推理模型 |
| Anthropic Messages | `POST /v1/messages` | Claude 系列 |
| Google Gemini | `POST /v1/gemini/...` | Gemini 系列 |
| Ollama | `POST /api/chat` `/api/tags` 等 | 偽裝 Ollama 服務，相容 Ollama 用戶端 |
| 影像產生 | `POST /v1/images/generations` | Text-to-Image |
| 影像編輯 | `POST /v1/images/edits` | Inpainting（multipart/form-data）|
| 嵌入向量 | `POST /v1/embeddings` | OpenAI 相容 |
| 語音 | `POST /v1/audio/speech` `/v1/audio/transcriptions` | TTS / ASR |
| 影片產生 | `POST /v1/video/generations` | 任務式提交與狀態查詢 |
| 重排序 | `POST /v1/reranks` | Rerank |
| 模型探索 | `GET /v1/models` | 可用模型清單 |

**驗證**：`Authorization: Bearer sk-xxxx`（AppKey）

**特性**：上游 429 指數退避重試（隨機抖動，最多 5 次）、Token 用量自動記錄、依 AppKey + 使用者雙維度統計

---

## VS Code 擴充功能

將 DeepSeek、阿里雲百煉、騰訊混元、火山引擎方舟、矽基流動、月之暗面、智譜、**NewLife AI 閘道**（OpenAI 相容的 ChatAI 端點）以及最多 3 個自訂 OpenAI 相容端點接入 **VS Code Chat / Copilot Chat**。使用自己的 API 金鑰，透過分組選擇器挑選模型，並在本機儀表板檢視**請求級用量與估算成本** —— 不中轉、不上報，金鑰只存放於 `SecretStorage`。

- **多服務商、單一選擇器**：每家服務商各自分組；跨雲共用的模型會標註來源。
- **自動探索模型**：`GET /models`，支援三種回應格式（OpenAI / 純陣列 / Ollama）；未知模型標記為「待補全」，不做猜測。
- **請求級帳本**：每個請求一行 JSONL（依月份與時間窗分檔）；優先採用真實用量，缺失資料顯示為*未知*，而非 0。
- **閒忙時段計價**：DeepSeek 依北京時間的忙時計費；空閒時段半價，並以請求發生時刻為準。
- **工作階段分析**：唯讀讀取本機 Copilot 工作階段資料庫，顯示真實標題、程式碼變更（+/-/檔案數）與思考檔位；請求依工作階段 id 或時間窗歸屬。
- **DeepSeek 聯網工具**：為 `deepseek-flash` 提供選用的伺服器端 `deepseek_web_search` / `deepseek_read_url`。
- **預算提醒**：日 / 月預算達 80% / 100% 時提醒，但不攔截請求。

![NewLife AI Provider usage dashboard](Doc/vscode-dashboard.zh.png)

![Manage model providers](Doc/vscode-manage-models.zh.png)

可從 Marketplace 安裝（**發行者 `NewLife`，擴充功能 `newlife-ai-provider`**）或使用 VSIX，接著從命令面板執行 `NewLife AI: Manage Model Providers`。需要桌面版 VS Code 1.104+ 與 Copilot Chat，詳情請參閱[擴充功能 README](NewLife.AI.VSCode/README.md)。

---

## 擴充開發

### 新增 AI 服務商

繼承 `OpenAIChatClient`，加入 `[AiClient]` 特性，`AiClientRegistry` 啟動自動掃描註冊：

```csharp
[AiClient("MyAI", "我的服務", "https://api.myai.com/v1",
    Description = "自訂 AI 服務")]
[AiClientModel("myai-latest", "MyAI Latest", Code = "MyAI",
    FunctionCalling = true, Vision = true)]
public class MyAiChatClient : OpenAIChatClient
{
    public MyAiChatClient() { }
    public MyAiChatClient(String apiKey, String? model = null, String? endpoint = null)
        : base(apiKey, model, endpoint) { }
}
```

### 新增工具

```csharp
public class MyTools
{
    /// <summary>查詢目前時間</summary>
    [ToolDescription("get_current_time")]
    public String GetCurrentTime()
        => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
}

var registry = new ToolRegistry();
registry.AddTools<MyTools>(new MyTools());

// DI 情境
services.AddSingleton<IToolProvider>(_ =>
{
    var r = new ToolRegistry();
    r.AddTools<MyTools>(new MyTools());
    return r;
});
```

### 新增輪次插件

依職責實作十類窄插件位之一（例如變數注入用 `ITurnContributor`），透過 DI 註冊。`MessageFlow.CreateTurnProfile` 會把支援目前入口來源的實例裝入本輪 `TurnProfile`；直接使用 SDK 時可顯式建構 Profile。

```csharp
public sealed class CurrentTimeContributor : ITurnContributor
{
    public ValueTask ContributeAsync(TurnDraft draft, CancellationToken cancellationToken = default)
    {
        draft.SystemSegments.Add($"目前時間：{DateTime.Now:yyyy-MM-dd HH:mm}");
        return ValueTask.CompletedTask;
    }
}

services.AddSingleton<ITurnContributor, CurrentTimeContributor>();
```

准入拒絕用 `ITurnGate`，完整回答來源用 `IAnswerSource`，輸出守衛／最終改寫用 `IOutputGuard` / `ITurnResultRewriter`，儲存後的冪等副作用用 `ITurnCompletedHandler`。不再支援 `Before / After / Interceptor` Handler 鏈。

### 新增步驟請求策略

`IStepRequestPolicy` 只整理每次模型呼叫的傳送副本。`StepRequestChatClient` 複製工作訊息、依序執行策略，再通知 `ITurnRequestObserver`，不會改共享歷史或已儲存訊息。

```csharp
public sealed class AuditPolicy : IStepRequestPolicy
{
    public Task ApplyAsync(StepRequestContext context, CancellationToken cancellationToken = default)
    {
        // context.Messages 是本次模型呼叫的傳送副本
        return Task.CompletedTask;
    }
}
```

透過 `ChatClientPipelineOptions.RequestPolicies`（或應用層 DI 約定）設定。舊 `IChatFilter` / `FilteredChatClient` 及洋蔥圈已刪除。

---

## 文件

| 文件 | 說明 | 對應模組 |
|------|------|:--------:|
| [需求文件](Doc/需求文档.md) | 產品願景、核心目標、功能需求（模組編碼體系） | ALL |
| [功能清單](Doc/功能清单.md) | 完整功能清單，三維狀態追蹤 | ALL |
| [架構設計](Doc/架构设计.md) | 四層架構、各模組設計細節 | ALL |
| [協定用戶端分析](Doc/协议客户端分析.md) | 協定用戶端 chat/stream/think 健康度分析、缺口修復記錄與測試涵蓋 | AI |
| [基礎庫稽核](Doc/基础库审计.md) | 基礎庫 12 維度全景稽核：分 15+ 輪登錄與修復問題（協定用戶端/MCP/工具鏈/記憶等） | ALL |
| [AI 編排框架需求](Doc/AI编排框架需求.md) | 工具 / 智慧代理 / 規劃器設計 | AI / AGENT |
| [API 閘道需求](Doc/API网关需求.md) | 閘道協定適配詳解 | GW |
| [MCP 架構](Doc/MCP架构.md) | MCP 用戶端與伺服器端設計 | TOOL |
| [技能管理需求](Doc/技能管理需求.md) | 技能系統詳細設計 | TOOL |
| [自學習系統需求](Doc/自学习系统需求.md) | 對話分析 + 記憶擷取 | EVO |
| [新架構核心資料流說明](../Doc/新架构-核心数据流说明.md) | 目前 TurnHost / TurnProfile / StepLoop 主線與步驟請求整形 | CHAT |
| [AOT 相容性分析](Doc/AOT兼容性分析.md) | NativeAOT 支援邊界、冒煙矩陣與平台/架構涵蓋 | ALL |
| [多語言在地化](Doc/多语言本地化.md) | 31 種執行階段語言、詞表維護與貢獻流程 | ALL |

---

## 相關專案

- [NewLife.Core](https://github.com/NewLifeX/X) — .NET 基礎庫
- [XCode](https://github.com/NewLifeX/X) — ORM 資料框架
- [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) — 魔方快速開發平台

## 生態版圖

NewLife 生態按相依分層，各專案獨立版本、獨立發行。下面的版圖在所有 NewLife 儲存庫中逐字一致；每個專案連結到程式碼儲存庫與對應的 NuGet 套件。

| 專案 | 一句話定位 | 下載量 |
| --- | --- | --- |
| **基礎底座** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | NewLife 生態的基礎核心函式庫：統一提供日誌、設定、快取、網路、序列化、排程與 APM 追蹤，兼顧高效能與低記憶體配置。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | 高效能 .NET 資料中介層：以多層快取、自動分表分庫與強型別查詢支撐百億級單表，相容數十種資料庫。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | 高效能 .NET 網路通訊函式庫：支援 TCP/UDP 與 SRMP 協定，單機實測 177 萬 pps、400 萬個長連線。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | 統一的 .NET 遠端通訊框架：以 SRMP、HTTP 與 WebSocket 承載 RPC、串流推送、裝置指令下達與自動更新。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | 面向長期執行 .NET 應用程式的跨平台服務框架：將應用程式安裝為系統服務，統一提供啟動與停止、監控、重新啟動與自我修復。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | NewLife 專案的 dotnet new 範本集：涵蓋管理後台、WebApi、資料層、背景工作、系統常駐服務與網路服務。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **資料儲存與訊息** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | 高效能 .NET Redis 用戶端：微秒級延遲，內建連線集區與訊息佇列，並相容阿里雲、騰訊雲與華為雲的 Redis 服務。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | 純受控 .NET RocketMQ 用戶端：支援 Remoting 與 gRPC 雙協定連線，零第三方相依，相容 Apache RocketMQ 與多家雲端訊息佇列服務。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | 零第三方相依的 MQTT 協定實作：同一個套件提供用戶端與 Broker，涵蓋 3.1 至 5.0，內建叢集、橋接與規則引擎。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | 純 C# 混合式資料庫：內嵌與網路雙模運作，一套引擎融合關聯式、時序、訊息佇列與鍵值儲存，複製資料夾即可備份與遷移。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | 純 C#、零第三方相依的 MySQL ADO.NET 驅動程式：以管線化批次寫入與端到端非同步提升吞吐量，支援 XCode 與 EF。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | 純 C# TDengine ADO.NET 驅動程式：依位址自動選擇 REST、WebSocket 或原生 RPC，前兩者無須本機動態函式庫。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | 純 C#、零第三方相依的 ADO.NET 驅動程式：同一個套件相容 PrestoDB 與 Trino，優先支援 XCode，並支援唯讀 EF Core/EF6。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **Web 與分散式** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | 面向 .NET 的後台快速開發基礎設施：定義實體即可得到具備使用者權限與標準 API 的管理後台，內建 SSO、OAuth 伺服器與多租戶能力。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.Vue](https://github.com/NewLifeX/NewLife.Cube/tree/master/NewLife.Cube.Vue) | 魔方 Vue 3 + Element Plus 前端外觀套件：後端定義控制器與欄位中繼資料後，即可得到可用的 CRUD 頁面，支援局部覆寫與微前端組裝。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.Vue?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.Vue) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | 魔方 React 19 + Ant Design 6 前端外觀套件：依後端欄位中繼資料產生清單與表單，與 NewLife.Cube 搭配並引用套件，即可獲得完整的管理後台。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | 把分散式應用的服務註冊與探索、設定、監控、發布與閘道集中在同一個平台，應用程式只要加入兩行程式碼，並在節點安裝一個代理程式即可接入。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | 純 .NET 的分散式任務排程與即時資料運算平台：將大型任務拆成可並行處理的分片，失敗時自動重試，業務端只需撰寫一個 Handler。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **AI、介面與視覺** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | 面向 .NET 的開源 AI 基礎函式庫：以統一的 IChatClient 介面接入 47 家模型服務供應商，提供函式呼叫、MCP、多模態與多智慧代理能力。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [ChatAI](https://github.com/NewLifeX/NewLife.AI/tree/master/NewLife.ChatAI) | 基於 NewLife.AI 的開源且標準化 Web 對話系統與 AI 閘道：提供多模型對話、技能與用量管理，可獨立部署或嵌入 ASP.NET Core。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.ChatAI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.ChatAI) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | 純受控 .NET 影像基礎函式庫：無須系統圖形元件即可完成多格式編解碼、像素處理與 2D 渲染，並支援 NativeAOT。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Imaging?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Imaging) |
| [NewLife.UI](https://github.com/NewLifeX/NewLife.UI) | 面向工控 HMI、監控面板與資訊技術應用創新（信創）辦公的跨平台介面框架：純受控提供介面樹、版面配置、樣式與輸入路由，優先採用原生橋接，並以自繪作為備援。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UI) |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | 面向 .NET 的視覺理解函式庫：將像素轉化為可檢索、可供決策的文字、條碼、物件目標與人臉辨識結果，且辨識引擎可替換。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Vision?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Vision) |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | 面向 .NET 的表格與流水資料機器學習函式庫：透過取得資料、訓練、儲存、預測四步，將業務資料表變成可部署的模型，並透過 ONNX 重用外部訓練成果。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.ML?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.ML) |
| **工業與物聯網** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | 物聯網標準函式庫：定義統一的驅動程式介面、物模型與傳輸契約，讓 IoT 平台與硬體驅動程式解除耦合，並提供序列埠、TCP、HTTP 等通用驅動程式。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | 工業現場 Modbus 協定函式庫：主端與從端功能齊備，涵蓋 19 個功能碼與 TCP/UDP/RTU/ASCII 傳輸，支援合併連續位址以批次擷取資料。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | 西門子 S7 協定函式庫：純受控存取 S7-200 至 S7-1500 等系列，支援 DB 與輸入/輸出區的讀寫，內建 PLC 模擬器，並可作為 IoT 標準驅動程式。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | 歐姆龍 PLC 協定函式庫：以 FINS/TCP、FINS/UDP 與 HostLink 涵蓋網路與序列埠機型，零第三方相依即可讀寫儲存區並監控裝置。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | 三菱 PLC 通訊函式庫：以序列埠 FxLinks 與 MC、SLMP 乙太網路訊框涵蓋 FX、Q、iQ-R 等系列，純受控且不依賴商業授權函式庫。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | 施耐德 PLC 通訊驅動程式：以 Modbus TCP 解析 %MW、%M、%I、%QW 等原生位址，透過標籤式讀寫與自動型別轉換，免去處理協定細節。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | OPC UA 與 OPC DA 協定驅動程式：將兩類 OPC 伺服器統一為 IoT 點位讀寫介面，傳回附帶品質碼與時間戳記的結果，適用於製程控制與製造業資料擷取。 | [![OPC UA](https://img.shields.io/nuget/dt/NewLife.OpcUa?style=flat-square&logo=nuget&label=OPC%20UA)](https://www.nuget.org/packages/NewLife.OpcUa) [![OPC DA](https://img.shields.io/nuget/dt/NewLife.OpcDa?style=flat-square&logo=nuget&label=OPC%20DA)](https://www.nuget.org/packages/NewLife.OpcDa) |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | BACnet/IP 樓宇自動化協定堆疊：純受控實作裝置探索、屬性讀寫、COV 變更訂閱與警報處理，同時具備用戶端與伺服器端，可作為 IoT 平台驅動程式。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | LoRaWAN 網路與應用伺服器完整堆疊：以純 C# 實作，可連接 Semtech 閘道並完成 OTAA/ABP 加入網路、Class A/C 下行排程與資料保存。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | 輕量級物聯網平台與邊緣閘道：南向透過 NewLife.IoT 驅動程式擷取裝置資料，北向經 HTTP/MQTT 回報並下達控制指令，可作為自訂平台的開發起點。 | — |
| **車聯網** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | JT/T 808 車輛定位與監控完整方案：涵蓋 2011/2013/2019 三版協定與 70+ 訊息體，並搭配 TCP 閘道、Web 管理與訊息消費服務。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | JT/T 809 部標平台互連協定：提供上級與下級運輸監管平台的用戶端與伺服器端，支援鏈路加密，涵蓋 2011/2013/2019 三版業務訊息。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | JT/T 1078 車載視訊協定：解析 RTP 並轉封裝為 FLV/fMP4，提供 TCP/UDP 連線、HTTP/WebSocket 直播與錄影回放。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **領域元件** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | 面向 .NET 的開源辦公文件函式庫：以零外部相依統一讀寫 Excel、Word、PPT、PDF 等格式，並為 AI 編輯提供結構快照與錨點修補。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | 面向 .NET 的跨平台音訊處理函式庫：以純受控為優先，實作編解碼、DSP、語音前處理與容器讀寫，訊號鏈可自由組合。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | 面向物聯網監控與即時串流媒體的 .NET 視訊函式庫：以影格級 API 編排編解碼、容器與串流推送，涵蓋 ONVIF、GB/T 28181 等視訊場景。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | 以單一 IMap 介面統一百度、高德、騰訊、天地圖等地理服務，內建座標互轉與多 Key 熔斷，業務切換廠商時無須修改程式碼。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | 適用於伺服器端的 IPv4 歸屬地函式庫：離線時以記憶體映射二分搜尋避免載入整張表，也可啟用具快取的線上查詢，資料檔會自動更新。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | 面向出勤、排班與計費的離線中國假期函式庫：內建歷年放假與調休安排，可推算未來年份，並附農曆與二十四節氣。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **工具與產品** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | 面向開發者與維運人員的跨平台離線工具箱：整合程式碼產生、網路與工業裝置偵錯、加解密、正規表示式與文字處理等常用功能。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | xUnit 測試執行順序控制函式庫：可依原始碼順序執行，也能以 TestOrder 屬性指定優先順序，讓有先後相依的測試案例依預期執行。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [XProxy](https://github.com/NewLifeX/XProxy) | 代理伺服器宿主：在單一處理序中同時託管 NAT 連接埠轉送、HTTP 正向與反向代理，可安裝為系統服務，支援設定熱更新與 NativeAOT。 | — |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | 開箱即用的自架 Git 平台：支援公有、私有儲存庫與團隊、個人兩級權限，內建程式碼瀏覽、Blame 審閱與操作稽核。 | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | 可由舊版宿主啟動的 .NET 執行階段安裝程式：依作業系統自動選擇 LTS/STS 版本並進行無提示安裝，涵蓋老舊的 Windows 與 Linux。 | — |

> 徽章取自各專案的主要 NuGet 套件；OPC 並列展示 UA 與 DA 兩個套件，其他主題套件、擴充套件與衛星套件請見對應的 NuGet 頁面。未列於表中的其他元件（Office 擴充、各類協定驅動程式與外觀套件等）請見 [NewLifeX 組織](https://github.com/NewLifeX) 與 [newlifex.com](https://newlifex.com)。

## 新生命開發團隊

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

新生命團隊（NewLife）成立於 2002 年，二十餘年來專注於 .NET、物聯網與 AI 技術生態，主導開源專案近百個（生態版圖收錄 48 個主幹專案），以「學無先後，達者為師」為信條。

開源專案涵蓋電力、物流快遞、醫療健康、汽車電子、工業控制、教育、跨境電商、企業管理、網際網路、大數據與資訊技術應用創新（信創）等行業，為這些行業提供軟硬體一體化解決方案。

開源元件在 NuGet 累計下載 <!--nuget-total:start-->6.97M<!--nuget-total:end--> 次（全生態口徑，截至 2026-12）。

官網：https://newlifex.com · 開源組織：https://github.com/NewLifeX · NuGet：https://www.nuget.org/profiles/newlife

<details>
<summary>微信公眾號：智能大石头（掃碼關注）</summary>

![智能大石头](https://newlifex.com/stone.jpg)

</details>

## 授權條款

[MIT License](LICENSE)

歡迎提交 Issue 與 Pull Request。

- GitHub：https://github.com/NewLifeX/NewLife.AI
- 官網：https://newlifex.com
- QQ 群：1600800
