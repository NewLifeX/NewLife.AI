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

## Mapa ekosystemu

NewLife to warstwowy ekosystem niezależnie wersjonowanych projektów open source. Poniższa mapa jest udostępniana dosłownie w każdym repozytorium NewLife; każdy projekt zawiera link do swojego repozytorium i głównego pakietu NuGet.

| Projekt | Co robi | Pobrania |
| --- | --- | --- |
| **Fundament** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | Rejestrowanie logów, konfiguracja, pamięć podręczna, obsługa sieci, serializacja, harmonogram zadań i śledzenie APM. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | Oprogramowanie pośredniczące do danych: pojedyncze tabele w skali dziesiątek miliardów wierszy, automatyczne fragmentowanie, rozdzielenie odczytu i zapisu, ponad 10 baz danych. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | Wydajna biblioteka sieciowa: 1,77 mln pps / 14,5 Gbps na jednej maszynie (TCP 1KB, 2026-10), 4 mln długotrwałych połączeń TCP. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | Komunikacja protokołami i framework RPC dla aplikacji klient/serwer oraz urządzeń IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | Instaluje aplikacje .NET jako demony systemowe: usługi Windows i systemd w Linuksie. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | Szablony projektów `dotnet new` dla projektów konsolowych, web, API, usług, danych i IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **Dane i komunikacja** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | Klient Redis z opóźnieniem w mikrosekundach, milionami operacji na sekundę i wbudowanymi kolejkami komunikatów. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | W pełni zarządzany klient RocketMQ dla Apache RocketMQ i Alibaba Cloud Message Queue. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | Klient i serwer MQTT, w tym łączność z Alibaba Cloud IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | Hybrydowa baza danych w C#: wbudowana lub sieciowa, relacyjna, szeregów czasowych, kolejka komunikatów i KV w jednym. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | Sterownik MySql i warstwa pomocnicza zbudowana na stosie danych NewLife. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | W pełni zarządzany sterownik ADO.NET do TDengine z transportem REST, WebSocket i natywnym RPC, bez zależności natywnych. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | Czysty sterownik ADO.NET Presto/Trino w C# bez zależności innych firm, z integracją z ORM XCode. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **Web i systemy rozproszone** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | Framework do szybkiego budowania platform administracyjnych: uprawnienia, SSO, serwer OAuth i szkielet CRUD. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | Rozdzielony przykład frontendu dla Cube: backend WebAPI z dokumentacją Swagger oraz klienci React, Vue i Blazor. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | Rozproszona platforma usług: zarządzanie węzłami, APM, centrum konfiguracji, rejestr usług i centrum wydań. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | Platforma do rozproszonych zadań i planowania danych w czasie rzeczywistym z fragmentowaniem, ponowieniami i uzupełnianiem zaległości. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **AI i wizja** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | Ujednolicony klient dla 46 dostawców LLM oraz ChatAI — gotowa do uruchomienia aplikacja czatu webowego. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | W pełni zarządzany fundament przetwarzania obrazu: model pikseli, kontrakty kodeków, rysowanie i metadane bez zależności natywnych. | — |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | Algorytmy wizji komputerowej: OCR, kody kreskowe, wykrywanie obiektów i rozpoznawanie twarzy na bazie NewLife.Imaging. | — |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | Uczenie maszynowe na danych tabelarycznych dla .NET: zamień tabele baz danych i arkusze Excel w gotowe do wdrożenia modele prognozowania i klasyfikacji. | — |
| **Przemysł i IoT** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | Standardowa biblioteka IoT definiująca kontrakty protokołów i abstrakcje urządzeń. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | Implementacja Modbus TCP/RTU/ASCII na bazie NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | Protokół sterowników Siemens PLC na bazie NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | Protokół sterowników Omron PLC na bazie NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | Protokół sterowników Mitsubishi Melsec PLC na bazie NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | Sterownik komunikacji ze sterownikami Schneider zbudowany na Modbus TCP. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | Klient OPC do dostępu do danych przemysłowych. | — |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | Stos protokołów automatyki budynkowej BACnet. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | Protokół LoRaWAN o małym zużyciu energii do łączności IoT na duże odległości. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | Lekka platforma IoT open source z zarządzaniem bramami i urządzeniami. | — |
| **Telematyka pojazdów** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | Protokół pozycjonowania pojazdów JT/T 808: ponad 70 typów treści komunikatów, wersje 2011/2013/2019. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | Protokół platforma-platforma JT/T 809 dla organów transportu. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | Wideo pokładowe JT/T 1078: parsowanie RTP, remuksowanie do FLV/fMP4 i transmisja strumieniowa na żywo. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **Komponenty domenowe** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | Jeden pakiet dla Excel, Word, PPT, PDF i ponad 15 formatów dokumentów. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | Wieloplatformowe audio: kodeki, wejście/wyjście urządzeń, DSP, kontenery i strumieniowanie. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | Kodeki wideo, formaty kontenerów, przetwarzanie klatek i strumieniowanie. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | Ujednolicony interfejs dla Baidu, AMap, Tencent i Tianditu z geokodowaniem i konwersją współrzędnych. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | Geolokalizacja IPv4 z bazą danych offline mapowaną w pamięci i zapasowym interfejsem API online. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | Biblioteka rozpoznawania chińskich świąt i dni roboczych wyrównawczych z wbudowanymi danymi rocznymi i obsługą świąt księżycowych, w pełni offline. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **Narzędzia i produkty** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | Zestaw narzędzi dla programistów: sieć, port szeregowy, kryptografia, wyrażenia regularne, Modbus i MQTT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | Rozszerzenia testów jednostkowych: klasy bazowe testów, testy sterowane danymi i pomocniki wstrzykiwania zależności. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | Samodzielnie hostowany system zarządzania kodem źródłowym Git. | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | Automatycznie instaluje pasujące środowisko uruchomieniowe .NET, gdy zostanie uruchomiony ze starszego hosta. | — |

> Odznaki pokazują główny pakiet każdego projektu; pakiety motywów, rozszerzeń i satelitarne są wymienione na ich stronach NuGet. Ponad 30 pakietów niewymienionych tutaj (FTP, rozszerzenia Office, sterowniki protokołów i inne) jest dostępnych w [organizacji NewLifeX](https://github.com/NewLifeX) i na [newlifex.com](https://newlifex.com).

## Zespół

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

Zespół NewLife, założony w 2002 roku, od ponad dwóch dekad działa w ekosystemie .NET i IoT, utrzymuje blisko 100 projektów open source (44 z nich to projekty kluczowe dla tej mapy) i dostarcza zintegrowane rozwiązania sprzętowo-programowe dla branż energetycznej, logistycznej, ochrony zdrowia, sterowania przemysłowego i internetowej. Kierujemy się motto „nauka nie ma starszeństwa — mistrzostwo budzi szacunek”.

Komponenty open source zostały pobrane z NuGet <!--nuget-total:start-->6.48M<!--nuget-total:end--> razy (w całym ekosystemie, stan na 2026-10).

Strona internetowa: https://newlifex.com · Organizacja open source: https://github.com/NewLifeX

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

## Powiązane projekty

- [NewLife.Core](https://github.com/NewLifeX/X) — biblioteka podstawowa .NET
- [XCode](https://github.com/NewLifeX/X) — framework danych ORM
- [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) — platforma szybkiego rozwoju
