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
🌐 [English](README.md) | [简体中文](README.zh-CN.md) | [繁體中文](README.zh-TW.md) | [Español](README.es.md) | [Deutsch](README.de.md) | [日本語](README.ja.md) | [Français](README.fr.md) | [Português](README.pt.md) | [Русский](README.ru.md) | [Nederlands](README.nl.md) | [Polski](README.pl.md) | [Türkçe](README.tr.md) | [Bahasa Indonesia](README.id.md) | [فارسی](README.fa.md) | [한국어](README.ko.md) | [Tiếng Việt](README.vi.md) | [العربية](README.ar.md) | [ไทย](README.th.md) | [Bahasa Melayu](README.ms.md)
<!-- lang:end -->

> ⚠️ Questa traduzione potrebbe essere arretrata; fa fede il [English README](README.md).

## Introduzione

**NewLife.AI** è una libreria di base open source per l'IA nell'ecosistema .NET, che fornisce un'interfaccia unificata `IChatClient` per **46 provider LLM principali**. Include function calling, protocollo MCP, output in streaming e supporto multimodale, oltre a capacità multi-agente, e può essere integrata come pacchetto NuGet in qualsiasi progetto .NET (`net45 → net11.0`, compatibile con NativeAOT).

La libreria supporta **31 lingue di runtime** (messaggi sorgente in inglese con fallback automatico) e si rivolge a Windows, Linux, macOS, Android e iOS su x64 / x86 / arm64 / arm / loongarch64 / riscv64 / s390x.

**NewLife.ChatAI** è un'applicazione web di chat completa costruita su NewLife.AI (ASP.NET Core), che offre un frontend multi-modello pronto all'uso, un gateway AI unificato e l'evoluzione automatica della memoria. Può essere distribuita in modo autonomo o integrata nei progetti ASP.NET Core esistenti tramite NuGet.

---

## Funzionalità principali

- **Compatibile con NativeAOT**: `IsAotCompatible` su net8.0/net10.0/net11.0, matrice smoke NativeAOT con 41 scenari su Windows / Linux / macOS e x64 / arm64 / loongarch64
- **31 lingue di runtime**: messaggi sorgente in inglese con tabelle di localizzazione compilate; le traduzioni mancanti ricadono sull'inglese e non serve modificare il codice per aggiungere nuove lingue
- **46 provider AI, 6 protocolli**: OpenAI / Anthropic / Gemini / Tongyi DashScope / Ollama / AWS Bedrock — cambio con una sola riga di codice
- **Interfaccia unificata `IChatClient`**: allineata alla specifica MEAI — turno singolo, streaming, function calling e multimodale con un'unica API
- **Function calling (strumenti)**: l'attributo `[ToolDescription]` genera automaticamente lo schema JSON; ciclo multi-turno di `ToolChatClient`; strumenti integrati per ricerca / meteo / traduzione / web scraping / geolocalizzazione IP
- **Supporto MCP bidirezionale**: il client si connette a server MCP esterni (stdio / HTTP SSE); il server espone gli strumenti locali come servizi MCP standard
- **Turn & Step Runtime**: `TurnRun` / `ITurnHost` for turn events and continuation, `TurnProfile` with ten narrow plugin slots, and `ToolStepLoop` with per-step `IStepRequestPolicy` shaping; legacy `IChatHandler` / `IChatFilter` APIs are removed
- **Evoluzione della memoria utente**: estrae automaticamente dalle conversazioni 10 categorie di memorie strutturate — più si chatta, meglio comprende l'utente
- **Gateway AI unificato**: compatibile con i protocolli OpenAI / Anthropic / Gemini; adattamento automatico snake_case/camelCase; multi-tenancy tramite AppKey; retry con backoff esponenziale sugli errori 429 a monte
- **Sistema di competenze**: riuso di prompt Markdown, riferimenti ricorsivi con `@`, attivazione automatica tramite parole chiave
- **Multi-agente**: `ConversableAgent` / `GroupChat` / `ParallelGroupChat` / `FunctionCallingPlanner`
- **Frontend web React 19**: streaming SSE + preset di chat + anteprima in tempo reale degli Artifact (HTML/SVG/Mermaid) + diramazione delle conversazioni + visualizzazione delle chiamate agli strumenti + tempi di reasoning + multimodale
- **Livello di evoluzione della conoscenza**: distilla automaticamente conoscenza dalle conversazioni e costruisce una base di conoscenza ricercabile con navigazione TOC e ricerca semantica vettoriale
- **Sintesi vocale TTS**: supporto a DashScope TTS e CosyVoice V3.5; sintesi vocale in streaming; API TTS dedicata per il frontend
- **Embedding / ricerca vettoriale**: HashTextEmbedder v2 e archivio vettoriale integrati; vettorializzazione dei documenti della base di conoscenza e ricerca semantica
- **Potenziamento multi-agente**: nuovi ReflectionAgent e ReviewAgent; scomposizione di attività complesse con aggregazione parallela dei sotto-agenti
- **Checkpoint human-in-the-loop**: selezione umana in tempo reale tra più percorsi proposti dall'IA; checkpoint decisionali con gruppi di domande
- **Potenziamento delle chiamate agli strumenti**: propagazione del contesto tramite ToolCallContext; circuit breaker per i provider di strumenti; filtro di visibilità degli strumenti per sessione; errori strutturati con sistema di permessi a tre livelli
- **Evoluzione della memoria**: servizio di consolidamento della memoria con deduplicazione/unione/scadenza; la memoria di apprendimento estrae automaticamente conoscenza strutturata dalle conversazioni

---

## Provider AI supportati

46 provider: **9 client di protocollo indipendenti + 37 adattatori compatibili con OpenAI**.

### Implementazioni di protocollo indipendenti (9)

| Provider | Protocollo | Funzionalità |
|----------|----------|----------|
| OpenAI | ChatCompletions / Responses | Vision / Function Calling / Generazione di immagini / Reasoning o3 |
| DeepSeek | DeepSeek API | reasoning_content / parametri esclusivi di DeepSeek v4 |
| Anthropic | Messages | Claude 3.5 / Claude 4 |
| Google | Gemini | Gemini 1.5 / 2.0 / 2.5 |
| Alibaba Cloud | DashScope | qwen-plus / qwen-max / Omni multimodale / Files API |
| Azure AI | Azure OpenAI | URL con nome di deployment + api-key |
| Ollama | Ollama API | llama / deepseek / qwen locali |
| AWS Bedrock | Firma SigV4 | Claude / Llama / Titan / Mistral |
| NewLifeAI | Proxy a cascata | Aggregazione multi-provider |
| (Altri) | Compatibile OpenAI | 37 piattaforme compatibili |

### Famiglia compatibile con OpenAI (37)

Doubao (Volcano Engine), Zhipu Qingyan (GLM), Wenxin Yiyan, Moonshot (Kimi), MiniMax, StepFun, Baichuan, iFlytek Spark, 01.AI, Mistral, Perplexity, Cohere, Together AI, Fireworks, OpenRouter, SiliconCloud, DeepInfra, Groq, Cerebras, Hyperbolic, Nebius, Novita, Lepton, 302.AI, xAI (Grok)… e altre piattaforme compatibili con OpenAI.

Tutti i provider sono dichiarati tramite l'attributo `[AiClient]`; `AiClientRegistry` esegue la scansione e la registrazione automatica all'avvio: nessuna configurazione necessaria per i nuovi provider.

---

## Avvio rapido

### 1. Solo AI SDK

```bash
dotnet add package NewLife.AI
```

```csharp
using NewLife.AI.Clients;

// Chat a turno singolo
using var client = new DashScopeChatClient("your-api-key", "qwen-plus");
var reply = await client.ChatAsync("Spiega i modelli linguistici di grandi dimensioni in tre frasi");
Console.WriteLine(reply);

// Messaggi multi-ruolo (array di tuple, senza costruire ChatMessage manualmente)
var reply2 = await client.ChatAsync([
    ("system", "Sei un assistente professionale per lo sviluppo in C#"),
    ("user", "Spiega la differenza tra ValueTask e Task"),
]);

// Output in streaming
await foreach (var chunk in client.GetStreamingResponseAsync([
    new ChatMessage { Role = "user", Content = "Scrivi una breve poesia sul codice" }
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
// Registrazione del servizio
builder.Services.AddDashScope("your-api-key", "qwen-plus");

// Coesistenza di più provider con chiavi
builder.Services.AddOpenAI("openai-key", serviceKey: "openai");
builder.Services.AddAnthropic("anthropic-key", serviceKey: "anthropic");

// Iniezione e utilizzo
public class MyService(IChatClient chatClient)
{
    public Task<String> ChatAsync(String question)
        => chatClient.ChatAsync(question);
}
```

### 3. Function calling (strumenti)

```csharp
public class MyTools
{
    /// <summary>Ottieni il meteo per una città specificata</summary>
    [ToolDescription("get_weather")]
    public async Task<String> GetWeatherAsync(
        [Description("Nome della città")] String city)
        => $"{city}: Soleggiato, 22 °C oggi";
}

// Registrazione degli strumenti
var registry = new ToolRegistry();
registry.AddTools<MyTools>(new MyTools());

// Aggiunta alla pipeline: ciclo automatico di chiamata multi-turno degli strumenti
var client = rawClient.AsBuilder()
    .UseTools(registry)
    .Build();

// Il modello chiama automaticamente get_weather("Beijing") e restituisce la risposta testuale finale
var reply = await client.ChatAsync("Che tempo fa oggi a Pechino?");
```

### 4. Ragionamento vincolato (pattern ReAct)

Quando l'IA tende a indovinare o a prendere scorciatoie sui problemi complessi, usa il **formato ReAct** nel system prompt per imporre un ragionamento passo dopo passo. `ToolChatClient` include un ciclo `while` (`MaxIterations = 10`): non serve scrivere un agente a mano. Combinalo con un system prompt ReAct per vincolare ulteriormente la direzione del ragionamento a ogni passo.

```csharp
// Pipeline UseTools: ToolChatClient ripete automaticamente finché il modello non smette di chiamare strumenti
var client = rawClient.AsBuilder()
    .UseTools(registry)
    .Build();

// System prompt ReAct: Thought → Action → Observation → Answer impone un ragionamento passo dopo passo
var reply = await client.ChatAsync([
    ("system",
        "Devi ragionare passo dopo passo nel seguente formato. Non saltare passaggi e non indovinare direttamente:\n" +
        "Thought: <analizza cosa occorre fare>\n" +
        "Action: <quale strumento chiamare e con quali parametri>\n" +
        "Observation: <analizza il risultato dello strumento>\n" +
        "(Ripeti Thought/Action/Observation finché non hai raccolto informazioni sufficienti)\n" +
        "Answer: <conclusione finale basata sulle osservazioni precedenti>\n\n" +
        "Regola: non fornire una Answer senza aver prima chiamato uno strumento."),
    ("user", "Il tempo a Pechino è adatto oggi allo sport all'aperto?"),
]);
```

### 5. Avvio dell'applicazione web di chat completa

```bash
git clone https://github.com/NewLifeX/NewLife.AI.git
cd NewLife.AI

# Compilazione del frontend (richiede Node.js + pnpm)
cd Web && pnpm install && pnpm build && cd ..

# Avvio
cd NewLife.ChatAI
dotnet run --framework net8.0
```

Apri `http://localhost:5000` nel browser: SQLite è la configurazione predefinita e tutto è pronto all'uso. Al primo avvio, configura le chiavi API dei provider tramite `/Admin`.

Puoi anche integrare `NewLife.ChatAI` in un progetto esistente tramite NuGet:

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

## Gateway API

NewLife.ChatAI include un gateway AI multi-protocollo integrato. I sistemi di terze parti possono integrarsi senza modifiche: tutti i percorsi passano attraverso l'iniezione della memoria e il potenziamento delle competenze.

| Protocollo | Percorso | Descrizione |
|----------|-------|-------------|
| OpenAI ChatCompletions | `POST /v1/chat/completions` | Streaming / non streaming / function calling / vision |
| OpenAI Responses | `POST /v1/responses` | Modelli di reasoning o3 / gpt-5 |
| Anthropic Messages | `POST /v1/messages` | Serie Claude |
| Google Gemini | `POST /v1/gemini/...` | Serie Gemini |
| Generazione di immagini | `POST /v1/images/generations` | Text-to-Image |
| Modifica di immagini | `POST /v1/images/edits` | Inpainting (multipart/form-data) |
| Scoperta dei modelli | `GET /v1/models` | Elenco dei modelli disponibili |

**Autenticazione**: `Authorization: Bearer sk-xxxx` (AppKey)

**Funzionalità**: retry con backoff esponenziale sugli errori 429 a monte (jitter casuale, fino a 5 tentativi); registrazione automatica dell'utilizzo dei token; statistiche su due dimensioni per AppKey + utente

---

## Estensione VS Code: NewLife AI Provider

Porta DeepSeek, Alibaba Cloud Bailian, Tencent Hunyuan, Volcengine Ark, SiliconFlow, Moonshot, Zhipu, un **gateway NewLife AI** (endpoint ChatAI compatibile OpenAI) e fino a 3 endpoint personalizzati compatibili OpenAI dentro **VS Code Chat / Copilot Chat**. Usa la tua chiave API, scegli i modelli da un selettore raggruppato e consulta **l'utilizzo per richiesta e il costo stimato** in una dashboard locale 鈥?nessun proxy, nessuna telemetria, le chiavi restano in `SecretStorage`.

- **Pi霉 provider, un solo selettore**: ogni provider 猫 un gruppo separato; i modelli condivisi (ad es. DeepSeek su pi霉 cloud) mostrano la loro origine.
- **Rilevamento automatico dei modelli**: `GET /models`, tre forme di risposta (OpenAI / array semplice / Ollama); i modelli sconosciuti sono contrassegnati come "parametri richiesti" invece di essere indovinati.
- **Registro per richiesta**: una riga JSONL per richiesta (per mese, per finestra); prima l'utilizzo reale, i dati mancanti sono mostrati come *sconosciuti*, non 0.
- **Tariffazione picco / fuori picco**: DeepSeek 猫 addebitato secondo le ore di punta di Pechino; fuori picco 猫 a met脿 prezzo e viene applicato al momento della richiesta.
- **Analisi delle sessioni**: legge l'archivio locale delle sessioni Copilot (solo lettura) per mostrare titoli reali delle sessioni, modifiche al codice (+/-/file) e livello di ragionamento; le richieste sono attribuite per id di sessione o finestra temporale.
- **Strumenti web DeepSeek**: `deepseek_web_search` / `deepseek_read_url` lato server opzionali per `deepseek-flash`.
- **Avvisi di budget**: i budget giornalieri/mensili avvisano all'80% / 100% senza bloccare le richieste.

![NewLife AI Provider usage dashboard](Doc/vscode-dashboard.en.png)

![Manage model providers](Doc/vscode-manage-models.en.png)

Installa dal Marketplace (**publisher `NewLife`, estensione `newlife-ai-provider`**) o tramite VSIX, poi esegui `NewLife AI: Manage Model Providers` dalla palette dei comandi. Richiede VS Code desktop 1.104+ con Copilot Chat. Per i dettagli vedi [il README dell'estensione](NewLife.AI.VSCode/README.en.md).

---

---

## Sviluppo di estensioni

### Aggiunta di un nuovo provider AI

Eredita da `OpenAIChatClient` e aggiungi l'attributo `[AiClient]`; `AiClientRegistry` esegue la scansione automatica all'avvio:

```csharp
[AiClient("MyAI", "Il mio servizio", "https://api.myai.com/v1",
    Description = "Servizio AI personalizzato")]
[AiClientModel("myai-latest", "MyAI Latest", Code = "MyAI",
    FunctionCalling = true, Vision = true)]
public class MyAiChatClient : OpenAIChatClient
{
    public MyAiChatClient() { }
    public MyAiChatClient(String apiKey, String? model = null, String? endpoint = null)
        : base(apiKey, model, endpoint) { }
}
```

### Aggiunta di un nuovo strumento

```csharp
public class MyTools
{
    /// <summary>Interroga l'ora corrente</summary>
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

## Documentazione

| Documento | Descrizione |
|----------|-------------|
| [Specifica dei requisiti](Doc/需求文档.md) | Obiettivi del prodotto, elenco delle funzionalità, requisiti non funzionali |
| [Progettazione dell'architettura](Doc/架构设计.md) | Architettura a quattro livelli, dettagli di progettazione dei moduli |
| [Framework di orchestrazione AI](Doc/AI编排框架需求.md) | Progettazione di strumenti / agenti / planner |
| [Requisiti del gateway API](Doc/API网关需求.md) | Dettagli di adattamento dei protocolli del gateway |
| [Architettura MCP](Doc/MCP架构.md) | Progettazione di client e server MCP |
| [Gestione delle competenze](Doc/技能管理需求.md) | Progettazione dettagliata del sistema di competenze |
| [Sistema di autoapprendimento](Doc/自学习系统需求.md) | Analisi delle conversazioni + estrazione della memoria |
| [Flusso di persistenza dei dati di chat](../Doc/新架构-核心数据流说明.md) | Processo dettagliato di MessageFlow |
| [Compatibilità AOT](Doc/AOT兼容性分析.md) | Confini del supporto NativeAOT, matrice smoke e copertura di piattaforme e architetture |
| [Localizzazione di runtime](Doc/多语言本地化.md) | 31 lingue di runtime, tabelle di localizzazione e flusso di contribuzione |
| [Elenco delle funzionalità](Doc/功能清单.md) | Inventario completo delle funzionalità |

---

## Progetti correlati

- [NewLife.Core](https://github.com/NewLifeX/X) — Libreria di base .NET
- [XCode](https://github.com/NewLifeX/X) — Framework ORM per i dati
- [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) — Piattaforma di sviluppo rapido

## Mappa dell'ecosistema

NewLife è un ecosistema organizzato per livelli di dipendenza: ogni progetto ha una versione e un rilascio indipendenti. La mappa seguente è riportata in modo identico in tutti i repository NewLife; ogni progetto rimanda al proprio repository e al pacchetto NuGet corrispondente.

| Progetto | Cosa fa | Download |
| --- | --- | --- |
| **Fondamenta** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | Libreria principale dell'ecosistema NewLife: offre in modo unificato logging, configurazione, caching, rete, serializzazione, pianificazione temporizzata e tracciamento APM, coniugando alte prestazioni e allocazioni ridotte. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | Middleware dati .NET ad alte prestazioni: grazie a cache a più livelli, sharding automatico di tabelle e database e query fortemente tipizzate, supporta tabelle singole da decine di miliardi di righe ed è compatibile con decine di database. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | Libreria .NET ad alte prestazioni per la comunicazione di rete: supporta TCP/UDP e il protocollo SRMP; misurata su una singola macchina a 1,77 milioni di pps con 4 milioni di connessioni TCP persistenti. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | Framework unificato .NET per la comunicazione remota: trasporta RPC, push in streaming, invio di comandi ai dispositivi e aggiornamenti automatici su SRMP, HTTP e WebSocket. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | Framework di servizi multipiattaforma per applicazioni .NET a esecuzione prolungata: installa il programma come servizio di sistema e offre in modo uniforme avvio, arresto, monitoraggio, riavvio e autoripristino. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | Insieme di modelli dotnet new per progetti NewLife: copre pannelli di amministrazione, WebApi, livello dati, attività in background, daemon di sistema e servizi di rete. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **Archiviazione dati e messaggistica** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | Client Redis .NET ad alte prestazioni: latenza nell'ordine dei microsecondi, pool di connessioni e code di messaggi integrati, con adattamento a Redis di Alibaba Cloud, Tencent Cloud e Huawei Cloud. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | Client RocketMQ .NET interamente gestito: supporta l'accesso con i protocolli Remoting e gRPC, ha zero dipendenze di terze parti ed è compatibile con Apache RocketMQ e diversi servizi di messaggistica cloud. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | Implementazione del protocollo MQTT senza dipendenze di terze parti: lo stesso pacchetto fornisce client e broker, copre le versioni dalla 3.1 alla 5.0 e include clustering, bridging e motore di regole. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | Database ibrido in puro C#: funziona sia in modalità embedded sia in rete e unisce in un unico motore dati relazionali, serie temporali, code di messaggi e archiviazione chiave-valore; per il backup e la migrazione basta copiare la cartella. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | Driver ADO.NET MySQL in puro C#, senza dipendenze di terze parti: aumenta il throughput con scritture batch pipeline e asincronia end-to-end, e supporta XCode ed EF. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | Driver ADO.NET TDengine in puro C#: sceglie automaticamente REST, WebSocket o RPC nativo in base all'indirizzo e i primi due non richiedono librerie dinamiche locali. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | Driver ADO.NET in puro C#, senza dipendenze di terze parti: un unico pacchetto è compatibile con PrestoDB e Trino, privilegia l'integrazione con XCode e supporta EF Core/EF6 in sola lettura. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **Web e sistemi distribuiti** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | Infrastruttura per lo sviluppo rapido di pannelli di amministrazione .NET: basta definire un'entità per ottenere un back-office con autorizzazioni utente e API standard, con SSO, server OAuth e supporto multi-tenant integrati. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.Vue](https://github.com/NewLifeX/NewLife.Cube/tree/master/NewLife.Cube.Vue) | Skin frontend Vue 3 + Element Plus per Cube: dopo aver definito controller e metadati dei campi nel backend si ottengono pagine CRUD subito utilizzabili, con supporto a override parziali e composizione micro-frontend. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.Vue?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.Vue) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | Skin frontend React 19 + Ant Design 6 per Cube: genera elenchi e form dai metadati dei campi del backend e, insieme a NewLife.Cube, basta aggiungere il pacchetto per ottenere un pannello di amministrazione completo. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | Piattaforma unica che raccoglie registrazione e discovery dei servizi, configurazione, monitoraggio, rilascio e gateway per applicazioni distribuite: per collegarsi bastano due righe di codice nell'applicazione e un agente installato su ogni nodo. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | Piattaforma di pianificazione distribuita di attività e calcolo dati in tempo reale in puro .NET: divide le attività grandi in shard paralleli e ritenta automaticamente in caso di errore; al business basta scrivere un Handler. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **IA, interfacce e visione** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | Libreria AI open source per .NET: connette 47 fornitori di servizi di modelli tramite l'interfaccia unificata IChatClient e offre chiamate a funzioni, MCP, multimodalità e capacità multi-agente. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [ChatAI](https://github.com/NewLifeX/NewLife.AI/tree/master/NewLife.ChatAI) | Sistema di chat web standard open source e gateway AI basato su NewLife.AI: offre conversazioni con più modelli, gestione delle competenze e dell'utilizzo, e può essere distribuito in autonomia o incorporato in ASP.NET Core. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.ChatAI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.ChatAI) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | Libreria di imaging .NET interamente gestita: esegue decodifica e codifica in più formati, elaborazione dei pixel e rendering 2D senza componenti grafiche di sistema e supporta NativeAOT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Imaging?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Imaging) |
| [NewLife.UI](https://github.com/NewLifeX/NewLife.UI) | Framework di interfaccia multipiattaforma per HMI industriali, pannelli di monitoraggio e ambienti di ufficio basati su tecnologie informatiche domestiche cinesi: fornisce in modalità interamente gestita albero dell'interfaccia, layout, stili e routing degli input, con bridge nativi privilegiati e disegno personalizzato come fallback. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UI) |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | Libreria di comprensione visiva per .NET: trasforma i pixel in testo, codici a barre, oggetti e volti, risultati ricercabili e utili alle decisioni, con motori di riconoscimento sostituibili. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Vision?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Vision) |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | Libreria di machine learning per dati tabellari e di flusso per .NET: con quattro passaggi (acquisizione, addestramento, salvataggio e previsione) trasforma le tabelle aziendali in modelli distribuibili e riutilizza tramite ONNX i risultati di addestramenti esterni. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.ML?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.ML) |
| **Industriale e IoT** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | Libreria standard per l'IoT: definisce interfacce dei driver, modelli dei dispositivi e contratti di trasporto uniformi, separa la piattaforma IoT dai driver hardware e fornisce driver comuni per seriale, TCP, HTTP e altro. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | Libreria del protocollo Modbus per l'industria: offre sia master sia slave, copre 19 codici funzione e i trasporti TCP/UDP/RTU/ASCII e supporta l'acquisizione in batch con fusione degli indirizzi contigui. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | Libreria per il protocollo Siemens S7: accede in modalità interamente gestita alle serie da S7-200 a S7-1500, legge e scrive aree DB e ingressi/uscite, include un simulatore PLC e può essere usata come driver standard per IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | Libreria per i protocolli PLC Omron: copre i modelli Ethernet e seriali con FINS/TCP, FINS/UDP e HostLink e, senza dipendenze di terze parti, legge e scrive aree di memoria e monitora i dispositivi. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | Libreria di comunicazione per PLC Mitsubishi: copre le serie FX, Q, iQ-R e altre con FxLinks seriale e frame Ethernet MC e SLMP; è interamente gestita e non dipende da librerie con licenza commerciale. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | Driver di comunicazione per PLC Schneider: basato su Modbus TCP, interpreta indirizzi nativi come %MW, %M, %I e %QW e nasconde i dettagli del protocollo dietro letture e scritture per tag e conversioni automatiche di tipo. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | Driver per i protocolli OPC UA e OPC DA: unifica i due tipi di server OPC in un'interfaccia IoT di lettura e scrittura per punti, restituisce risultati con codice di qualità e timestamp ed è pensato per il controllo di processo e l'acquisizione in ambito manifatturiero. | [![OPC UA](https://img.shields.io/nuget/dt/NewLife.OpcUa?style=flat-square&logo=nuget&label=OPC%20UA)](https://www.nuget.org/packages/NewLife.OpcUa) [![OPC DA](https://img.shields.io/nuget/dt/NewLife.OpcDa?style=flat-square&logo=nuget&label=OPC%20DA)](https://www.nuget.org/packages/NewLife.OpcDa) |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | Stack del protocollo BACnet/IP per l'automazione degli edifici: implementa in modalità interamente gestita individuazione dei dispositivi, lettura e scrittura di proprietà, sottoscrizioni COV e gestione degli allarmi; dispone di client e server e può funzionare come driver per piattaforme IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | Stack completo di network server e application server LoRaWAN: in puro C# si collega ai gateway Semtech e gestisce l'ingresso in rete OTAA/ABP, la pianificazione downlink Class A/C e la persistenza dei dati. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | Piattaforma IoT leggera e gateway di edge: sul lato sud raccoglie i dati dai dispositivi tramite i driver NewLife.IoT, mentre sul lato nord li inoltra via HTTP/MQTT e distribuisce i comandi; può servire da base per piattaforme personalizzate. | — |
| **Telematica veicolare** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | Catena completa per la localizzazione e il monitoraggio dei veicoli con JT/T 808: copre le tre edizioni 2011/2013/2019 del protocollo e oltre 70 corpi di messaggio, con gateway TCP, gestione Web e servizi di consumo dei dati. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | Protocollo di interconnessione tra piattaforme JT/T 809: fornisce client e server per le piattaforme di vigilanza dei trasporti di livello superiore e subordinato, supporta la cifratura del collegamento e copre i messaggi delle tre edizioni 2011/2013/2019. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | Protocollo per il video a bordo veicolo JT/T 1078: analizza RTP e lo rimultiplexa in FLV/fMP4, offre accesso TCP/UDP, streaming live e riproduzione delle registrazioni via HTTP/WebSocket. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **Componenti di dominio** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | Libreria open source per documenti d'ufficio .NET: legge e scrive in modo unificato Excel, Word, PPT, PDF e altri formati senza alcuna dipendenza esterna e, per l'editing assistito dall'IA, offre snapshot strutturali e patch basate su punti di ancoraggio. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | Libreria di elaborazione audio multipiattaforma per .NET: privilegia implementazioni interamente gestite per codec, DSP, pre-elaborazione vocale e lettura/scrittura di contenitori, con catene di segnale liberamente componibili. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | Libreria video .NET per il monitoraggio IoT e lo streaming in tempo reale: organizza codec, contenitori e pubblicazione di flussi tramite API a livello di frame, coprendo scenari come ONVIF e GB/T 28181. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | Unifica con un'unica interfaccia IMap i servizi geografici di Baidu, AMap, Tencent e Tianditu: include conversione bidirezionale delle coordinate e protezione tramite circuit breaker su più chiavi, così cambiare fornitore non richiede modifiche al codice. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | Libreria server di geolocalizzazione IPv4: offline esegue ricerche binarie su una mappa in memoria senza caricare l'intera tabella; online è opzionale e prevede una cache; i file dei dati si aggiornano automaticamente. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | Libreria offline di festività cinesi per presenze, pianificazione dei turni e fatturazione: include i calendari storici di festività e giornate lavorative compensate, può calcolare quelli degli anni futuri e comprende il calendario lunare e i ventiquattro termini solari. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **Strumenti e prodotti** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | Cassetta degli attrezzi offline multipiattaforma per sviluppatori e operatori: riunisce generazione di codice, debug di rete e dispositivi industriali, cifratura e decifratura, espressioni regolari ed elaborazione di testo. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | Libreria per il controllo dell'ordine di esecuzione dei test xUnit: consente di eseguirli nell'ordine del codice sorgente o di assegnare priorità con l'attributo TestOrder, così i casi che dipendono da un ordine preciso vengono eseguiti come previsto. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [XProxy](https://github.com/NewLifeX/XProxy) | Host di server proxy: in un unico processo ospita port forwarding NAT, proxy HTTP forward e reverse, può essere installato come servizio di sistema e supporta l'aggiornamento a caldo della configurazione e NativeAOT. | — |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | Piattaforma Git self-hosted pronta all'uso: supporta repository pubblici e privati e autorizzazioni a due livelli, per team e singoli utenti; include navigazione del codice, revisione Blame e audit delle operazioni. | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | Programma di installazione del runtime .NET avviabile da host meno recenti: sceglie automaticamente la versione LTS/STS in base al sistema e la installa in modo silenzioso, coprendo sistemi Windows e Linux obsoleti. | — |

> I badge mostrano il pacchetto NuGet principale di ciascun progetto; per OPC sono mostrati affiancati i pacchetti UA e DA, mentre gli altri pacchetti di tema, estensione e satellite sono elencati nelle rispettive pagine NuGet. Gli altri componenti non elencati nella tabella (estensioni Office, driver di protocollo, skin e altro) sono disponibili nell'[organizzazione NewLifeX](https://github.com/NewLifeX) e su [newlifex.com](https://newlifex.com).

## Team

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

Fondato nel 2002, il team NewLife si concentra da oltre due decenni sull'ecosistema tecnologico .NET, IoT e AI, guida quasi 100 progetti open source (48 dei quali sono i progetti principali raccolti nella mappa dell'ecosistema) e ha come motto «l'apprendimento non ha anzianità — la padronanza conquista il rispetto».

I progetti open source coprono energia, logistica e consegne, sanità, elettronica automobilistica, controllo industriale, istruzione, commercio elettronico transfrontaliero, gestione aziendale, internet, big data e tecnologie informatiche domestiche cinesi, offrendo a questi settori soluzioni integrate di hardware e software.

I componenti open source sono stati scaricati <!--nuget-total:start-->6.97M<!--nuget-total:end--> volte da NuGet (a livello di intero ecosistema, al 2026-12).

Sito web: https://newlifex.com · Organizzazione open source: https://github.com/NewLifeX · NuGet: https://www.nuget.org/profiles/newlife

<details>
<summary>Account ufficiale WeChat: 智能大石头 (scansiona per seguire)</summary>

![智能大石头](https://newlifex.com/stone.jpg)

</details>

## Licenza

[Licenza MIT](LICENSE)

Le issue e le pull request sono benvenute.

- GitHub: https://github.com/NewLifeX/NewLife.AI
- Sito web: https://newlifex.com
- Gruppo QQ: 1600800
