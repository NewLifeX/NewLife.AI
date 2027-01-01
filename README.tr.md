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
🌐 [English](README.md) | [简体中文](README.zh-CN.md) | [繁體中文](README.zh-TW.md) | [Español](README.es.md) | [Deutsch](README.de.md) | [日本語](README.ja.md) | [Français](README.fr.md) | [Português](README.pt.md) | [Русский](README.ru.md) | [Italiano](README.it.md) | [Nederlands](README.nl.md) | [Polski](README.pl.md) | [Bahasa Indonesia](README.id.md) | [فارسی](README.fa.md) | [한국어](README.ko.md) | [Tiếng Việt](README.vi.md) | [العربية](README.ar.md) | [ไทย](README.th.md) | [Bahasa Melayu](README.ms.md)
<!-- lang:end -->

> ⚠️ Bu çeviri geride kalabilir; geçerli olan [English README](README.md) sürümüdür.

## Giriş

**NewLife.AI**, .NET ekosistemi için açık kaynaklı bir yapay zeka temel kitaplığıdır ve **46 önde gelen LLM sağlayıcısını** saran birleşik bir `IChatClient` arabirimi sunar. Yerleşik işlev çağrısı, MCP protokolü, akışlı çıktı, çok kipli destek ve çoklu ajan yetenekleriyle gelir; herhangi bir .NET projesine NuGet paketi olarak gömülebilir (`net45 → net11.0`, NativeAOT uyumlu). Kitaplık **31 çalışma zamanı dili** içerir (İngilizce kaynak, otomatik geri dönüş) ve Windows, Linux, macOS, Android ile iOS üzerinde x64 / x86 / arm64 / arm / loongarch64 / riscv64 / s390x mimarilerini hedefler.

**NewLife.ChatAI**, NewLife.AI üzerine kurulu eksiksiz bir web sohbet uygulamasıdır (ASP.NET Core); kutudan çıktığı gibi çalışan çok modelli bir sohbet ön yüzü, birleşik bir yapay zeka ağ geçidi ve otomatik bellek evrimi sunar. Tek başına dağıtılabilir veya NuGet ile mevcut ASP.NET Core projelerine gömülebilir.

---

## Temel Özellikler

- **NativeAOT Uyumlu**: net8.0/net10.0/net11.0 üzerinde `IsAotCompatible`, Windows / Linux / macOS ve x64 / arm64 / loongarch64 genelinde 41 senaryolu NativeAOT duman testi matrisi
- **31 Çalışma Zamanı Dili**: İngilizce kaynak iletiler ve derlenmiş yerel ayar tabloları; eksik çeviriler İngilizceye geri döner, yeni diller için kod değişikliği gerekmez
- **46 Yapay Zeka Sağlayıcısı, 6 Protokol**: OpenAI / Anthropic / Gemini / Tongyi DashScope / Ollama / AWS Bedrock — tek satır kodla geçiş
- **Birleşik `IChatClient` Arabirimi**: MEAI belirtimiyle hizalı — tek tur, akış, işlev çağrısı ve çok kipli içerik tek API üzerinden
- **İşlev Çağrısı (Araçlar)**: `[ToolDescription]` özniteliği JSON Schema'yı otomatik üretir; `ToolChatClient` çok turlu döngü; yerleşik arama / hava durumu / çeviri / web kazıma / IP konum araçları
- **Çift Yönlü MCP Desteği**: İstemci harici MCP sunucularına bağlanır (stdio / HTTP SSE); sunucu yerel araçları standart MCP hizmeti olarak sunar
- **Turn & Step Runtime**: `TurnRun` / `ITurnHost` for turn events and continuation, `TurnProfile` with ten narrow plugin slots, and `ToolStepLoop` with per-step `IStepRequestPolicy` shaping; legacy `IChatHandler` / `IChatFilter` APIs are removed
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

### Updated extension guide

The legacy IChatHandler / IChatFilter extension examples were removed. Use the Turn plugin and IStepRequestPolicy examples in [README.md](README.md) or [README.zh-CN.md](README.zh-CN.md); current architecture is in [New Architecture Core Data Flow](../Doc/新架构-核心数据流说明.md).


---

## Belgeler

| Belge | Açıklama |
|----------|-------------|
| [Gereksinim Belirtimi](Doc/需求文档.md) | Ürün hedefleri, özellik listesi, işlevsel olmayan gereksinimler |
| [Mimari Tasarım](Doc/架构设计.md) | Dört katmanlı mimari, modül tasarım ayrıntıları |
| [Yapay Zeka Orkestrasyon Çerçevesi](Doc/AI编排框架需求.md) | Araçlar / Ajanlar / Planlayıcı tasarımı |
| [API Ağ Geçidi Gereksinimleri](Doc/API网关需求.md) | Ağ geçidi protokol uyarlama ayrıntıları |
| [MCP Mimarisi](Doc/MCP架构.md) | MCP istemci ve sunucu tasarımı |
| [Yetenek Yönetimi](Doc/技能管理需求.md) | Yetenek sisteminin ayrıntılı tasarımı |
| [Öz Öğrenme Sistemi](Doc/自学习系统需求.md) | Sohbet analizi + bellek çıkarımı |
| [Sohbet Verisi Kalıcılığı Akışı](../Doc/新架构-核心数据流说明.md) | MessageFlow ayrıntılı süreci |
| [AOT Uyumluluğu](Doc/AOT兼容性分析.md) | NativeAOT destek sınırı, duman matrisi ve platform/mimari kapsamı |
| [Çalışma Zamanı Yerelleştirmesi](Doc/多语言本地化.md) | 31 çalışma zamanı dili, yerel ayar tabloları ve katkı iş akışı |
| [Özellik Modülü Listesi](Doc/功能清单.md) | Eksiksiz özellik envanteri |

---

## İlgili Projeler

- [NewLife.Core](https://github.com/NewLifeX/X) — .NET Temel Kitaplığı
- [XCode](https://github.com/NewLifeX/X) — ORM Veri Çerçevesi
- [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) — Hızlı Geliştirme Platformu

## Ekosistem Haritası

NewLife ekosistemi bağımlılıklara göre katmanlanır; her proje bağımsız sürümlenir ve bağımsız olarak yayımlanır. Aşağıdaki harita tüm NewLife depolarında birebir aynıdır; her proje kendi kod deposuna ve ilgili NuGet paketine bağlantı verir.

| Proje | Ne yapar | İndirmeler |
| --- | --- | --- |
| **Temel Altyapı** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | NewLife ekosisteminin temel çekirdek kitaplığı: günlük kaydı, yapılandırma, önbellek, ağ, serileştirme, zamanlama ve APM izlemeyi tek çatı altında sunar; yüksek performansı düşük bellek ayırmayla birleştirir. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | Yüksek performanslı .NET veri ara yazılımı: çok katmanlı önbellek, otomatik tablo ve veritabanı bölümleme ile tür güvenli sorgularla on milyarlarca satırlık tek tabloları destekler, onlarca veritabanıyla uyumludur. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | Yüksek performanslı .NET ağ iletişim kitaplığı: TCP/UDP ve SRMP protokollerini destekler; tek makinede 1,77 milyon pps ve 4 milyon uzun ömürlü bağlantı ölçülmüştür. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | Birleşik .NET uzak iletişim çerçevesi: SRMP, HTTP ve WebSocket üzerinden RPC, akışlı gönderim, cihaz komutu dağıtımı ve otomatik güncelleme sunar. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | Uzun süre çalışan .NET uygulamaları için platformlar arası hizmet çerçevesi: uygulamayı sistem hizmeti olarak kurar; başlatma/durdurma, izleme, yeniden başlatma ve kendi kendini onarmayı tek çatı altında sağlar. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | NewLife projeleri için dotnet new şablonları: yönetim arka uçları, WebApi, veri katmanı, arka plan görevleri, sistem artalan süreçleri ve ağ hizmetlerini kapsar. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **Veri Depolama ve Mesajlaşma** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | Yüksek performanslı .NET Redis istemcisi: mikrosaniye düzeyinde gecikme, yerleşik bağlantı havuzu ve ileti kuyrukları sunar; Alibaba Cloud, Tencent Cloud ve Huawei Cloud Redis ile uyumludur. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | Tamamen yönetilen .NET RocketMQ istemcisi: Remoting ve gRPC olmak üzere iki protokolle bağlanır, üçüncü taraf bağımlılığı yoktur; Apache RocketMQ ve çeşitli bulut ileti kuyruklarıyla uyumludur. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | Üçüncü taraf bağımlılığı olmayan MQTT protokolü uygulaması: aynı pakette istemci ve Broker sunar, 3.1'den 5.0'a kadar sürümleri kapsar; yerleşik kümeleme, köprüleme ve kural motoru içerir. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | Saf C# karma veritabanı: hem gömülü hem ağ üzerinden çalışır; tek motorda ilişkisel, zaman serisi, ileti kuyruğu ve anahtar-değer depolamayı birleştirir, klasörü kopyalayarak yedek alıp taşıyabilirsiniz. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | Saf C# ile yazılmış, üçüncü taraf bağımlılığı olmayan MySQL ADO.NET sürücüsü: pipeline tabanlı toplu yazma ve uçtan uca zaman uyumsuz işlemlerle verimi artırır; XCode ve EF desteği sunar. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | Saf C# TDengine ADO.NET sürücüsü: adrese göre REST, WebSocket veya yerel RPC'yi otomatik seçer; ilk ikisi için makinede yerel dinamik kitaplık gerekmez. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | Saf C# ile yazılmış, üçüncü taraf bağımlılığı olmayan ADO.NET sürücüsü: tek paket PrestoDB ve Trino ile uyumludur; XCode ile öncelikli olarak uyumludur, salt okunur EF Core/EF6 desteği sunar. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **Web ve Dağıtık** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | .NET için hızlı yönetim arka ucu geliştirme altyapısı: bir varlığı tanımladığınız anda kullanıcı izinleri ve standart API'lerle yönetim arka ucunuz hazır olur; SSO, OAuth sunucusu ve çok kiracılı yapı yerleşiktir. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.Vue](https://github.com/NewLifeX/NewLife.Cube/tree/master/NewLife.Cube.Vue) | Cube için Vue 3 + Element Plus ön yüz teması: arka uçta denetleyici ve alan meta verilerini tanımladığınızda kullanılabilir CRUD sayfaları hemen oluşur; kısmi geçersiz kılmayı ve mikro ön yüz birleştirmeyi destekler. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.Vue?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.Vue) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | Cube için React 19 + Ant Design 6 ön yüz teması: arka uçtaki alan meta verilerine göre liste ve formlar üretir; NewLife.Cube ile birlikte paketi eklediğinizde eksiksiz bir yönetim arka ucu elde edersiniz. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | Dağıtık uygulamaların hizmet kaydı ve keşfi, yapılandırma, izleme, yayınlama ve ağ geçidi işlerini tek platformda toplar; uygulamaya iki satır kod eklemek, düğüme bir ajan kurmak yeterlidir. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | Saf .NET dağıtık görev zamanlama ve gerçek zamanlı veri hesaplama platformu: büyük görevleri paralel parçalara böler, hataları otomatik yeniden dener; sizin tek yapmanız gereken bir Handler yazmaktır. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **Yapay Zeka, Arayüz ve Görü** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | .NET için açık kaynak AI temel kitaplığı: birleşik IChatClient arabirimiyle 47 model sağlayıcısına bağlanır; işlev çağırma, MCP, çok modlu ve çok ajanlı yetenekler sunar. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [ChatAI](https://github.com/NewLifeX/NewLife.AI/tree/master/NewLife.ChatAI) | NewLife.AI tabanlı açık kaynak standart web sohbet sistemi ve AI ağ geçidi: çok modelli sohbet, beceri ve kullanım yönetimi sunar; bağımsız olarak dağıtılabilir veya ASP.NET Core içine gömülebilir. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.ChatAI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.ChatAI) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | Tamamen yönetilen .NET görüntü temel kitaplığı: sistem grafik bileşenlerine ihtiyaç duymadan çok biçimli kodlama/kod çözme, piksel işleme ve 2D oluşturma yapar; NativeAOT desteği sunar. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Imaging?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Imaging) |
| [NewLife.UI](https://github.com/NewLifeX/NewLife.UI) | Endüstriyel kontrol HMI uygulamaları, izleme panelleri ve yerli bilişim ofis çözümleri için platformlar arası arayüz çerçevesi: arayüz ağacı, yerleşim, stil ve giriş yönlendirmesini tamamen yönetilen biçimde sunar; yerel köprülemeyi önceler, gerektiğinde kendi çizimine düşer. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UI) |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | .NET için görüntü anlama kitaplığı: pikselleri aranabilir ve karar vermeye elverişli metin, barkod, nesne ve yüz sonuçlarına dönüştürür; tanıma motoru değiştirilebilir. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Vision?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Vision) |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | .NET için tablosal ve akış verileri üzerinde makine öğrenmesi kitaplığı: veri alma, eğitme, kaydetme ve tahmin olmak üzere dört adımda iş tablolarını dağıtılabilir modellere dönüştürür; ONNX ile dışarıda eğitilmiş modelleri yeniden kullanır. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.ML?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.ML) |
| **Endüstriyel ve IoT** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | Nesnelerin İnterneti standart kitaplığı: birleşik sürücü arabirimlerini, cihaz modellerini ve aktarım sözleşmelerini tanımlar; IoT platformunu donanım sürücülerinden ayırır ve seri port, TCP, HTTP gibi ortak sürücüler sunar. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | Endüstriyel saha Modbus protokol kitaplığı: hem master hem slave tarafı hazırdır; 19 işlev kodunu ve TCP/UDP/RTU/ASCII aktarımlarını kapsar, ardışık adresleri birleştirip toplu okumayı destekler. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | Siemens S7 protokol kitaplığı: S7-200'den S7-1500'e kadar serilere tamamen yönetilen erişim sağlar; DB ve giriş/çıkış alanlarında okuma-yazmayı destekler, yerleşik PLC emülatörü içerir ve standart IoT sürücüsü olarak kullanılabilir. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | Omron PLC protokol kitaplığı: FINS/TCP, FINS/UDP ve HostLink ile ağ ve seri port modellerini kapsar; üçüncü taraf bağımlılığı olmadan bellek alanı okuma-yazma ve cihaz izleme sağlar. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | Mitsubishi PLC iletişim kitaplığı: seri FxLinks ile MC ve SLMP Ethernet çerçeveleri üzerinden FX, Q, iQ-R gibi serileri kapsar; tamamen yönetilen biçimde çalışır ve ticari lisanslı kitaplıklara ihtiyaç duymaz. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | Schneider PLC iletişim sürücüsü: Modbus TCP üzerinden %MW, %M, %I, %QW gibi yerel adresleri çözümler; etiket tabanlı okuma-yazma ve otomatik tür dönüşümüyle protokol ayrıntılarını gizler. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | OPC UA ve OPC DA protokol sürücüsü: iki tür OPC sunucusunu birleşik IoT nokta okuma-yazma arabirimine dönüştürür; kalite kodu ve zaman damgası içeren sonuçlar döndürür; süreç denetimi ve üretim verisi toplamaya yöneliktir. | [![OPC UA](https://img.shields.io/nuget/dt/NewLife.OpcUa?style=flat-square&logo=nuget&label=OPC%20UA)](https://www.nuget.org/packages/NewLife.OpcUa) [![OPC DA](https://img.shields.io/nuget/dt/NewLife.OpcDa?style=flat-square&logo=nuget&label=OPC%20DA)](https://www.nuget.org/packages/NewLife.OpcDa) |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | BACnet/IP bina otomasyonu protokol yığını: cihaz keşfi, özellik okuma-yazma, COV değişiklik aboneliği ve alarm işlemeyi tamamen yönetilen biçimde uygular; hem istemci hem sunucu içerir ve IoT platformu sürücüsü olarak kullanılabilir. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | LoRaWAN ağ ve uygulama sunucusu tam yığını: saf C# ile yazılmıştır; Semtech ağ geçitlerine bağlanır, OTAA/ABP katılımını, Class A/C aşağı yönlü zamanlamasını ve veri kalıcılığını üstlenir. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | Hafif bir nesnelerin İnterneti platformu ve uç ağ geçidi: güney yönünde, cihaz tarafında NewLife.IoT sürücüleriyle veri toplar; kuzey yönünde, üst katmana HTTP/MQTT üzerinden raporlar ve denetim komutları gönderir; kendi platformunuzu kurarken başlangıç iskeleti olarak kullanılabilir. | — |
| **Araç Telematiği** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | JT/T 808 araç konumlandırma ve izleme için uçtan uca çözüm: 2011/2013/2019 sürümlerinin üçünü ve 70'ten fazla ileti gövdesini kapsar; TCP ağ geçidi, web yönetimi ve tüketici hizmetleriyle birlikte gelir. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | JT/T 809 standartlarına dayalı platformlar arası bağlantı protokolü: üst ve alt düzey ulaştırma denetim platformları için istemci ve sunucu sağlar; bağlantı şifrelemeyi destekler ve 2011/2013/2019 iş iletilerinin üç sürümünü kapsar. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | JT/T 1078 araç içi video protokolü: RTP'yi çözümleyip FLV/fMP4'e yeniden sarar; TCP/UDP bağlantısı, HTTP/WebSocket canlı yayını ve kayıt oynatmayı sunar. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **Alan Bileşenleri** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | .NET için açık kaynak ofis belgesi kitaplığı: dış bağımlılık olmadan Excel, Word, PPT, PDF ve benzeri biçimleri tek çatı altında okur ve yazar; AI ile düzenleme için yapı anlık görüntüsü ve çapa tabanlı yamalar sunar. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | .NET için platformlar arası ses işleme kitaplığı: kodlama/kod çözmeyi, DSP'yi, ses ön işlemeyi ve kapsayıcı okuma-yazmayı öncelikle tamamen yönetilen biçimde uygular; sinyal zinciri serbestçe birleştirilebilir. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | IoT izleme ve gerçek zamanlı akış için .NET video kitaplığı: kodlama/kod çözmeyi, kapsayıcıları ve akış gönderimini çerçeve düzeyinde API'lerle düzenler; ONVIF, GB/T 28181 gibi video senaryolarını kapsar. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | Tek bir IMap arabirimiyle Baidu, AMap, Tencent ve Tianditu gibi coğrafi hizmetleri birleştirir; yerleşik koordinat dönüşümü ve çoklu anahtar için devre kesici sayesinde sağlayıcı değiştirmek için kod değiştirmeniz gerekmez. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | Sunucular için IPv4 coğrafi konum kitaplığı: çevrimdışıyken bellek eşlemeli ikili aramayla tüm tabloyu yüklemekten kaçınır; çevrimiçi mod isteğe bağlıdır ve önbelleklidir, veri dosyası otomatik güncellenir. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | Personel devam takibi, vardiya planlama ve faturalama için çevrimdışı Çin tatil kitaplığı: yıllara göre tatil ve telafi iş günü düzenlemelerini yerleşik olarak içerir, gelecek yılları hesaplayabilir; ay takvimi ve yirmi dört güneş terimini de sunar. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **Araçlar ve Ürünler** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | Geliştiriciler ve BT operasyon ekipleri için platformlar arası çevrimdışı araç kutusu: kod üretimi, ağ ve endüstriyel cihaz hata ayıklama, şifreleme ve şifre çözme, düzenli ifadeler ve metin işleme gibi günlük işlevleri bir araya getirir. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | xUnit test yürütme sırasını denetleme kitaplığı: kaynak kodu sırasına göre çalışmayı destekler; TestOrder özniteliğiyle öncelik de belirleyebilirsiniz, böylece birbirine bağımlı testler beklenen sırada çalışır. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [XProxy](https://github.com/NewLifeX/XProxy) | Proxy sunucusu barındırıcısı: tek süreçte NAT bağlantı noktası yönlendirmesini, HTTP ileri ve ters proxy'lerini birlikte barındırır; sistem hizmeti olarak kurulabilir, yapılandırma sıcak yeniden yüklemesini ve NativeAOT desteğini sunar. | — |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | Kutudan çıktığı gibi kullanılabilen, kendi barındırılan Git platformu: genel ve özel depolar ile ekip ve kişi düzeyinde iki kademeli izinleri destekler; kod göz atma, Blame incelemesi ve işlem denetimi yerleşiktir. | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | Eski bir ana bilgisayar uygulamasından başlatılabilen .NET çalışma zamanı yükleyicisi: işletim sistemine göre LTS/STS sürümünü otomatik seçip sessizce kurar; eski Windows ve Linux sürümlerini kapsar. | — |

> Rozetler her projenin birincil NuGet paketini gösterir; OPC için UA ve DA olmak üzere iki paket yan yana sunulur. Diğer tema, uzantı ve uydu paketleri ilgili NuGet sayfalarında listelenir. Tabloda listelenmeyen diğer bileşenler (Office uzantıları, çeşitli protokol sürücüleri, temalar vb.) [NewLifeX kuruluşunda](https://github.com/NewLifeX) ve [newlifex.com](https://newlifex.com) adresinde bulunabilir.

## Ekip

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

NewLife ekibi 2002 yılında kuruldu; yirmi yılı aşkın süredir .NET, nesnelerin İnterneti ve yapay zeka teknoloji ekosistemine odaklanıyor. Yaklaşık yüz açık kaynak projeye öncülük ediyor (ekosistem haritasında 48 ana proje yer alıyor) ve “öğrenmenin kıdemi olmaz — ustalık saygı kazandırır” ilkesini benimsiyor.

Açık kaynak projeleri enerji, lojistik ve kargo, sağlık, otomotiv elektroniği, endüstriyel kontrol, eğitim, sınır ötesi e-ticaret, kurumsal yönetim, internet, büyük veri ve yerli bilgi teknolojisi gibi sektörleri kapsıyor; bu sektörlere yazılım ve donanımı bütünleştiren çözümler sunuyor.

Açık kaynak bileşenleri NuGet'ten toplam <!--nuget-total:start-->6.97M<!--nuget-total:end--> kez indirildi (tüm ekosistem genelinde, 2026-12 itibarıyla).

Web sitesi: https://newlifex.com · Açık kaynak kuruluşu: https://github.com/NewLifeX · NuGet: https://www.nuget.org/profiles/newlife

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
