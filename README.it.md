# NewLife.AI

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
- **Kernel di chat completo**: pipeline a tre fasi di `IChatHandler` (OnBefore → Execute → OnAfter), handler integrati (attivazione delle competenze / iniezione della memoria / persistenza / tracciamento dell'utilizzo / generazione del titolo), `IChatFilter` collegabile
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

### Aggiunta di un nuovo IChatHandler

Inietta logica personalizzata prima (OnBefore) o dopo (OnAfter) la chat, ad esempio iniezione di contesto, auditing o logging:

```csharp
[ChatHandlerOrder(150)]
public class CurrentTimeHandler : ChatHandlerBase
{
    public override Task OnBefore(IChatContext context, CancellationToken cancellationToken)
    {
        context.ContextMessages.Insert(0,
            new ChatMessage { Role = "system", Content = $"Ora corrente: {DateTime.Now:yyyy-MM-dd HH:mm}" });
        return Task.CompletedTask;
    }
}

// Registrazione DI: MessageFlow ordina automaticamente in base a ChatHandlerOrderAttribute
services.AddSingleton<IChatHandler, CurrentTimeHandler>();
```

---

## Documentazione

| Documento | Descrizione |
|----------|-------------|
| [Specifica dei requisiti](Doc/需求规格说明.md) | Obiettivi del prodotto, elenco delle funzionalità, requisiti non funzionali |
| [Progettazione dell'architettura](Doc/架构设计.md) | Architettura a quattro livelli, dettagli di progettazione dei moduli |
| [Framework di orchestrazione AI](Doc/AI编排框架需求.md) | Progettazione di strumenti / agenti / planner |
| [Requisiti del gateway API](Doc/API网关需求.md) | Dettagli di adattamento dei protocolli del gateway |
| [Architettura MCP](Doc/MCP架构.md) | Progettazione di client e server MCP |
| [Gestione delle competenze](Doc/技能管理需求.md) | Progettazione dettagliata del sistema di competenze |
| [Sistema di autoapprendimento](Doc/自学习系统需求.md) | Analisi delle conversazioni + estrazione della memoria |
| [Flusso di persistenza dei dati di chat](Doc/对话数据保存流程.md) | Processo dettagliato di MessageFlow |
| [Compatibilità AOT](Doc/AOT兼容性分析.md) | Confini del supporto NativeAOT, matrice smoke e copertura di piattaforme e architetture |
| [Localizzazione di runtime](Doc/多语言本地化.md) | 31 lingue di runtime, tabelle di localizzazione e flusso di contribuzione |
| [Elenco delle funzionalità](Doc/功能清单.md) | Inventario completo delle funzionalità |

---

## Mappa dell'ecosistema

NewLife è un ecosistema a livelli di progetti open source con versioni indipendenti. La mappa seguente è condivisa testualmente da ogni repository NewLife; ogni progetto rimanda al proprio repository e al pacchetto NuGet principale.

| Progetto | Funzione | Download |
| --- | --- | --- |
| **Fondamenta** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | Logging, configurazione, caching, rete, serializzazione, pianificazione e tracciamento APM. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | Middleware dati: tabelle singole su scala di decine di miliardi di righe, sharding automatico, separazione lettura/scrittura, oltre 10 database. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | Libreria di rete ad alte prestazioni: 1,77 M pps / 14,5 Gbps su una singola macchina (TCP 1KB, 2026-10), 4 M connessioni TCP persistenti. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | Comunicazione di protocollo e framework RPC per applicazioni client/server e dispositivi IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | Installa applicazioni .NET come servizi di sistema operativo: servizi Windows e systemd di Linux. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | Modelli di progetto `dotnet new` per console, web, API, servizi, dati e IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **Dati e messaggistica** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | Client Redis con latenza in microsecondi, milioni di operazioni al secondo e code di messaggi integrate. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | Client RocketMQ interamente gestito per Apache RocketMQ e Alibaba Cloud Message Queue. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | Client e server MQTT, inclusa la connettività IoT di Alibaba Cloud. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | Database ibrido in C#: embedded o in rete, relazionale, serie temporali, coda di messaggi e KV in un unico prodotto. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | Driver MySql e livello di supporto basati sullo stack dati NewLife. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | Driver ADO.NET TDengine interamente gestito con trasporti REST, WebSocket e RPC nativo, senza dipendenze native. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | Driver ADO.NET Presto/Trino in puro C# senza dipendenze di terze parti e con integrazione dell'ORM XCode. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **Web e distribuzione** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | Framework rapido per piattaforme di amministrazione: permessi, SSO, server OAuth e scaffolding CRUD. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | Esempio front-end disaccoppiato per Cube: back-end WebAPI con Swagger e client React, Vue e Blazor. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | Piattaforma di servizi distribuiti: gestione dei nodi, APM, centro di configurazione, registry e centro di rilascio. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | Piattaforma di scheduling per attività distribuite e dati in tempo reale con sharding, nuovi tentativi e backfill. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **IA e visione** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | Client unificato per 46 provider LLM, più ChatAI, un'applicazione web di chat pronta all'uso. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | Base di imaging interamente gestita: modello di pixel, contratti dei codec, disegno e metadati senza alcuna dipendenza nativa. | — |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | Algoritmi di visione: OCR, codici a barre, rilevamento di oggetti e riconoscimento facciale su NewLife.Imaging. | — |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | Machine learning tabellare per .NET: trasforma tabelle di database e fogli Excel in modelli di previsione e classificazione distribuibili. | — |
| **Industriale e IoT** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | Libreria standard IoT che definisce contratti di protocollo e astrazioni dei dispositivi. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | Implementazione Modbus TCP/RTU/ASCII su NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | Protocollo per PLC Siemens su NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | Protocollo per PLC Omron su NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | Protocollo per PLC Mitsubishi Melsec su NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | Driver di comunicazione per PLC Schneider basato su Modbus TCP. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | Client OPC per l'accesso ai dati industriali. | — |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | Stack del protocollo BACnet per l'automazione degli edifici. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | Protocollo LoRaWAN a basso consumo per connettività IoT a lungo raggio. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | Piattaforma IoT open source leggera con gestione di gateway e dispositivi. | — |
| **Telematica veicolare** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | Protocollo di posizionamento veicolare JT/T 808: oltre 70 corpi di messaggio, 2011/2013/2019. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | Protocollo piattaforma-piattaforma JT/T 809 per le autorità dei trasporti. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | Video a bordo veicolo JT/T 1078: parsing RTP, remuxing FLV/fMP4 e streaming live. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **Componenti di dominio** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | Un unico pacchetto per Excel, Word, PPT, PDF e oltre 15 formati di documento. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | Audio multipiattaforma: codec, I/O dei dispositivi, DSP, container e streaming. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | Codec video, formati di container, elaborazione dei frame e streaming. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | Interfaccia unificata per Baidu, AMap, Tencent e Tianditu con geocodifica e conversione di coordinate. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | Geolocalizzazione IPv4 con database offline mappato in memoria e fallback su API online. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | Libreria per l'identificazione delle festività cinesi e dei giorni lavorativi compensati, con dati annuali integrati e supporto alle festività lunari, completamente offline. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **Strumenti e prodotti** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | Cassetta degli attrezzi per sviluppatori: rete, porta seriale, crittografia, regex, Modbus e MQTT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | Estensioni per gli unit test: classi base di test, test basati su dati e supporto alla dependency injection. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | Sistema di gestione del codice sorgente Git ospitato autonomamente. | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | Installa automaticamente il runtime .NET corrispondente quando viene avviato da un host meno recente. | — |

> I badge mostrano il pacchetto principale di ogni progetto; i pacchetti di tema, estensione e satellite sono elencati nelle rispettive pagine NuGet. Gli oltre 30 pacchetti non elencati qui (FTP, estensioni Office, driver di protocollo e altro) sono disponibili nell'[organizzazione NewLifeX](https://github.com/NewLifeX) e su [newlifex.com](https://newlifex.com).

## Team

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

Fondato nel 2002, il team NewLife si occupa da più di due decenni dell'ecosistema .NET e IoT, mantiene quasi 100 progetti open source (44 dei quali sono il nucleo di questa mappa) e offre soluzioni integrate hardware e software per i settori energia, logistica, sanità, controllo industriale e internet. Il nostro motto è "l'apprendimento non ha anzianità — la padronanza conquista il rispetto".

I componenti open source sono stati scaricati <!--nuget-total:start-->6.48M<!--nuget-total:end--> volte da NuGet (a livello di ecosistema, al 2026-10).

Sito web: https://newlifex.com · Organizzazione open source: https://github.com/NewLifeX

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

## Progetti correlati

- [NewLife.Core](https://github.com/NewLifeX/X) — Libreria di base .NET
- [XCode](https://github.com/NewLifeX/X) — Framework ORM per i dati
- [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) — Piattaforma di sviluppo rapido
