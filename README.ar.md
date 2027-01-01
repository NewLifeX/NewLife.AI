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
🌐 [English](README.md) | [简体中文](README.zh-CN.md) | [繁體中文](README.zh-TW.md) | [Español](README.es.md) | [Deutsch](README.de.md) | [日本語](README.ja.md) | [Français](README.fr.md) | [Português](README.pt.md) | [Русский](README.ru.md) | [Italiano](README.it.md) | [Nederlands](README.nl.md) | [Polski](README.pl.md) | [Türkçe](README.tr.md) | [Bahasa Indonesia](README.id.md) | [فارسی](README.fa.md) | [한국어](README.ko.md) | [Tiếng Việt](README.vi.md) | [ไทย](README.th.md) | [Bahasa Melayu](README.ms.md)
<!-- lang:end -->

> ⚠️ قد تتأخر هذه الترجمة عن أحدث نسخة؛ المحتوى المعتمد هو [English README](README.md).

## مقدمة

**NewLife.AI** مكتبة أساس مفتوحة المصدر للذكاء الاصطناعي في منظومة .NET، توفّر واجهة موحّدة `IChatClient` تغلّف **46 من مزوّدي نماذج اللغة الكبيرة (LLM) السائدين**. وتتضمّن استدعاء الدوال المدمج، وبروتوكول MCP، والإخراج المتدفّق، ودعم الوسائط المتعددة، وقدرات الوكلاء المتعددين، ويمكن تضمينها كحزمة NuGet في أي مشروع .NET (`net45 → net11.0`، وجاهزة لـ NativeAOT).

توفّر المكتبة **31 لغة وقت تشغيل** (المصدر بالإنجليزية مع تراجع تلقائي)، وتستهدف Windows وLinux وmacOS وAndroid وiOS عبر معماريات x64 / x86 / arm64 / arm / loongarch64 / riscv64 / s390x.

**NewLife.ChatAI** تطبيق دردشة ويب متكامل مبني على NewLife.AI (ASP.NET Core)، يقدّم واجهة أمامية للدردشة متعددة النماذج جاهزة للاستخدام، وبوابة ذكاء اصطناعي موحّدة، وتطوّرًا تلقائيًا للذاكرة. ويمكن نشره بشكل مستقل أو تضمينه في مشاريع ASP.NET Core القائمة عبر NuGet.

---

## الميزات الأساسية

- **جاهزية NativeAOT**: تفعيل `IsAotCompatible` على net8.0/net10.0/net11.0، ومصفوفة فحص دخاني لـ NativeAOT من 41 سيناريو عبر Windows / Linux / macOS وx64 / arm64 / loongarch64
- **31 لغة وقت تشغيل**: رسائل المصدر بالإنجليزية مع جداول لغات مُجمّعة؛ وتعود الترجمات المفقودة إلى الإنجليزية، دون الحاجة إلى تغييرات في الشيفرة لإضافة لغات جديدة
- **46 مزوّد ذكاء اصطناعي، 6 بروتوكولات**: OpenAI / Anthropic / Gemini / Tongyi DashScope / Ollama / AWS Bedrock — التبديل بسطر واحد من الشيفرة
- **واجهة `IChatClient` موحّدة**: متوافقة مع مواصفات MEAI — الدور الواحد والبث المتدفّق واستدعاء الدوال والوسائط المتعددة كلها عبر واجهة برمجية واحدة
- **استدعاء الدوال (الأدوات)**: السمة `[ToolDescription]` تولّد JSON Schema تلقائيًا؛ وحلقة متعددة الأدوار في `ToolChatClient`؛ وأدوات مدمجة للبحث / الطقس / الترجمة / كشط الويب / تحديد موقع IP
- **دعم MCP ثنائي الاتجاه**: يتصل العميل بخوادم MCP خارجية (stdio / HTTP SSE)؛ ويكشف الخادم الأدوات المحلية كخدمات MCP قياسية
- **Turn & Step Runtime**: `TurnRun` / `ITurnHost` for turn events and continuation, `TurnProfile` with ten narrow plugin slots, and `ToolStepLoop` with per-step `IStepRequestPolicy` shaping; legacy `IChatHandler` / `IChatFilter` APIs are removed
- **تطوّر ذاكرة المستخدم**: يستخرج تلقائيًا 10 فئات من الذكريات المهيكلة من المحادثات — كلما تحدثت أكثر، فهمك أفضل
- **بوابة ذكاء اصطناعي موحّدة**: متوافقة مع بروتوكولات OpenAI / Anthropic / Gemini؛ وتكيّف تلقائي بين snake_case/camelCase؛ وتعدد مستأجرين عبر AppKey؛ وإعادة محاولة بتراجع أُسّي عند استجابة 429 من المنبع
- **نظام المهارات**: إعادة استخدام أوامر Markdown، ومراجع `@` التكرارية، وتفعيل تلقائي بكلمات التفعيل
- **وكلاء متعددون**: `ConversableAgent` / `GroupChat` / `ParallelGroupChat` / `FunctionCallingPlanner`
- **واجهة ويب React 19**: بث SSE + إعدادات دردشة مسبقة + معاينة فورية لـ Artifact (HTML/SVG/Mermaid) + تفرّع المحادثة + تصوّر استدعاءات الأدوات + توقيت الاستدلال + الوسائط المتعددة
- **طبقة تطوّر المعرفة**: تقطير المعرفة تلقائيًا من المحادثات، وبناء قاعدة معرفة قابلة للبحث مع تصفح جدول المحتويات والبحث الدلالي المتجهي
- **تركيب الكلام TTS**: دعم DashScope TTS وCosyVoice V3.5؛ وتركيب كلام متدفّق؛ وواجهة TTS مخصصة للواجهة الأمامية
- **التضمين / الاسترجاع المتجهي**: HashTextEmbedder v2 وتخزين متجهي مدمجان؛ وترميز مستندات قاعدة المعرفة والبحث الدلالي
- **تعزيز الوكلاء المتعددين**: وكيلا ReflectionAgent وReviewAgent الجديدان؛ وتفكيك المهام المعقدة مع تجميع متوازٍ للوكلاء الفرعيين
- **نقاط تحقق بمشاركة بشرية (Human-in-the-Loop)**: اختيار بشري فوري بين خيارات متعددة المسارات من الذكاء الاصطناعي؛ ونقاط تحقق لقرارات جماعية متعددة الأسئلة
- **تعزيز استدعاء الأدوات**: نشر سياق ToolCallContext؛ وقاطع دائرة لمزوّد الأدوات؛ وتصفية ظهور الأدوات على مستوى الجلسة؛ وإرجاع أخطاء مهيكل مع نظام أذونات ثلاثي المستويات
- **تطوّر الذاكرة**: خدمة توحيد الذاكرة مع إزالة التكرار/الدمج/الانتهاء؛ وذاكرة تعلّم تستخرج تلقائيًا معرفة مهيكلة من المحادثات

---

## مزوّدو الذكاء الاصطناعي المدعومون

46 مزوّدًا: **9 عملاء بروتوكولات مستقلة + 37 محوّلًا متوافقًا مع OpenAI**.

### تطبيقات البروتوكولات المستقلة (9)

| المزوّد | البروتوكول | الميزات |
|----------|----------|----------|
| OpenAI | ChatCompletions / Responses | الرؤية / استدعاء الدوال / توليد الصور / استدلال o3 |
| DeepSeek | DeepSeek API | reasoning_content / معاملات DeepSeek v4 الحصرية |
| Anthropic | Messages | Claude 3.5 / Claude 4 |
| Google | Gemini | Gemini 1.5 / 2.0 / 2.5 |
| Alibaba Cloud | DashScope | qwen-plus / qwen-max / Omni متعدد الوسائط / Files API |
| Azure AI | Azure OpenAI | عنوان URL لاسم النشر + api-key |
| Ollama | Ollama API | llama / deepseek / qwen محلية |
| AWS Bedrock | SigV4 Signature | Claude / Llama / Titan / Mistral |
| NewLifeAI | Cascade Proxy | تجميع متعدد المزوّدين |
| (أخرى) | OpenAI Compatible | 37 منصة متوافقة |

### عائلة المتوافقين مع OpenAI (37)

Doubao (Volcano Engine)، Zhipu Qingyan (GLM)، Wenxin Yiyan، Moonshot (Kimi)، MiniMax، StepFun، Baichuan، iFlytek Spark، 01.AI، Mistral، Perplexity، Cohere، Together AI، Fireworks، OpenRouter، SiliconCloud، DeepInfra، Groq، Cerebras، Hyperbolic، Nebius، Novita، Lepton، 302.AI، xAI (Grok)… ومنصات أخرى متوافقة مع OpenAI.

يُعلن عن جميع المزوّدين عبر السمة `[AiClient]`؛ ويفحص `AiClientRegistry` ويسجّل تلقائيًا عند بدء التشغيل — دون أي إعداد للمزوّدين الجدد.

---

## البدء السريع

### 1. حزمة AI SDK فقط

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

### 2. حقن التبعيات في ASP.NET Core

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

### 3. استدعاء الدوال (الأدوات)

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

### 4. الاستدلال المقيّد (نمط ReAct)

عندما يميل الذكاء الاصطناعي إلى التخمين أو اتباع اختصارات في المشكلات المعقدة، استخدم **نمط ReAct** في System Prompt لفرض الاستدلال خطوة بخطوة. يتضمّن `ToolChatClient` حلقة `while` مدمجة (`MaxIterations = 10`) — دون حاجة إلى كتابة Agent يدويًا. ادمجه مع ReAct System Prompt لتقييد اتجاه الاستدلال في كل خطوة بقدر أكبر.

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

### 5. تشغيل تطبيق الدردشة الويب الكامل

```bash
git clone https://github.com/NewLifeX/NewLife.AI.git
cd NewLife.AI

# Build frontend (requires Node.js + pnpm)
cd Web && pnpm install && pnpm build && cd ..

# Start
cd NewLife.ChatAI
dotnet run --framework net8.0
```

افتح `http://localhost:5000` في متصفحك — SQLite افتراضيًا، وجاهز للاستخدام مباشرة. عند أول تشغيل، اضبط مفاتيح API للمزوّدين عبر `/Admin`.

يمكنك أيضًا تضمين `NewLife.ChatAI` في مشروع قائم عبر NuGet:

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

## بوابة API

يتضمّن NewLife.ChatAI بوابة ذكاء اصطناعي مدمجة متعددة البروتوكولات. يمكن للأنظمة الخارجية التكامل دون تعديل — إذ تمر جميع المسارات عبر حقن الذاكرة وتعزيز المهارات.

| البروتوكول | المسار | الوصف |
|----------|-------|-------------|
| OpenAI ChatCompletions | `POST /v1/chat/completions` | متدفّق / غير متدفّق / استدعاء الدوال / الرؤية |
| OpenAI Responses | `POST /v1/responses` | نماذج الاستدلال o3 / gpt-5 |
| Anthropic Messages | `POST /v1/messages` | سلسلة Claude |
| Google Gemini | `POST /v1/gemini/...` | سلسلة Gemini |
| Image Generation | `POST /v1/images/generations` | نص إلى صورة |
| Image Edit | `POST /v1/images/edits` | الترميم الداخلي (multipart/form-data) |
| Model Discovery | `GET /v1/models` | قائمة النماذج المتاحة |

**المصادقة**: `Authorization: Bearer sk-xxxx` (AppKey)

**الميزات**: إعادة محاولة بتراجع أُسّي عند استجابة 429 من المنبع (اهتزاز عشوائي، حتى 5 محاولات)؛ وتسجيل تلقائي لاستخدام Token؛ وإحصاءات ثنائية الأبعاد حسب AppKey + User

---

## إضافة VS Code: NewLife AI Provider

اربط DeepSeek وAlibaba Cloud Bailian وTencent Hunyuan وVolcengine Ark وSiliconFlow وMoonshot وZhipu و**بوابة NewLife AI** (نقطة نهاية ChatAI المتوافقة مع OpenAI) وما يصل إلى 3 نقاط نهاية مخصّصة متوافقة مع OpenAI بـ **VS Code Chat / Copilot Chat**. استخدم مفتاح API الخاص بك، واختر النماذج من منتقي مُجمّع حسب المجموعات، وراجع **الاستهلاك على مستوى كل طلب والتكلفة التقديرية** في لوحة معلومات محلية — بلا وسيط ولا إرسال بيانات، وتبقى المفاتيح في `SecretStorage` فقط.

- **مزوّدون متعددون، منتقي واحد**: كل مزوّد مجموعة مستقلة، والنماذج المشتركة تظهر مع مصدرها.
- **اكتشاف تلقائي للنماذج**: استدعاء `GET /models` مع دعم ثلاثة أشكال للاستجابة؛ النماذج غير المعروفة تُوسم "بحاجة إلى معاملات" بدلًا من التخمين.
- **سجل على مستوى الطلب**: صف JSONL لكل طلب، مع تفضيل الاستهلاك الفعلي، وعرض البيانات الناقصة كـ «غير معروف» لا كصفر.
- **تسعير وقت الذروة / خارج الذروة**: يُحاسب DeepSeek حسب ساعات الذروة بتوقيت بكين؛ وخارج الذروة بنصف السعر، ويُطبَّق وقت إرسال الطلب.
- **تحليل الجلسات**: قراءة مخزن جلسات Copilot المحلي بوضع القراءة فقط لعرض عناوين الجلسات الحقيقية وتغييرات الشيفرة (+/-/الملفات) ومستوى التفكير؛ وتُنسب الطلبات حسب معرّف الجلسة أو النطاق الزمني.
- **أدوات الويب في DeepSeek**: أدوات اختيارية على جانب الخادم للبحث/قراءة الصفحات من أجل `deepseek-flash`.
- **تنبيهات الميزانية**: تنبيه عند بلوغ 80% / 100% من ميزانية اليوم/الشهر دون إيقاف الطلبات.

![NewLife AI Provider usage dashboard](Doc/vscode-dashboard.en.png)

![Manage model providers](Doc/vscode-manage-models.en.png)

ثبّت من Marketplace (**publisher `NewLife`, extension `newlife-ai-provider`**) أو من ملف VSIX، ثم نفّذ `NewLife AI: Manage Model Providers` من لوحة الأوامر. يتطلب VS Code سطح المكتب 1.104+ مع Copilot Chat. راجع [README الإضافة](NewLife.AI.VSCode/README.en.md) للتفاصيل.

---

## تطوير الإضافات

### إضافة مزوّد ذكاء اصطناعي جديد

ورّث من `OpenAIChatClient` وأضف السمة `[AiClient]` — يفحص `AiClientRegistry` تلقائيًا عند بدء التشغيل:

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

### إضافة أداة جديدة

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

### Updated extension guide

The legacy IChatHandler / IChatFilter extension examples were removed. Use the Turn plugin and IStepRequestPolicy examples in [README.md](README.md) or [README.zh-CN.md](README.zh-CN.md); current architecture is in [New Architecture Core Data Flow](../Doc/新架构-核心数据流说明.md).


---

## التوثيق

| المستند | الوصف |
|----------|-------------|
| [مواصفات المتطلبات](Doc/需求文档.md) | أهداف المنتج، وقائمة الميزات، والمتطلبات غير الوظيفية |
| [تصميم البنية المعمارية](Doc/架构设计.md) | بنية من أربع طبقات، وتفاصيل تصميم الوحدات |
| [إطار تنسيق الذكاء الاصطناعي](Doc/AI编排框架需求.md) | تصميم الأدوات / الوكلاء / المخطِّط |
| [متطلبات بوابة API](Doc/API网关需求.md) | تفاصيل تكييف بروتوكولات البوابة |
| [بنية MCP](Doc/MCP架构.md) | تصميم عميل وخادم MCP |
| [إدارة المهارات](Doc/技能管理需求.md) | التصميم التفصيلي لنظام المهارات |
| [نظام التعلّم الذاتي](Doc/自学习系统需求.md) | تحليل المحادثات + استخراج الذاكرة |
| [تدفق حفظ بيانات الدردشة](../Doc/新架构-核心数据流说明.md) | العملية التفصيلية لـ MessageFlow |
| [توافق AOT](Doc/AOT兼容性分析.md) | حدود دعم NativeAOT، ومصفوفة الفحص الدخاني، وتغطية المنصات/المعماريات |
| [التعريب وقت التشغيل](Doc/多语言本地化.md) | 31 لغة وقت تشغيل، وجداول اللغات، وسير عمل المساهمة |
| [قائمة وحدات الميزات](Doc/功能清单.md) | جرد كامل للميزات |

---

## مشاريع ذات صلة

- [NewLife.Core](https://github.com/NewLifeX/X) — مكتبة أساس .NET
- [XCode](https://github.com/NewLifeX/X) — إطار بيانات ORM
- [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) — منصة تطوير سريع

## خريطة المنظومة

تُنظَّم منظومة NewLife في طبقات حسب التبعيات، ولكل مشروع إصداره المستقل ونشره المستقل. الخريطة أدناه متطابقة حرفيًا في جميع مستودعات NewLife؛ ويرتبط كل مشروع بمستودع الشيفرة وبحزمة NuGet المقابلة له.

| المشروع | الوظيفة | التنزيلات |
| --- | --- | --- |
| **الأساس** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | المكتبة الأساسية الجوهرية لمنظومة NewLife: توفّر بشكل موحّد التسجيل والتهيئة والتخزين المؤقت والشبكات والتسلسل والجدولة الزمنية وتتبّع APM، مع الجمع بين الأداء العالي وانخفاض تخصيص الذاكرة. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | وسيط بيانات .NET عالي الأداء: يوفّر التخزين المؤقت متعدد المستويات والتقسيم التلقائي للجداول وقواعد البيانات والاستعلامات قوية الأنواع، فيدعم جداول مفردة بمستوى عشرات المليارات من الصفوف ويتوافق مع عشرات قواعد البيانات. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | مكتبة اتصالات شبكية .NET عالية الأداء: تدعم TCP/UDP وبروتوكول SRMP، وسجّلت على جهاز واحد 1.77 مليون pps و4 ملايين اتصال طويل الأمد. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | إطار اتصال عن بُعد موحّد لـ .NET: يحمل RPC والدفع المتدفّق وإرسال أوامر الأجهزة والتحديث التلقائي عبر SRMP وHTTP وWebSocket. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | إطار خدمات متعدّد المنصات لتطبيقات .NET طويلة التشغيل: يثبّت البرنامج خدمة نظام، ويوفّر بشكل موحّد التشغيل والإيقاف والمراقبة وإعادة التشغيل والتعافي الذاتي. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | مجموعة قوالب dotnet new لمشاريع NewLife: تغطي لوحة الإدارة وWebApi وطبقة البيانات والمهام الخلفية وحراسة النظام وخدمات الشبكة. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **تخزين البيانات والرسائل** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | عميل Redis عالي الأداء لـ .NET: زمن استجابة بمستوى الميكروثانية، مع تجمّع اتصالات وقوائم رسائل مدمجين، ومتوافق مع Redis في Alibaba Cloud وTencent Cloud وHuawei Cloud. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | عميل RocketMQ مُدار بالكامل لـ .NET: يدعم الاتصال عبر Remoting وgRPC معًا، بلا اعتماديات خارجية، ومتوافق مع Apache RocketMQ وخدمات رسائل سحابية من مزوّدين متعددين. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | تنفيذ بروتوكول MQTT بلا اعتماديات خارجية: توفّر الحزمة نفسها العميل والوسيط Broker، وتغطي الإصدارات من 3.1 إلى 5.0، مع دعم العناقيد والتجسير ومحرّك قواعد مدمج. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | قاعدة بيانات هجينة بلغة C# خالصة: تعمل بوضعين مدمج وشبكي، ويدمج محرّك واحد العلائقية والسلاسل الزمنية وقوائم الرسائل ومخازن المفتاح-القيمة، ويكفي نسخ المجلد للنسخ الاحتياطي والترحيل. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | برنامج تشغيل MySQL ADO.NET بلغة C# خالصة وبلا اعتماديات خارجية: يرفع الإنتاجية عبر الكتابة الدفعية بأسلوب خط الأنابيب والتنفيذ غير المتزامن الشامل، ويدعم XCode وEF. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | برنامج تشغيل TDengine ADO.NET بلغة C# خالصة: يختار تلقائيًا وفق العنوان بين REST وWebSocket وRPC الأصلي، ولا يحتاج الأولان إلى مكتبات ديناميكية محلية. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | برنامج تشغيل ADO.NET بلغة C# خالصة وبلا اعتماديات خارجية: حزمة واحدة تتوافق مع PrestoDB وTrino، مع أولوية لدعم XCode ودعم EF Core/EF6 للقراءة فقط. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **Web والأنظمة الموزّعة** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | بنية تحتية سريعة لتطوير لوحات الإدارة على .NET: يكفي تعريف الكيانات لتحصل على لوحة إدارة بصلاحيات المستخدمين وواجهات API قياسية، مع دعم مدمج لـ SSO وخادم OAuth وتعدّد المستأجرين. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.Vue](https://github.com/NewLifeX/NewLife.Cube/tree/master/NewLife.Cube.Vue) | سمة واجهة أمامية لـ Cube مبنية على Vue 3 + Element Plus: يكفي تعريف المتحكّمات وبيانات الحقول الوصفية في الخلفية للحصول على صفحات CRUD جاهزة، مع دعم التجاوز الجزئي والتجميع بالواجهات المصغّرة. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.Vue?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.Vue) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | سمة واجهة أمامية لـ Cube مبنية على React 19 + Ant Design 6: تولّد القوائم والنماذج وفق بيانات الحقول الوصفية من الخلفية، ومع NewLife.Cube يكفي إضافة الحزمة للحصول على لوحة إدارة متكاملة. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | تجمع منصة واحدة تسجيل التطبيقات الموزّعة واكتشافها والتهيئة والمراقبة والنشر والبوابة؛ ويكفي التطبيق سطران من الشيفرة وتثبيت وكيل واحد على العقدة للانضمام. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | منصة توزيع المهام والحوسبة الفورية للبيانات بلغة .NET خالصة: تقسّم المهام الكبيرة إلى أجزاء متوازية وتعيد المحاولة تلقائيًا عند الفشل، ويكفي العمل كتابة Handler واحد. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **الذكاء الاصطناعي والواجهات والرؤية** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | مكتبة ذكاء اصطناعي مفتوحة المصدر لـ .NET: تربط 47 مزوّد خدمة نماذج عبر واجهة IChatClient الموحّدة، وتوفّر استدعاء الدوال وMCP والقدرات متعدّدة الوسائط والمتعدّدة الوكلاء. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [ChatAI](https://github.com/NewLifeX/NewLife.AI/tree/master/NewLife.ChatAI) | نظام محادثة ويب قياسي مفتوح المصدر وبوابة AI مبنيان على NewLife.AI: يوفّران المحادثة متعدّدة النماذج وإدارة المهارات والاستخدام، ويمكن نشرهما مستقلين أو تضمينهما في ASP.NET Core. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.ChatAI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.ChatAI) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | مكتبة صور .NET مُدارة بالكامل: تنجز الترميز وفك الترميز للصيغ المتعددة ومعالجة البكسلات والرسم ثنائي الأبعاد دون الحاجة إلى مكوّنات رسوميات النظام، وتدعم NativeAOT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Imaging?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Imaging) |
| [NewLife.UI](https://github.com/NewLifeX/NewLife.UI) | إطار واجهات متعدّد المنصات للواجهات البشرية-الآلية HMI في التحكّم الصناعي ولوحات المراقبة ومكاتب الابتكار التقني المحلي: يوفّر بأسلوب مُدار بالكامل شجرة الواجهة والتخطيط والأنماط وتوجيه الإدخال، مع أولوية للجسر الأصلي والرسم الذاتي كبديل احتياطي. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UI) |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | مكتبة فهم بصري لـ .NET: تحوّل البكسلات إلى نصوص وباركود وأجسام ووجوه قابلة للبحث واتخاذ القرار، مع محرّك تعرّف قابل للاستبدال. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Vision?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Vision) |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | مكتبة تعلّم آلي لبيانات الجداول والبيانات المتدفّقة لـ .NET: تحوّل جداول العمل إلى نماذج قابلة للنشر عبر أربع خطوات هي جلب البيانات والتدريب والحفظ والتنبؤ، وتعيد استخدام نتائج التدريب الخارجية عبر ONNX. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.ML?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.ML) |
| **الصناعة وإنترنت الأشياء** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | مكتبة معايير لإنترنت الأشياء: تعرّف واجهة موحّدة لبرامج التشغيل ونموذج الأجهزة وعقود النقل، وتفصل منصات IoT عن برامج تشغيل العتاد، وتوفّر برامج تشغيل عامة للمنفذ التسلسلي وTCP وHTTP. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | مكتبة بروتوكول Modbus للمواقع الصناعية: تجمع طرفي الرئيس والتابع، وتغطي 19 رمز وظيفة والنقل عبر TCP/UDP/RTU/ASCII، وتدعم الجمع الدفعي بدمج العناوين المتتالية. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | مكتبة بروتوكول Siemens S7: تصل بأسلوب مُدار بالكامل إلى سلاسل S7-200 حتى S7-1500 وغيرها، وتدعم قراءة نطاقات DB ومناطق الإدخال/الإخراج وكتابتها، وتضمّ محاكي PLC مدمجًا ويمكن استخدامها برنامج تشغيل قياسيًا لـ IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | مكتبة بروتوكول PLC من Omron: تغطي طرازات الشبكة والمنفذ التسلسلي عبر FINS/TCP وFINS/UDP وHostLink، وتنجز قراءة مناطق التخزين وكتابتها ومراقبة الأجهزة بلا اعتماديات خارجية. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | مكتبة اتصال PLC من Mitsubishi: تغطي سلاسل FX وQ وiQ-R وغيرها عبر FxLinks التسلسلي وإطارات MC وSLMP الإيثرنت، وهي مُدارة بالكامل ولا تعتمد على مكتبات ترخيص تجارية. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | برنامج تشغيل اتصال PLC من Schneider: يحلّل العناوين الأصلية مثل %MW و%M و%I و%QW عبر Modbus TCP، ويخفي تفاصيل البروتوكول بالقراءة والكتابة على شكل وسوم والتحويل التلقائي للأنواع. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | برنامج تشغيل بروتوكولي OPC UA وOPC DA: يوحّد نوعَي خادم OPC في واجهة قراءة وكتابة لنقاط IoT، ويعيد نتائج مع رمز الجودة والطابع الزمني، موجّهًا للتحكّم في العمليات والجمع في التصنيع. | [![OPC UA](https://img.shields.io/nuget/dt/NewLife.OpcUa?style=flat-square&logo=nuget&label=OPC%20UA)](https://www.nuget.org/packages/NewLife.OpcUa) [![OPC DA](https://img.shields.io/nuget/dt/NewLife.OpcDa?style=flat-square&logo=nuget&label=OPC%20DA)](https://www.nuget.org/packages/NewLife.OpcDa) |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | مكدّس بروتوكول BACnet/IP لأتمتة المباني: ينفّذ بأسلوب مُدار بالكامل اكتشاف الأجهزة وقراءة الخصائص وكتابتها والاشتراك في تغييرات COV ومعالجة الإنذارات، ويجمع العميل والخادم، ويمكن استخدامه برنامج تشغيل لمنصات IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | مكدّس كامل لخادمَي شبكة LoRaWAN وتطبيقاتها: منفّذ بلغة C# خالصة، يتصل ببوابات Semtech وينجز انضمام OTAA/ABP وجدولة الإرسال الهابط لفئتي Class A/C وحفظ البيانات. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | منصة إنترنت أشياء خفيفة وبوابة طرفية: تتصل بالأجهزة في الاتجاه الجنوبي عبر برامج تشغيل NewLife.IoT، وترفع البيانات وتنزّل التحكّم في الاتجاه الشمالي عبر HTTP/MQTT، ويمكن استخدامها هيكلًا لمنصة مخصّصة. | — |
| **تليماتيكا المركبات** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | سلسلة كاملة لتحديد مواقع المركبات ومراقبتها وفق JT/T 808: تغطي إصدارات البروتوكول 2011/2013/2019 وأكثر من 70 جسم رسالة، مع بوابة TCP ولوحة إدارة ويب وخدمات استهلاك البيانات. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | بروتوكول JT/T 809 لربط المنصّات وفق المعيار الوزاري: يوفّر العميل والخادم لمنصّات الإشراف على النقل بين المستويات الأعلى والأدنى، ويدعم تشفير الوصلة، ويغطي رسائل الأعمال في الإصدارات 2011/2013/2019. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | بروتوكول JT/T 1078 لفيديو المركبات: يحلّل RTP ويعيد تغليفه بصيغتي FLV/fMP4، ويوفّر الوصول عبر TCP/UDP والبث المباشر عبر HTTP/WebSocket وإعادة تشغيل التسجيلات. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **مكوّنات المجال** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | مكتبة مستندات مكتبية مفتوحة المصدر لـ .NET: تقرأ وتكتب Excel وWord وPPT وPDF وغيرها بشكل موحّد بلا اعتماديات خارجية، وتوفّر للتحرير بالذكاء الاصطناعي لقطات للبنية ورقعًا مرتبطة بنقاط إرساء. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | مكتبة معالجة صوتية متعدّدة المنصات لـ .NET: تنفّذ الترميز وفك الترميز وDSP والمعالجة المسبقة للكلام وقراءة الحاويات وكتابتها بأسلوب مُدار أولًا، مع إمكانية تركيب سلسلة الإشارات بحرية. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | مكتبة فيديو لـ .NET موجّهة لمراقبة إنترنت الأشياء والبث المباشر: تنظّم الترميز وفك الترميز والحاويات ودفع البث عبر API على مستوى الإطار، وتغطي ONVIF وGB/T 28181 وغيرها من سيناريوهات الفيديو. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | توحّد واجهة IMap واحدة خدمات الخرائط مثل Baidu وAMap وTencent وTianditu، مع تحويل الإحداثيات وقاطع الدائرة متعدّد المفاتيح مدمجين، بحيث ينتقل التطبيق بين المزوّدين دون تعديل الشيفرة. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | مكتبة تحديد موقع عناوين IPv4 موجّهة للخوادم: تعتمد دون اتصال بحثًا ثنائيًا بالتعيين في الذاكرة لتجنّب تحميل الجدول كاملًا، وتوفّر في الوضع المتصل استعلامًا اختياريًا مع تخزين مؤقت، وملف البيانات يُحدَّث تلقائيًا. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | مكتبة عطل صينية تعمل دون اتصال للحضور والجداول والفوترة: تضمّ ترتيبات العطل وأيام العمل المعدّلة للسنوات السابقة، ويمكنها استنتاج السنوات المستقبلية، مع التقويم القمري والفصول الشمسية الأربعة والعشرين. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **الأدوات والمنتجات** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | صندوق أدوات متعدّد المنصات ويعمل دون اتصال للمطوّرين وفِرق التشغيل: يدمج توليد الشيفرة وتصحيح الشبكات والأجهزة الصناعية والتشفير وفك التشفير والتعبيرات النمطية ومعالجة النصوص وغيرها. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | مكتبة للتحكّم في ترتيب تنفيذ اختبارات xUnit: تدعم التنفيذ بترتيب الشيفرة المصدرية، ويمكنها تحديد الأولوية بسمة TestOrder، لتعمل الحالات المعتمدة على تسلسل معيّن كما هو متوقّع. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [XProxy](https://github.com/NewLifeX/XProxy) | مضيف خادم وكيل: تستضيف العملية الواحدة إعادة توجيه منافذ NAT والوكيل الأمامي والعكسي لـ HTTP، ويمكن تثبيتها خدمة نظام، وتدعم التحديث الفوري للتهيئة وNativeAOT. | — |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | منصة Git للاستضافة الذاتية جاهزة للاستخدام: تدعم المستودعات العامة والخاصة والصلاحيات على مستويي الفِرق والأفراد، وتضمّ تصفّح الشيفرة ومراجعة Blame وتدقيق العمليات. | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | مثبّت بيئة تشغيل .NET يمكن تشغيله من مضيف أقدم: يختار تلقائيًا إصدار LTS/STS وفق النظام ويثبّته بصمت، ويغطي إصدارات Windows القديمة وLinux. | — |

> تعرض الشارات الحزمة الرئيسية لكل مشروع؛ ويعرض OPC حزمتي UA وDA جنبًا إلى جنب، أما بقية حزم السمات وحزم الإضافات والحزم التابعة فمذكورة في صفحاتها على NuGet. للمكوّنات الأخرى غير المدرجة في الجدول (إضافات Office وبرامج تشغيل البروتوكولات والسمات وغيرها) انظر [منظمة NewLifeX](https://github.com/NewLifeX) و[newlifex.com](https://newlifex.com).

## الفريق

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

تأسّس فريق NewLife في عام 2002، وكرّس أكثر من عشرين عامًا لمنظومة تقنيات .NET وإنترنت الأشياء والذكاء الاصطناعي، ويقود ما يقارب 100 مشروع مفتوح المصدر (تضمّ خريطة المنظومة 48 مشروعًا رئيسيًا)، ومبدؤه "لا أسبقية في التعلّم — الإتقان يكسب الاحترام".

تغطي المشاريع مفتوحة المصدر قطاعات الطاقة والخدمات اللوجستية والشحن السريع والرعاية الصحية وإلكترونيات السيارات والتحكّم الصناعي والتعليم والتجارة الإلكترونية العابرة للحدود وإدارة المؤسسات والإنترنت والبيانات الضخمة والابتكار التقني المحلي، وتقدّم لهذه القطاعات حلولًا متكاملة تجمع البرمجيات والعتاد.

نُزّلت المكوّنات مفتوحة المصدر <!--nuget-total:start-->6.97M<!--nuget-total:end--> مرة من NuGet (على مستوى المنظومة بأكملها، حتى 2026-12).

الموقع: https://newlifex.com · المنظمة مفتوحة المصدر: https://github.com/NewLifeX · NuGet: https://www.nuget.org/profiles/newlife

<details>
<summary>حساب WeChat الرسمي: 智能大石头 (امسح للاشتراك)</summary>

![智能大石头](https://newlifex.com/stone.jpg)

</details>

## الترخيص

[رخصة MIT](LICENSE)

نرحّب بالمشكلات وطلبات السحب.

- GitHub: https://github.com/NewLifeX/NewLife.AI
- الموقع: https://newlifex.com
- مجموعة QQ: 1600800
