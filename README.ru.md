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
🌐 [English](README.md) | [简体中文](README.zh-CN.md) | [繁體中文](README.zh-TW.md) | [Español](README.es.md) | [Deutsch](README.de.md) | [日本語](README.ja.md) | [Français](README.fr.md) | [Português](README.pt.md) | [Italiano](README.it.md) | [Nederlands](README.nl.md) | [Polski](README.pl.md) | [Türkçe](README.tr.md) | [Bahasa Indonesia](README.id.md) | [فارسی](README.fa.md) | [한국어](README.ko.md) | [Tiếng Việt](README.vi.md) | [العربية](README.ar.md) | [ไทย](README.th.md) | [Bahasa Melayu](README.ms.md)
<!-- lang:end -->

> ⚠️ Этот перевод может отставать от актуальной версии; основным является [English README](README.md).

## Введение

**NewLife.AI** — это **открытая библиотека ИИ** для экосистемы .NET, предоставляющая единый интерфейс `IChatClient`, который объединяет **46 ведущих провайдеров LLM**. Включает встроенные вызовы функций, протокол MCP, потоковый вывод, мультимодальную поддержку, мультиагентные возможности и может быть встроена как NuGet-пакет в любой проект .NET (`net45 → net11.0`).

**NewLife.ChatAI** — это **полноценное веб-приложение для чата**, построенное на NewLife.AI (ASP.NET Core), предлагающее готовый к использованию мультимодельный фронтенд чата, единый AI-шлюз и автоматическую эволюцию памяти. Может быть развернуто самостоятельно или встроено в существующие проекты ASP.NET Core.

---

## Ключевые возможности

- **Готовность к NativeAOT**: `IsAotCompatible` для net8.0/net10.0/net11.0, матрица smoke-тестов NativeAOT из 41 сценариев на Windows / Linux / macOS и x64 / arm64 / loongarch64
- **31 язык во время выполнения**: английский исходный текст + таблицы языков на этапе компиляции, отсутствующие переводы откатываются на английский, добавление языка не требует изменений кода
- **46 ИИ-провайдеров, 6 протоколов**: OpenAI / Anthropic / Gemini / Tongyi DashScope / Ollama / AWS Bedrock — переключение одной строкой кода
- **Единый интерфейс `IChatClient`**: Соответствует спецификации MEAI — одиночный раунд, потоковая передача, вызовы функций, мультимодальность — всё через единый API
- **Вызовы функций (Инструменты)**: Атрибут `[ToolDescription]` автоматически генерирует JSON Schema; многораундовый цикл `ToolChatClient`; встроенные инструменты поиска / погоды / перевода / веб-скрапинга / IP-геолокации
- **Двунаправленная поддержка MCP**: Клиент подключается к внешним MCP-серверам (stdio / HTTP SSE); сервер предоставляет локальные инструменты как стандартные MCP-сервисы
- **Turn & Step Runtime**: `TurnRun` / `ITurnHost` for turn events and continuation, `TurnProfile` with ten narrow plugin slots, and `ToolStepLoop` with per-step `IStepRequestPolicy` shaping; legacy `IChatHandler` / `IChatFilter` APIs are removed
- **Эволюция памяти пользователя**: Автоматически извлекает 10 категорий структурированных воспоминаний из разговоров — чем больше вы общаетесь, тем лучше оно вас понимает
- **Единый AI-шлюз**: Совместимость с протоколами OpenAI / Anthropic / Gemini; автоматическая адаптация snake_case/camelCase; мультитенантность AppKey; экспоненциальная повторная попытка при ошибке 429
- **Система навыков**: Повторное использование Markdown-промптов, рекурсивные ссылки `@`, автоматическая активация по триггерным словам
- **Мультиагентность**: `ConversableAgent` / `GroupChat` / `ParallelGroupChat` / `FunctionCallingPlanner`
- **Веб-фронтенд React 19**: SSE-потоковая передача + пресеты чата + предпросмотр Artifact в реальном времени (HTML/SVG/Mermaid) + ветвление диалогов + визуализация вызовов инструментов + замер времени рассуждения + мультимодальность
- **Слой эволюции знаний**: Автоматически извлекает знания из разговоров, строит поисковую базу знаний с навигацией по содержанию и векторным семантическим поиском
- **Синтез речи TTS**: Поддержка DashScope TTS и CosyVoice V3.5; потоковый синтез речи; выделенный TTS API для фронтенда
- **Эмбеддинги / Векторный поиск**: Встроенный HashTextEmbedder v2 и векторное хранилище; векторизация документов базы знаний и семантический поиск
- **Улучшенная мультиагентность**: Новые ReflectionAgent и ReviewAgent; декомпозиция сложных задач с параллельной агрегацией подагентов
- **Контрольные точки с участием человека**: Выбор человеком в реальном времени среди множества путей ИИ; контрольные точки принятия решений для групп вопросов
- **Улучшенные вызовы инструментов**: Передача контекста ToolCallContext; автоматический выключатель провайдера инструментов; фильтрация видимости инструментов на уровне сессии; структурированные ошибки с трёхуровневой системой разрешений
- **Эволюция памяти**: Сервис консолидации памяти с дедупликацией/слиянием/истечением срока; обучающая память автоматически извлекает структурированные знания из разговоров

---

## Поддерживаемые ИИ-провайдеры

46 провайдеров: **9 независимых протокольных клиентов + 37 OpenAI-совместимых адаптеров**.

### Независимые реализации протоколов (9)

| Провайдер | Протокол | Особенности |
|-----------|----------|-------------|
| OpenAI | ChatCompletions / Responses | Зрение / Вызовы функций / Генерация изображений / Рассуждение o3 |
| DeepSeek | DeepSeek API | reasoning_content / Эксклюзивные параметры DeepSeek v4 |
| Anthropic | Messages | Claude 3.5 / Claude 4 |
| Google | Gemini | Gemini 1.5 / 2.0 / 2.5 |
| Alibaba Cloud | DashScope | qwen-plus / qwen-max / Omni мультимодальный / Files API |
| Azure AI | Azure OpenAI | URL имени развертывания + api-key |
| Ollama | Ollama API | Локальные llama / deepseek / qwen |
| AWS Bedrock | Подпись SigV4 | Claude / Llama / Titan / Mistral |
| NewLifeAI | Каскадный прокси | Агрегация нескольких провайдеров |
| (Прочие) | OpenAI-совместимые | 37 совместимых платформ |

### OpenAI-совместимое семейство (37)

Doubao (Volcano Engine), Zhipu Qingyan (GLM), Wenxin Yiyan, Moonshot (Kimi), MiniMax, StepFun, Baichuan, iFlytek Spark, 01.AI, Mistral, Perplexity, Cohere, Together AI, Fireworks, OpenRouter, SiliconCloud, DeepInfra, Groq, Cerebras, Hyperbolic, Nebius, Novita, Lepton, 302.AI, xAI (Grok)… и другие OpenAI-совместимые платформы.

Все провайдеры объявляются через атрибут `[AiClient]`; `AiClientRegistry` автоматически сканирует и регистрирует при запуске — нулевая конфигурация для новых провайдеров.

---

## Быстрый старт

### 1. Только AI SDK

```bash
dotnet add package NewLife.AI
```

```csharp
using NewLife.AI.Clients;

// Одиночный раунд чата
using var client = new DashScopeChatClient("your-api-key", "qwen-plus");
var reply = await client.ChatAsync("Объясните большие языковые модели в трёх предложениях");
Console.WriteLine(reply);

// Многоролевые сообщения (массив кортежей, без ручного создания ChatMessage)
var reply2 = await client.ChatAsync([
    ("system", "Вы — профессиональный ассистент по разработке на C#"),
    ("user", "Объясните разницу между ValueTask и Task"),
]);

// Потоковый вывод
await foreach (var chunk in client.GetStreamingResponseAsync([
    new ChatMessage { Role = "user", Content = "Напишите короткое стихотворение о коде" }
], new ChatOptions()))
{
    Console.Write(chunk.Text);
}
```

### 2. Внедрение зависимостей ASP.NET Core

```bash
dotnet add package NewLife.AI.Extensions
```

```csharp
// Регистрация сервиса
builder.Services.AddDashScope("your-api-key", "qwen-plus");

// Сосуществование нескольких провайдеров через Keyed
builder.Services.AddOpenAI("openai-key", serviceKey: "openai");
builder.Services.AddAnthropic("anthropic-key", serviceKey: "anthropic");

// Внедрение и использование
public class MyService(IChatClient chatClient)
{
    public Task<String> ChatAsync(String question)
        => chatClient.ChatAsync(question);
}
```

### 3. Вызовы функций (Инструменты)

```csharp
public class MyTools
{
    /// <summary>Получить погоду для указанного города</summary>
    [ToolDescription("get_weather")]
    public async Task<String> GetWeatherAsync(
        [Description("Название города")] String city)
        => $"{city}: Солнечно, 22°C сегодня";
}

// Регистрация инструментов
var registry = new ToolRegistry();
registry.AddTools<MyTools>(new MyTools());

// Добавление в конвейер — автоматический многораундовый цикл вызовов инструментов
var client = rawClient.AsBuilder()
    .UseTools(registry)
    .Build();

// Модель автоматически вызывает get_weather("Пекин"), возвращает итоговый текстовый ответ
var reply = await client.ChatAsync("Какая сегодня погода в Пекине?");
```

### 4. Ограниченное рассуждение (паттерн ReAct)

Когда ИИ склонен угадывать или срезать углы на сложных задачах, используйте **формат ReAct** в System Prompt для принудительного пошагового рассуждения. `ToolChatClient` имеет встроенный цикл `while` (`MaxIterations = 10`) — не нужно писать Агента вручную.

```csharp
var client = rawClient.AsBuilder()
    .UseTools(registry)
    .Build();

var reply = await client.ChatAsync([
    ("system",
        "Вы должны рассуждать пошагово в следующем формате. Не пропускайте шаги и не угадывайте напрямую:\n" +
        "Thought: <проанализируйте, что нужно сделать>\n" +
        "Action: <какой инструмент вызвать и параметры>\n" +
        "Observation: <проанализируйте результат инструмента>\n" +
        "(Повторяйте Thought/Action/Observation, пока не соберёте достаточно информации)\n" +
        "Answer: <окончательный вывод на основе наблюдений>\n\n" +
        "Правило: Не давайте Answer без предварительного вызова инструмента."),
    ("user", "Подходит ли погода в Пекине сегодня для занятий спортом на улице?"),
]);
```

### 5. Запуск полного веб-приложения чата

```bash
git clone https://github.com/NewLifeX/NewLife.AI.git
cd NewLife.AI

# Сборка фронтенда (требуется Node.js + pnpm)
cd Web && pnpm install && pnpm build && cd ..

# Запуск
cd NewLife.ChatAI
dotnet run --framework net8.0
```

Откройте `http://localhost:5000` в браузере — по умолчанию SQLite, готово к использованию. При первом запуске настройте API-ключи провайдеров через `/Admin`.

Вы также можете встроить `NewLife.ChatAI` в существующий проект через NuGet:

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

## API-шлюз

NewLife.ChatAI включает встроенный мультипротокольный AI-шлюз. Сторонние системы могут подключаться без модификаций — все пути проходят через внедрение памяти и улучшение навыков.

| Протокол | Маршрут | Описание |
|----------|---------|----------|
| OpenAI ChatCompletions | `POST /v1/chat/completions` | Потоковый / не потоковый / вызовы функций / зрение |
| OpenAI Responses | `POST /v1/responses` | Модели рассуждения o3 / gpt-5 |
| Anthropic Messages | `POST /v1/messages` | Серия Claude |
| Google Gemini | `POST /v1/gemini/...` | Серия Gemini |
| Генерация изображений | `POST /v1/images/generations` | Text-to-Image |
| Редактирование изображений | `POST /v1/images/edits` | Inpainting (multipart/form-data) |
| Обнаружение моделей | `GET /v1/models` | Список доступных моделей |

**Аутентификация**: `Authorization: Bearer sk-xxxx` (AppKey)

**Особенности**: Экспоненциальная повторная попытка при ошибке 429 (случайный джиттер, до 5 попыток); автоматическая запись использования токенов; двумерная статистика по AppKey + Пользователь

---

## 袪邪褋褕懈褉械薪懈械 VS Code: NewLife AI Provider

袩芯写泻谢褞褔懈褌械 DeepSeek, Alibaba Cloud Bailian, Tencent Hunyuan, Volcengine Ark, SiliconFlow, Moonshot, Zhipu, **褕谢褞蟹 NewLife AI** (褋芯胁屑械褋褌懈屑褘泄 褋 OpenAI endpoint ChatAI) 懈 写芯 3 褋芯斜褋褌胁械薪薪褘褏 endpoint, 褋芯胁屑械褋褌懈屑褘褏 褋 OpenAI, 泻 **VS Code Chat / Copilot Chat**. 袠褋锌芯谢褜蟹褍泄褌械 褋胁芯泄 API-泻谢褞褔, 胁褘斜懈褉邪泄褌械 屑芯写械谢懈 胁 褋谐褉褍锌锌懈褉芯胁邪薪薪芯屑 褋械谢械泻褌芯褉械 懈 锌褉芯褋屑邪褌褉懈胁邪泄褌械 **褉邪褋褏芯写 锌芯 蟹邪锌褉芯褋邪屑 懈 芯褑械薪泻褍 褋褌芯懈屑芯褋褌懈** 薪邪 谢芯泻邪谢褜薪芯泄 锌邪薪械谢懈 鈥?斜械蟹 锌褉芯泻褋懈, 斜械蟹 褌械谢械屑械褌褉懈懈, 泻谢褞褔懈 褏褉邪薪褟褌褋褟 胁 `SecretStorage`.

- **袧械褋泻芯谢褜泻芯 锌褉芯胁邪泄写械褉芯胁, 芯写懈薪 褋械谢械泻褌芯褉**: 泻邪卸写褘泄 锌褉芯胁邪泄写械褉 鈥?芯褌写械谢褜薪邪褟 谐褉褍锌锌邪; 芯斜褖懈械 屑芯写械谢懈 (薪邪锌褉懈屑械褉, DeepSeek 褍 薪械褋泻芯谢褜泻懈褏 芯斜谢邪泻芯胁) 锌芯泻邪蟹褘胁邪褞褌 褋胁芯泄 懈褋褌芯褔薪懈泻.
- **袗胁褌芯芯斜薪邪褉褍卸械薪懈械 屑芯写械谢械泄**: `GET /models`, 褌褉懈 褎芯褉屑邪褌邪 芯褌胁械褌邪 (OpenAI / 锌褉芯褋褌芯泄 屑邪褋褋懈胁 / Ollama); 薪械懈蟹胁械褋褌薪褘械 屑芯写械谢懈 锌芯屑械褔邪褞褌褋褟 泻邪泻 芦褌褉械斜褍褞褌褋褟 锌邪褉邪屑械褌褉褘禄, 邪 薪械 褍谐邪写褘胁邪褞褌褋褟.
- **袩芯卸褍褉薪邪谢褜薪褘泄 褍褔褢褌**: 芯写薪邪 褋褌褉芯泻邪 JSONL 薪邪 蟹邪锌褉芯褋 (锌芯 屑械褋褟褑邪屑, 锌芯 芯泻薪邪屑); 胁 锌褉懈芯褉懈褌械褌械 褉械邪谢褜薪褘泄 褉邪褋褏芯写, 芯褌褋褍褌褋褌胁褍褞褖懈械 写邪薪薪褘械 锌芯泻邪蟹褘胁邪褞褌褋褟 泻邪泻 *薪械懈蟹胁械褋褌薪芯*, 邪 薪械 0.
- **孝邪褉懈褎褘 锌懈泻 / 薪械锌懈泻**: DeepSeek 褌邪褉懈褎懈褑懈褉褍械褌褋褟 锌芯 锌械泻懈薪褋泻芯屑褍 胁褉械屑械薪懈 锌懈泻芯胁芯泄 薪邪谐褉褍蟹泻懈; 胁 薪械锌懈泻芯胁褘械 褔邪褋褘 写械泄褋褌胁褍械褌 锌芯谢芯胁懈薪薪邪褟 褑械薪邪, 锌褉懈屑械薪褟械屑邪褟 薪邪 屑芯屑械薪褌 蟹邪锌褉芯褋邪.
- **袗薪邪谢懈蟹 褋械褋褋懈泄**: 褔懈褌邪械褌 谢芯泻邪谢褜薪芯械 褏褉邪薪懈谢懈褖械 褋械褋褋懈泄 Copilot (褌芯谢褜泻芯 褔褌械薪懈械), 锌芯泻邪蟹褘胁邪褟 褉械邪谢褜薪褘械 蟹邪谐芯谢芯胁泻懈 褋械褋褋懈泄, 懈蟹屑械薪械薪懈褟 泻芯写邪 (+/-/褎邪泄谢褘) 懈 褍褉芯胁械薪褜 屑褘褕谢械薪懈褟; 蟹邪锌褉芯褋褘 锌褉懈胁褟蟹褘胁邪褞褌褋褟 锌芯 id 褋械褋褋懈懈 懈谢懈 胁褉械屑械薪薪芯屑褍 芯泻薪褍.
- **袙械斜-懈薪褋褌褉褍屑械薪褌褘 DeepSeek**: 芯锌褑懈芯薪邪谢褜薪褘械 褋械褉胁械褉薪褘械 `deepseek_web_search` / `deepseek_read_url` 写谢褟 `deepseek-flash`.
- **袨锌芯胁械褖械薪懈褟 芯 斜褞写卸械褌械**: 写薪械胁薪芯泄/屑械褋褟褔薪褘泄 斜褞写卸械褌 锌褉械写褍锌褉械卸写邪械褌 薪邪 80% / 100%, 薪械 斜谢芯泻懈褉褍褟 蟹邪锌褉芯褋褘.

![NewLife AI Provider usage dashboard](Doc/vscode-dashboard.en.png)

![Manage model providers](Doc/vscode-manage-models.en.png)

校褋褌邪薪芯胁懈褌械 懈蟹 Marketplace (**懈蟹写邪褌械谢褜 `NewLife`, 褉邪褋褕懈褉械薪懈械 `newlife-ai-provider`**) 懈谢懈 褔械褉械蟹 VSIX, 蟹邪褌械屑 胁褘锌芯谢薪懈褌械 `NewLife AI: Manage Model Providers` 懈蟹 泻芯屑邪薪写薪芯泄 锌邪谢懈褌褉褘. 孝褉械斜褍械褌褋褟 薪邪褋褌芯谢褜薪褘泄 VS Code 1.104+ 褋 Copilot Chat. 袩芯写褉芯斜薪芯褋褌懈 鈥?胁 [README 褉邪褋褕懈褉械薪懈褟](NewLife.AI.VSCode/README.en.md).

---

---

## Разработка расширений

### Добавление нового ИИ-провайдера

Унаследуйте от `OpenAIChatClient`, добавьте атрибут `[AiClient]` — `AiClientRegistry` автоматически сканирует при запуске:

```csharp
[AiClient("MyAI", "Мой сервис", "https://api.myai.com/v1",
    Description = "Пользовательский ИИ-сервис")]
[AiClientModel("myai-latest", "MyAI Latest", Code = "MyAI",
    FunctionCalling = true, Vision = true)]
public class MyAiChatClient : OpenAIChatClient
{
    public MyAiChatClient() { }
    public MyAiChatClient(String apiKey, String? model = null, String? endpoint = null)
        : base(apiKey, model, endpoint) { }
}
```

### Добавление нового инструмента

```csharp
public class MyTools
{
    /// <summary>Получить текущее время</summary>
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

## Документация

| Документ | Описание |
|----------|----------|
| [Спецификация требований](Doc/需求文档.md) | Цели продукта, список функций, нефункциональные требования |
| [Архитектурный дизайн](Doc/架构设计.md) | 4-слойная архитектура, детали дизайна модулей |
| [Фреймворк оркестрации ИИ](Doc/AI编排框架需求.md) | Дизайн инструментов / агентов / планировщика |
| [Требования к API-шлюзу](Doc/API网关需求.md) | Детали адаптации протоколов шлюза |
| [Архитектура MCP](Doc/MCP架构.md) | Дизайн клиента и сервера MCP |
| [Управление навыками](Doc/技能管理需求.md) | Детальный дизайн системы навыков |
| [Система самообучения](Doc/自学习系统需求.md) | Анализ разговоров + извлечение памяти |
| [Поток сохранения данных чата](../Doc/新架构-核心数据流说明.md) | Детальный процесс MessageFlow |
| [Список функциональных модулей](Doc/功能清单.md) | Полный перечень функций |

---

## Связанные проекты

- [NewLife.Core](https://github.com/NewLifeX/X) — Базовая библиотека .NET
- [XCode](https://github.com/NewLifeX/X) — ORM-фреймворк для работы с данными
- [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) — Платформа быстрой разработки

## Карта экосистемы

Экосистема NewLife организована по уровням зависимостей: каждый проект версионируется и выпускается независимо. Приведённая ниже карта дословно совпадает во всех репозиториях NewLife; каждый проект ссылается на репозиторий с исходным кодом и соответствующий пакет NuGet.

| Проект | Что делает | Загрузки |
| --- | --- | --- |
| **Базовый слой** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | Базовая библиотека экосистемы NewLife: логирование, конфигурация, кэширование, сетевые функции, сериализация, планировщик задач и APM-трассировка в одном наборе, сочетающем высокую производительность с минимальными выделениями памяти. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | Высокопроизводительное промежуточное ПО для данных на .NET: многоуровневый кэш, автоматическое секционирование таблиц и баз данных и строго типизированные запросы позволяют работать с таблицами в десятки миллиардов строк; поддерживаются десятки СУБД. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | Высокопроизводительная библиотека сетевого взаимодействия для .NET с поддержкой TCP/UDP и SRMP: на одной машине измерено 1,77 млн pps и 4 млн долгоживущих TCP-соединений. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | Единая платформа удалённого взаимодействия для .NET: на базе SRMP, HTTP и WebSocket реализованы RPC, потоковая передача, доставка команд устройствам и автоматическое обновление. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | Кроссплатформенная сервисная платформа для длительно работающих .NET-приложений: устанавливает программу как системную службу и централизованно обеспечивает запуск, остановку, мониторинг, перезапуск и самовосстановление. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | Набор шаблонов dotnet new для проектов NewLife: панели администрирования, WebApi, уровень данных, фоновые задачи, системные демоны и сетевые сервисы. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **Хранение данных и обмен сообщениями** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | Высокопроизводительный клиент Redis для .NET: задержка в микросекундах, встроенные пул соединений и очереди сообщений, поддержка Redis в Alibaba Cloud, Tencent Cloud и Huawei Cloud. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | Полностью управляемый клиент RocketMQ для .NET: подключение по двум протоколам, Remoting и gRPC, без сторонних зависимостей; совместим с Apache RocketMQ и облачными очередями сообщений разных провайдеров. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | Реализация протокола MQTT без сторонних зависимостей: один пакет предоставляет и клиент, и брокер, охватывает версии 3.1–5.0 и включает кластеризацию, мосты и движок правил. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | Гибридная база данных на чистом C#: работает во встраиваемом и сетевом режимах; единый движок объединяет реляционное хранилище, временные ряды, очередь сообщений и хранилище «ключ — значение». Для резервной копии и переноса достаточно скопировать папку. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | Драйвер MySQL ADO.NET на чистом C# без сторонних зависимостей: конвейерная пакетная запись и асинхронность на всём пути выполнения повышают пропускную способность; поддерживает XCode и EF. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | Драйвер TDengine ADO.NET на чистом C#: по адресу автоматически выбирает REST, WebSocket или нативный RPC; для первых двух локальные динамические библиотеки не требуются. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | Драйвер ADO.NET на чистом C# без сторонних зависимостей: один пакет поддерживает PrestoDB и Trino, в первую очередь адаптирован к XCode, а также поддерживает EF Core/EF6 в режиме только для чтения. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **Web и распределённые системы** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | Инфраструктура для быстрой разработки административных панелей на .NET: достаточно определить сущности, чтобы получить панель с правами пользователей и стандартным API; встроены SSO, сервер OAuth и мультиарендность. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.Vue](https://github.com/NewLifeX/NewLife.Cube/tree/master/NewLife.Cube.Vue) | Интерфейсная тема Cube на Vue 3 и Element Plus: после определения контроллеров и метаданных полей на сервере сразу получаются готовые CRUD-страницы; поддерживаются локальные переопределения и подключение в качестве микрофронтенда. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.Vue?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.Vue) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | Интерфейсная тема Cube на React 19 и Ant Design 6: по метаданным полей с сервера строит списки и формы; вместе с NewLife.Cube достаточно подключить пакет, чтобы получить полноценную административную панель. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | Единая платформа для распределённых приложений: регистрация и обнаружение, конфигурация, мониторинг, публикация и шлюз; для подключения достаточно двух строк кода в приложении и одного агента на узле. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | Платформа распределённого планирования задач и вычислений над данными в реальном времени на чистом .NET: большие задачи делятся на параллельные шарды, при сбое выполнение автоматически повторяется, а бизнес-логике достаточно написать один Handler. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **AI, пользовательские интерфейсы и компьютерное зрение** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | Открытая базовая библиотека AI для .NET: единый интерфейс IChatClient для подключения 47 поставщиков моделей; поддерживает вызов функций, MCP, мультимодальность и мультиагентные сценарии. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [ChatAI](https://github.com/NewLifeX/NewLife.AI/tree/master/NewLife.ChatAI) | Открытая стандартная веб-система диалога и AI-шлюз на основе NewLife.AI: диалоги с несколькими моделями, управление навыками и учёт использования; развёртывается отдельно или встраивается в ASP.NET Core. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.ChatAI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.ChatAI) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | Полностью управляемая базовая библиотека изображений для .NET: кодирование и декодирование многих форматов, обработка пикселей и 2D-рендеринг без системных графических компонентов; поддерживает NativeAOT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Imaging?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Imaging) |
| [NewLife.UI](https://github.com/NewLifeX/NewLife.UI) | Кроссплатформенный UI-фреймворк для промышленных HMI, панелей мониторинга и офисных приложений на китайском импортозамещающем ИТ-стеке: полностью управляемый, предоставляет дерево интерфейса, компоновку, стили и маршрутизацию ввода; приоритет — нативный мост, запасной вариант — собственная отрисовка. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UI) |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | Библиотека компьютерного зрения для .NET: преобразует пиксели в пригодные для поиска и принятия решений результаты — текст, штрихкоды, объекты и лица; движок распознавания можно заменять. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Vision?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Vision) |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | Библиотека машинного обучения для табличных и потоковых данных на .NET: четыре шага — получение данных, обучение, сохранение и прогнозирование — превращают бизнес-таблицу в готовую к развёртыванию модель; результаты внешнего обучения можно использовать через ONNX. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.ML?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.ML) |
| **Промышленность и IoT** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | Стандартная библиотека IoT: унифицированные интерфейсы драйверов, модель устройства и транспортные контракты отделяют IoT-платформу от аппаратных драйверов; содержит общие драйверы для последовательного порта, TCP, HTTP и других каналов. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | Библиотека промышленного протокола Modbus: реализованы ведущая и ведомая стороны, 19 функциональных кодов и передача по TCP/UDP/RTU/ASCII; поддерживает объединение последовательных адресов для пакетного сбора данных. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | Библиотека протокола Siemens S7: полностью управляемый доступ к семействам от S7-200 до S7-1500, чтение и запись DB и областей ввода-вывода, встроенный симулятор ПЛК; может использоваться как стандартный драйвер IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | Библиотека протоколов ПЛК Omron: FINS/TCP, FINS/UDP и HostLink охватывают модели с сетевым интерфейсом и последовательным портом; без сторонних зависимостей реализованы чтение и запись областей памяти и мониторинг устройств. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | Библиотека связи с ПЛК Mitsubishi: последовательный FxLinks и кадры MC и SLMP по Ethernet охватывают семейства FX, Q, iQ-R и другие; полностью управляемая, без зависимости от коммерческих лицензируемых библиотек. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | Драйвер связи с ПЛК Schneider: на основе Modbus TCP разбирает нативные адреса %MW, %M, %I, %QW и другие; чтение и запись по тегам и автоматическое преобразование типов скрывают детали протокола. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | Драйверы протоколов OPC UA и OPC DA: оба типа OPC-серверов объединены в единый интерфейс чтения и записи точек IoT; результаты содержат код качества и метку времени; ориентированы на управление технологическими процессами и сбор данных в производстве. | [![OPC UA](https://img.shields.io/nuget/dt/NewLife.OpcUa?style=flat-square&logo=nuget&label=OPC%20UA)](https://www.nuget.org/packages/NewLife.OpcUa) [![OPC DA](https://img.shields.io/nuget/dt/NewLife.OpcDa?style=flat-square&logo=nuget&label=OPC%20DA)](https://www.nuget.org/packages/NewLife.OpcDa) |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | Стек протокола автоматизации зданий BACnet/IP: полностью управляемая реализация обнаружения устройств, чтения и записи свойств, подписки на изменения COV и обработки тревожных событий; есть клиент и сервер, может использоваться как драйвер IoT-платформы. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | Полный стек сетевого сервера и сервера приложений LoRaWAN: реализован на чистом C#, подключает шлюзы Semtech, поддерживает активацию OTAA/ABP, нисходящее планирование для классов A/C и сохранение данных. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | Лёгкая IoT-платформа и пограничный шлюз: собирает данные устройств через драйверы NewLife.IoT, передаёт их внешним системам по HTTP/MQTT и доставляет команды управления; может служить каркасом для собственной платформы. | — |
| **Телематика транспорта** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | Полный контур позиционирования и мониторинга транспорта JT/T 808: три версии протокола — 2011, 2013 и 2019 — и более 70 типов сообщений; в комплекте TCP-шлюз, веб-панель управления и сервис-потребитель. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | Протокол взаимодействия платформ JT/T 809: клиент и сервер для вышестоящих и нижестоящих платформ транспортного надзора, шифрование канала, три версии бизнес-сообщений — 2011, 2013 и 2019. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | Протокол автомобильного видео JT/T 1078: разбирает RTP и переупаковывает его в FLV/fMP4, обеспечивает приём по TCP/UDP, прямые трансляции через HTTP/WebSocket и воспроизведение записей. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **Прикладные компоненты** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | Открытая библиотека офисных документов для .NET: без внешних зависимостей читает и записывает Excel, Word, PPT, PDF и другие форматы; для редактирования с помощью AI предоставляет снимок структуры и патчи по якорям. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | Кроссплатформенная библиотека обработки звука для .NET: кодеки, DSP, предобработка речи и чтение/запись контейнеров реализованы в первую очередь на полностью управляемом коде; сигнальную цепочку можно свободно комбинировать. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | Библиотека видео для .NET, ориентированная на мониторинг IoT и потоковое вещание в реальном времени: покадровый API для работы с кодеками, контейнерами и публикацией потока; охватывает ONVIF, GB/T 28181 и другие видеосценарии. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | Единый интерфейс IMap объединяет геосервисы Baidu, AMap, Tencent, Tianditu и других: встроены взаимное преобразование координат и механизм автоматического отключения при сбоях для нескольких ключей; сменить поставщика можно без изменений в бизнес-коде. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | Серверная библиотека геолокации IPv4: в офлайн-режиме двоичный поиск по отображённому в память файлу избавляет от загрузки всей таблицы; онлайн-режим доступен как опция и использует кэш; файлы данных обновляются автоматически. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | Офлайн-библиотека китайских праздников для учёта посещаемости, составления графиков и тарификации: содержит праздничные дни и переносы выходных за прошедшие годы, умеет рассчитывать праздники на будущие годы, а также включает лунный календарь и 24 солнечных сезона. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **Инструменты и продукты** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | Кроссплатформенный офлайн-инструментарий для разработчиков и инженеров эксплуатации: генерация кода, отладка сетей и промышленного оборудования, шифрование и расшифровка, работа с регулярными выражениями и текстом, а также другие повседневные задачи. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | Библиотека управления порядком выполнения тестов xUnit: поддерживает запуск в порядке исходного кода и указание приоритета атрибутом TestOrder, чтобы зависимые по порядку тесты выполнялись как ожидается. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [XProxy](https://github.com/NewLifeX/XProxy) | Хост прокси-сервера: в одном процессе одновременно обслуживает NAT-перенаправление портов, прямой и обратный HTTP-прокси; устанавливается как системная служба, поддерживает горячую перезагрузку конфигурации и NativeAOT. | — |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | Готовая к работе платформа для самостоятельного размещения Git: поддерживает публичные и приватные репозитории, права доступа двух уровней — для команд и отдельных пользователей, встроенные просмотр кода, Blame и аудит операций. | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | Установщик среды выполнения .NET, запускаемый на старом хосте: автоматически выбирает версию LTS/STS для системы и устанавливает её в тихом режиме; работает в старых версиях Windows и Linux. | — |

> Бейджи показывают основной пакет NuGet каждого проекта; для OPC рядом показаны пакеты UA и DA. Остальные тематические пакеты, пакеты расширений и сопутствующие пакеты смотрите на соответствующих страницах NuGet. Другие компоненты, не перечисленные в таблице (расширения Office, различные драйверы протоколов, темы оформления и т. п.), см. в [организации NewLifeX](https://github.com/NewLifeX) и на [newlifex.com](https://newlifex.com).

## Команда

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

Команда NewLife основана в 2002 году; более двадцати лет она работает в экосистеме технологий .NET, IoT и AI, ведёт почти сотню открытых проектов (в карту экосистемы входят 48 основных проектов) и следует девизу «в учении нет старших — мастерство приносит уважение».

Открытые проекты охватывают энергетику, логистику и экспресс-доставку, здравоохранение, автомобильную электронику, промышленную автоматизацию, образование, трансграничную электронную коммерцию, управление предприятиями, интернет-индустрию, большие данные и сферу импортозамещения ИТ, предоставляя для этих отраслей интегрированные программно-аппаратные решения.

Компоненты с открытым исходным кодом скачали с NuGet <!--nuget-total:start-->6.97M<!--nuget-total:end--> раз (по всей экосистеме, по состоянию на 2026-12).

Сайт: https://newlifex.com · Организация с открытым исходным кодом: https://github.com/NewLifeX · NuGet: https://www.nuget.org/profiles/newlife

<details>
<summary>Официальный аккаунт WeChat: 智能大石头 (отсканируйте, чтобы подписаться)</summary>

![智能大石头](https://newlifex.com/stone.jpg)

</details>

## Лицензия

[Лицензия MIT](LICENSE)

Приветствуются Issues и Pull Requests.

- GitHub: https://github.com/NewLifeX/NewLife.AI
- Сайт: https://newlifex.com
- QQ группа: 1600800
