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
🌐 [English](README.md) | [简体中文](README.zh-CN.md) | [繁體中文](README.zh-TW.md) | [Español](README.es.md) | [Deutsch](README.de.md) | [日本語](README.ja.md) | [Português](README.pt.md) | [Русский](README.ru.md) | [Italiano](README.it.md) | [Nederlands](README.nl.md) | [Polski](README.pl.md) | [Türkçe](README.tr.md) | [Bahasa Indonesia](README.id.md) | [فارسی](README.fa.md) | [한국어](README.ko.md) | [Tiếng Việt](README.vi.md) | [العربية](README.ar.md) | [ไทย](README.th.md) | [Bahasa Melayu](README.ms.md)
<!-- lang:end -->

> ⚠️ Cette traduction peut être en retard ; la référence est le [English README](README.md).

## Introduction

**NewLife.AI** est une **bibliothèque d'IA open source** pour l'écosystème .NET, fournissant une interface unifiée `IChatClient` qui encapsule **46 fournisseurs majeurs de LLM**. Elle intègre les appels de fonctions, le protocole MCP, la sortie en streaming, le support multimodal, les capacités multi-agents, et peut être intégrée en tant que package NuGet dans tout projet .NET (`net45 → net11.0`).

**NewLife.ChatAI** est une **application web de chat complète** construite sur NewLife.AI (ASP.NET Core), offrant un frontend de chat multi-modèle prêt à l'emploi, une passerelle AI unifiée et une évolution automatique de la mémoire. Elle peut être déployée indépendamment ou intégrée dans des projets ASP.NET Core existants.

---

## Fonctionnalités Principales

- **Prêt pour NativeAOT** : `IsAotCompatible` sur net8.0/net10.0/net11.0, matrice de fumée NativeAOT de 41 scénarios sous Windows / Linux / macOS et x64 / arm64 / loongarch64
- **31 langues à l'exécution** : texte source en anglais + tables de langues à la compilation, les traductions manquantes retombent sur l'anglais et ajouter une langue ne demande aucun code
- **46 fournisseurs d'IA, 6 protocoles** : OpenAI / Anthropic / Gemini / Tongyi DashScope / Ollama / AWS Bedrock — changez avec une ligne de code
- **Interface unifiée `IChatClient`** : Alignée sur la spécification MEAI — tour unique, streaming, appels de fonctions, multimodal, le tout avec une seule API
- **Appels de fonctions (Outils)** : L'attribut `[ToolDescription]` génère automatiquement le JSON Schema ; boucle multi-tour `ToolChatClient` ; outils intégrés de recherche / météo / traduction / web scraping / géolocalisation IP
- **Support MCP bidirectionnel** : Le client se connecte aux serveurs MCP externes (stdio / HTTP SSE) ; le serveur expose les outils locaux en tant que services MCP standard
- **Turn & Step Runtime**: `TurnRun` / `ITurnHost` for turn events and continuation, `TurnProfile` with ten narrow plugin slots, and `ToolStepLoop` with per-step `IStepRequestPolicy` shaping; legacy `IChatHandler` / `IChatFilter` APIs are removed
- **Évolution de la mémoire utilisateur** : Extrait automatiquement 10 catégories de souvenirs structurés des conversations — plus vous discutez, mieux il vous comprend
- **Passerelle AI unifiée** : Compatible avec les protocoles OpenAI / Anthropic / Gemini ; adaptation automatique snake_case/camelCase ; multi-location AppKey ; nouvelle tentative avec backoff exponentiel 429
- **Système de compétences** : Réutilisation de prompts Markdown, références récursives `@`, activation automatique par mots-clés
- **Multi-agent** : `ConversableAgent` / `GroupChat` / `ParallelGroupChat` / `FunctionCallingPlanner`
- **Frontend Web React 19** : Streaming SSE + préréglages de chat + aperçu Artifact en temps réel (HTML/SVG/Mermaid) + bifurcation de conversation + visualisation des appels d'outils + chronométrage du raisonnement + multimodal
- **Couche d'évolution des connaissances** : Extrait automatiquement les connaissances des conversations, construit une base de connaissances consultable avec navigation TOC et recherche sémantique vectorielle
- **Synthèse vocale TTS** : Support DashScope TTS et CosyVoice V3.5 ; synthèse vocale en streaming ; API TTS dédiée pour le frontend
- **Embedding / Recherche vectorielle** : HashTextEmbedder v2 intégré et stockage vectoriel ; vectorisation de documents et recherche sémantique
- **Amélioration multi-agent** : Nouveaux ReflectionAgent et ReviewAgent ; décomposition de tâches complexes avec agrégation parallèle de sous-agents
- **Points de contrôle avec intervention humaine** : Sélection humaine en temps réel parmi les chemins multiples de l'IA ; points de décision pour groupes de questions multiples
- **Appels d'outils améliorés** : Propagation de contexte ToolCallContext ; disjoncteur de fournisseur d'outils ; filtrage de visibilité au niveau session ; erreurs structurées avec système de permissions à trois niveaux
- **Évolution de la mémoire** : Service de consolidation de mémoire avec déduplication/fusion/expiration ; la mémoire d'apprentissage extrait automatiquement les connaissances structurées

---

## Fournisseurs d'IA Supportés

46 fournisseurs : **9 clients de protocole indépendant + 37 adaptateurs compatibles OpenAI**.

### Implémentations de protocole indépendant (9)

| Fournisseur | Protocole | Caractéristiques |
|-------------|-----------|------------------|
| OpenAI | ChatCompletions / Responses | Vision / Appels de fonctions / Génération d'images / Raisonnement o3 |
| DeepSeek | DeepSeek API | reasoning_content / Paramètres exclusifs DeepSeek v4 |
| Anthropic | Messages | Claude 3.5 / Claude 4 |
| Google | Gemini | Gemini 1.5 / 2.0 / 2.5 |
| Alibaba Cloud | DashScope | qwen-plus / qwen-max / Omni multimodal / Files API |
| Azure AI | Azure OpenAI | URL de nom de déploiement + api-key |
| Ollama | Ollama API | llama / deepseek / qwen local |
| AWS Bedrock | Signature SigV4 | Claude / Llama / Titan / Mistral |
| NewLifeAI | Proxy en cascade | Agrégation multi-fournisseur |
| (Autres) | Compatible OpenAI | 37 plateformes compatibles |

### Famille compatible OpenAI (37)

Doubao (Volcano Engine), Zhipu Qingyan (GLM), Wenxin Yiyan, Moonshot (Kimi), MiniMax, StepFun, Baichuan, iFlytek Spark, 01.AI, Mistral, Perplexity, Cohere, Together AI, Fireworks, OpenRouter, SiliconCloud, DeepInfra, Groq, Cerebras, Hyperbolic, Nebius, Novita, Lepton, 302.AI, xAI (Grok)… et autres plateformes compatibles OpenAI.

Tous les fournisseurs sont déclarés via l'attribut `[AiClient]` ; `AiClientRegistry` scanne et enregistre automatiquement au démarrage — configuration zéro pour les nouveaux fournisseurs.

---

## Démarrage Rapide

### 1. SDK AI uniquement

```bash
dotnet add package NewLife.AI
```

```csharp
using NewLife.AI.Clients;

// Chat à tour unique
using var client = new DashScopeChatClient("your-api-key", "qwen-plus");
var reply = await client.ChatAsync("Expliquez les grands modèles de langage en trois phrases");
Console.WriteLine(reply);

// Messages multi-rôles (tableau de tuples, sans construction manuelle de ChatMessage)
var reply2 = await client.ChatAsync([
    ("system", "Vous êtes un assistant de développement C# professionnel"),
    ("user", "Expliquez la différence entre ValueTask et Task"),
]);

// Sortie en streaming
await foreach (var chunk in client.GetStreamingResponseAsync([
    new ChatMessage { Role = "user", Content = "Écrivez un court poème sur le code" }
], new ChatOptions()))
{
    Console.Write(chunk.Text);
}
```

### 2. Injection de dépendances ASP.NET Core

```bash
dotnet add package NewLife.AI.Extensions
```

```csharp
// Enregistrer le service
builder.Services.AddDashScope("your-api-key", "qwen-plus");

// Coexistence multi-fournisseur avec Keyed
builder.Services.AddOpenAI("openai-key", serviceKey: "openai");
builder.Services.AddAnthropic("anthropic-key", serviceKey: "anthropic");

// Injecter et utiliser
public class MyService(IChatClient chatClient)
{
    public Task<String> ChatAsync(String question)
        => chatClient.ChatAsync(question);
}
```

### 3. Appels de fonctions (Outils)

```csharp
public class MyTools
{
    /// <summary>Obtenir la météo d'une ville spécifiée</summary>
    [ToolDescription("get_weather")]
    public async Task<String> GetWeatherAsync(
        [Description("Nom de la ville")] String city)
        => $"{city} : Ensoleillé, 22°C aujourd'hui";
}

// Enregistrer les outils
var registry = new ToolRegistry();
registry.AddTools<MyTools>(new MyTools());

// Ajouter au pipeline — boucle automatique d'appels d'outils multi-tour
var client = rawClient.AsBuilder()
    .UseTools(registry)
    .Build();

// Le modèle appelle automatiquement get_weather("北京"), renvoie la réponse finale
var reply = await client.ChatAsync("Quel temps fait-il à Pékin aujourd'hui ?");
```

### 4. Raisonnement contraint (Pattern ReAct)

Lorsque l'IA a tendance à deviner ou à prendre des raccourcis sur des problèmes complexes, utilisez le **format ReAct** dans le System Prompt pour forcer le raisonnement étape par étape. `ToolChatClient` a une boucle `while` intégrée (`MaxIterations = 10`), pas besoin d'écrire un Agent manuellement.

```csharp
var client = rawClient.AsBuilder()
    .UseTools(registry)
    .Build();

var reply = await client.ChatAsync([
    ("system",
        "Vous devez raisonner étape par étape dans le format suivant. Ne sautez pas d'étapes et ne devinez pas directement :\n" +
        "Thought: <analysez ce que vous devez faire>\n" +
        "Action: <quel outil appeler et paramètres>\n" +
        "Observation: <analysez le résultat de l'outil>\n" +
        "(Répétez Thought/Action/Observation jusqu'à avoir suffisamment d'informations)\n" +
        "Answer: <conclusion finale basée sur les observations ci-dessus>\n\n" +
        "Règle : Ne donnez pas d'Answer sans d'abord appeler un outil."),
    ("user", "Le temps à Pékin aujourd'hui est-il adapté aux sports de plein air ?"),
]);
```

### 5. Exécuter l'application web de chat complète

```bash
git clone https://github.com/NewLifeX/NewLife.AI.git
cd NewLife.AI

# Construire le frontend (nécessite Node.js + pnpm)
cd Web && pnpm install && pnpm build && cd ..

# Démarrer
cd NewLife.ChatAI
dotnet run --framework net8.0
```

Ouvrez `http://localhost:5000` dans votre navigateur — SQLite par défaut, prêt à l'emploi. Au premier démarrage, configurez les clés API des fournisseurs via `/Admin`.

Vous pouvez également intégrer `NewLife.ChatAI` dans un projet existant via NuGet :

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

## Passerelle API

NewLife.ChatAI inclut une passerelle AI multi-protocole intégrée. Les systèmes tiers peuvent se connecter sans modification — tous les chemins passent par l'injection de mémoire et l'amélioration des compétences.

| Protocole | Route | Description |
|-----------|-------|-------------|
| OpenAI ChatCompletions | `POST /v1/chat/completions` | Streaming / non-streaming / appels de fonctions / vision |
| OpenAI Responses | `POST /v1/responses` | Modèles de raisonnement o3 / gpt-5 |
| Anthropic Messages | `POST /v1/messages` | Série Claude |
| Google Gemini | `POST /v1/gemini/...` | Série Gemini |
| Génération d'images | `POST /v1/images/generations` | Text-to-Image |
| Édition d'images | `POST /v1/images/edits` | Inpainting (multipart/form-data) |
| Découverte de modèles | `GET /v1/models` | Liste des modèles disponibles |

**Authentification** : `Authorization: Bearer sk-xxxx` (AppKey)

**Caractéristiques** : Nouvelle tentative avec backoff exponentiel 429 (jitter aléatoire, max 5 tentatives) ; enregistrement automatique de l'utilisation des tokens ; statistiques bidimensionnelles par AppKey + Utilisateur

---

## Extension VS Code : NewLife AI Provider

Connectez DeepSeek, Alibaba Cloud Bailian, Tencent Hunyuan, Volcengine Ark, SiliconFlow, Moonshot, Zhipu, une **passerelle NewLife AI** (point de terminaison ChatAI compatible OpenAI) et jusqu'脿 3 points de terminaison personnalis茅s compatibles OpenAI dans **VS Code Chat / Copilot Chat**. Utilisez votre propre cl茅 API, choisissez vos mod猫les dans un s茅lecteur group茅 et consultez **l'utilisation par requ锚te et le co没t estim茅** dans un tableau de bord local 鈥?aucun proxy, aucune t茅l茅m茅trie, les cl茅s restent dans `SecretStorage`.

- **Multi-fournisseurs, un seul s茅lecteur** : chaque fournisseur forme un groupe distinct ; les mod猫les partag茅s (par ex. DeepSeek chez plusieurs clouds) indiquent leur source.
- **D茅couverte automatique des mod猫les** : `GET /models`, trois formats de r茅ponse (OpenAI / tableau brut / Ollama) ; les mod猫les inconnus sont marqu茅s 芦 param猫tres requis 禄 plut么t que devin茅s.
- **Journal par requ锚te** : une ligne JSONL par requ锚te (par mois, par fen锚tre) ; l'utilisation r茅elle est prioritaire, les donn茅es manquantes s'affichent comme *inconnues* et non 0.
- **Tarification heures pleines / creuses** : DeepSeek est factur茅 selon les heures pleines de P茅kin ; les heures creuses sont 脿 moiti茅 prix et appliqu茅es au moment de la requ锚te.
- **Analyse des sessions** : lit le stockage local des sessions Copilot (en lecture seule) pour afficher les vrais titres de session, les modifications de code (+/-/fichiers) et le niveau de r茅flexion ; les requ锚tes sont rattach茅es par identifiant de session ou par fen锚tre temporelle.
- **Outils web DeepSeek** : `deepseek_web_search` / `deepseek_read_url` c么t茅 serveur en option pour `deepseek-flash`.
- **Alertes de budget** : les budgets journaliers/mensuels avertissent 脿 80 % / 100 % sans bloquer les requ锚tes.

![NewLife AI Provider usage dashboard](Doc/vscode-dashboard.en.png)

![Manage model providers](Doc/vscode-manage-models.en.png)

Installez depuis le Marketplace (**茅diteur `NewLife`, extension `newlife-ai-provider`**) ou via un VSIX, puis ex茅cutez `NewLife AI: Manage Model Providers` depuis la palette de commandes. N茅cessite VS Code desktop 1.104+ avec Copilot Chat. Voir [le README de l'extension](NewLife.AI.VSCode/README.en.md) pour plus de d茅tails.

---

---

## Développement d'Extensions

### Ajouter un nouveau fournisseur d'IA

Héritez de `OpenAIChatClient`, ajoutez l'attribut `[AiClient]` — `AiClientRegistry` scanne automatiquement au démarrage :

```csharp
[AiClient("MyAI", "Mon Service", "https://api.myai.com/v1",
    Description = "Service d'IA personnalisé")]
[AiClientModel("myai-latest", "MyAI Latest", Code = "MyAI",
    FunctionCalling = true, Vision = true)]
public class MyAiChatClient : OpenAIChatClient
{
    public MyAiChatClient() { }
    public MyAiChatClient(String apiKey, String? model = null, String? endpoint = null)
        : base(apiKey, model, endpoint) { }
}
```

### Ajouter un nouvel outil

```csharp
public class MyTools
{
    /// <summary>Obtenir l'heure actuelle</summary>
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

## Documentation

| Document | Description |
|----------|-------------|
| [Spécification des exigences](Doc/需求文档.md) | Objectifs du produit, liste des fonctionnalités, exigences non fonctionnelles |
| [Conception de l'architecture](Doc/架构设计.md) | Architecture 4 couches, détails de conception des modules |
| [Framework d'orchestration AI](Doc/AI编排框架需求.md) | Conception des outils / agents / planificateur |
| [Exigences de la passerelle API](Doc/API网关需求.md) | Détails d'adaptation des protocoles |
| [Architecture MCP](Doc/MCP架构.md) | Conception du client et du serveur MCP |
| [Gestion des compétences](Doc/技能管理需求.md) | Conception détaillée du système de compétences |
| [Système d'auto-apprentissage](Doc/自学习系统需求.md) | Analyse de conversation + extraction de mémoire |
| [Flux de persistance des données](../Doc/新架构-核心数据流说明.md) | Processus détaillé de MessageFlow |
| [Liste des modules fonctionnels](Doc/功能清单.md) | Inventaire complet des fonctionnalités |

---

## Projets Connexes

- [NewLife.Core](https://github.com/NewLifeX/X) — Bibliothèque de base .NET
- [XCode](https://github.com/NewLifeX/X) — Framework ORM de données
- [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) — Plateforme de développement rapide

## Carte de l'écosystème

L'écosystème NewLife est organisé en couches selon les dépendances ; chaque projet est versionné et publié indépendamment. La carte ci-dessous est reprise à l'identique dans tous les dépôts NewLife ; chaque projet renvoie à son dépôt de code et au paquet NuGet correspondant.

| Projet | Rôle | Téléchargements |
| --- | --- | --- |
| **Fondation** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | Bibliothèque centrale de l'écosystème NewLife : fournit de manière unifiée journalisation, configuration, cache, réseau, sérialisation, ordonnancement et traçage APM, avec de hautes performances et des allocations réduites. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | Intergiciel de données .NET hautes performances : compatible avec des dizaines de bases de données, il gère des tables uniques de dizaines de milliards de lignes grâce à ses caches multiniveaux, à son partitionnement automatique des tables et des bases et à ses requêtes fortement typées. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | Bibliothèque de communication réseau .NET hautes performances : prend en charge les protocoles TCP/UDP et SRMP, avec des mesures sur une seule machine de 1,77 million de paquets par seconde (pps) et de 4 millions de connexions persistantes. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | Framework unifié de communication à distance pour .NET : transporte RPC, diffusion en flux continu, transmission de commandes aux appareils et mises à jour automatiques via SRMP, HTTP et WebSocket. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | Framework de services multiplateforme pour applications .NET de longue durée : installe un programme comme service système et gère de manière unifiée son démarrage, son arrêt, sa supervision, son redémarrage et sa récupération automatique. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | Collection de modèles dotnet new pour les projets NewLife : couvre les back-offices d'administration, WebApi, la couche de données, les tâches en arrière-plan, les démons système et les services réseau. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **Stockage de données et messagerie** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | Client Redis .NET hautes performances : latence de l'ordre de la microseconde, pool de connexions et files de messages intégrés ; compatible avec les services Redis d'Alibaba Cloud, de Tencent Cloud et de Huawei Cloud. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | Client RocketMQ .NET entièrement managé : prend en charge les protocoles Remoting et gRPC, sans aucune dépendance tierce, et est compatible avec Apache RocketMQ ainsi qu'avec plusieurs services de messagerie cloud. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | Implémentation du protocole MQTT sans dépendance tierce : le même paquet fournit client et broker, couvre les versions 3.1 à 5.0 et intègre clustering, pontage et moteur de règles. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | Base de données hybride en C# pur : fonctionne en mode embarqué ou en réseau ; un même moteur réunit données relationnelles, séries temporelles, files de messages et stockage clé-valeur, et la copie du dossier suffit pour la sauvegarde et la migration. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | Pilote ADO.NET MySQL en C# pur et sans dépendance tierce : les écritures groupées en pipeline et l'asynchronisme de bout en bout améliorent le débit ; compatible avec XCode et EF. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | Pilote ADO.NET TDengine en C# pur : choisit automatiquement REST, WebSocket ou RPC natif selon l'adresse ; les deux premiers ne nécessitent aucune bibliothèque native locale. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | Pilote ADO.NET en C# pur et sans dépendance tierce : un seul paquet compatible avec PrestoDB et Trino, adapté en priorité à XCode et prenant en charge EF Core/EF6 en lecture seule. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **Web et systèmes distribués** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | Infrastructure de développement rapide de back-offices pour .NET : il suffit de définir une entité pour obtenir un back-office doté de permissions utilisateurs et d'une API standard, avec SSO, serveur OAuth et gestion multi-locataires intégrés. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.Vue](https://github.com/NewLifeX/NewLife.Cube/tree/master/NewLife.Cube.Vue) | Habillage front-end Vue 3 + Element Plus pour Cube : une fois les contrôleurs et les métadonnées de champs définis côté backend, les pages CRUD sont directement utilisables ; prend en charge les surcharges locales et l'assemblage en micro-frontends. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.Vue?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.Vue) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | Habillage front-end React 19 + Ant Design 6 pour Cube : génère listes et formulaires à partir des métadonnées de champs du backend ; associé à NewLife.Cube, il suffit d'ajouter les paquets pour obtenir un back-office complet. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | Réunit en une seule plateforme l'enregistrement et la découverte de services, la configuration, la supervision, la publication et la passerelle pour applications distribuées ; deux lignes de code dans l'application et un agent installé sur chaque nœud suffisent pour l'intégrer. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | Plateforme de planification de tâches distribuées et de calcul de données en temps réel, 100 % .NET : découpe les tâches volumineuses en partitions parallèles et réessaie automatiquement en cas d'échec ; côté métier, il suffit d'écrire un seul Handler. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **IA, interfaces et vision** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | Bibliothèque de base d'IA open source pour .NET : l'interface unifiée IChatClient connecte 47 fournisseurs de modèles et fournit appels de fonctions, MCP, multimodalité et capacités multi-agents. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [ChatAI](https://github.com/NewLifeX/NewLife.AI/tree/master/NewLife.ChatAI) | Système de chat Web standard open source et passerelle d'IA basés sur NewLife.AI : ils gèrent les dialogues multi-modèles ainsi que les compétences et la consommation, et peuvent être déployés de façon autonome ou intégrés à ASP.NET Core. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.ChatAI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.ChatAI) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | Bibliothèque fondamentale d'imagerie .NET entièrement managée : encodage et décodage de nombreux formats, traitement des pixels et rendu 2D sans composants graphiques système ; prend en charge NativeAOT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Imaging?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Imaging) |
| [NewLife.UI](https://github.com/NewLifeX/NewLife.UI) | Framework d'interface multiplateforme pour les HMI industriels, les tableaux de bord de supervision et la bureautique souveraine : entièrement managé, il fournit un arbre d'interface, la disposition, les styles et le routage des entrées, en privilégiant les ponts natifs et en se rabattant sur son propre rendu. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UI) |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | Bibliothèque de compréhension visuelle pour .NET : convertit les pixels en résultats de texte, de codes-barres, d'objets et de visages, consultables et exploitables pour la décision, avec des moteurs de reconnaissance interchangeables. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Vision?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Vision) |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | Bibliothèque d'apprentissage automatique pour .NET dédiée aux données tabulaires et aux flux : transforme une table métier en modèle déployable en quatre étapes (extraction, entraînement, sauvegarde et prédiction) et réutilise des modèles entraînés ailleurs grâce à ONNX. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.ML?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.ML) |
| **Industrie et IoT** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | Bibliothèque standard pour l'IoT : définit des interfaces de pilotes, un modèle d'appareils et des contrats de transport unifiés, découple les plateformes IoT des pilotes matériels et fournit des pilotes génériques pour le port série, TCP, HTTP, etc. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | Bibliothèque du protocole Modbus pour les environnements industriels : rôles maître et esclave, 19 codes de fonction et transports TCP/UDP/RTU/ASCII pris en charge, avec fusion des adresses contiguës pour des acquisitions par lots. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | Bibliothèque du protocole Siemens S7 : accès entièrement managé aux séries S7-200 à S7-1500, lecture et écriture des blocs DB et des zones d'entrées/sorties, simulateur d'automate programmable (PLC) intégré et utilisation possible comme pilote IoT standard. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | Bibliothèque de protocoles pour les automates programmables Omron : FINS/TCP, FINS/UDP et HostLink couvrent les modèles Ethernet et série ; lecture et écriture des zones mémoire et supervision des équipements sans aucune dépendance tierce. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | Bibliothèque de communication pour les automates programmables Mitsubishi : FxLinks en série et trames Ethernet MC et SLMP couvrent les séries FX, Q, iQ-R, etc. ; entièrement managée et sans dépendance à une bibliothèque à licence commerciale. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | Pilote de communication pour automates programmables Schneider : s'appuie sur Modbus TCP pour interpréter les adresses natives %MW, %M, %I, %QW, etc. ; la lecture et l'écriture par tags ainsi que la conversion automatique des types masquent les détails du protocole. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | Pilotes pour les protocoles OPC UA et OPC DA : unifient les deux types de serveurs OPC derrière une interface de lecture et d'écriture de points IoT, avec un code de qualité et un horodatage dans les résultats ; destinés au contrôle des procédés et à la collecte dans l'industrie manufacturière. | [![OPC UA](https://img.shields.io/nuget/dt/NewLife.OpcUa?style=flat-square&logo=nuget&label=OPC%20UA)](https://www.nuget.org/packages/NewLife.OpcUa) [![OPC DA](https://img.shields.io/nuget/dt/NewLife.OpcDa?style=flat-square&logo=nuget&label=OPC%20DA)](https://www.nuget.org/packages/NewLife.OpcDa) |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | Pile de protocoles BACnet/IP pour l'automatisation des bâtiments : implémentation entièrement managée de la découverte d'équipements, de la lecture et de l'écriture de propriétés, de l'abonnement aux changements de valeur (COV) et du traitement des alarmes ; rôles client et serveur disponibles, utilisable comme pilote de plateforme IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | Pile LoRaWAN complète, du serveur réseau au serveur applicatif : implémentée en C# pur, elle se connecte aux passerelles Semtech et assure l'activation OTAA/ABP, l'ordonnancement descendant de classe A/C et la persistance des données. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | Plateforme IoT légère et passerelle de périphérie : collecte les données des équipements côté sud via les pilotes NewLife.IoT, les remonte et envoie les commandes côté nord via HTTP/MQTT ; peut servir de base à une plateforme personnalisée. | — |
| **Télématique embarquée** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | Chaîne complète de localisation et de supervision de véhicules JT/T 808 : couvre les trois versions 2011/2013/2019 du protocole et plus de 70 corps de messages, avec passerelle TCP, administration Web et services de consommation des messages. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | Protocole d'interconnexion des plateformes JT/T 809 : fournit les rôles client et serveur pour les plateformes de supervision des transports de niveaux supérieur et inférieur, avec chiffrement des liaisons et prise en charge des messages métier des versions 2011, 2013 et 2019. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | Protocole de vidéo embarquée JT/T 1078 : analyse les flux RTP et les réencapsule en FLV/fMP4 ; fournit l'accès TCP/UDP, la diffusion en direct via HTTP/WebSocket et la lecture des enregistrements vidéo. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **Composants métier** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | Bibliothèque open source de documents bureautiques pour .NET : lit et écrit de manière unifiée les formats Excel, Word, PPT, PDF, etc., sans aucune dépendance externe ; fournit à l'édition assistée par IA des instantanés de structure et des correctifs par points d'ancrage. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | Bibliothèque de traitement audio multiplateforme pour .NET : privilégie une implémentation entièrement managée pour l'encodage et le décodage, le DSP, le prétraitement vocal, ainsi que la lecture et l'écriture de conteneurs ; la chaîne de signal est librement composable. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | Bibliothèque vidéo .NET pour la surveillance IoT et la diffusion multimédia en temps réel : organise l'encodage et le décodage, les conteneurs et la diffusion de flux via une API au niveau des images ; couvre des scénarios vidéo comme ONVIF, GB/T 28181, etc. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | L'interface IMap unifie les services géographiques Baidu, AMap, Tencent, Tianditu, etc., avec conversion des coordonnées et disjoncteur multi-clés intégrés ; changer de fournisseur ne nécessite aucune modification du code métier. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | Base de localisation d'adresses IPv4 côté serveur : la recherche dichotomique hors ligne sur un fichier mappé en mémoire évite de charger toute la table ; recherche en ligne optionnelle avec cache et mise à jour automatique du fichier de données. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | Bibliothèque hors ligne des jours fériés chinois pour le suivi des présences, la planification des équipes et la facturation : intègre les congés et les jours de compensation des années écoulées, peut calculer les années futures et inclut le calendrier lunaire ainsi que les vingt-quatre termes solaires. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **Outils et produits** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | Boîte à outils hors ligne multiplateforme pour les développeurs et les équipes d'exploitation : génération de code, débogage des réseaux et des équipements industriels, chiffrement et déchiffrement, expressions régulières et traitement de texte, entre autres. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | Bibliothèque de contrôle de l'ordre d'exécution des tests xUnit : permet de suivre l'ordre du code source ou de définir une priorité avec l'attribut TestOrder, afin que les tests qui dépendent les uns des autres s'exécutent dans l'ordre prévu. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [XProxy](https://github.com/NewLifeX/XProxy) | Hôte de serveurs proxy : héberge dans un seul processus la redirection de ports NAT ainsi que les proxies HTTP direct et inverse ; installable comme service système, avec rechargement à chaud de la configuration et prise en charge de NativeAOT. | — |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | Plateforme Git auto-hébergée prête à l'emploi : dépôts publics et privés, permissions à deux niveaux (équipe et individu), navigation dans le code, revue Blame et audit des opérations intégrés. | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | Programme d'installation du runtime .NET capable de démarrer depuis un hôte plus ancien : choisit automatiquement la version LTS ou STS adaptée au système et l'installe en mode silencieux, y compris sur les anciennes versions de Windows et sous Linux. | — |

> Les badges correspondent au paquet NuGet principal de chaque projet ; pour OPC, les deux paquets UA et DA sont affichés côte à côte. Les autres paquets de thèmes, d'extensions et satellites sont répertoriés sur leurs pages NuGet. Les autres composants absents du tableau (extensions Office, pilotes de protocoles, habillages, etc.) sont disponibles dans l'[organisation NewLifeX](https://github.com/NewLifeX) et sur [newlifex.com](https://newlifex.com).

## Équipe

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

NewLife a été fondée en 2002. Depuis plus de vingt ans, l'équipe se consacre à l'écosystème technologique .NET, à l'IoT et à l'IA, et pilote près d'une centaine de projets open source, dont 48 projets principaux recensés dans la carte de l'écosystème. Sa devise : « l'apprentissage ne connaît pas l'ancienneté ; celui qui maîtrise devient maître ».

Les projets open source couvrent l'énergie, la logistique et la livraison express, la santé, l'électronique automobile, le contrôle industriel, l'éducation, le commerce électronique transfrontalier, la gestion d'entreprise, l'Internet, le big data et l'informatique souveraine, entre autres secteurs. Ils fournissent à ces industries des solutions matérielles et logicielles intégrées.

Les composants open source cumulent <!--nuget-total:start-->6.97M<!--nuget-total:end--> téléchargements sur NuGet (ensemble de l'écosystème, chiffres arrêtés en 2026-12).

Site web : https://newlifex.com · Organisation open source : https://github.com/NewLifeX · NuGet : https://www.nuget.org/profiles/newlife

<details>
<summary>Compte officiel WeChat : 智能大石头 (scannez pour suivre)</summary>

![智能大石头](https://newlifex.com/stone.jpg)

</details>

## Licence

[Licence MIT](LICENSE)

Les Issues et Pull Requests sont les bienvenues.

- GitHub : https://github.com/NewLifeX/NewLife.AI
- Site web : https://newlifex.com
- Groupe QQ : 1600800
