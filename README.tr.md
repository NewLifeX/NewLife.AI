# NewLife.AI

![GitHub License](https://img.shields.io/github/license/NewLifeX/NewLife.AI?logo=github)
![NuGet Downloads](https://img.shields.io/nuget/dt/NewLife.AI?logo=nuget)
![NuGet](https://img.shields.io/nuget/v/NewLife.AI?logo=nuget)
![NuGet prerelease](https://img.shields.io/nuget/vpre/NewLife.AI?label=dev%20nuget&logo=nuget)
[![test](https://github.com/NewLifeX/NewLife.AI/actions/workflows/test.yml/badge.svg?branch=master)](https://github.com/NewLifeX/NewLife.AI/actions/workflows/test.yml)
[![NativeAOT](https://github.com/NewLifeX/NewLife.AI/actions/workflows/aot.yml/badge.svg?branch=master)](https://github.com/NewLifeX/NewLife.AI/actions/workflows/aot.yml)
<!-- metrics:start -->
[![AOT smoke](https://img.shields.io/badge/AOT%20smoke-38%2F38-brightgreen?logo=dotnet)](Doc/AOT兼容性分析.md)
[![TFM](https://img.shields.io/badge/TFM-6%20%28net45%20%E2%86%92%20net11.0%29-512BD4?logo=dotnet)](https://www.nuget.org/packages/NewLife.AI)
[![locales](https://img.shields.io/badge/locales-31-2ea44f?logo=dotnet)](Doc/多语言本地化.md)
<!-- metrics:end -->
![platform](https://img.shields.io/badge/platform-Windows%20%7C%20Linux%20%7C%20macOS%20%7C%20Android%20%7C%20iOS-blue)
![arch](https://img.shields.io/badge/arch-x64%20%7C%20x86%20%7C%20arm64%20%7C%20arm%20%7C%20loongarch64%20%7C%20riscv64%20%7C%20s390x-orange)
[![contributors](https://img.shields.io/github/contributors/NewLifeX/NewLife.AI?logo=github)](https://github.com/NewLifeX/NewLife.AI/graphs/contributors)

<!-- lang:start -->
🌐 [English](README.md) | [简体中文](README.zh-CN.md) | [繁體中文](README.zh-TW.md) | [Español](README.es.md) | [Deutsch](README.de.md) | [日本語](README.ja.md) | [Français](README.fr.md) | [Português](README.pt.md) | [Русский](README.ru.md) | [Italiano](README.it.md) | [Nederlands](README.nl.md) | [Polski](README.pl.md) | [Bahasa Indonesia](README.id.md) | [فارسی](README.fa.md) | [한국어](README.ko.md) | [Tiếng Việt](README.vi.md) | [العربية](README.ar.md) | [ไทย](README.th.md) | [Bahasa Melayu](README.ms.md)
<!-- lang:end -->

> ⚠️ Bu çeviri geride kalabilir; geçerli olan [English README](README.md) sürümüdür.

## Giriş

**NewLife.AI**, .NET ekosistemi için açık kaynaklı bir yapay zeka temel kitaplığıdır ve **46 önde gelen LLM sağlayıcısını** saran birleşik bir `IChatClient` arabirimi sunar. Yerleşik işlev çağrısı, MCP protokolü, akışlı çıktı, çok kipli destek ve çoklu ajan yetenekleriyle gelir; herhangi bir .NET projesine NuGet paketi olarak gömülebilir (`net45 → net11.0`, NativeAOT uyumlu). Kitaplık **31 çalışma zamanı dili** içerir (İngilizce kaynak, otomatik geri dönüş) ve Windows, Linux, macOS, Android ile iOS üzerinde x64 / x86 / arm64 / arm / loongarch64 / riscv64 / s390x mimarilerini hedefler.

**NewLife.ChatAI**, NewLife.AI üzerine kurulu eksiksiz bir web sohbet uygulamasıdır (ASP.NET Core); kutudan çıktığı gibi çalışan çok modelli bir sohbet ön yüzü, birleşik bir yapay zeka ağ geçidi ve otomatik bellek evrimi sunar. Tek başına dağıtılabilir veya NuGet ile mevcut ASP.NET Core projelerine gömülebilir.

---

## Temel Özellikler

- **NativeAOT Uyumlu**: net8.0/net10.0/net11.0 üzerinde `IsAotCompatible`, Windows / Linux / macOS ve x64 / arm64 / loongarch64 genelinde 38 senaryolu NativeAOT duman testi matrisi
- **31 Çalışma Zamanı Dili**: İngilizce kaynak iletiler ve derlenmiş yerel ayar tabloları; eksik çeviriler İngilizceye geri döner, yeni diller için kod değişikliği gerekmez
- **46 Yapay Zeka Sağlayıcısı, 6 Protokol**: OpenAI / Anthropic / Gemini / Tongyi DashScope / Ollama / AWS Bedrock — tek satır kodla geçiş
- **Birleşik `IChatClient` Arabirimi**: MEAI belirtimiyle hizalı — tek tur, akış, işlev çağrısı ve çok kipli içerik tek API üzerinden
- **İşlev Çağrısı (Araçlar)**: `[ToolDescription]` özniteliği JSON Schema'yı otomatik üretir; `ToolChatClient` çok turlu döngü; yerleşik arama / hava durumu / çeviri / web kazıma / IP konum araçları
- **Çift Yönlü MCP Desteği**: İstemci harici MCP sunucularına bağlanır (stdio / HTTP SSE); sunucu yerel araçları standart MCP hizmeti olarak sunar
- **Eksiksiz Sohbet Çekirdeği**: `IChatHandler` üç aşamalı işlem hattı (OnBefore → Execute → OnAfter), yerleşik işleyiciler (yetenek etkinleştirme / bellek enjeksiyonu / kalıcılık / kullanım izleme / başlık üretimi), takılabilir `IChatFilter`
- **Kullanıcı Belleği Evrimi**: Sohbetlerden 10 kategoride yapılandırılmış anı otomatik çıkarır — ne kadar çok sohbet ederseniz sizi o kadar iyi anlar
- **Birleşik Yapay Zeka Ağ Geçidi**: OpenAI / Anthropic / Gemini protokolleriyle uyumlu; snake_case/camelCase otomatik uyarlama; AppKey çok kiracılılık; üst akış 429 için üstel geri çekilmeli yeniden deneme
- **Yetenek Sistemi**: Markdown istem yeniden kullanımı, `@` özyinelemeli başvurular, tetikleyici sözcükle otomatik etkinleştirme
- **Çoklu Ajan**: `ConversableAgent` / `GroupChat` / `ParallelGroupChat` / `FunctionCallingPlanner`
- **React 19 Web Ön Yüzü**: SSE akışı + sohbet ön ayarları + Artifact gerçek zamanlı önizleme (HTML/SVG/Mermaid) + konuşma dallanması + araç çağrısı görselleştirmesi + akıl yürütme süresi + çok kipli
- **Bilgi Evrimi Katmanı**: Sohbetlerden bilgiyi otomatik damıtır, içindekiler gezintisi ve vektör anlamsal arama ile aranabilir bir bilgi tabanı oluşturur
- **TTS Konuşma Sentezi**: DashScope TTS ve CosyVoice V3.5 desteği; akışlı konuşma sentezi; ön yüze özel TTS API'si
- **Embedding / Vektör Arama**: Yerleşik HashTextEmbedder v2 ve vektör depolama; bilgi tabanı belgelerini vektörleştirme ve anlamsal arama
- **Çoklu Ajan Geliştirmeleri**: Yeni ReflectionAgent ve ReviewAgent; paralel alt ajan toplama ile karmaşık görev ayrıştırma
- **İnsan Denetimli Kontrol Noktaları**: Yapay zekanın çoklu yol seçenekleri arasında gerçek zamanlı insan seçimi; çok sorulu grup karar kontrol noktaları
- **Araç Çağrısı Geliştirmeleri**: ToolCallContext bağlam yayılımı; araç sağlayıcı devre kesici; oturum düzeyinde araç görünürlüğü filtreleme; üç kademeli izin sistemiyle yapılandırılmış hata döndürme
- **Bellek Evrimi**: Yinelenenleri ayıklama/birleştirme/süre sonu ile bellek pekiştirme hizmeti; öğrenme belleği sohbetlerden yapılandırılmış bilgiyi otomatik çıkarır

---

## Desteklenen Yapay Zeka Sağlayıcıları

46 sağlayıcı: **9 bağımsız protokol istemcisi + 37 OpenAI uyumlu bağdaştırıcı**.

### Bağımsız Protokol Uygulamaları (9)

| Sağlayıcı | Protokol | Özellikler |
|----------|----------|----------|
| OpenAI | ChatCompletions / Responses | Görüntü / İşlev Çağrısı / Görsel Üretimi / o3 Akıl Yürütme |
| DeepSeek | DeepSeek API | reasoning_content / DeepSeek v4'e özel parametreler |
| Anthropic | Messages | Claude 3.5 / Claude 4 |
| Google | Gemini | Gemini 1.5 / 2.0 / 2.5 |
| Alibaba Cloud | DashScope | qwen-plus / qwen-max / Omni çok kipli / Files API |
| Azure AI | Azure OpenAI | Dağıtım adı URL'si + api-key |
| Ollama | Ollama API | Yerel llama / deepseek / qwen |
| AWS Bedrock | SigV4 İmzası | Claude / Llama / Titan / Mistral |
| NewLifeAI | Kademeli Proxy | Çoklu sağlayıcı toplama |
| (Diğerleri) | OpenAI Uyumlu | 37 uyumlu platform |

### OpenAI Uyumlu Aile (37)

Doubao (Volcano Engine), Zhipu Qingyan (GLM), Wenxin Yiyan, Moonshot (Kimi), MiniMax, StepFun, Baichuan, iFlytek Spark, 01.AI, Mistral, Perplexity, Cohere, Together AI, Fireworks, OpenRouter, SiliconCloud, DeepInfra, Groq, Cerebras, Hyperbolic, Nebius, Novita, Lepton, 302.AI, xAI (Grok)… ve diğer OpenAI uyumlu platformlar. Tüm sağlayıcılar `[AiClient]` özniteliğiyle bildirilir; `AiClientRegistry` başlangıçta otomatik olarak tarar ve kaydeder — yeni sağlayıcılar için sıfır yapılandırma.

---

## Hızlı Başlangıç

### 1. Yalnızca AI SDK

```bash
dotnet add package NewLife.AI
```

```csharp
using NewLife.AI.Clients;

// Tek turlu sohbet
using var client = new DashScopeChatClient("your-api-key", "qwen-plus");
var reply = await client.ChatAsync("Büyük dil modellerini üç cümleyle açıklayın");
Console.WriteLine(reply);

// Çok rollü iletiler (demet dizisi, elle ChatMessage oluşturmaya gerek yok)
var reply2 = await client.ChatAsync([
    ("system", "Siz profesyonel bir C# geliştirme asistanısınız"),
    ("user", "ValueTask ile Task arasındaki farkı açıklayın"),
]);

await foreach (var chunk in client.GetStreamingResponseAsync([
    new ChatMessage { Role = "user", Content = "Kod hakkında kısa bir şiir yazın" }
], new ChatOptions()))
{
    Console.Write(chunk.Text);
}
```

### 2. ASP.NET Core Bağımlılık Enjeksiyonu

```bash
dotnet add package NewLife.AI.Extensions
```

```csharp
builder.Services.AddDashScope("your-api-key", "qwen-plus");

builder.Services.AddOpenAI("openai-key", serviceKey: "openai");
builder.Services.AddAnthropic("anthropic-key", serviceKey: "anthropic");

public class MyService(IChatClient chatClient)
{
    public Task<String> ChatAsync(String question)
        => chatClient.ChatAsync(question);
}
```

### 3. İşlev Çağrısı (Araçlar)

```csharp
public class MyTools
{
    /// <summary>Belirtilen şehir için hava durumunu alır</summary>
    [ToolDescription("get_weather")]
    public async Task<String> GetWeatherAsync(
        [Description("Şehir adı")] String city)
        => $"{city}: Güneşli, bugün 22°C";
}

var registry = new ToolRegistry();
registry.AddTools<MyTools>(new MyTools());

// İşlem hattına ekle — otomatik çok turlu araç çağrısı döngüsü
var client = rawClient.AsBuilder()
    .UseTools(registry)
    .Build();

// Model otomatik olarak get_weather("Pekin") çağırır ve son metin yanıtını döndürür
var reply = await client.ChatAsync("Bugün Pekin'de hava nasıl?");
```

### 4. Kısıtlı Akıl Yürütme (ReAct Kalıbı)

Yapay zeka karmaşık problemlerde tahmin yürütmeye veya kestirme yollara sapmaya eğilim gösterdiğinde, adım adım akıl yürütmeyi zorunlu kılmak için Sistem İsteminde **ReAct biçimini** kullanın. `ToolChatClient` yerleşik bir `while` döngüsüne sahiptir (`MaxIterations = 10`) — el ile bir Ajan yazmanız gerekmez. Her adımda akıl yürütme yönünü daha da kısıtlamak için bir ReAct Sistem İstemi ile birleştirin.

```csharp
var client = rawClient.AsBuilder()
    .UseTools(registry)
    .Build();

var reply = await client.ChatAsync([
    ("system",
        "Aşağıdaki biçimde adım adım akıl yürütmelisiniz. Adımları atlamayın ve doğrudan tahmin etmeyin:\n" +
        "Thought: <ne yapılması gerektiğini analiz edin>\n" +
        "Action: <hangi aracı hangi parametrelerle çağıracağınız>\n" +
        "Observation: <araç sonucunu analiz edin>\n" +
        "(Yeterli bilgi toplanana kadar Thought/Action/Observation adımlarını yineleyin)\n" +
        "Answer: <yukarıdaki gözlemlere dayanan nihai sonuç>\n\n" +
        "Kural: Önce bir araç çağırmadan Answer vermeyin."),
    ("user", "Bugün Pekin'deki hava açık hava sporları için uygun mu?"),
]);
```

### 5. Tam Web Sohbet Uygulamasını Çalıştırma

```bash
git clone https://github.com/NewLifeX/NewLife.AI.git
cd NewLife.AI

# Ön yüzü derle (Node.js + pnpm gerekir)
cd Web && pnpm install && pnpm build && cd ..

# Başlat
cd NewLife.ChatAI
dotnet run --framework net8.0
```

Tarayıcınızda `http://localhost:5000` adresini açın — varsayılan olarak SQLite kullanılır, kutudan çıktığı gibi çalışır. İlk açılışta sağlayıcı API anahtarlarını `/Admin` üzerinden yapılandırın. `NewLife.ChatAI` paketini NuGet üzerinden mevcut bir projeye de gömebilirsiniz:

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

## API Ağ Geçidi

NewLife.ChatAI, yerleşik bir çok protokollü yapay zeka ağ geçidi içerir. Üçüncü taraf sistemler değişiklik yapmadan entegre olabilir — tüm yollar bellek enjeksiyonu ve yetenek geliştirmeden geçer.

| Protokol | Yol | Açıklama |
|----------|-------|-------------|
| OpenAI ChatCompletions | `POST /v1/chat/completions` | Akışlı / akışsız / işlev çağrısı / görüntü |
| OpenAI Responses | `POST /v1/responses` | o3 / gpt-5 akıl yürütme modelleri |
| Anthropic Messages | `POST /v1/messages` | Claude serisi |
| Google Gemini | `POST /v1/gemini/...` | Gemini serisi |
| Görsel Üretimi | `POST /v1/images/generations` | Metinden görsele |
| Görsel Düzenleme | `POST /v1/images/edits` | İç boyama (multipart/form-data) |
| Model Keşfi | `GET /v1/models` | Kullanılabilir model listesi |

**Kimlik doğrulama**: `Authorization: Bearer sk-xxxx` (AppKey) · **Özellikler**: Üst akış 429 için üstel geri çekilmeli yeniden deneme (rastgele jitter, en fazla 5 deneme); otomatik Token kullanım kaydı; AppKey + Kullanıcı bazında iki boyutlu istatistik

---

## VS Code Uzant谋: NewLife AI Provider

DeepSeek, Alibaba Cloud Bailian, Tencent Hunyuan, Volcengine Ark, SiliconFlow, Moonshot, Zhipu, bir **NewLife AI Gateway** (OpenAI uyumlu ChatAI u莽 noktas谋) ve en fazla 3 枚zel OpenAI uyumlu u莽 noktay谋 **VS Code Chat / Copilot Chat**'e getirin. Kendi API anahtar谋n谋z谋 kullan谋n, modelleri grupland谋r谋lm谋艧 se莽iciden se莽in ve **istek d眉zeyinde kullan谋m谋 ve tahmini maliyeti** yerel bir panoda inceleyin 鈥?arac谋 yok, telemetri yok, anahtarlar `SecretStorage` i莽inde kal谋r.

- **脟ok sa臒lay谋c谋, tek se莽ici**: her sa臒lay谋c谋 ayr谋 bir gruptur; payla艧谋lan modeller kaynaklar谋n谋 g枚sterir.
- **Otomatik model ke艧fi**: 眉莽 yan谋t 艧ekline sahip `GET /models` (OpenAI / yal谋n dizi / Ollama); bilinmeyen modeller tahmin edilmek yerine "tamamlanmas谋 gerekiyor" olarak i艧aretlenir.
- **陌stek d眉zeyinde kay谋t**: her istek i莽in bir JSONL sat谋r谋 (ayl谋k, pencere ba艧谋na); 枚nce ger莽ek kullan谋m, eksik veriler 0 de臒il *bilinmiyor* olarak g枚sterilir.
- **Yo臒un / yo臒un olmayan fiyatland谋rma**: DeepSeek, Pekin saatiyle yo臒un saatlere g枚re 眉cretlendirilir; yo臒un olmayan saatlerde yar谋 fiyat uygulan谋r ve istek an谋nda ge莽erli olur.
- **Oturum analizi**: yerel Copilot oturum deposunu (salt okunur) okuyarak ger莽ek oturum ba艧l谋klar谋n谋, kod de臒i艧ikliklerini (+/-/dosyalar) ve d眉艧眉nme d眉zeyini g枚sterir; istekler oturum kimli臒ine veya zaman penceresine g枚re ili艧kilendirilir.
- **DeepSeek web ara莽lar谋**: `deepseek-flash` i莽in iste臒e ba臒l谋 sunucu taraf谋 `deepseek_web_search` / `deepseek_read_url`.
- **B眉t莽e uyar谋lar谋**: g眉nl眉k/ayl谋k b眉t莽eler %80 / %100'de uyar谋r, istekleri engellemez.

![NewLife AI Provider usage dashboard](Doc/vscode-dashboard.en.png)

![Manage model providers](Doc/vscode-manage-models.en.png)

Marketplace'ten (**publisher `NewLife`, uzant谋 `newlife-ai-provider`**) veya bir VSIX dosyas谋ndan y眉kleyin, ard谋ndan komut paletinden `NewLife AI: Manage Model Providers` komutunu 莽al谋艧t谋r谋n. Masa眉st眉 VS Code 1.104+ ve Copilot Chat gerektirir. Ayr谋nt谋lar i莽in [uzant谋 README dosyas谋na](NewLife.AI.VSCode/README.en.md) bak谋n.

---

## Uzantı Geliştirme

### Yeni Yapay Zeka Sağlayıcısı Ekleme

`OpenAIChatClient` sınıfından türetin ve `[AiClient]` özniteliğini ekleyin — `AiClientRegistry` başlangıçta otomatik tarar:

```csharp
[AiClient("MyAI", "Hizmetim", "https://api.myai.com/v1",
    Description = "Özel yapay zeka hizmeti")]
[AiClientModel("myai-latest", "MyAI Latest", Code = "MyAI",
    FunctionCalling = true, Vision = true)]
public class MyAiChatClient : OpenAIChatClient
{
    public MyAiChatClient() { }
    public MyAiChatClient(String apiKey, String? model = null, String? endpoint = null)
        : base(apiKey, model, endpoint) { }
}
```

### Yeni Araç Ekleme

```csharp
public class MyTools
{
    /// <summary>Geçerli saati sorgular</summary>
    [ToolDescription("get_current_time")]
    public String GetCurrentTime()
        => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
}

var registry = new ToolRegistry();
registry.AddTools<MyTools>(new MyTools());
```

### Yeni IChatHandler Ekleme

```csharp
[ChatHandlerOrder(150)]
public class CurrentTimeHandler : ChatHandlerBase
{
    public override Task OnBefore(IChatContext context, CancellationToken cancellationToken)
    {
        context.ContextMessages.Insert(0,
            new ChatMessage { Role = "system", Content = $"Geçerli saat: {DateTime.Now:yyyy-MM-dd HH:mm}" });
        return Task.CompletedTask;
    }
}

// DI kaydı — MessageFlow, ChatHandlerOrderAttribute'e göre otomatik sıralar
services.AddSingleton<IChatHandler, CurrentTimeHandler>();
```

### Yeni Filtre Ekleme

```csharp
public class AuditFilter : IChatFilter
{
    public async Task OnChatAsync(
        ChatFilterContext ctx,
        Func<ChatFilterContext, CancellationToken, Task> next,
        CancellationToken ct)
    {
        await next(ctx, ct);
    }

    public Task OnStreamCompletedAsync(ChatFilterContext ctx, CancellationToken ct) => Task.CompletedTask;
}
```

---

## Belgeler

| Belge | Açıklama |
|----------|-------------|
| [Gereksinim Belirtimi](Doc/需求规格说明.md) | Ürün hedefleri, özellik listesi, işlevsel olmayan gereksinimler |
| [Mimari Tasarım](Doc/架构设计.md) | Dört katmanlı mimari, modül tasarım ayrıntıları |
| [Yapay Zeka Orkestrasyon Çerçevesi](Doc/AI编排框架需求.md) | Araçlar / Ajanlar / Planlayıcı tasarımı |
| [API Ağ Geçidi Gereksinimleri](Doc/API网关需求.md) | Ağ geçidi protokol uyarlama ayrıntıları |
| [MCP Mimarisi](Doc/MCP架构.md) | MCP istemci ve sunucu tasarımı |
| [Yetenek Yönetimi](Doc/技能管理需求.md) | Yetenek sisteminin ayrıntılı tasarımı |
| [Öz Öğrenme Sistemi](Doc/自学习系统需求.md) | Sohbet analizi + bellek çıkarımı |
| [Sohbet Verisi Kalıcılığı Akışı](Doc/对话数据保存流程.md) | MessageFlow ayrıntılı süreci |
| [AOT Uyumluluğu](Doc/AOT兼容性分析.md) | NativeAOT destek sınırı, duman matrisi ve platform/mimari kapsamı |
| [Çalışma Zamanı Yerelleştirmesi](Doc/多语言本地化.md) | 31 çalışma zamanı dili, yerel ayar tabloları ve katkı iş akışı |
| [Özellik Modülü Listesi](Doc/功能清单.md) | Eksiksiz özellik envanteri |

---

## Ekosistem Haritası

NewLife, bağımsız olarak sürümlenen açık kaynak projelerden oluşan katmanlı bir ekosistemdir. Aşağıdaki harita her NewLife deposunda birebir paylaşılır; her proje kendi deposuna ve birincil NuGet paketine bağlantı verir.

| Proje | Ne yapar | İndirmeler |
| --- | --- | --- |
| **Temel** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | Günlük kaydı, yapılandırma, önbellek, ağ, serileştirme, zamanlama ve APM izleme. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | Veri ara yazılımı: on milyarlar ölçeğinde tek tablolar, otomatik parçalama, okuma-yazma ayrımı, 10'dan fazla veritabanı. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | Yüksek performanslı ağ kitaplığı: tek makinede 1,77M pps / 14,5 Gbps (TCP 1KB, 2026-10), 4M uzun ömürlü TCP bağlantısı. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | İstemci/sunucu uygulamaları ve IoT cihazları için protokol iletişimi ve RPC çerçevesi. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | .NET uygulamalarını işletim sistemi artalan süreçleri olarak yükler: Windows hizmetleri ve Linux systemd. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | Konsol, web, API, hizmet, veri ve IoT projeleri için `dotnet new` proje şablonları. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **Veri ve Mesajlaşma** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | Mikrosaniye gecikmeli, saniyede milyonlarca işlem ve yerleşik ileti kuyrukları sunan Redis istemcisi. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | Apache RocketMQ ve Alibaba Cloud Message Queue için tamamen yönetilen RocketMQ istemcisi. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | Alibaba Cloud IoT bağlantısı dahil MQTT istemcisi ve sunucusu. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | C# ile karma veritabanı: gömülü veya ağ üzerinden, ilişkisel, zaman serisi, ileti kuyruğu ve KV bir arada. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | NewLife veri yığını üzerine kurulu MySql sürücüsü ve yardımcı katmanı. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | REST, WebSocket ve yerel RPC aktarımları sunan, yerel bağımlılığı olmayan tamamen yönetilen TDengine ADO.NET sürücüsü. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | Üçüncü taraf bağımlılığı olmayan saf C# Presto/Trino ADO.NET sürücüsü ve XCode ORM entegrasyonu. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **Web ve Dağıtık** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | Hızlı yönetim platformu çerçevesi: izinler, SSO, OAuth sunucusu ve CRUD iskeleti. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | Cube için ayrıştırılmış ön uç örneği: Swagger'lı WebAPI arka ucu ile React, Vue ve Blazor istemcileri. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | Dağıtık hizmet platformu: düğüm yönetimi, APM, yapılandırma merkezi, kayıt defteri ve sürüm merkezi. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | Parçalama, yeniden deneme ve geri doldurma ile dağıtık görev ve gerçek zamanlı veri zamanlama platformu. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **Yapay Zeka ve Görü** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | 46 LLM sağlayıcısı için birleşik istemci ve kullanıma hazır bir web sohbet uygulaması olan ChatAI. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | Tamamen yönetilen görüntüleme temeli: piksel modeli, kodek sözleşmeleri, çizim ve meta veriler, sıfır yerel bağımlılıkla. | — |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | Görü algoritmaları: NewLife.Imaging üzerinde OCR, barkodlar, nesne algılama ve yüz tanıma. | — |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | .NET için tablosal makine öğrenmesi: veritabanı tablolarını ve Excel sayfalarını dağıtılabilir tahmin ve sınıflandırma modellerine dönüştürün. | — |
| **Endüstriyel ve IoT** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | Protokol sözleşmelerini ve cihaz soyutlamalarını tanımlayan IoT standart kitaplığı. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | NewLife.IoT üzerinde Modbus TCP/RTU/ASCII uygulaması. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | NewLife.IoT üzerinde Siemens PLC protokolü. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | NewLife.IoT üzerinde Omron PLC protokolü. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | NewLife.IoT üzerinde Mitsubishi Melsec PLC protokolü. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | Modbus TCP üzerine kurulu Schneider PLC iletişim sürücüsü. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | Endüstriyel veri erişimi için OPC istemcisi. | — |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | BACnet bina otomasyonu protokol yığını. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | Uzun menzilli IoT bağlantısı için LoRaWAN düşük güçlü geniş alan protokolü. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | Ağ geçidi ve cihaz yönetimi sunan hafif açık kaynak IoT platformu. | — |
| **Araç Telematiği** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | JT/T 808 araç konumlandırma protokolü: 70'ten fazla ileti gövdesi, 2011/2013/2019. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | Ulaştırma yetkilileri için JT/T 809 platformlar arası protokol. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | JT/T 1078 araç içi video: RTP ayrıştırma, FLV/fMP4 yeniden çoğullama ve canlı akış. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **Alan Bileşenleri** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | Excel, Word, PPT, PDF ve 15'ten fazla belge biçimi için tek paket. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | Platformlar arası ses: kodekler, aygıt G/Ç, DSP, kapsayıcılar ve akış. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | Video kodekleri, kapsayıcı biçimleri, çerçeve işleme ve akış. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | Geokodlama ve koordinat dönüşümü ile Baidu, AMap, Tencent ve Tianditu üzerinde birleşik arabirim. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | Çevrimdışı bellek eşlemeli veritabanı ve çevrimiçi API yedeği ile IPv4 coğrafi konumlandırma. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | Yerleşik yıllık veriler ve ay festivali desteğiyle tamamen çevrimdışı çalışan Çin tatilleri ve telafi iş günleri tanımlama kitaplığı. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **Araçlar ve Ürünler** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | Geliştirici araç kutusu: ağ, seri bağlantı noktası, şifreleme, regex, Modbus ve MQTT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | Birim testi uzantıları: test temel sınıfları, veri odaklı testler ve bağımlılık enjeksiyonu yardımcıları. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | Kendi barındırılan Git kaynak kodu yönetim sistemi. | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | Daha eski bir ana bilgisayardan başlatıldığında eşleşen .NET çalışma zamanını otomatik olarak yükler. | — |

> Rozetler her projenin birincil paketini gösterir; tema, uzantı ve uydu paketleri ilgili NuGet sayfalarında listelenir. Burada listelenmeyen 30'dan fazla paket (FTP, Office uzantıları, protokol sürücüleri ve daha fazlası) [NewLifeX kuruluşunda](https://github.com/NewLifeX) ve [newlifex.com](https://newlifex.com) adresinde mevcuttur.

## Ekip

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

2002 yılında kurulan NewLife ekibi, yirmi yılı aşkın süredir .NET ve IoT ekosistemi üzerinde çalışıyor, yaklaşık 100 açık kaynak projeyi (bunlardan 44'ü bu haritanın çekirdeğindedir) sürdürüyor ve enerji, lojistik, sağlık, endüstriyel kontrol ile internet sektörlerine yazılım ve donanım entegre çözümler sunuyor. “Öğrenmenin kıdemi olmaz — ustalık saygı kazandırır” sözüyle yaşıyoruz.

Açık kaynak bileşenleri NuGet'ten <!--nuget-total:start-->6.48M<!--nuget-total:end--> kez indirildi (ekosistem genelinde, 2026-10 itibarıyla).

Web sitesi: https://newlifex.com · Açık kaynak kuruluşu: https://github.com/NewLifeX

<details>
<summary>WeChat Resmi Hesabı: 智能大石头 (takip etmek için tarayın)</summary>

![智能大石头](https://newlifex.com/stone.jpg)

</details>

## Lisans

[MIT License](LICENSE)

Katkılar ve Pull Request'ler memnuniyetle karşılanır.

- GitHub: https://github.com/NewLifeX/NewLife.AI
- Web sitesi: https://newlifex.com
- QQ Grubu: 1600800

## İlgili Projeler

- [NewLife.Core](https://github.com/NewLifeX/X) — .NET Temel Kitaplığı
- [XCode](https://github.com/NewLifeX/X) — ORM Veri Çerçevesi
- [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) — Hızlı Geliştirme Platformu
