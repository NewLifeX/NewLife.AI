# NewLife.AI

> **Translation pending (2026-12-22):** this translated README still contains pre-v2 architecture wording in some places. The removed `IChatHandler` / `IChatFilter` extension examples have been replaced by a link to the current guide. Authoritative, updated versions: [README.md](README.md) and [README.zh-CN.md](README.zh-CN.md); current architecture: [New Architecture Core Data Flow](../Doc/新架构-核心数据流说明.md).

![GitHub License](https://img.shields.io/github/license/NewLifeX/NewLife.AI?logo=github)
![NuGet Downloads](https://img.shields.io/nuget/dt/NewLife.AI?logo=nuget)
![NuGet](https://img.shields.io/nuget/v/NewLife.AI?logo=nuget)
![NuGet prerelease](https://img.shields.io/nuget/vpre/NewLife.AI?label=dev%20nuget&logo=nuget)
[![test](https://github.com/NewLifeX/NewLife.AI/actions/workflows/test.yml/badge.svg?branch=master)](https://github.com/NewLifeX/NewLife.AI/actions/workflows/test.yml)
[![NativeAOT](https://github.com/NewLifeX/NewLife.AI/actions/workflows/aot.yml/badge.svg?branch=master)](https://github.com/NewLifeX/NewLife.AI/actions/workflows/aot.yml)
<!-- metrics:start -->
[![AOT smoke](https://img.shields.io/badge/AOT%20smoke-41%2F41-brightgreen?logo=dotnet)](Doc/AOT兼容性分析.md)
[![TFM](https://img.shields.io/badge/TFM-6%20%28net45%20%E2%86%92%20net11.0%29-512BD4?logo=dotnet)](https://www.nuget.org/packages/NewLife.AI)
[![locales](https://img.shields.io/badge/locales-31-2ea44f?logo=dotnet)](Doc/多语言本地化.md)
<!-- metrics:end -->
![platform](https://img.shields.io/badge/platform-Windows%20%7C%20Linux%20%7C%20macOS%20%7C%20Android%20%7C%20iOS-blue)
![arch](https://img.shields.io/badge/arch-x64%20%7C%20x86%20%7C%20arm64%20%7C%20arm%20%7C%20loongarch64%20%7C%20riscv64%20%7C%20s390x-orange)
[![contributors](https://img.shields.io/github/contributors/NewLifeX/NewLife.AI?logo=github)](https://github.com/NewLifeX/NewLife.AI/graphs/contributors)

<!-- lang:start -->
🌐 [English](README.md) | [简体中文](README.zh-CN.md) | [繁體中文](README.zh-TW.md) | [Español](README.es.md) | [Deutsch](README.de.md) | [日本語](README.ja.md) | [Français](README.fr.md) | [Português](README.pt.md) | [Русский](README.ru.md) | [Italiano](README.it.md) | [Polski](README.pl.md) | [Türkçe](README.tr.md) | [Bahasa Indonesia](README.id.md) | [فارسی](README.fa.md) | [한국어](README.ko.md) | [Tiếng Việt](README.vi.md) | [العربية](README.ar.md) | [ไทย](README.th.md) | [Bahasa Melayu](README.ms.md)
<!-- lang:end -->

> ⚠️ Deze vertaling kan achterlopen; het [English README](README.md) is leidend.

## Inleiding

**NewLife.AI** is een **open-source AI-basisbibliotheek** voor het .NET-ecosysteem. De bibliotheek biedt één uniforme `IChatClient`-interface die **46 toonaangevende LLM-aanbieders** afdekt, met ingebouwde functieaanroepen, MCP-protocol, streaminguitvoer, multimodale ondersteuning en multi-agentmogelijkheden. Het geheel is als NuGet-pakket op te nemen in elk .NET-project (`net45 → net11.0`, klaar voor NativeAOT).

De bibliotheek bevat **31 runtimetalen** (Engels als bron met automatische terugval) en richt zich op Windows, Linux, macOS, Android en iOS, op x64 / x86 / arm64 / arm / loongarch64 / riscv64 / s390x.

**NewLife.ChatAI** is een **complete webchattoepassing** op basis van NewLife.AI (ASP.NET Core). De toepassing biedt een direct bruikbare frontend voor chatten met meerdere modellen, een uniforme AI-gateway en automatische geheugenevolutie. U kunt haar zelfstandig uitrollen of via NuGet opnemen in een bestaand ASP.NET Core-project.

---

## Kernfuncties

- **Klaar voor NativeAOT**: `IsAotCompatible` op net8.0/net10.0/net11.0, NativeAOT-smokematrix met 41 scenario's op Windows / Linux / macOS en x64 / arm64 / loongarch64
- **31 runtimetalen**: Engelse bronberichten met gecompileerde languagetabellen; ontbrekende vertalingen vallen terug op Engels, geen codewijziging nodig voor een nieuwe taal
- **46 AI-aanbieders, 6 protocollen**: OpenAI / Anthropic / Gemini / Tongyi DashScope / Ollama / AWS Bedrock — wisselen met één regel code
- **Uniforme `IChatClient`-interface**: afgestemd op de MEAI-specificatie — één beurt, streaming, functieaanroepen en multimodaal via één API
- **Functieaanroepen (tools)**: het attribuut `[ToolDescription]` genereert automatisch JSON Schema; `ToolChatClient` verzorgt de lus over meerdere beurten; ingebouwde tools voor zoeken / weer / vertalen / webscraping / IP-geolocatie
- **Bidirectionele MCP-ondersteuning**: de client verbindt met externe MCP-servers (stdio / HTTP SSE); de server stelt lokale tools beschikbaar als standaard MCP-diensten
- **Turn & Step Runtime**: `TurnRun` / `ITurnHost` for turn events and continuation, `TurnProfile` with ten narrow plugin slots, and `ToolStepLoop` with per-step `IStepRequestPolicy` shaping; legacy `IChatHandler` / `IChatFilter` APIs are removed
- **Evolutie van gebruikersgeheugen**: extraheert automatisch 10 categorieën gestructureerde herinneringen uit gesprekken — hoe meer u chat, hoe beter het u begrijpt
- **Uniforme AI-gateway**: compatibel met de protocollen OpenAI / Anthropic / Gemini; automatische aanpassing van snake_case/camelCase; AppKey-multi-tenancy; exponentiële backoff-retry bij upstream 429
- **Vaardigheidssysteem**: hergebruik van Markdown-prompts, recursieve `@`-verwijzingen, automatische activering op triggerwoorden
- **Multi-agent**: `ConversableAgent` / `GroupChat` / `ParallelGroupChat` / `FunctionCallingPlanner`
- **React 19-web-frontend**: SSE-streaming + chatvoorinstellingen + Artifact-realtimevoorbeeld (HTML/SVG/Mermaid) + vertakking van gesprekken + visualisatie van toolaanroepen + redeneertijd + multimodaal
- **Kennisevolutielaag**: destilleert automatisch kennis uit gesprekken en bouwt een doorzoekbare kennisbank met inhoudsopgave en vectorgebaseerde semantische zoekopdracht
- **TTS-spraaksynthese**: ondersteuning voor DashScope TTS en CosyVoice V3.5; streaming-spraaksynthese; speciale TTS-API voor de frontend
- **Embedding / vectorretrieval**: ingebouwde HashTextEmbedder v2 en vectoropslag; vectorisering van kennisbankdocumenten en semantisch zoeken
- **Multi-agent-uitbreiding**: nieuwe ReflectionAgent en ReviewAgent; opsplitsing van complexe taken met parallelle aggregatie van subagenten
- **Human-in-the-loop-checkpoints**: realtime menselijke keuze tussen meerdere AI-paden; beslissingscheckpoints met meerdere vragen
- **Uitbreiding van toolaanroepen**: contextdoorgifte via ToolCallContext; circuit breaker per toolprovider; zichtbaarheidsfiltering van tools per sessie; gestructureerde foutretour met een machtigingssysteem in drie niveaus
- **Geheugenevolutie**: consolidatiedienst voor geheugen met deduplicatie/samenvoeging/verval; leergeheugen extraheert automatisch gestructureerde kennis uit gesprekken

---

## Ondersteunde AI-aanbieders

46 aanbieders: **9 onafhankelijke protocolclients + 37 OpenAI-compatibele adapters**.

### Onafhankelijke protocolimplementaties (9)

| Aanbieder | Protocol | Kenmerken |
|----------|----------|----------|
| OpenAI | ChatCompletions / Responses | Vision / functieaanroepen / beeldgeneratie / o3-redenering |
| DeepSeek | DeepSeek API | reasoning_content / exclusieve parameters van DeepSeek v4 |
| Anthropic | Messages | Claude 3.5 / Claude 4 |
| Google | Gemini | Gemini 1.5 / 2.0 / 2.5 |
| Alibaba Cloud | DashScope | qwen-plus / qwen-max / Omni multimodaal / Files API |
| Azure AI | Azure OpenAI | URL met implementatienaam + api-key |
| Ollama | Ollama API | Lokaal llama / deepseek / qwen |
| AWS Bedrock | SigV4-handtekening | Claude / Llama / Titan / Mistral |
| NewLifeAI | Cascadeproxy | Aggregatie van meerdere aanbieders |
| (Overige) | OpenAI-compatibel | 37 compatibele platforms |

### OpenAI-compatibele familie (37)

Doubao (Volcano Engine), Zhipu Qingyan (GLM), Wenxin Yiyan, Moonshot (Kimi), MiniMax, StepFun, Baichuan, iFlytek Spark, 01.AI, Mistral, Perplexity, Cohere, Together AI, Fireworks, OpenRouter, SiliconCloud, DeepInfra, Groq, Cerebras, Hyperbolic, Nebius, Novita, Lepton, 302.AI, xAI (Grok)… en andere OpenAI-compatibele platforms.

Alle aanbieders worden gedeclareerd met het attribuut `[AiClient]`; `AiClientRegistry` scant en registreert ze automatisch bij het opstarten — nul configuratie voor een nieuwe aanbieder.

---

## Snelstart

### 1. Alleen de AI SDK

```bash
dotnet add package NewLife.AI
```

```csharp
using NewLife.AI.Clients;

// Chat met één beurt
using var client = new DashScopeChatClient("your-api-key", "qwen-plus");
var reply = await client.ChatAsync("Leg in drie zinnen uit wat grote taalmodellen zijn");
Console.WriteLine(reply);

// Berichten met meerdere rollen (tuple-array, geen handmatige ChatMessage)
var reply2 = await client.ChatAsync([
    ("system", "Je bent een professionele C#-ontwikkelassistent"),
    ("user", "Leg het verschil uit tussen ValueTask en Task"),
]);

// Streaminguitvoer
await foreach (var chunk in client.GetStreamingResponseAsync([
    new ChatMessage { Role = "user", Content = "Schrijf een kort gedicht over code" }
], new ChatOptions()))
{
    Console.Write(chunk.Text);
}
```

### 2. Dependency injection in ASP.NET Core

```bash
dotnet add package NewLife.AI.Extensions
```

```csharp
// Dienst registreren
builder.Services.AddDashScope("your-api-key", "qwen-plus");

// Meerdere aanbieders naast elkaar met keyed services
builder.Services.AddOpenAI("openai-key", serviceKey: "openai");
builder.Services.AddAnthropic("anthropic-key", serviceKey: "anthropic");

// Injecteren en gebruiken
public class MyService(IChatClient chatClient)
{
    public Task<String> ChatAsync(String question)
        => chatClient.ChatAsync(question);
}
```

### 3. Functieaanroepen (tools)

```csharp
public class MyTools
{
    /// <summary>Haal het weer op voor een opgegeven stad</summary>
    [ToolDescription("get_weather")]
    public async Task<String> GetWeatherAsync(
        [Description("Stadsnaam")] String city)
        => $"{city}: zonnig, 22°C vandaag";
}

// Tools registreren
var registry = new ToolRegistry();
registry.AddTools<MyTools>(new MyTools());

// Aan de pijplijn toevoegen — automatische lus voor toolaanroepen over meerdere beurten
var client = rawClient.AsBuilder()
    .UseTools(registry)
    .Build();

// Het model roept automatisch get_weather("Peking") aan en geeft het uiteindelijke tekstantwoord terug
var reply = await client.ChatAsync("Wat is het weer vandaag in Peking?");
```

### 4. Beperkt redeneren (ReAct-patroon)

Wanneer de AI bij complexe problemen de neiging heeft te gokken of een kortere weg te nemen, dwingt u met het **ReAct-formaat** in de System Prompt stapsgewijs redeneren af. `ToolChatClient` heeft een ingebouwde `while`-lus (`MaxIterations = 10`) — u hoeft geen agent met de hand te schrijven. Combineer dit met een ReAct System Prompt om de redeneerrichting per stap verder te beperken.

```csharp
// UseTools-pijplijn: ToolChatClient blijft herhalen tot het model geen tools meer aanroept
var client = rawClient.AsBuilder()
    .UseTools(registry)
    .Build();

// ReAct System Prompt: Thought → Action → Observation → Answer dwingt stapsgewijs redeneren af
var reply = await client.ChatAsync([
    ("system",
        "Je moet stapsgewijs redeneren in het volgende formaat. Sla geen stappen over en gok niet direct:\n" +
        "Thought: <analyseer wat er moet gebeuren>\n" +
        "Action: <welke tool je aanroept en met welke parameters>\n" +
        "Observation: <analyseer het resultaat van de tool>\n" +
        "(Herhaal Thought/Action/Observation tot je voldoende informatie hebt)\n" +
        "Answer: <definitieve conclusie op basis van de observaties hierboven>\n\n" +
        "Regel: geef geen Answer zonder eerst een tool aan te roepen."),
    ("user", "Is het weer in Peking vandaag geschikt voor buitensport?"),
]);
```

### 5. De volledige webchattoepassing starten

```bash
git clone https://github.com/NewLifeX/NewLife.AI.git
cd NewLife.AI

# Frontend bouwen (vereist Node.js + pnpm)
cd Web && pnpm install && pnpm build && cd ..

# Starten
cd NewLife.ChatAI
dotnet run --framework net8.0
```

Open `http://localhost:5000` in uw browser — standaard SQLite, direct bruikbaar. Configureer bij de eerste start de API-sleutels van de aanbieders via `/Admin`.

U kunt `NewLife.ChatAI` ook via NuGet opnemen in een bestaand project:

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

## API-gateway

NewLife.ChatAI bevat een ingebouwde AI-gateway voor meerdere protocollen. Externe systemen kunnen zonder wijzigingen aansluiten — alle routes lopen door geheugeninjectie en vaardigheidsverrijking.

| Protocol | Route | Beschrijving |
|----------|-------|-------------|
| OpenAI ChatCompletions | `POST /v1/chat/completions` | Streaming / niet-streaming / functieaanroepen / vision |
| OpenAI Responses | `POST /v1/responses` | Redeneermodellen o3 / gpt-5 |
| Anthropic Messages | `POST /v1/messages` | Claude-serie |
| Google Gemini | `POST /v1/gemini/...` | Gemini-serie |
| Beeldgeneratie | `POST /v1/images/generations` | Tekst naar beeld |
| Beeldbewerking | `POST /v1/images/edits` | Inpainting (multipart/form-data) |
| Modeldetectie | `GET /v1/models` | Lijst met beschikbare modellen |

**Authenticatie**: `Authorization: Bearer sk-xxxx` (AppKey)

**Kenmerken**: exponentiële backoff-retry bij upstream 429 (willekeurige jitter, maximaal 5 pogingen); automatische registratie van tokengebruik; statistieken op twee dimensies (AppKey + gebruiker)

---

## VS Code-extensie: NewLife AI Provider

Breng DeepSeek, Alibaba Cloud Bailian, Tencent Hunyuan, Volcengine Ark, SiliconFlow, Moonshot, Zhipu, een **NewLife AI Gateway** (OpenAI-compatibel ChatAI-eindpunt) en maximaal 3 eigen OpenAI-compatibele eindpunten naar **VS Code Chat / Copilot Chat**. Gebruik uw eigen API-sleutel, kies modellen uit een gegroepeerde selectielijst en bekijk **verbruik per verzoek en geschatte kosten** op een lokaal dashboard 鈥?geen proxy, geen telemetrie, sleutels blijven in `SecretStorage`.

- **Meerdere aanbieders, 茅茅n selectielijst**: elke aanbieder staat in een eigen groep; gedeelde modellen tonen hun bron.
- **Automatische modeldetectie**: `GET /models` met drie responsvormen (OpenAI / kale array / Ollama); onbekende modellen worden als "aanvulling nodig" gemarkeerd in plaats van geraden.
- **Administratie per verzoek**: 茅茅n JSONL-regel per verzoek (per maand, per venster); echte cijfers eerst, ontbrekende gegevens worden als *onbekend* getoond, niet als 0.
- **Piek- en daltarief**: DeepSeek rekent op basis van spitsuren in Peking-tijd; buiten de spits geldt de halve prijs, toegepast op het moment van het verzoek.
- **Sessieanalyse**: leest de lokale Copilot-sessieopslag (alleen-lezen) en toont echte sessietitels, codewijzigingen (+/-/bestanden) en denkniveau; verzoeken worden toegewezen op sessie-id of tijdvenster.
- **DeepSeek-webtools**: optionele `deepseek_web_search` / `deepseek_read_url` aan de serverzijde voor `deepseek-flash`.
- **Budgetwaarschuwingen**: dag- en maandbudgetten waarschuwen bij 80% / 100% zonder verzoeken te blokkeren.

![NewLife AI Provider usage dashboard](Doc/vscode-dashboard.en.png)

![Manage model providers](Doc/vscode-manage-models.en.png)

Installeer via de Marketplace (**publisher `NewLife`, extensie `newlife-ai-provider`**) of een VSIX en voer `NewLife AI: Manage Model Providers` uit via het opdrachtenpalet. Vereist desktop VS Code 1.104+ met Copilot Chat. Zie [de README van de extensie](NewLife.AI.VSCode/README.en.md) voor meer informatie.

---

## Extensies ontwikkelen

### Een nieuwe AI-aanbieder toevoegen

Laat uw klasse overerven van `OpenAIChatClient` en voeg het attribuut `[AiClient]` toe — `AiClientRegistry` scant bij het opstarten automatisch:

```csharp
[AiClient("MyAI", "Mijn dienst", "https://api.myai.com/v1",
    Description = "Eigen AI-dienst")]
[AiClientModel("myai-latest", "MyAI Latest", Code = "MyAI",
    FunctionCalling = true, Vision = true)]
public class MyAiChatClient : OpenAIChatClient
{
    public MyAiChatClient() { }
    public MyAiChatClient(String apiKey, String? model = null, String? endpoint = null)
        : base(apiKey, model, endpoint) { }
}
```

### Een nieuwe tool toevoegen

```csharp
public class MyTools
{
    /// <summary>Vraag de huidige tijd op</summary>
    [ToolDescription("get_current_time")]
    public String GetCurrentTime()
        => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
}

var registry = new ToolRegistry();
registry.AddTools<MyTools>(new MyTools());
```

### Updated extension guide

The legacy IChatHandler / IChatFilter extension examples were removed. Use the Turn plugin and IStepRequestPolicy examples in [README.md](README.md) or [README.zh-CN.md](README.zh-CN.md); current architecture is in [New Architecture Core Data Flow](../Doc/新架构-核心数据流说明.md).


---

## Documentatie

| Document | Beschrijving |
|----------|-------------|
| [Eisenpecificatie](Doc/需求文档.md) | Productdoelen, functielijst, niet-functionele eisen |
| [Architectuurontwerp](Doc/架构设计.md) | Vierlaagse architectuur, details van het modulair ontwerp |
| [AI-orkestratieframework](Doc/AI编排框架需求.md) | Ontwerp van tools / agents / planner |
| [API-gateway-eisen](Doc/API网关需求.md) | Details van de protocoladaptatie in de gateway |
| [MCP-architectuur](Doc/MCP架构.md) | Ontwerp van MCP-client en -server |
| [Vaardighedenbeheer](Doc/技能管理需求.md) | Gedetailleerd ontwerp van het vaardigheidssysteem |
| [Zelflerend systeem](Doc/自学习系统需求.md) | Gespreksanalyse + geheugenextractie |
| [Persistentie van chatgegevens](../Doc/新架构-核心数据流说明.md) | Gedetailleerd verloop van MessageFlow |
| [AOT-compatibiliteit](Doc/AOT兼容性分析.md) | NativeAOT-ondersteuningsgrens, smokematrix en dekking van platformen/architecturen |
| [Runtimelokalisatie](Doc/多语言本地化.md) | 31 runtimetalen, languagetabellen en werkwijze voor bijdragen |
| [Functiemodulelijst](Doc/功能清单.md) | Volledige inventaris van functies |

---

## Ecosysteemkaart

NewLife is een gelaagd ecosysteem van onafhankelijk geversioneerde open-sourceprojecten. De onderstaande kaart wordt woordelijk gedeeld door elke NewLife-repository; elk project linkt naar zijn repository en zijn primaire NuGet-pakket.

| Project | Wat het doet | Downloads |
| --- | --- | --- |
| **Fundament** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | Logboekregistratie, configuratie, caching, netwerken, serialisatie, planning en APM-tracing. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | Data-middleware: enkele tabellen op de schaal van tientallen miljarden rijen, automatische sharding, lees-/schrijfsplitsing, meer dan 10 databases. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | Hoogperformante netwerkbibliotheek: 1,77 miljoen pps / 14,5 Gbps op één machine (TCP 1KB, 2026-10), 4 miljoen langdurige TCP-verbindingen. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | Protocolcommunicatie en RPC-framework voor client/server-toepassingen en IoT-apparaten. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | Installeert .NET-toepassingen als OS-daemons: Windows-services en Linux-systemd. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | `dotnet new`-projectsjablonen voor console-, web-, API-, service-, data- en IoT-projecten. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **Data en messaging** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | Redis-client met latentie in microseconden, miljoenen bewerkingen per seconde en ingebouwde berichtenwachtrijen. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | Volledig beheerde RocketMQ-client voor Apache RocketMQ en Alibaba Cloud Message Queue. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | MQTT-client en -server, inclusief connectiviteit met Alibaba Cloud IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | Hybride database in C#: ingebed of via het netwerk, relationeel, tijdreeksen, berichtenwachtrij en KV in één. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | MySql-stuurprogramma en hulplaag bovenop de NewLife-gegevensstack. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | Volledig beheerd TDengine ADO.NET-stuurprogramma met REST-, WebSocket- en native RPC-transport, zonder native afhankelijkheden. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | Zuiver C# ADO.NET-stuurprogramma voor Presto/Trino zonder afhankelijkheden van derden, met XCode-ORM-integratie. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **Web en gedistribueerd** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | Snel framework voor beheerplatforms: machtigingen, SSO, OAuth-server en CRUD-scaffolding. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | Ontkoppeld front-endvoorbeeld voor Cube: WebAPI-backend met Swagger plus React-, Vue- en Blazor-clients. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | Gedistribueerd serviceplatform: knooppuntbeheer, APM, configuratiecentrum, registry en releasecentrum. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | Platform voor gedistribueerde taken en realtime gegevensplanning met sharding, herhalingen en backfill. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **AI en vision** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | Uniforme client voor 46 LLM-aanbieders plus ChatAI, een direct bruikbare webchattoepassing. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | Volledig beheerde imaging-basis: pixelmodel, codec-contracten, tekenen en metadata zonder native afhankelijkheden. | — |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | Vision-algoritmen: OCR, barcodes, objectdetectie en gezichtsherkenning bovenop NewLife.Imaging. | — |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | Tabelgebaseerd machine learning voor .NET: zet databasetabellen en Excel-bladen om in inzetbare voorspellings- en classificatiemodellen. | — |
| **Industrie en IoT** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | IoT-standaardbibliotheek met protocolcontracten en apparaatabstracties. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | Modbus TCP/RTU/ASCII-implementatie bovenop NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | Siemens-PLC-protocol bovenop NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | Omron-PLC-protocol bovenop NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | Mitsubishi Melsec-PLC-protocol bovenop NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | Communicatiestuurprogramma voor Schneider-PLC's, gebouwd op Modbus TCP. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | OPC-client voor industriële gegevenstoegang. | — |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | BACnet-protocolstack voor gebouwautomatisering. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | LoRaWAN-protocol met laag energieverbruik voor IoT-verbindingen over lange afstand. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | Lichtgewicht open-source-IoT-platform met gateway- en apparaatbeheer. | — |
| **Voertuigtelemetrie** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | JT/T 808-protocol voor voertuigpositionering: meer dan 70 berichtlichamen, 2011/2013/2019. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | JT/T 809-platform-naar-platformprotocol voor vervoersautoriteiten. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | JT/T 1078-voertuigvideo: RTP-parsing, FLV/fMP4-remuxing en live streaming. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **Domeincomponenten** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | Eén pakket voor Excel, Word, PPT, PDF en meer dan 15 documentindelingen. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | Platformonafhankelijke audio: codecs, apparaat-I/O, DSP, containers en streaming. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | Videocodecs, containerindelingen, frameverwerking en streaming. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | Uniforme interface voor Baidu, AMap, Tencent en Tianditu met geocodering en coördinatenconversie. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | IPv4-geolocatie met een offline memory-mapped database en een online-API als terugvaloptie. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | Bibliotheek voor het herkennen van Chinese feestdagen en compensatiewerkdagen, met ingebouwde jaarlijkse gegevens en ondersteuning voor maanfeesten, volledig offline. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **Hulpmiddelen en producten** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | Ontwikkelaarstoolbox: netwerk, seriële poort, crypto, regex, Modbus en MQTT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | Uitbreidingen voor unit-tests: testbasisklassen, datagestuurde tests en hulpmiddelen voor dependency injection. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | Zelf gehost Git-systeem voor broncodebeheer. | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | Installeert automatisch de juiste .NET-runtime wanneer het vanuit een oudere host wordt gestart. | — |

> Badges tonen het primaire pakket van elk project; thema-, extensie- en satellietpakketten staan op de bijbehorende NuGet-pagina's. De meer dan 30 pakketten die hier niet zijn vermeld (FTP, Office-extensies, protocolstuurprogramma's en meer) zijn beschikbaar binnen de [NewLifeX-organisatie](https://github.com/NewLifeX) en op [newlifex.com](https://newlifex.com).

## Team

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

Het NewLife-team is opgericht in 2002 en werkt al meer dan twee decennia aan het .NET- en IoT-ecosysteem. Het onderhoudt bijna 100 open-sourceprojecten (waarvan 44 kernprojecten in deze kaart) en levert geïntegreerde software- en hardwareoplossingen voor de energie-, logistiek-, gezondheidszorg-, industriële automatiserings- en internetsector. Ons motto is “leren kent geen anciënniteit — beheersing verdient respect”.

De open-sourcecomponenten zijn <!--nuget-total:start-->6.48M<!--nuget-total:end--> keer gedownload van NuGet (ecosysteembreed, stand 2026-10).

Website: https://newlifex.com · Open-sourceorganisatie: https://github.com/NewLifeX

<details>
<summary>WeChat-officieel account: 智能大石头 (scan om te volgen)</summary>

![智能大石头](https://newlifex.com/stone.jpg)

</details>

## Licentie

[MIT-licentie](LICENSE)

Issues en pull requests zijn welkom.

- GitHub: https://github.com/NewLifeX/NewLife.AI
- Website: https://newlifex.com
- QQ-groep: 1600800

## Gerelateerde projecten

- [NewLife.Core](https://github.com/NewLifeX/X) — .NET-basisbibliotheek
- [XCode](https://github.com/NewLifeX/X) — ORM-gegevensframework
- [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) — Platform voor snelle ontwikkeling
