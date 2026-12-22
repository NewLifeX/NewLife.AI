<!-- generated from README.md by tools/sync-readme-package.ps1; do not edit -->

# NewLife.AI

![GitHub License](https://img.shields.io/github/license/NewLifeX/NewLife.AI?logo=github)
![NuGet Downloads](https://img.shields.io/nuget/dt/NewLife.AI?logo=nuget)
![NuGet](https://img.shields.io/nuget/v/NewLife.AI?logo=nuget)
![NuGet prerelease](https://img.shields.io/nuget/vpre/NewLife.AI?label=dev%20nuget&logo=nuget)
[![test](https://github.com/NewLifeX/NewLife.AI/actions/workflows/test.yml/badge.svg?branch=master)](https://github.com/NewLifeX/NewLife.AI/actions/workflows/test.yml)
[![NativeAOT](https://github.com/NewLifeX/NewLife.AI/actions/workflows/aot.yml/badge.svg?branch=master)](https://github.com/NewLifeX/NewLife.AI/actions/workflows/aot.yml)
<!-- metrics:start -->
[![AOT smoke](https://img.shields.io/badge/AOT%20smoke-42%2F42-brightgreen?logo=dotnet)](https://github.com/NewLifeX/NewLife.AI/blob/master/Doc/AOT兼容性分析.md)
[![TFM](https://img.shields.io/badge/TFM-6%20%28net45%20%E2%86%92%20net11.0%29-512BD4?logo=dotnet)](https://www.nuget.org/packages/NewLife.AI)
[![locales](https://img.shields.io/badge/locales-31-2ea44f?logo=dotnet)](https://github.com/NewLifeX/NewLife.AI/blob/master/Doc/多语言本地化.md)
<!-- metrics:end -->
![platform](https://img.shields.io/badge/platform-Windows%20%7C%20Linux%20%7C%20macOS%20%7C%20Android%20%7C%20iOS-blue)
![arch](https://img.shields.io/badge/arch-x64%20%7C%20x86%20%7C%20arm64%20%7C%20arm%20%7C%20loongarch64%20%7C%20riscv64%20%7C%20s390x-orange)
[![contributors](https://img.shields.io/github/contributors/NewLifeX/NewLife.AI?logo=github)](https://github.com/NewLifeX/NewLife.AI/graphs/contributors)

<!-- lang:start -->
🌐 [简体中文](https://github.com/NewLifeX/NewLife.AI/blob/master/README.zh-CN.md) | [繁體中文](https://github.com/NewLifeX/NewLife.AI/blob/master/README.zh-TW.md) | [Español](https://github.com/NewLifeX/NewLife.AI/blob/master/README.es.md) | [Deutsch](https://github.com/NewLifeX/NewLife.AI/blob/master/README.de.md) | [日本語](https://github.com/NewLifeX/NewLife.AI/blob/master/README.ja.md) | [Français](https://github.com/NewLifeX/NewLife.AI/blob/master/README.fr.md) | [Português](https://github.com/NewLifeX/NewLife.AI/blob/master/README.pt.md) | [Русский](https://github.com/NewLifeX/NewLife.AI/blob/master/README.ru.md) | [Italiano](https://github.com/NewLifeX/NewLife.AI/blob/master/README.it.md) | [Nederlands](https://github.com/NewLifeX/NewLife.AI/blob/master/README.nl.md) | [Polski](https://github.com/NewLifeX/NewLife.AI/blob/master/README.pl.md) | [Türkçe](https://github.com/NewLifeX/NewLife.AI/blob/master/README.tr.md) | [Bahasa Indonesia](https://github.com/NewLifeX/NewLife.AI/blob/master/README.id.md) | [فارسی](https://github.com/NewLifeX/NewLife.AI/blob/master/README.fa.md) | [한국어](https://github.com/NewLifeX/NewLife.AI/blob/master/README.ko.md) | [Tiếng Việt](https://github.com/NewLifeX/NewLife.AI/blob/master/README.vi.md) | [العربية](https://github.com/NewLifeX/NewLife.AI/blob/master/README.ar.md) | [ไทย](https://github.com/NewLifeX/NewLife.AI/blob/master/README.th.md) | [Bahasa Melayu](https://github.com/NewLifeX/NewLife.AI/blob/master/README.ms.md)
<!-- lang:end -->


## Introduction

**NewLife.AI** is an open-source AI foundation library for the .NET ecosystem, providing a unified `IChatClient` interface that wraps **47 built-in LLM providers** (48 default descriptors including the factory-registered LiteLLM). It features built-in function calling, MCP protocol, streaming output, multimodal support, multi-agent capabilities, and can be embedded as a NuGet package in any .NET project (`net45 → net11.0`, NativeAOT ready).

Within the NewLife ecosystem, NewLife.AI is the open-source foundation under StarChat's evolvable domain agents and their Harness; it keeps only general capabilities that make that foundation reliable, controllable, and evolvable.

The library ships **31 runtime languages** (English source with automatic fallback) and targets Windows, Linux, macOS, Android and iOS across x64 / x86 / arm64 / arm / loongarch64 / riscv64 / s390x.

**NewLife.ChatAI** is a complete web chat application built on NewLife.AI (ASP.NET Core), offering an out-of-the-box multi-model chat frontend, a unified AI gateway, and automatic memory evolution. It can be deployed standalone or embedded into existing ASP.NET Core projects via NuGet.

---

## Core Features

- **NativeAOT Ready**: `IsAotCompatible` on net8.0/net10.0/net11.0, 42-scenario NativeAOT smoke matrix across Windows / Linux / macOS and x64 / arm64 / loongarch64
- **31 Runtime Languages**: English source messages with compiled locale tables; missing translations fall back to English, no code changes needed for new languages
- **47 Built-in AI Providers, 6 Protocols**: OpenAI / Anthropic / Gemini / Tongyi DashScope / Ollama / AWS Bedrock — switch with a single line of code
- **Unified `IChatClient` Interface**: Aligned with MEAI specification — single-turn, streaming, function calling, multimodal all via a single API
- **Function Calling (Tools)**: `[ToolDescription]` attribute auto-generates JSON Schema; `ToolStepLoop` step loop (`ToolChatClient` compatibility subclass); built-in search / weather / translation / web scraping / IP geolocation tools
- **MCP Server and Client Contracts**: the SDK provides stdio / HTTP MCP server hosts and shared protocol models; `NewLife.AI.Extensions` adds ASP.NET Core Streamable HTTP and optional legacy SSE. ChatAI's `McpClientService` currently supports Streamable HTTP (`Http`) only and rejects stdio / legacy SSE configurations
- **Turn & Step Runtime**: `TurnRun` / `ITurnHost` for turn events and continuation, `TurnProfile` with ten narrow plugin slots, and `ToolStepLoop` with per-step `IStepRequestPolicy` shaping; legacy `IChatHandler` / `IChatFilter` APIs are removed
- **User Memory Evolution**: Automatically extracts 10 categories of structured memories from conversations — the more you chat, the better it understands you
- **Unified AI Gateway**: Compatible with OpenAI / Anthropic / Gemini protocols; snake_case/camelCase auto-adaptation; AppKey multi-tenancy; upstream 429 exponential backoff retry
- **Skill System**: Markdown prompt reuse, `@` recursive references, trigger-word auto-activation
- **Multi-Agent**: `ConversableAgent` / `GroupChat` / `ParallelGroupChat` / `FunctionCallingPlanner`
- **React 19 Web Frontend**: SSE streaming + chat presets + tool call visualization + reasoning display + multimodal input (images/documents)
- **Coding Agent**: `CodingAgent` + `CodingTools` provide a plan → implement → review loop with workspace-scoped file tools
- **TTS Speech Synthesis**: DashScope TTS and CosyVoice V3.5 support; streaming speech synthesis; dedicated frontend TTS API
- **Embedding / Vector Retrieval**: Built-in HashTextEmbedder v2 and in-memory vector store (`IVectorStore`); suitable for semantic retrieval and small-scale RAG
- **Multi-Agent Enhancement**: `ReflectionAgent` + `CriticAgent` review loop and `ParallelGroupChat` result aggregation
- **Human-in-the-Loop Primitives**: tool approval tiers and deferred-approval/checkpoint models in the SDK; the full multi-question web workflow ships in StarChat
- **Tool Call Enhancement**: ToolCallContext context propagation; tool Provider circuit breaker; session-level tool visibility filtering; structured error returns with three-tier permission system

---

## Supported AI Providers

47 built-in providers: **10 dedicated client implementations + 37 OpenAI-compatible adapters**. `AiClientRegistry.Default` also registers LiteLLM via a factory, for 48 descriptors in total.

### Dedicated Client Implementations (10)

| Provider | Protocol | Features |
|----------|----------|----------|
| OpenAI | ChatCompletions / Responses | Vision / Function Calling / Image Generation / o3 Reasoning |
| DeepSeek | DeepSeek API | reasoning_content / DeepSeek v4 exclusive parameters |
| Anthropic | Messages | Claude 3.5 / Claude 4 |
| Google | Gemini | Gemini 1.5 / 2.0 / 2.5 |
| Alibaba Cloud | DashScope | qwen-plus / qwen-max / Omni multimodal / Files API |
| Azure AI | Azure OpenAI | Deployment name URL + api-key |
| Ollama | Ollama API | Local llama / deepseek / qwen |
| AWS Bedrock | SigV4 Signature | Claude / Llama / Titan / Mistral |
| NewLifeAI | Cascade Proxy | Multi-provider aggregation |
| TEI | OpenAI embeddings / TEI rerank | Local embedding and rerank models |

### OpenAI-Compatible Family (37)

Doubao (Volcano Engine), Zhipu Qingyan (GLM), Wenxin Yiyan, Moonshot (Kimi), MiniMax, StepFun, Baichuan, iFlytek Spark, 01.AI, Mistral, Perplexity, Cohere, Together AI, Fireworks, OpenRouter, SiliconCloud, DeepInfra, Groq, Cerebras, Hyperbolic, Nebius, Novita, Lepton, 302.AI, xAI (Grok)… and other OpenAI-compatible platforms.

All built-in providers except the factory-registered LiteLLM are declared via the `[AiClient]` attribute; `AiClientRegistry` auto-scans and registers at startup — zero configuration for new providers.

---

## Quick Start

### 1. AI SDK Only

```bash
dotnet add package NewLife.AI
```

```csharp
using NewLife.AI.Clients;

// Single-turn chat
using var client = new DashScopeChatClient("your-api-key", "qwen-plus");
var reply = await client.ChatAsync("Explain large language models in three sentences");
Console.WriteLine(reply);

// Multi-role messages (tuple array, no manual ChatMessage construction)
var reply2 = await client.ChatAsync([
    ("system", "You are a professional C# development assistant"),
    ("user", "Explain the difference between ValueTask and Task"),
]);

// Streaming output
await foreach (var chunk in client.GetStreamingResponseAsync([
    new ChatMessage { Role = "user", Content = "Write a short poem about code" }
], new ChatOptions()))
{
    Console.Write(chunk.Text);
}
```

### 2. ASP.NET Core Dependency Injection

```bash
dotnet add package NewLife.AI.Extensions
```

```csharp
// Register service
builder.Services.AddDashScope("your-api-key", "qwen-plus");

// Keyed multi-provider coexistence
builder.Services.AddOpenAI("openai-key", serviceKey: "openai");
builder.Services.AddAnthropic("anthropic-key", serviceKey: "anthropic");

// Inject and use
public class MyService(IChatClient chatClient)
{
    public Task<String> ChatAsync(String question)
        => chatClient.ChatAsync(question);
}
```

### 3. Function Calling (Tools)

```csharp
public class MyTools
{
    /// <summary>Get weather for a specified city</summary>
    [ToolDescription("get_weather")]
    public async Task<String> GetWeatherAsync(
        [Description("City name")] String city)
        => $"{city}: Sunny, 22°C today";
}

// Register tools
var registry = new ToolRegistry();
registry.AddTools<MyTools>(new MyTools());

// Add to pipeline — automatic multi-turn tool calling loop
var client = rawClient.AsBuilder()
    .UseTools(registry)
    .Build();

// Model auto-calls get_weather("Beijing"), returns final text answer
var reply = await client.ChatAsync("What's the weather like in Beijing today?");
```

### 4. Constrained Reasoning (ReAct Pattern)

When the AI tends to guess or take shortcuts on complex problems, use the **ReAct format** in the System Prompt to enforce step-by-step reasoning. `ToolChatClient` has a built-in `while` loop (`MaxIterations = 10`) — no need to hand-write an Agent. Combine with a ReAct System Prompt to further constrain the reasoning direction at each step.

```csharp
// UseTools pipeline: ToolChatClient loops automatically until the model stops calling tools
var client = rawClient.AsBuilder()
    .UseTools(registry)
    .Build();

// ReAct System Prompt: Thought → Action → Observation → Answer enforces step-by-step reasoning
var reply = await client.ChatAsync([
    ("system",
        "You must reason step by step in the following format. Do not skip steps or guess directly:\n" +
        "Thought: <analyze what needs to be done>\n" +
        "Action: <which tool to call and parameters>\n" +
        "Observation: <analyze the tool result>\n" +
        "(Repeat Thought/Action/Observation until sufficient information is gathered)\n" +
        "Answer: <final conclusion based on the above observations>\n\n" +
        "Rule: Do not give an Answer without first calling a tool."),
    ("user", "Is the weather in Beijing suitable for outdoor sports today?"),
]);
```

### 5. Run the Full Web Chat Application

```bash
git clone https://github.com/NewLifeX/NewLife.AI.git
cd NewLife.AI

# Build frontend (requires Node.js + pnpm)
cd Web && pnpm install && pnpm build && cd ..

# Start
cd NewLife.ChatAI
dotnet run --framework net8.0
```

Open `http://localhost:5000` in your browser — SQLite by default, ready out of the box. On first launch, configure provider API keys via `/Admin`.

You can also embed `NewLife.ChatAI` into an existing project via NuGet:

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

## API Gateway

NewLife.ChatAI includes a built-in multi-protocol AI gateway. By default it runs as a pure forwarding gateway (authentication, rate limits, quotas and usage; no memory injection and no conversation recording). Memory injection and skill enhancement run only when `EnableGatewayDomainMode` is enabled.

| Protocol | Route | Description |
|----------|-------|-------------|
| OpenAI ChatCompletions | `POST /v1/chat/completions` | Streaming / non-streaming / function calling / vision |
| OpenAI Responses | `POST /v1/responses` | o3 / gpt-5 reasoning models |
| Anthropic Messages | `POST /v1/messages` | Claude series |
| Google Gemini | `POST /v1/gemini/...` | Gemini series |
| Image Generation | `POST /v1/images/generations` | Text-to-Image |
| Image Edit | `POST /v1/images/edits` | Inpainting (multipart/form-data) |
| Model Discovery | `GET /v1/models` | Available model list |

**Authentication**: `Authorization: Bearer sk-xxxx` (AppKey)

**Features**: Upstream 429 exponential backoff retry (random jitter, up to 5 retries); automatic Token usage recording; dual-dimension statistics by AppKey + User

---

## VS Code Extension: NewLife AI Provider

Bring DeepSeek, Alibaba Cloud Bailian, Tencent Hunyuan, Volcengine Ark, SiliconFlow, Moonshot, Zhipu, a **NewLife AI Gateway** (OpenAI-compatible ChatAI endpoint) and up to 3 custom OpenAI-compatible endpoints into **VS Code Chat / Copilot Chat**. Use your own API key, pick models from a grouped picker, and review **request-level usage and estimated cost** in a local dashboard — no proxy, no telemetry, keys stay in `SecretStorage`.

- **Multi-provider, one picker**: each provider is a separate group; shared models (e.g. DeepSeek on several clouds) show their source.
- **Auto model discovery**: `GET /models`, three response shapes (OpenAI / bare array / Ollama); unknown models are marked "needs parameters" instead of guessed.
- **Request-level ledger**: one JSONL row per request (by month, per window); real usage first, missing data shown as *unknown*, not 0.
- **Peak / off-peak pricing**: DeepSeek is charged by Beijing-time busy hours; off-peak is half price and applied at request time.
- **Session analysis**: reads the local Copilot session store (read-only) to show real session titles, code changes (+/-/files) and thinking level; requests are attributed by session id or time window.
- **DeepSeek web tools**: optional server-side `deepseek_web_search` / `deepseek_read_url` for `deepseek-flash`.
- **Budget alerts**: daily/monthly budgets warn at 80% / 100% without blocking requests.

![NewLife AI Provider usage dashboard](https://github.com/NewLifeX/NewLife.AI/blob/master/Doc/vscode-dashboard.en.png)

![Manage model providers](https://github.com/NewLifeX/NewLife.AI/blob/master/Doc/vscode-manage-models.en.png)

Install from the Marketplace (**publisher `NewLife`, extension `newlife-ai-provider`**) or a VSIX, then run `NewLife AI: Manage Model Providers` from the command palette. Requires desktop VS Code 1.104+ with Copilot Chat. See [the extension README](https://github.com/NewLifeX/NewLife.AI/blob/master/NewLife.AI.VSCode/README.en.md) for details.

---

## Extension Development

### Adding a New AI Provider

Inherit from `OpenAIChatClient`, add the `[AiClient]` attribute — `AiClientRegistry` auto-scans at startup:

```csharp
[AiClient("MyAI", "My Service", "https://api.myai.com/v1",
    Description = "Custom AI Service")]
[AiClientModel("myai-latest", "MyAI Latest", Code = "MyAI",
    FunctionCalling = true, Vision = true)]
public class MyAiChatClient : OpenAIChatClient
{
    public MyAiChatClient() { }
    public MyAiChatClient(String apiKey, String? model = null, String? endpoint = null)
        : base(apiKey, model, endpoint) { }
}
```

### Adding a New Tool

```csharp
public class MyTools
{
    /// <summary>Query current time</summary>
    [ToolDescription("get_current_time")]
    public String GetCurrentTime()
        => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
}

var registry = new ToolRegistry();
registry.AddTools<MyTools>(new MyTools());

// DI scenario
services.AddSingleton<IToolProvider>(_ =>
{
    var r = new ToolRegistry();
    r.AddTools<MyTools>(new MyTools());
    return r;
});
```

### Adding a Turn Plugin

Implement one of the ten narrow turn slots (for example `ITurnContributor` for context injection) and register it with DI. `MessageFlow.CreateTurnProfile` selects the plugins that support the current source and puts them into this turn's profile. When using the SDK directly, build a `TurnProfile` explicitly.

```csharp
public sealed class CurrentTimeContributor : ITurnContributor
{
    public ValueTask ContributeAsync(TurnDraft draft, CancellationToken cancellationToken = default)
    {
        draft.SystemSegments.Add($"Current time: {DateTime.Now:yyyy-MM-dd HH:mm}");
        return ValueTask.CompletedTask;
    }
}

services.AddSingleton<ITurnContributor, CurrentTimeContributor>();
```

Use `ITurnGate` for admission, `IAnswerSource` for a complete replacement answer, `IOutputGuard` / `ITurnResultRewriter` for output handling and rewriting, and `ITurnCompletedHandler` for idempotent post-save work. There is no Before/After/Interceptor Handler chain anymore.

### Adding a Step Request Policy

`IStepRequestPolicy` shapes only a per-call send copy. `StepRequestChatClient` clones the working messages, runs the policies in order, and then notifies `ITurnRequestObserver`; shared history and persisted messages are never modified.

```csharp
public sealed class AuditPolicy : IStepRequestPolicy
{
    public Task ApplyAsync(StepRequestContext context, CancellationToken cancellationToken = default)
    {
        // context.Messages is the send copy for this model call.
        return Task.CompletedTask;
    }
}
```

Configure policies through `ChatClientPipelineOptions.RequestPolicies` (or the application's DI convention). `IChatFilter` / `FilteredChatClient` and their onion-ring pipeline have been removed.

---

## Documentation

| Document | Description |
|----------|-------------|
| [Requirements Specification](https://github.com/NewLifeX/NewLife.AI/blob/master/Doc/需求文档.md) | Product goals, feature list, non-functional requirements |
| [Architecture Design](https://github.com/NewLifeX/NewLife.AI/blob/master/Doc/架构设计.md) | Four-layer architecture, module design details |
| [AI Orchestration Framework](https://github.com/NewLifeX/NewLife.AI/blob/master/Doc/AI编排框架需求.md) | Tools / Agents / Planner design |
| [API Gateway Requirements](https://github.com/NewLifeX/NewLife.AI/blob/master/Doc/API网关需求.md) | Gateway protocol adaptation details |
| [MCP Architecture](https://github.com/NewLifeX/NewLife.AI/blob/master/Doc/MCP架构.md) | MCP client and server design |
| [Skill Management](https://github.com/NewLifeX/NewLife.AI/blob/master/Doc/技能管理需求.md) | Skill system detailed design |
| [Self-Learning System](https://github.com/NewLifeX/NewLife.AI/blob/master/Doc/自学习系统需求.md) | Conversation analysis + memory extraction |
| [New Architecture Core Data Flow](https://github.com/NewLifeX/NewLife.AI/blob/master/../Doc/新架构-核心数据流说明.md) | Current TurnHost/TurnProfile/StepLoop mainline and request shaping |
| [AOT Compatibility](https://github.com/NewLifeX/NewLife.AI/blob/master/Doc/AOT兼容性分析.md) | NativeAOT support boundary, smoke matrix and platform/architecture coverage |
| [Runtime Localization](https://github.com/NewLifeX/NewLife.AI/blob/master/Doc/多语言本地化.md) | 31 runtime languages, locale tables and contribution workflow |
| [Feature Module List](https://github.com/NewLifeX/NewLife.AI/blob/master/Doc/功能清单.md) | Complete feature inventory |
| [VS Code Extension Design](https://github.com/NewLifeX/NewLife.AI/blob/master/Doc/Copilot多服务商模型提供商.md) | Multi-provider Copilot Chat extension, usage ledger and session analysis |

---

## Ecosystem Map

NewLife is a layered ecosystem of independently versioned open-source projects. The map below is shared verbatim by every NewLife repository; each project links to its repository and its primary NuGet package.

| Project | What it does | Downloads |
| --- | --- | --- |
| **Foundation** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | Logging, configuration, caching, networking, serialization, scheduling and APM tracing. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | Data middleware: single tables at the tens-of-billions scale, automatic sharding, read-write splitting, 10+ databases. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | High-performance network library: 1.77M pps / 14.5 Gbps on a single machine (TCP 1KB, 2026-10), 4M long-lived TCP connections. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | Protocol communication and RPC framework for client/server applications and IoT devices. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | Installs .NET applications as OS daemons: Windows services and Linux systemd. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | `dotnet new` project templates for console, web, API, service, data and IoT projects. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **Data & Messaging** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | Redis client with microsecond latency, millions of ops/s and built-in message queues. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | Pure managed RocketMQ client for Apache RocketMQ and Alibaba Cloud Message Queue. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | MQTT client and server, including Alibaba Cloud IoT connectivity. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | Hybrid database in C#: embedded or networked, relational, time-series, message queue and KV in one. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | MySql driver and helper layer built on the NewLife data stack. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | Pure managed TDengine ADO.NET driver with REST, WebSocket and native RPC transports, no native dependency. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | Pure C# Presto/Trino ADO.NET driver with zero third-party dependencies and XCode ORM integration. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **Web & Distributed** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | Rapid admin-platform framework: permissions, SSO, OAuth server and CRUD scaffolding. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | Decoupled front-end sample for Cube: WebAPI backend with Swagger plus React, Vue and Blazor clients. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | Distributed service platform: node management, APM, configuration center, registry and release center. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | Distributed task and real-time data scheduling platform with sharding, retries and backfill. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **AI & Vision** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | Unified client for 47 built-in LLM providers plus ChatAI, a ready-to-run web chat application. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [NewLife AI Provider](https://marketplace.visualstudio.com/items?itemName=NewLife.newlife-ai-provider) | VS Code extension: multi-provider models in Copilot Chat plus a local usage/cost dashboard. | [![Marketplace](https://img.shields.io/visual-studio-marketplace/v/NewLife.newlife-ai-provider?style=flat-square&logo=visualstudiocode&label=marketplace)](https://marketplace.visualstudio.com/items?itemName=NewLife.newlife-ai-provider) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | Pure managed imaging foundation: pixel model, codec contracts, drawing and metadata with zero native dependencies. | — |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | Vision algorithms: OCR, barcodes, object detection and face recognition on top of NewLife.Imaging. | — |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | Tabular machine learning for .NET: turn database tables and Excel sheets into deployable prediction and classification models. | — |
| **Industrial & IoT** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | IoT standard library defining protocol contracts and device abstractions. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | Modbus TCP/RTU/ASCII implementation on top of NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | Siemens PLC protocol on top of NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | Omron PLC protocol on top of NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | Mitsubishi Melsec PLC protocol on top of NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | Schneider PLC communication driver built on Modbus TCP. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | OPC client for industrial data access. | — |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | BACnet building-automation protocol stack. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | LoRaWAN low-power wide-area protocol for long-range IoT connectivity. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | Lightweight open-source IoT platform with gateway and device management. | — |
| **Vehicle Telematics** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | JT/T 808 vehicle positioning protocol: 70+ message bodies, 2011/2013/2019. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | JT/T 809 platform-to-platform protocol for transport authorities. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | JT/T 1078 in-vehicle video: RTP parsing, FLV/fMP4 remuxing and live streaming. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **Domain Components** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | One package for Excel, Word, PPT, PDF and 15+ document formats. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | Cross-platform audio: codecs, device I/O, DSP, containers and streaming. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | Video codecs, container formats, frame processing and streaming. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | Unified interface over Baidu, AMap, Tencent and Tianditu with geocoding and coordinate conversion. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | IPv4 geolocation with an offline memory-mapped database and an online API fallback. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | Chinese holiday and adjusted-workday identification library with built-in annual data and lunar festival support, fully offline. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **Tools & Products** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | Developer toolbox: network, serial port, crypto, regex, Modbus and MQTT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | Unit test extensions: test base classes, data-driven tests and dependency-injection helpers. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | Self-hosted Git source code management system. | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | Installs the matching .NET runtime automatically when launched from an older host. | — |

> Badges show the primary package of each project; theme, extension and satellite packages are listed on their NuGet pages. The 30+ packages not listed here (FTP, Office extensions, protocol drivers and more) are available under the [NewLifeX organization](https://github.com/NewLifeX) and on [newlifex.com](https://newlifex.com).

## Team

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

Founded in 2002, the NewLife team has spent more than two decades on the .NET and IoT ecosystem, maintains nearly 100 open-source projects (44 of them core to this map), and delivers integrated software and hardware solutions for power, logistics, healthcare, industrial control and internet industries. We live by the motto "learning has no seniority — mastery earns respect".

Open-source components have been downloaded <!--nuget-total:start-->6.48M<!--nuget-total:end--> times from NuGet (ecosystem-wide, as of 2026-10).

Website: https://newlifex.com · Open source organization: https://github.com/NewLifeX

<details>
<summary>WeChat Official Account: 智能大石头 (scan to follow)</summary>

![智能大石头](https://newlifex.com/stone.jpg)

</details>

## License

[MIT License](https://github.com/NewLifeX/NewLife.AI/blob/master/LICENSE)

Issues and Pull Requests are welcome.

- GitHub: https://github.com/NewLifeX/NewLife.AI
- Website: https://newlifex.com
- QQ Group: 1600800

## Related Projects

- [NewLife.Core](https://github.com/NewLifeX/X) — .NET Foundation Library
- [XCode](https://github.com/NewLifeX/X) — ORM Data Framework
- [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) — Rapid Development Platform
