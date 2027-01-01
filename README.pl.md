# NewLife.AI

> **Translation pending (2026-12-22):** this translated README still contains pre-v2 architecture wording in some places. The removed `IChatHandler` / `IChatFilter` extension examples have been replaced by a link to the current guide. Authoritative, updated versions: [README.md](README.md) and [README.zh-CN.md](README.zh-CN.md); current architecture: [New Architecture Core Data Flow](../Doc/新架构-核心数据流说明.md).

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
🌐 [English](README.md) | [简体中文](README.zh-CN.md) | [繁體中文](README.zh-TW.md) | [Español](README.es.md) | [Deutsch](README.de.md) | [日本語](README.ja.md) | [Français](README.fr.md) | [Português](README.pt.md) | [Русский](README.ru.md) | [Italiano](README.it.md) | [Nederlands](README.nl.md) | [Türkçe](README.tr.md) | [Bahasa Indonesia](README.id.md) | [فارسی](README.fa.md) | [한국어](README.ko.md) | [Tiếng Việt](README.vi.md) | [العربية](README.ar.md) | [ไทย](README.th.md) | [Bahasa Melayu](README.ms.md)
<!-- lang:end -->

> ⚠️ To tłumaczenie może być nieaktualne; wiążąca jest wersja [English README](README.md).

## Wprowadzenie

**NewLife.AI** to otwarta biblioteka fundamentowa AI dla ekosystemu .NET, udostępniająca ujednolicony interfejs `IChatClient`, który obejmuje **46 wiodących dostawców LLM**. Zawiera wbudowane wywoływanie funkcji, protokół MCP, strumieniowanie odpowiedzi, obsługę multimodalną i możliwości multi-agentowe, a ponadto można ją osadzić jako pakiet NuGet w dowolnym projekcie .NET (`net45 → net11.0`, gotowa na NativeAOT).

Biblioteka dostarcza **31 języków środowiska uruchomieniowego** (komunikaty źródłowe są angielskie, a brakujące tłumaczenia automatycznie do nich wracają) i obsługuje Windows, Linux, macOS, Android oraz iOS na architekturach x64 / x86 / arm64 / arm / loongarch64 / riscv64 / s390x.

**NewLife.ChatAI** to kompletna aplikacja czatu webowego zbudowana na NewLife.AI (ASP.NET Core), oferująca gotowy do użycia frontend czatu z wieloma modelami, ujednoliconą bramę AI i automatyczną ewolucję pamięci. Można ją wdrożyć samodzielnie lub osadzić w istniejących projektach ASP.NET Core przez NuGet.

---

## Główne funkcje

- **Gotowość na NativeAOT**: `IsAotCompatible` w net8.0/net10.0/net11.0; matryca testów dymnych NativeAOT obejmująca 41 scenariuszy w systemach Windows / Linux / macOS i architekturach x64 / arm64 / loongarch64
- **31 języków środowiska uruchomieniowego**: angielskie komunikaty źródłowe i kompilowane tablice lokalizacji; brakujące tłumaczenia wracają do angielskiego, a dodanie języka nie wymaga zmian w kodzie
- **46 dostawców AI, 6 protokołów**: OpenAI / Anthropic / Gemini / Tongyi DashScope / Ollama / AWS Bedrock — przełączanie jedną linią kodu
- **Ujednolicony interfejs `IChatClient`**: zgodny ze specyfikacją MEAI — pojedyncza tura, strumieniowanie, wywoływanie funkcji i multimodalność w jednym API
- **Wywoływanie funkcji (narzędzia)**: atrybut `[ToolDescription]` automatycznie generuje JSON Schema; wieloturowa pętla `ToolChatClient`; wbudowane narzędzia wyszukiwania / pogody / tłumaczenia / scrapowania stron / geolokalizacji IP
- **Dwukierunkowa obsługa MCP**: klient łączy się z zewnętrznymi serwerami MCP (stdio / HTTP SSE); serwer udostępnia lokalne narzędzia jako standardowe usługi MCP
- **Turn & Step Runtime**: `TurnRun` / `ITurnHost` for turn events and continuation, `TurnProfile` with ten narrow plugin slots, and `ToolStepLoop` with per-step `IStepRequestPolicy` shaping; legacy `IChatHandler` / `IChatFilter` APIs are removed
- **Ewolucja pamięci użytkownika**: automatyczne wydobywanie 10 kategorii ustrukturyzowanych wspomnień z rozmów — im więcej rozmawiasz, tym lepiej cię rozumie
- **Ujednolicona brama AI**: zgodna z protokołami OpenAI / Anthropic / Gemini; automatyczne dopasowanie snake_case/camelCase; wielodostępność AppKey; wykładnicze ponawianie z backoffem przy odpowiedzi 429 od dostawcy nadrzędnego
- **System umiejętności**: wielokrotne użycie promptów zapisanych w Markdown, rekurencyjne odwołania `@`, automatyczna aktywacja przez słowa wyzwalające
- **Multi-agent**: `ConversableAgent` / `GroupChat` / `ParallelGroupChat` / `FunctionCallingPlanner`
- **Frontend webowy oparty na React 19**: strumieniowanie SSE + presety czatu + podgląd artefaktów w czasie rzeczywistym (HTML/SVG/Mermaid) + rozgałęzianie rozmów + wizualizacja wywołań narzędzi + pomiar czasu rozumowania + multimodalność
- **Warstwa ewolucji wiedzy**: automatyczne destylowanie wiedzy z rozmów i budowa przeszukiwalnej bazy wiedzy z przeglądaniem spisu treści i wektorowym wyszukiwaniem semantycznym
- **Synteza mowy TTS**: obsługa DashScope TTS i CosyVoice V3.5; strumieniowa synteza mowy; dedykowane API TTS dla frontendu
- **Embedding / wyszukiwanie wektorowe**: wbudowany HashTextEmbedder v2 i magazyn wektorów; wektoryzacja dokumentów bazy wiedzy i wyszukiwanie semantyczne
- **Rozszerzenia multi-agent**: nowe ReflectionAgent i ReviewAgent; dekompozycja złożonych zadań z równoległą agregacją podagentów
- **Punkty kontrolne human-in-the-loop**: wybór przez człowieka w czasie rzeczywistym spośród wielu ścieżek AI; punkty decyzyjne dla grup wielu pytań
- **Rozszerzenia wywołań narzędzi**: propagacja kontekstu ToolCallContext; bezpiecznik (circuit breaker) dostawcy narzędzi; filtrowanie widoczności narzędzi na poziomie sesji; strukturalne zwracanie błędów z trzystopniowym systemem uprawnień
- **Ewolucja pamięci**: usługa konsolidacji pamięci z deduplikacją/scalaniem/wygaśnięciem; pamięć ucząca automatycznie wydobywa ustrukturyzowaną wiedzę z rozmów

---

## Obsługiwani dostawcy AI

46 dostawców: **9 niezależnych klientów protokołów + 37 adapterów zgodnych z OpenAI**.

### Niezależne implementacje protokołów (9)

| Dostawca | Protokół | Funkcje |
|----------|----------|----------|
| OpenAI | ChatCompletions / Responses | Vision / wywoływanie funkcji / generowanie obrazów / rozumowanie o3 |
| DeepSeek | DeepSeek API | reasoning_content / parametry wyłączne DeepSeek v4 |
| Anthropic | Messages | Claude 3.5 / Claude 4 |
| Google | Gemini | Gemini 1.5 / 2.0 / 2.5 |
| Alibaba Cloud | DashScope | qwen-plus / qwen-max / Omni multimodal / Files API |
| Azure AI | Azure OpenAI | URL z nazwą wdrożenia + api-key |
| Ollama | Ollama API | Lokalne llama / deepseek / qwen |
| AWS Bedrock | Podpis SigV4 | Claude / Llama / Titan / Mistral |
| NewLifeAI | Kaskadowe proxy | Agregacja wielu dostawców |
| (Pozostali) | Zgodność z OpenAI | 37 kompatybilnych platform |

### Rodzina zgodna z OpenAI (37)

Doubao (Volcano Engine), Zhipu Qingyan (GLM), Wenxin Yiyan, Moonshot (Kimi), MiniMax, StepFun, Baichuan, iFlytek Spark, 01.AI, Mistral, Perplexity, Cohere, Together AI, Fireworks, OpenRouter, SiliconCloud, DeepInfra, Groq, Cerebras, Hyperbolic, Nebius, Novita, Lepton, 302.AI, xAI (Grok)… oraz inne platformy zgodne z OpenAI.

Wszyscy dostawcy są deklarowani atrybutem `[AiClient]`; `AiClientRegistry` automatycznie skanuje i rejestruje ich przy starcie — zero konfiguracji dla nowych dostawców.

---

## Szybki start

### 1. Tylko SDK AI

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

### 2. Wstrzykiwanie zależności w ASP.NET Core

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

### 3. Wywoływanie funkcji (narzędzia)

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

### 4. Ograniczone rozumowanie (wzorzec ReAct)

Gdy AI ma skłonność do zgadywania lub pójścia na skróty przy złożonych problemach, użyj **formatu ReAct** w prompcie systemowym, aby wymusić rozumowanie krok po kroku. `ToolChatClient` ma wbudowaną pętlę `while` (`MaxIterations = 10`) — nie trzeba pisać agenta ręcznie. Połącz to z promptem systemowym ReAct, aby dodatkowo ograniczyć kierunek rozumowania na każdym kroku.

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

### 5. Uruchomienie pełnej aplikacji czatu webowego

```bash
git clone https://github.com/NewLifeX/NewLife.AI.git
cd NewLife.AI

# Build frontend (requires Node.js + pnpm)
cd Web && pnpm install && pnpm build && cd ..

# Start
cd NewLife.ChatAI
dotnet run --framework net8.0
```

Otwórz `http://localhost:5000` w przeglądarce — domyślnie używany jest SQLite, więc wszystko działa od razu. Przy pierwszym uruchomieniu skonfiguruj klucze API dostawców przez `/Admin`.

Możesz też osadzić `NewLife.ChatAI` w istniejącym projekcie przez NuGet:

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

## Brama API

NewLife.ChatAI zawiera wbudowaną wieloprotokołową bramę AI. Systemy zewnętrzne mogą integrować się bez modyfikacji — wszystkie ścieżki przechodzą przez wstrzykiwanie pamięci i wzbogacanie o umiejętności.

| Protokół | Trasa | Opis |
|----------|-------|-------------|
| OpenAI ChatCompletions | `POST /v1/chat/completions` | Strumieniowanie / bez strumieniowania / wywoływanie funkcji / vision |
| OpenAI Responses | `POST /v1/responses` | Modele rozumowania o3 / gpt-5 |
| Anthropic Messages | `POST /v1/messages` | Seria Claude |
| Google Gemini | `POST /v1/gemini/...` | Seria Gemini |
| Generowanie obrazów | `POST /v1/images/generations` | Tekst na obraz |
| Edycja obrazów | `POST /v1/images/edits` | Inpainting (multipart/form-data) |
| Odkrywanie modeli | `GET /v1/models` | Lista dostępnych modeli |

**Uwierzytelnianie**: `Authorization: Bearer sk-xxxx` (AppKey)

**Funkcje**: wykładnicze ponawianie z backoffem przy 429 od dostawcy nadrzędnego (losowy jitter, maks. 5 prób); automatyczne rejestrowanie zużycia tokenów; statystyki dwuwymiarowe według AppKey + użytkownik

---

## Rozszerzenie VS Code: NewLife AI Provider

Wprowad藕 DeepSeek, Alibaba Cloud Bailian, Tencent Hunyuan, Volcengine Ark, SiliconFlow, Moonshot, Zhipu, **NewLife AI Gateway** (punkt ko艅cowy ChatAI zgodny z OpenAI) oraz maksymalnie 3 w艂asne punkty ko艅cowe zgodne z OpenAI do **VS Code Chat / Copilot Chat**. U偶ywaj w艂asnego klucza API, wybieraj modele z pogrupowanej listy i przegl膮daj **zu偶ycie na poziomie 偶膮dania oraz szacowane koszty** na lokalnym pulpicie 鈥?bez po艣rednika, bez telemetrii, klucze pozostaj膮 w `SecretStorage`.

- **Wielu dostawc贸w, jedna lista**: ka偶dy dostawca to osobna grupa; wsp贸艂dzielone modele pokazuj膮 swoje 藕r贸d艂o.
- **Automatyczne wykrywanie modeli**: `GET /models` w trzech kszta艂tach odpowiedzi (OpenAI / sama tablica / Ollama); nieznane modele s膮 oznaczane jako 鈥瀢ymaga uzupe艂nienia鈥? a nie zgadywane.
- **Rejestr na poziomie 偶膮dania**: jeden wiersz JSONL na 偶膮danie (wed艂ug miesi膮ca, na okno); najpierw rzeczywiste dane, brakuj膮ce warto艣ci pokazywane jako *nieznane*, a nie 0.
- **Cennik szczytu i poza szczytem**: DeepSeek rozlicza wed艂ug godzin szczytu czasu peki艅skiego; poza szczytem obowi膮zuje po艂owa ceny, stosowana w momencie 偶膮dania.
- **Analiza sesji**: odczytuje lokalny magazyn sesji Copilot (tylko do odczytu) i pokazuje rzeczywiste tytu艂y sesji, zmiany w kodzie (+/-/pliki) oraz poziom rozumowania; 偶膮dania przypisywane s膮 wed艂ug identyfikatora sesji lub okna czasowego.
- **Narz臋dzia web DeepSeek**: opcjonalne narz臋dzia po stronie serwera `deepseek_web_search` / `deepseek_read_url` dla `deepseek-flash`.
- **Ostrze偶enia bud偶etowe**: bud偶ety dzienne i miesi臋czne ostrzegaj膮 przy 80% / 100%, nie blokuj膮c 偶膮da艅.

![NewLife AI Provider usage dashboard](Doc/vscode-dashboard.en.png)

![Manage model providers](Doc/vscode-manage-models.en.png)

Zainstaluj z Marketplace (**publisher `NewLife`, rozszerzenie `newlife-ai-provider`**) lub z pliku VSIX, a nast臋pnie uruchom `NewLife AI: Manage Model Providers` z palety polece艅. Wymaga desktopowego VS Code 1.104+ z Copilot Chat. Szczeg贸艂y znajdziesz w [README rozszerzenia](NewLife.AI.VSCode/README.en.md).

---

## Rozwój rozszerzeń

### Dodawanie nowego dostawcy AI

Odziedzicz po `OpenAIChatClient` i dodaj atrybut `[AiClient]` — `AiClientRegistry` automatycznie skanuje dostawców przy starcie:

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

### Dodawanie nowego narzędzia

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
```

### Updated extension guide

The legacy IChatHandler / IChatFilter extension examples were removed. Use the Turn plugin and IStepRequestPolicy examples in [README.md](README.md) or [README.zh-CN.md](README.zh-CN.md); current architecture is in [New Architecture Core Data Flow](../Doc/新架构-核心数据流说明.md).


---

## Dokumentacja

| Dokument | Opis |
|----------|-------------|
| [Wymagania funkcjonalne](Doc/需求文档.md) | Cele produktu, lista funkcji, wymagania niefunkcjonalne |
| [Projekt architektury](Doc/架构设计.md) | Architektura czterowarstwowa, szczegóły projektowania modułów |
| [Framework orkiestracji AI](Doc/AI编排框架需求.md) | Projekt narzędzi / agentów / planisty |
| [Wymagania bramy API](Doc/API网关需求.md) | Szczegóły adaptacji protokołów bramy |
| [Architektura MCP](Doc/MCP架构.md) | Projekt klienta i serwera MCP |
| [Zarządzanie umiejętnościami](Doc/技能管理需求.md) | Szczegółowy projekt systemu umiejętności |
| [System samouczący się](Doc/自学习系统需求.md) | Analiza rozmów + ekstrakcja pamięci |
| [Przepływ zapisywania danych rozmów](../Doc/新架构-核心数据流说明.md) | Szczegółowy proces MessageFlow |
| [Zgodność z AOT](Doc/AOT兼容性分析.md) | Zakres obsługi NativeAOT, matryca testów dymnych oraz pokrycie platform i architektur |
| [Lokalizacja środowiska uruchomieniowego](Doc/多语言本地化.md) | 31 języków środowiska uruchomieniowego, tablice lokalizacji i proces współtworzenia |
| [Lista modułów funkcjonalnych](Doc/功能清单.md) | Kompletny wykaz funkcji |

---

## Powiązane projekty

- [NewLife.Core](https://github.com/NewLifeX/X) — biblioteka podstawowa .NET
- [XCode](https://github.com/NewLifeX/X) — framework danych ORM
- [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) — platforma szybkiego rozwoju

## Mapa ekosystemu

Ekosystem NewLife jest podzielony na warstwy według zależności, a projekty są wersjonowane i wydawane niezależnie. Poniższa mapa jest dosłownie taka sama we wszystkich repozytoriach NewLife; każdy projekt prowadzi do swojego repozytorium i odpowiadającego mu pakietu NuGet.

| Projekt | Co robi | Pobrania |
| --- | --- | --- |
| **Fundament** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | Podstawowa biblioteka rdzenia ekosystemu NewLife: w jednym pakiecie zapewnia rejestrowanie logów, konfigurację, pamięć podręczną, obsługę sieci, serializację, harmonogram zadań i śledzenie APM, łącząc wysoką wydajność z małą liczbą alokacji. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | Wysokowydajne oprogramowanie pośredniczące do danych dla .NET: dzięki wielopoziomowej pamięci podręcznej, automatycznemu dzieleniu tabel i baz danych oraz zapytaniom silnie typowanym obsługuje pojedyncze tabele o rozmiarze dziesiątek miliardów wierszy i jest zgodne z dziesiątkami baz danych. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | Wysokowydajna biblioteka komunikacji sieciowej dla .NET: obsługuje protokoły TCP/UDP i SRMP, a w pomiarach na pojedynczej maszynie osiąga 1,77 mln pps i utrzymuje 4 mln długotrwałych połączeń. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | Ujednolicony framework komunikacji zdalnej dla .NET: oparty na SRMP, HTTP i WebSocket, obsługuje RPC, strumieniowe wypychanie danych, wysyłanie poleceń do urządzeń i automatyczne aktualizacje. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | Wieloplatformowy framework usług dla długotrwale działających aplikacji .NET: instaluje program jako usługę systemową i zapewnia uruchamianie, zatrzymywanie, monitorowanie, ponowne uruchamianie oraz samonaprawę. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | Zestaw szablonów `dotnet new` dla projektów NewLife: obejmuje panele administracyjne, WebAPI, warstwę danych, zadania w tle, demony systemowe i usługi sieciowe. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **Przechowywanie danych i komunikacja** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | Wysokowydajny klient Redis dla .NET: zapewnia opóźnienia rzędu mikrosekund, wbudowaną pulę połączeń i kolejkę komunikatów oraz współpracę z Redis w chmurach Alibaba Cloud, Tencent Cloud i Huawei Cloud. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | W pełni zarządzany klient RocketMQ dla .NET: obsługuje protokoły Remoting i gRPC, nie ma zależności zewnętrznych i współpracuje z Apache RocketMQ oraz kolejkami komunikatów wielu dostawców chmury. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | Implementacja protokołu MQTT bez zależności zewnętrznych: w jednym pakiecie dostarcza klienta i brokera, obsługuje wersje od 3.1 do 5.0 oraz wbudowane klastrowanie, mosty i silnik reguł. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | Hybrydowa baza danych napisana w całości w C#: działa w trybie osadzonym i sieciowym, a jeden silnik łączy model relacyjny, dane szeregów czasowych, kolejkę komunikatów i magazyn klucz-wartość. Skopiowanie katalogu wystarcza do wykonania kopii zapasowej lub migracji. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | Sterownik ADO.NET do MySQL napisany w całości w C# bez zależności zewnętrznych: potokowe zapisy wsadowe i asynchroniczność na całej ścieżce zwiększają przepustowość, a wsparcie obejmuje XCode i EF. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | Sterownik ADO.NET do TDengine napisany w całości w C#: na podstawie adresu automatycznie wybiera REST, WebSocket lub natywne RPC, przy czym dwa pierwsze tryby nie wymagają lokalnej biblioteki natywnej. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | Sterownik ADO.NET do PrestoDB i Trino napisany w całości w C# bez zależności zewnętrznych: priorytetowo obsługuje XCode, a w EF Core i EF6 zapewnia obsługę tylko do odczytu. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **Web i systemy rozproszone** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | Fundament szybkiego tworzenia paneli administracyjnych dla .NET: wystarczy zdefiniować encję, aby otrzymać panel administracyjny z uprawnieniami użytkowników i standardowym API, a wbudowane mechanizmy SSO, serwer OAuth i obsługa wielu dzierżawców przyspieszają rozwój. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.Vue](https://github.com/NewLifeX/NewLife.Cube/tree/master/NewLife.Cube.Vue) | Skórka frontendowa dla Cube oparta na Vue 3 i Element Plus: po zdefiniowaniu kontrolerów i metadanych pól na backendzie od razu otrzymujesz działające strony CRUD, z możliwością częściowego nadpisywania i montowania w architekturze mikrofrontendów. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.Vue?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.Vue) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | Skórka frontendowa dla Cube oparta na React 19 i Ant Design 6: generuje listy i formularze z metadanych pól backendu, a razem z NewLife.Cube po dodaniu pakietów daje kompletny panel administracyjny. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | Platforma usług rozproszonych: łączy rejestrację i odkrywanie usług, konfigurację, monitorowanie, publikowanie i bramę w jednym systemie, dzięki czemu aplikacja wymaga dodania dwóch linii kodu, a węzeł zainstalowania jednego agenta. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | Napisana w całości w .NET platforma do rozproszonego planowania zadań i obliczeń danych w czasie rzeczywistym: dzieli duże zadania na równoległe fragmenty, automatycznie ponawia nieudane operacje, a w kodzie biznesowym wystarczy napisać jeden Handler. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **AI, interfejs użytkownika i wizja komputerowa** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | Otwarta biblioteka fundamentowa AI dla .NET: udostępnia ujednolicony interfejs IChatClient do łączenia się z 47 dostawcami usług modelowych oraz zapewnia wywoływanie funkcji, MCP, obsługę wielu modalności i pracę wielu agentów. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [ChatAI](https://github.com/NewLifeX/NewLife.AI/tree/master/NewLife.ChatAI) | Otwarty, standardowy system czatu webowego i brama AI oparte na NewLife.AI: oferują rozmowy z wieloma modelami, zarządzanie umiejętnościami i zużyciem, a także wdrożenie samodzielne lub osadzenie w ASP.NET Core. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.ChatAI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.ChatAI) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | W pełni zarządzana biblioteka podstawowa do przetwarzania obrazu dla .NET: bez systemowych komponentów graficznych zapewnia kodowanie i dekodowanie wielu formatów, przetwarzanie pikseli i renderowanie 2D, a także obsługę NativeAOT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Imaging?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Imaging) |
| [NewLife.UI](https://github.com/NewLifeX/NewLife.UI) | Wieloplatformowy framework interfejsu użytkownika dla przemysłowych interfejsów HMI, paneli monitoringu i aplikacji biurowych z chińskiego ekosystemu Xinchuang: w całości zarządzany, dostarcza drzewo elementów interfejsu, układ, style i trasowanie danych wejściowych, preferując mostki natywne z własnym renderowaniem jako rozwiązaniem zastępczym. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UI) |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | Biblioteka rozumienia obrazu dla .NET: zamienia piksele w wyniki, które można przeszukiwać i na których można opierać decyzje — tekst, kody kreskowe, obiekty i twarze; silnik rozpoznawania można wymieniać. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Vision?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Vision) |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | Biblioteka uczenia maszynowego dla .NET przeznaczona do danych tabelarycznych i strumieniowych: w czterech krokach — pobranie danych, uczenie, zapis i predykcja — zamienia tabele biznesowe w gotowe do wdrożenia modele, a dzięki ONNX pozwala ponownie wykorzystać wyniki uczenia uzyskane poza biblioteką. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.ML?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.ML) |
| **Przemysł i IoT** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | Standardowa biblioteka IoT: definiuje ujednolicone interfejsy sterowników, modele urządzeń i kontrakty transportowe, oddziela platformy IoT od sterowników sprzętowych oraz dostarcza typowe sterowniki dla portu szeregowego, TCP i HTTP. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | Biblioteka protokołu Modbus dla przemysłowych sieci polowych: udostępnia zarówno stronę master, jak i slave, obsługuje 19 kodów funkcji oraz transport TCP/UDP/RTU/ASCII, a także łączenie ciągłych adresów w zbiorcze odczyty. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | Biblioteka protokołu S7 dla sterowników Siemens: w pełni zarządzany dostęp do serii od S7-200 do S7-1500, odczyt i zapis bloków DB oraz obszarów wejść i wyjść, wbudowany symulator PLC i możliwość użycia jako standardowy sterownik IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | Biblioteka protokołu sterowników Omron: FINS/TCP, FINS/UDP i HostLink obsługują modele z interfejsem sieciowym i portem szeregowym, a bez zależności zewnętrznych umożliwia odczyt i zapis obszarów pamięci oraz monitorowanie urządzeń. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | Biblioteka komunikacji ze sterownikami Mitsubishi PLC: obsługuje serie FX, Q i iQ-R przez szeregowe ramki FxLinks oraz ramki Ethernet MC i SLMP, jest w całości zarządzana i nie wymaga komercyjnych bibliotek z licencją. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | Sterownik komunikacji ze sterownikami Schneider PLC: bazuje na Modbus TCP i mapuje natywne adresy %MW, %M, %I i %QW na odczyt i zapis w stylu tagów, a automatyczna konwersja typów ukrywa szczegóły protokołu. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | Sterownik protokołów OPC UA i OPC DA: ujednolica oba typy serwerów OPC w interfejs odczytu i zapisu punktów IoT, zwraca wyniki z kodem jakości i znacznikiem czasu i jest przeznaczony do sterowania procesami oraz zbierania danych w produkcji. | [![OPC UA](https://img.shields.io/nuget/dt/NewLife.OpcUa?style=flat-square&logo=nuget&label=OPC%20UA)](https://www.nuget.org/packages/NewLife.OpcUa) [![OPC DA](https://img.shields.io/nuget/dt/NewLife.OpcDa?style=flat-square&logo=nuget&label=OPC%20DA)](https://www.nuget.org/packages/NewLife.OpcDa) |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | Stos protokołu automatyki budynkowej BACnet/IP: w pełni zarządzana implementacja odkrywania urządzeń, odczytu i zapisu właściwości, subskrypcji zmian COV oraz obsługi alarmów, dostępna zarówno jako klient, jak i serwer, może też działać jako sterownik platformy IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | Kompletny stos serwera sieciowego i aplikacyjnego LoRaWAN: napisany w całości w C#, współpracuje z bramami Semtech, obsługuje dołączanie OTAA/ABP, planowanie transmisji w dół dla klas A i C oraz utrwalanie danych. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | Lekka platforma IoT i brama brzegowa: w kierunku południowym zbiera dane urządzeń przez sterowniki NewLife.IoT, a w kierunku północnym raportuje dane przez HTTP/MQTT i przekazuje polecenia sterujące; może służyć jako szkielet własnej platformy. | — |
| **Telematyka pojazdów** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | Kompletny łańcuch obsługi pozycjonowania i monitoringu pojazdów w protokole JT/T 808: obejmuje wersje z lat 2011, 2013 i 2019 oraz ponad 70 typów komunikatów, a wraz z nim dostępne są brama TCP, panel webowy i usługi konsumenckie. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | Protokół wymiany między platformami JT/T 809 dla organów nadzoru transportu: dostarcza klienta i serwer dla nadrzędnych i podrzędnych platform nadzoru, obsługuje szyfrowanie łącza i komunikaty biznesowe trzech wersji z lat 2011, 2013 i 2019. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | Protokół wideo pokładowego JT/T 1078: parsuje RTP i remuksuje strumień do FLV/fMP4, a także zapewnia dostęp przez TCP/UDP, transmisję na żywo przez HTTP/WebSocket i odtwarzanie nagrań. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **Komponenty domenowe** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | Otwarta biblioteka dokumentów biurowych dla .NET: bez zewnętrznych zależności ujednolica odczyt i zapis plików Excel, Word, PPT, PDF i innych formatów, a do edycji przez AI udostępnia migawki struktury i łatki oparte na kotwicach. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | Wieloplatformowa biblioteka przetwarzania dźwięku dla .NET: w pierwszej kolejności implementuje w czystym kodzie zarządzanym kodeki, DSP, wstępne przetwarzanie mowy oraz odczyt i zapis kontenerów, a łańcuch przetwarzania sygnału można swobodnie komponować. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | Biblioteka wideo dla .NET przeznaczona do monitoringu IoT i strumieniowania w czasie rzeczywistym: API działające na poziomie klatek obejmuje kodowanie i dekodowanie, kontenery i publikowanie strumienia, a scenariusze obejmują ONVIF, GB/T 28181 i inne zastosowania wideo. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | Jeden interfejs IMap ujednolica usługi map Baidu, AMap, Tencent i Tianditu: dzięki wbudowanej konwersji współrzędnych i mechanizmowi circuit breakera dla wielu kluczy API zmiana dostawcy map nie wymaga zmian w kodzie. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | Biblioteka geolokalizacji IPv4 dla serwerów: w trybie offline korzysta z wyszukiwania binarnego na pliku odwzorowanym w pamięci, unikając wczytywania całej tabeli; tryb online jest opcjonalny, korzysta z pamięci podręcznej, a pliki danych aktualizują się automatycznie. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | Działająca w pełni offline biblioteka chińskich świąt do ewidencji czasu pracy, planowania zmian i rozliczeń: zawiera historyczne dane o dniach wolnych i dodatkowych dniach roboczych wynikających z przesunięć świąt, potrafi obliczać przyszłe lata, a także uwzględnia kalendarz księżycowy i 24 terminy słoneczne. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **Narzędzia i produkty** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | Wieloplatformowy zestaw narzędzi offline dla programistów i administratorów: łączy generowanie kodu, debugowanie sieci i urządzeń przemysłowych, szyfrowanie i odszyfrowywanie, wyrażenia regularne oraz przetwarzanie tekstu. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | Biblioteka sterująca kolejnością wykonywania testów xUnit: pozwala wykonywać testy w kolejności kodu źródłowego lub wyznaczać priorytety atrybutem TestOrder, aby przypadki zależne od siebie działały zgodnie z oczekiwaniem. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [XProxy](https://github.com/NewLifeX/XProxy) | Host serwera proxy: w jednym procesie obsługuje jednocześnie przekierowanie portów NAT oraz proxy HTTP w trybie forward i reverse, można go zainstalować jako usługę systemową, a obsługa obejmuje przeładowywanie konfiguracji na gorąco i NativeAOT. | — |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | Gotowa do użycia, samodzielnie hostowana platforma Git: obsługuje repozytoria publiczne i prywatne oraz dwupoziomowe uprawnienia zespołowe i indywidualne, a także wbudowane przeglądanie kodu, przeglądanie Blame i audyt operacji. | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | Instalator środowiska uruchomieniowego .NET uruchamiany z poziomu starszego hosta: automatycznie wybiera wersję LTS lub STS i instaluje ją w trybie cichym, obejmując stare wersje Windows i Linuksa. | — |
> Odznaki pokazują główny pakiet NuGet każdego projektu; OPC ma osobne odznaki dla pakietów UA i DA, a pakiety motywów, rozszerzeń i pakiety satelitarne są wymienione na ich stronach NuGet. Pozostałe komponenty niewymienione w tabeli (rozszerzenia Office, sterowniki różnych protokołów, skórki i inne) znajdują się w [organizacji NewLifeX](https://github.com/NewLifeX) i na [newlifex.com](https://newlifex.com).

## Zespół

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

Zespół NewLife, założony w 2002 roku, od ponad dwóch dekad koncentruje się na ekosystemie technologicznym .NET, IoT i AI, prowadzi blisko 100 projektów open source (w mapie ekosystemu ujęto 48 projektów głównych) i kieruje się zasadą „nauka nie ma starszeństwa — mistrzostwo budzi szacunek”.

Projekty open source obejmują branże energetyczną, logistyki i przesyłek ekspresowych, ochrony zdrowia, elektroniki samochodowej, sterowania przemysłowego, edukacji, transgranicznego handlu elektronicznego, zarządzania przedsiębiorstwami, internetową, big data oraz krajowego ekosystemu informatycznego Xinchuang. Dla tych branż dostarczamy zintegrowane rozwiązania sprzętowo-programowe.

Komponenty open source zostały pobrane z NuGet <!--nuget-total:start-->6.97M<!--nuget-total:end--> razy (w całym ekosystemie, stan na 2026-12).

Strona internetowa: https://newlifex.com · Organizacja open source: https://github.com/NewLifeX · NuGet: https://www.nuget.org/profiles/newlife

<details>
<summary>Oficjalne konto WeChat: 智能大石头 (zeskanuj, aby obserwować)</summary>

![智能大石头](https://newlifex.com/stone.jpg)

</details>

## Licencja

[Licencja MIT](LICENSE)

Zgłoszenia (Issues) i Pull Requesty są mile widziane.

- GitHub: https://github.com/NewLifeX/NewLife.AI
- Strona internetowa: https://newlifex.com
- Grupa QQ: 1600800
