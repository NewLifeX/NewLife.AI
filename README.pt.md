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
🌐 [English](README.md) | [简体中文](README.zh-CN.md) | [繁體中文](README.zh-TW.md) | [Español](README.es.md) | [Deutsch](README.de.md) | [日本語](README.ja.md) | [Français](README.fr.md) | [Русский](README.ru.md) | [Italiano](README.it.md) | [Nederlands](README.nl.md) | [Polski](README.pl.md) | [Türkçe](README.tr.md) | [Bahasa Indonesia](README.id.md) | [فارسی](README.fa.md) | [한국어](README.ko.md) | [Tiếng Việt](README.vi.md) | [العربية](README.ar.md) | [ไทย](README.th.md) | [Bahasa Melayu](README.ms.md)
<!-- lang:end -->

> ⚠️ Esta tradução pode estar desatualizada; a referência é o [English README](README.md).

## Introdução

**NewLife.AI** é uma **biblioteca de IA de código aberto** para o ecossistema .NET, fornecendo uma interface unificada `IChatClient` que encapsula **46 provedores principais de LLM**. Inclui chamadas de função integradas, protocolo MCP, saída em streaming, suporte multimodal, capacidades multiagente, e pode ser incorporada como pacote NuGet em qualquer projeto .NET (`net45 → net11.0`).

**NewLife.ChatAI** é uma **aplicação web de chat completa** construída sobre NewLife.AI (ASP.NET Core), oferecendo um frontend de chat multimodelo pronto para uso, um gateway de IA unificado e evolução automática de memória. Pode ser implantada independentemente ou incorporada em projetos ASP.NET Core existentes.

---
## Funcionalidades Principais

- **Pronto para NativeAOT**: `IsAotCompatible` em net8.0/net10.0/net11.0, matriz de fumaça NativeAOT de 41 cenários em Windows / Linux / macOS e x64 / arm64 / loongarch64
- **31 idiomas em tempo de execução**: texto fonte em inglês + tabelas de idioma em tempo de compilação, traduções ausentes recorrem ao inglês e adicionar um idioma não exige código
- **46 Provedores de IA, 6 Protocolos**: OpenAI / Anthropic / Gemini / Tongyi DashScope / Ollama / AWS Bedrock — alterne com uma linha de código
- **Interface unificada `IChatClient`**: Alinhada com a especificação MEAI — turno único, streaming, chamadas de função, multimodal, tudo com uma única API
- **Chamadas de função (Ferramentas)**: Atributo `[ToolDescription]` gera automaticamente JSON Schema; loop multi-turno `ToolChatClient`; ferramentas integradas de busca / clima / tradução / web scraping / geolocalização IP
- **Suporte MCP bidirecional**: Cliente conecta-se a servidores MCP externos (stdio / HTTP SSE); Servidor expõe ferramentas locais como serviços MCP padrão
- **Turn & Step Runtime**: `TurnRun` / `ITurnHost` for turn events and continuation, `TurnProfile` with ten narrow plugin slots, and `ToolStepLoop` with per-step `IStepRequestPolicy` shaping; legacy `IChatHandler` / `IChatFilter` APIs are removed
- **Evolução da memória do usuário**: Extrai automaticamente 10 categorias de memórias estruturadas das conversas — quanto mais você conversa, melhor ele entende você
- **Gateway de IA unificado**: Compatível com protocolos OpenAI / Anthropic / Gemini; adaptação automática snake_case/camelCase; multilocação AppKey; retentativa com backoff exponencial 429
- **Sistema de habilidades**: Reutilização de prompts Markdown, referências recursivas `@`, ativação automática por palavras-chave
- **Multiagente**: `ConversableAgent` / `GroupChat` / `ParallelGroupChat` / `FunctionCallingPlanner`
- **Frontend Web React 19**: Streaming SSE + predefinições de chat + visualização Artifact em tempo real (HTML/SVG/Mermaid) + ramificação de conversa + visualização de chamadas de ferramentas + cronometragem de raciocínio + multimodal
- **Camada de evolução do conhecimento**: Extrai automaticamente conhecimento das conversas, constrói uma base de conhecimento pesquisável com navegação TOC e busca semântica vetorial
- **Síntese de voz TTS**: Suporte a DashScope TTS e CosyVoice V3.5; síntese de voz em streaming; API TTS dedicada para frontend
- **Incorporação / Busca vetorial**: HashTextEmbedder v2 integrado e armazenamento vetorial; vetorização de documentos e busca semântica
- **Aprimoramento multiagente**: Novos ReflectionAgent e ReviewAgent; decomposição de tarefas complexas com agregação paralela de subagentes
- **Pontos de verificação com intervenção humana**: Seleção humana em tempo real entre múltiplos caminhos de IA; pontos de decisão para grupos de múltiplas perguntas
- **Chamadas de ferramentas aprimoradas**: Propagação de contexto ToolCallContext; disjuntor de provedor de ferramentas; filtragem de visibilidade em nível de sessão; erros estruturados com sistema de permissões de três níveis
- **Evolução da memória**: Serviço de consolidação de memória com deduplicação/fusão/expiração; memória de aprendizado extrai automaticamente conhecimento estruturado das conversas

---

## Provedores de IA Suportados

46 provedores: **9 clientes de protocolo independente + 37 adaptadores compatíveis com OpenAI**.

### Implementações de protocolo independente (9)

| Provedor | Protocolo | Características |
|----------|----------|-----------------|
| OpenAI | ChatCompletions / Responses | Visão / Chamadas de função / Geração de imagens / Raciocínio o3 |
| DeepSeek | DeepSeek API | reasoning_content / Parâmetros exclusivos DeepSeek v4 |
| Anthropic | Messages | Claude 3.5 / Claude 4 |
| Google | Gemini | Gemini 1.5 / 2.0 / 2.5 |
| Alibaba Cloud | DashScope | qwen-plus / qwen-max / Omni multimodal / Files API |
| Azure AI | Azure OpenAI | URL de nome de implantação + api-key |
| Ollama | Ollama API | llama / deepseek / qwen local |
| AWS Bedrock | Assinatura SigV4 | Claude / Llama / Titan / Mistral |
| NewLifeAI | Proxy em cascata | Agregação multiprovedor |
| (Outros) | Compatível OpenAI | 37 plataformas compatíveis |

### Família compatível com OpenAI (37)

Doubao (Volcano Engine), Zhipu Qingyan (GLM), Wenxin Yiyan, Moonshot (Kimi), MiniMax, StepFun, Baichuan, iFlytek Spark, 01.AI, Mistral, Perplexity, Cohere, Together AI, Fireworks, OpenRouter, SiliconCloud, DeepInfra, Groq, Cerebras, Hyperbolic, Nebius, Novita, Lepton, 302.AI, xAI (Grok)… e outras plataformas compatíveis com OpenAI.

Todos os provedores são declarados via atributo `[AiClient]`; `AiClientRegistry` escaneia e registra automaticamente na inicialização — configuração zero para novos provedores.

---

## Início Rápido

### 1. Apenas SDK de IA

```bash
dotnet add package NewLife.AI
```

```csharp
using NewLife.AI.Clients;

// Chat de turno único
using var client = new DashScopeChatClient("your-api-key", "qwen-plus");
var reply = await client.ChatAsync("Explique modelos de linguagem grandes em três frases");
Console.WriteLine(reply);

// Mensagens multi-função (array de tuplas, sem construção manual de ChatMessage)
var reply2 = await client.ChatAsync([
    ("system", "Você é um assistente profissional de desenvolvimento C#"),
    ("user", "Explique a diferença entre ValueTask e Task"),
]);

// Saída em streaming
await foreach (var chunk in client.GetStreamingResponseAsync([
    new ChatMessage { Role = "user", Content = "Escreva um poema curto sobre código" }
], new ChatOptions()))
{
    Console.Write(chunk.Text);
}
```

### 2. Injeção de dependência ASP.NET Core

```bash
dotnet add package NewLife.AI.Extensions
```

```csharp
// Registrar serviço
builder.Services.AddDashScope("your-api-key", "qwen-plus");

// Coexistência multiprovedor com Keyed
builder.Services.AddOpenAI("openai-key", serviceKey: "openai");
builder.Services.AddAnthropic("anthropic-key", serviceKey: "anthropic");

// Injetar e usar
public class MyService(IChatClient chatClient)
{
    public Task<String> ChatAsync(String question)
        => chatClient.ChatAsync(question);
}
```

### 3. Chamadas de função (Ferramentas)

```csharp
public class MyTools
{
    /// <summary>Obter clima de uma cidade especificada</summary>
    [ToolDescription("get_weather")]
    public async Task<String> GetWeatherAsync(
        [Description("Nome da cidade")] String city)
        => $"{city}: Ensolarado, 22°C hoje";
}

// Registrar ferramentas
var registry = new ToolRegistry();
registry.AddTools<MyTools>(new MyTools());

// Adicionar ao pipeline — loop automático de chamadas de ferramentas multi-turno
var client = rawClient.AsBuilder()
    .UseTools(registry)
    .Build();

// Modelo chama automaticamente get_weather("Pequim"), retorna resposta final
var reply = await client.ChatAsync("Como está o tempo em Pequim hoje?");
```

### 4. Raciocínio restrito (Padrão ReAct)

Quando a IA tende a adivinhar ou tomar atalhos em problemas complexos, use o **formato ReAct** no System Prompt para forçar o raciocínio passo a passo. `ToolChatClient` tem um loop `while` integrado (`MaxIterations = 10`) — não é necessário escrever um Agent manualmente.

```csharp
var client = rawClient.AsBuilder()
    .UseTools(registry)
    .Build();

var reply = await client.ChatAsync([
    ("system",
        "Você deve raciocinar passo a passo no seguinte formato. Não pule etapas nem adivinhe diretamente:\n" +
        "Thought: <analise o que precisa ser feito>\n" +
        "Action: <qual ferramenta chamar e parâmetros>\n" +
        "Observation: <analise o resultado da ferramenta>\n" +
        "(Repita Thought/Action/Observation até ter informações suficientes)\n" +
        "Answer: <conclusão final baseada nas observações acima>\n\n" +
        "Regra: Não dê uma Answer sem antes chamar uma ferramenta."),
    ("user", "O clima em Pequim hoje está adequado para esportes ao ar livre?"),
]);
```

### 5. Executar a aplicação web de chat completa

```bash
git clone https://github.com/NewLifeX/NewLife.AI.git
cd NewLife.AI

# Construir frontend (requer Node.js + pnpm)
cd Web && pnpm install && pnpm build && cd ..

# Iniciar
cd NewLife.ChatAI
dotnet run --framework net8.0
```

Abra `http://localhost:5000` no navegador — SQLite por padrão, pronto para uso. Na primeira execução, configure as chaves API dos provedores via `/Admin`.

Você também pode incorporar `NewLife.ChatAI` em um projeto existente via NuGet:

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

## Gateway de API

NewLife.ChatAI inclui um gateway de IA multiprotocolo integrado. Sistemas de terceiros podem conectar-se sem modificações — todos os caminhos passam por injeção de memória e aprimoramento de habilidades.

| Protocolo | Rota | Descrição |
|-----------|------|-----------|
| OpenAI ChatCompletions | `POST /v1/chat/completions` | Streaming / não streaming / chamadas de função / visão |
| OpenAI Responses | `POST /v1/responses` | Modelos de raciocínio o3 / gpt-5 |
| Anthropic Messages | `POST /v1/messages` | Série Claude |
| Google Gemini | `POST /v1/gemini/...` | Série Gemini |
| Geração de imagens | `POST /v1/images/generations` | Text-to-Image |
| Edição de imagens | `POST /v1/images/edits` | Inpainting (multipart/form-data) |
| Descoberta de modelos | `GET /v1/models` | Lista de modelos disponíveis |

**Autenticação**: `Authorization: Bearer sk-xxxx` (AppKey)

**Características**: Retentativa com backoff exponencial 429 (jitter aleatório, máximo 5 tentativas); registro automático de uso de tokens; estatísticas bidimensionais por AppKey + Usuário

---

## Extens茫o do VS Code: NewLife AI Provider

Traga DeepSeek, Alibaba Cloud Bailian, Tencent Hunyuan, Volcengine Ark, SiliconFlow, Moonshot, Zhipu, um **Gateway NewLife AI** (endpoint ChatAI compat铆vel com OpenAI) e at茅 3 endpoints personalizados compat铆veis com OpenAI para o **VS Code Chat / Copilot Chat**. Use sua pr贸pria chave de API, escolha modelos em um seletor agrupado e consulte **o uso por requisi莽茫o e o custo estimado** em um painel local 鈥?sem proxy, sem telemetria, as chaves ficam no `SecretStorage`.

- **V谩rios provedores, um 煤nico seletor**: cada provedor 茅 um grupo separado; modelos compartilhados (por exemplo, DeepSeek em v谩rias nuvens) mostram sua origem.
- **Descoberta autom谩tica de modelos**: `GET /models`, tr锚s formatos de resposta (OpenAI / array simples / Ollama); modelos desconhecidos s茫o marcados como "requer par芒metros" em vez de adivinhados.
- **Registro por requisi莽茫o**: uma linha JSONL por requisi莽茫o (por m锚s, por janela); o uso real vem primeiro, dados ausentes aparecem como *desconhecidos*, e n茫o 0.
- **Pre莽o de pico / fora de pico**: o DeepSeek 茅 cobrado pelo hor谩rio de pico de Pequim; fora de pico custa metade do pre莽o e 茅 aplicado no momento da requisi莽茫o.
- **An谩lise de sess玫es**: l锚 o armazenamento local de sess玫es do Copilot (somente leitura) para mostrar t铆tulos reais de sess茫o, altera莽玫es de c贸digo (+/-/arquivos) e n铆vel de pensamento; as requisi莽玫es s茫o atribu铆das por id de sess茫o ou por janela de tempo.
- **Ferramentas web do DeepSeek**: `deepseek_web_search` / `deepseek_read_url` opcionais no servidor para `deepseek-flash`.
- **Alertas de or莽amento**: or莽amentos di谩rios/mensais avisam em 80% / 100% sem bloquear requisi莽玫es.

![NewLife AI Provider usage dashboard](Doc/vscode-dashboard.en.png)

![Manage model providers](Doc/vscode-manage-models.en.png)

Instale pelo Marketplace (**editor `NewLife`, extens茫o `newlife-ai-provider`**) ou via VSIX, depois execute `NewLife AI: Manage Model Providers` na paleta de comandos. Requer VS Code desktop 1.104+ com Copilot Chat. Veja [o README da extens茫o](NewLife.AI.VSCode/README.en.md) para detalhes.

---

---

## Desenvolvimento de Extensões

### Adicionar um novo provedor de IA

Herde de `OpenAIChatClient`, adicione o atributo `[AiClient]` — `AiClientRegistry` escaneia automaticamente na inicialização:

```csharp
[AiClient("MyAI", "Meu Serviço", "https://api.myai.com/v1",
    Description = "Serviço de IA personalizado")]
[AiClientModel("myai-latest", "MyAI Latest", Code = "MyAI",
    FunctionCalling = true, Vision = true)]
public class MyAiChatClient : OpenAIChatClient
{
    public MyAiChatClient() { }
    public MyAiChatClient(String apiKey, String? model = null, String? endpoint = null)
        : base(apiKey, model, endpoint) { }
}
```

### Adicionar uma nova ferramenta

```csharp
public class MyTools
{
    /// <summary>Consultar hora atual</summary>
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

## Documentação

| Documento | Descrição |
|-----------|-----------|
| [Especificação de requisitos](Doc/需求文档.md) | Objetivos do produto, lista de funcionalidades, requisitos não funcionais |
| [Design de arquitetura](Doc/架构设计.md) | Arquitetura de 4 camadas, detalhes de design dos módulos |
| [Framework de orquestração de IA](Doc/AI编排框架需求.md) | Design de ferramentas / agentes / planejador |
| [Requisitos do API Gateway](Doc/API网关需求.md) | Detalhes de adaptação de protocolos do gateway |
| [Arquitetura MCP](Doc/MCP架构.md) | Design de cliente e servidor MCP |
| [Gerenciamento de habilidades](Doc/技能管理需求.md) | Design detalhado do sistema de habilidades |
| [Sistema de autoaprendizagem](Doc/自学习系统需求.md) | Análise de conversas + extração de memória |
| [Fluxo de persistência de dados](../Doc/新架构-核心数据流说明.md) | Processo detalhado do MessageFlow |
| [Lista de módulos funcionais](Doc/功能清单.md) | Inventário completo de funcionalidades |

---

## Mapa do ecossistema

NewLife é um ecossistema em camadas de projetos open source versionados de forma independente. O mapa abaixo é compartilhado literalmente por todos os repositórios NewLife; cada projeto tem links para o seu repositório e para o seu pacote principal no NuGet.

| Projeto | O que faz | Downloads |
| --- | --- | --- |
| **Base** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | Log, configuração, cache, rede, serialização, agendamento e rastreamento APM. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | Middleware de dados: tabelas únicas na escala de dezenas de bilhões de linhas, particionamento automático, separação de leitura e escrita, mais de 10 bancos de dados. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | Biblioteca de rede de alto desempenho: 1,77M pps / 14,5 Gbps em uma máquina (TCP 1KB, 2026-10), 4M de conexões TCP persistentes. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | Framework de comunicação por protocolo e RPC para aplicações cliente/servidor e dispositivos IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | Instala aplicações .NET como daemons do sistema operacional: serviços do Windows e systemd do Linux. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | Modelos de projeto `dotnet new` para console, web, API, serviço, dados e IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **Dados e mensagens** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | Cliente Redis com latência em microssegundos, milhões de operações por segundo e filas de mensagens integradas. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | Cliente RocketMQ totalmente gerenciado para Apache RocketMQ e Alibaba Cloud Message Queue. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | Cliente e servidor MQTT, incluindo conectividade com o Alibaba Cloud IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | Banco de dados híbrido em C#: embarcado ou em rede, relacional, séries temporais, fila de mensagens e KV em um só. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | Driver MySql e camada auxiliar construídos sobre a pilha de dados NewLife. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | Driver ADO.NET do TDengine totalmente gerenciado, com transportes REST, WebSocket e RPC nativo, sem dependências nativas. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | Driver ADO.NET Presto/Trino em C# puro, sem dependências de terceiros e com integração ao XCode ORM. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **Web e distribuído** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | Framework de plataforma administrativa rápida: permissões, SSO, servidor OAuth e scaffolding CRUD. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | Exemplo desacoplado do Cube: backend WebAPI com Swagger e clientes React, Vue e Blazor. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | Plataforma de serviços distribuídos: gestão de nós, APM, centro de configuração, registro e centro de publicação. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | Plataforma distribuída de tarefas e agendamento de dados em tempo real, com particionamento, repetição e reprocessamento. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **IA e visão** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | Cliente unificado para 46 provedores de LLM, além do ChatAI, uma aplicação web de chat pronta para uso. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | Base de imagens totalmente gerenciada: modelo de pixels, contratos de codec, desenho e metadados sem dependências nativas. | — |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | Algoritmos de visão: OCR, códigos de barras, detecção de objetos e reconhecimento facial sobre o NewLife.Imaging. | — |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | Aprendizado de máquina tabular para .NET: transforme tabelas de banco de dados e planilhas Excel em modelos de previsão e classificação implantáveis. | — |
| **Industrial e IoT** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | Biblioteca padrão de IoT que define contratos de protocolo e abstrações de dispositivos. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | Implementação Modbus TCP/RTU/ASCII sobre NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | Protocolo Siemens PLC sobre NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | Protocolo Omron PLC sobre NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | Protocolo Mitsubishi Melsec PLC sobre NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | Driver de comunicação para CLPs Schneider baseado em Modbus TCP. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | Cliente OPC para acesso a dados industriais. | — |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | Pilha do protocolo de automação predial BACnet. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | Protocolo LoRaWAN de baixo consumo para conectividade IoT de longo alcance. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | Plataforma IoT de código aberto leve, com gestão de gateways e dispositivos. | — |
| **Telemática veicular** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | Protocolo de posicionamento veicular JT/T 808: mais de 70 corpos de mensagem, 2011/2013/2019. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | Protocolo plataforma-a-plataforma JT/T 809 para autoridades de transporte. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | Vídeo veicular JT/T 1078: análise RTP, remux para FLV/fMP4 e transmissão ao vivo. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **Componentes de domínio** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | Um pacote para Excel, Word, PPT, PDF e mais de 15 formatos de documento. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | Áudio multiplataforma: codecs, E/S de dispositivos, DSP, contêineres e streaming. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | Codecs de vídeo, formatos de contêiner, processamento de frames e streaming. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | Interface unificada sobre Baidu, AMap, Tencent e Tianditu, com geocodificação e conversão de coordenadas. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | Geolocalização IPv4 com banco de dados offline mapeado em memória e API online como alternativa. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | Biblioteca de identificação de feriados chineses e dias de compensação, com dados anuais integrados e suporte a festivais lunares, totalmente offline. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **Ferramentas e produtos** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | Caixa de ferramentas do desenvolvedor: rede, porta serial, criptografia, regex, Modbus e MQTT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | Extensões para testes unitários: classes base, testes orientados a dados e auxiliares de injeção de dependência. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | Sistema auto-hospedado de gerenciamento de código-fonte Git. | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | Instala automaticamente o runtime .NET correspondente quando iniciado em um host mais antigo. | — |

> Os badges mostram o pacote principal de cada projeto; pacotes de tema, extensão e satélites estão listados nas respectivas páginas do NuGet. Os mais de 30 pacotes não listados aqui (FTP, extensões do Office, drivers de protocolo e outros) estão disponíveis na [organização NewLifeX](https://github.com/NewLifeX) e em [newlifex.com](https://newlifex.com).

## Equipe

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

Fundada em 2002, a equipe NewLife dedica-se há mais de duas décadas ao ecossistema .NET e de IoT, mantém cerca de 100 projetos de código aberto (44 deles principais) e oferece soluções integradas de software e hardware para os setores de energia, logística, saúde, controle industrial e internet. Seguimos o lema "não há hierarquia no aprendizado — o domínio conquista o respeito".

Os componentes de código aberto já foram baixados <!--nuget-total:start-->6.48M<!--nuget-total:end--> vezes no NuGet (todo o ecossistema, até 2026-10).

Website: https://newlifex.com · Organização de código aberto: https://github.com/NewLifeX

<details>
<summary>Conta oficial no WeChat: 智能大石头 (escaneie para seguir)</summary>

![智能大石头](https://newlifex.com/stone.jpg)

</details>

## Licença

[Licença MIT](LICENSE)

Issues e Pull Requests são bem-vindos.

- GitHub: https://github.com/NewLifeX/NewLife.AI
- Site: https://newlifex.com
- Grupo QQ: 1600800

## Projetos Relacionados

- [NewLife.Core](https://github.com/NewLifeX/X) — Biblioteca base .NET
- [XCode](https://github.com/NewLifeX/X) — Framework ORM de dados
- [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) — Plataforma de desenvolvimento rápido
