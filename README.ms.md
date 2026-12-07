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
🌐 [English](README.md) | [简体中文](README.zh-CN.md) | [繁體中文](README.zh-TW.md) | [Español](README.es.md) | [Deutsch](README.de.md) | [日本語](README.ja.md) | [Français](README.fr.md) | [Português](README.pt.md) | [Русский](README.ru.md) | [Italiano](README.it.md) | [Nederlands](README.nl.md) | [Polski](README.pl.md) | [Türkçe](README.tr.md) | [Bahasa Indonesia](README.id.md) | [فارسی](README.fa.md) | [한국어](README.ko.md) | [Tiếng Việt](README.vi.md) | [العربية](README.ar.md) | [ไทย](README.th.md)
<!-- lang:end -->

> ⚠️ Terjemahan ini mungkin ketinggalan daripada versi terkini; rujukan muktamad ialah [English README](README.md).

## Pengenalan

**NewLife.AI** ialah pustaka asas AI sumber terbuka untuk ekosistem .NET, menyediakan antara muka `IChatClient` bersatu yang membungkus **46 penyedia LLM utama**. Ia menampilkan panggilan fungsi terbina dalam, protokol MCP, output penstriman, sokongan multimodal, keupayaan multi-ejen, dan boleh disematkan sebagai pakej NuGet dalam mana-mana projek .NET (`net45 → net11.0`, sedia NativeAOT).

Pustaka ini menyediakan **31 bahasa runtime** (sumber bahasa Inggeris dengan sandaran automatik) dan menyasarkan Windows, Linux, macOS, Android dan iOS merentas x64 / x86 / arm64 / arm / loongarch64 / riscv64 / s390x.

**NewLife.ChatAI** ialah aplikasi sembang web lengkap yang dibina di atas NewLife.AI (ASP.NET Core), menawarkan bahagian hadapan sembang berbilang model sedia guna, gerbang AI bersatu dan evolusi memori automatik. Ia boleh dilaksanakan secara berdikari atau disematkan ke dalam projek ASP.NET Core sedia ada melalui NuGet.

---

## Ciri-ciri Utama

- **Sedia NativeAOT**: `IsAotCompatible` pada net8.0/net10.0/net11.0, matriks smoke NativeAOT 38 senario merentas Windows / Linux / macOS dan x64 / arm64 / loongarch64
- **31 Bahasa Runtime**: mesej sumber bahasa Inggeris dengan jadual lokal terkompil; terjemahan yang hilang kembali kepada bahasa Inggeris, tiada perubahan kod diperlukan untuk bahasa baharu
- **46 Penyedia AI, 6 Protokol**: OpenAI / Anthropic / Gemini / Tongyi DashScope / Ollama / AWS Bedrock — tukar dengan satu baris kod
- **Antara Muka `IChatClient` Bersatu**: Selaras dengan spesifikasi MEAI — pusingan tunggal, penstriman, panggilan fungsi, multimodal semuanya melalui satu API
- **Panggilan Fungsi (Alat)**: atribut `[ToolDescription]` menjana JSON Schema secara automatik; gelung berbilang pusingan `ToolChatClient`; alat terbina dalam carian / cuaca / terjemahan / pengikisan web / geolokasi IP
- **Sokongan MCP Dua Hala**: Klien menyambung ke Pelayan MCP luaran (stdio / HTTP SSE); Pelayan mendedahkan alat tempatan sebagai perkhidmatan MCP piawai
- **Kernel Sembang Lengkap**: saluran paip tiga peringkat `IChatHandler` (OnBefore → Execute → OnAfter), pengendali terbina dalam (pengaktifan kemahiran / suntikan memori / pengekalan / penjejakan penggunaan / penjanaan tajuk), `IChatFilter` boleh pasang
- **Evolusi Memori Pengguna**: mengekstrak secara automatik 10 kategori memori berstruktur daripada perbualan — lebih banyak anda bersembang, lebih baik ia memahami anda
- **Gerbang AI Bersatu**: Serasi dengan protokol OpenAI / Anthropic / Gemini; penyesuaian auto snake_case/camelCase; berbilang penyewa AppKey; cubaan semula backoff eksponen 429 huluan
- **Sistem Kemahiran**: penggunaan semula prompt Markdown, rujukan rekursif `@`, pengaktifan automatik kata pencetus
- **Multi-Ejen**: `ConversableAgent` / `GroupChat` / `ParallelGroupChat` / `FunctionCallingPlanner`
- **Bahagian Hadapan Web React 19**: penstriman SSE + pratetap sembang + pratonton masa nyata Artifact (HTML/SVG/Mermaid) + pencabangan perbualan + visualisasi panggilan alat + pemasaan penaakulan + multimodal
- **Lapisan Evolusi Pengetahuan**: menyaring pengetahuan daripada perbualan secara automatik, membina pangkalan pengetahuan boleh cari dengan pelayaran TOC dan carian semantik vektor
- **Sintesis Pertuturan TTS**: sokongan DashScope TTS dan CosyVoice V3.5; sintesis pertuturan penstriman; API TTS bahagian hadapan khusus
- **Embedding / Perolehan Vektor**: HashTextEmbedder v2 dan storan vektor terbina dalam; pemevektoran dokumen pangkalan pengetahuan dan carian semantik
- **Pengukuhan Multi-Ejen**: ReflectionAgent dan ReviewAgent baharu; penguraian tugas kompleks dengan pengagregatan sub-ejen selari
- **Checkpoint Human-in-the-Loop**: pemilihan manusia masa nyata antara pilihan berbilang laluan AI; checkpoint keputusan kumpulan berbilang soalan
- **Pengukuhan Panggilan Alat**: penyebaran konteks ToolCallContext; pemutus litar penyedia alat; penapisan keterlihatan alat peringkat sesi; pulangan ralat berstruktur dengan sistem kebenaran tiga peringkat
- **Evolusi Memori**: perkhidmatan penyatuan memori dengan penyahduplikatan/penggabungan/tamat tempoh; memori pembelajaran mengekstrak pengetahuan berstruktur daripada perbualan secara automatik

---

## Penyedia AI yang Disokong

46 penyedia: **9 klien protokol bebas + 37 penyesuai serasi OpenAI**.

### Pelaksanaan Protokol Bebas (9)

| Penyedia | Protokol | Ciri |
|----------|----------|----------|
| OpenAI | ChatCompletions / Responses | Vision / Panggilan Fungsi / Penjanaan Imej / Penaakulan o3 |
| DeepSeek | DeepSeek API | reasoning_content / parameter eksklusif DeepSeek v4 |
| Anthropic | Messages | Claude 3.5 / Claude 4 |
| Google | Gemini | Gemini 1.5 / 2.0 / 2.5 |
| Alibaba Cloud | DashScope | qwen-plus / qwen-max / Omni multimodal / Files API |
| Azure AI | Azure OpenAI | URL nama penggunaan + api-key |
| Ollama | Ollama API | llama / deepseek / qwen tempatan |
| AWS Bedrock | Tandatangan SigV4 | Claude / Llama / Titan / Mistral |
| NewLifeAI | Proksi Lata | Pengagregatan berbilang penyedia |
| (Lain-lain) | Serasi OpenAI | 37 platform serasi |

### Keluarga Serasi OpenAI (37)

Doubao (Volcano Engine), Zhipu Qingyan (GLM), Wenxin Yiyan, Moonshot (Kimi), MiniMax, StepFun, Baichuan, iFlytek Spark, 01.AI, Mistral, Perplexity, Cohere, Together AI, Fireworks, OpenRouter, SiliconCloud, DeepInfra, Groq, Cerebras, Hyperbolic, Nebius, Novita, Lepton, 302.AI, xAI (Grok)… dan platform serasi OpenAI yang lain.

Semua penyedia diisytiharkan melalui atribut `[AiClient]`; `AiClientRegistry` mengimbas dan mendaftar secara automatik semasa permulaan — sifar konfigurasi untuk penyedia baharu.

---

## Mula Pantas

### 1. SDK AI Sahaja

```bash
dotnet add package NewLife.AI
```

```csharp
using NewLife.AI.Clients;
// Sembang pusingan tunggal
using var client = new DashScopeChatClient("your-api-key", "qwen-plus");
var reply = await client.ChatAsync("Terangkan model bahasa besar dalam tiga ayat");
Console.WriteLine(reply);
// Mesej berbilang peranan (tatasusunan tuple, tanpa pembinaan ChatMessage manual)
var reply2 = await client.ChatAsync([
    ("system", "Anda ialah pembantu pembangunan C# profesional"),
    ("user", "Terangkan perbezaan antara ValueTask dan Task"),
]);
// Output penstriman
await foreach (var chunk in client.GetStreamingResponseAsync([
    new ChatMessage { Role = "user", Content = "Tulis puisi pendek tentang kod" }
], new ChatOptions()))
{
    Console.Write(chunk.Text);
}
```

### 2. Suntikan Kebergantungan ASP.NET Core

```bash
dotnet add package NewLife.AI.Extensions
```

```csharp
// Daftar perkhidmatan
builder.Services.AddDashScope("your-api-key", "qwen-plus");
// Kewujudan bersama berbilang penyedia berkunci
builder.Services.AddOpenAI("openai-key", serviceKey: "openai");
builder.Services.AddAnthropic("anthropic-key", serviceKey: "anthropic");
// Suntik dan guna
public class MyService(IChatClient chatClient)
{
    public Task<String> ChatAsync(String question)
        => chatClient.ChatAsync(question);
}
```

### 3. Panggilan Fungsi (Alat)

```csharp
public class MyTools
{
    /// <summary>Dapatkan cuaca untuk bandar yang ditentukan</summary>
    [ToolDescription("get_weather")]
    public async Task<String> GetWeatherAsync(
        [Description("Nama bandar")] String city)
        => $"{city}: Cerah, 22°C hari ini";
}
// Daftar alat
var registry = new ToolRegistry();
registry.AddTools<MyTools>(new MyTools());
// Tambah ke saluran paip — gelung panggilan alat berbilang pusingan automatik
var client = rawClient.AsBuilder()
    .UseTools(registry)
    .Build();
// Model memanggil get_weather("Beijing") secara automatik, memulangkan jawapan teks akhir
var reply = await client.ChatAsync("Bagaimana cuaca di Beijing hari ini?");
```

### 4. Penaakulan Terkekang (Corak ReAct)

Apabila AI cenderung meneka atau mengambil jalan pintas pada masalah kompleks, gunakan **format ReAct** dalam System Prompt untuk menguatkuasakan penaakulan langkah demi langkah. `ToolChatClient` mempunyai gelung `while` terbina dalam (`MaxIterations = 10`) — tidak perlu menulis Ejen secara manual. Gabungkan dengan System Prompt ReAct untuk mengekang lagi arah penaakulan pada setiap langkah.

```csharp
var client = rawClient.AsBuilder()
    .UseTools(registry)
    .Build();
var reply = await client.ChatAsync([
    ("system",
        "Anda mesti menaakul langkah demi langkah dalam format berikut. Jangan langkau langkah atau meneka secara terus:\n" +
        "Thought: <analisis apa yang perlu dilakukan>\n" +
        "Action: <alat mana untuk dipanggil dan parameter>\n" +
        "Observation: <analisis hasil alat>\n" +
        "(Ulang Thought/Action/Observation sehingga maklumat mencukupi dikumpulkan)\n" +
        "Answer: <kesimpulan akhir berdasarkan pemerhatian di atas>\n\n" +
        "Peraturan: Jangan beri Answer tanpa memanggil alat terlebih dahulu."),
    ("user", "Adakah cuaca di Beijing sesuai untuk sukan luar hari ini?"),
]);
```

### 5. Jalankan Aplikasi Sembang Web Penuh

```bash
git clone https://github.com/NewLifeX/NewLife.AI.git
cd NewLife.AI
# Bina bahagian hadapan (memerlukan Node.js + pnpm)
cd Web && pnpm install && pnpm build && cd ..
# Mula
cd NewLife.ChatAI
dotnet run --framework net8.0
```

Buka `http://localhost:5000` dalam pelayar anda — SQLite secara lalai, sedia guna; konfigurasikan kunci API penyedia melalui `/Admin` pada pelancaran pertama. Anda juga boleh menyematkan `NewLife.ChatAI` ke dalam projek sedia ada melalui NuGet:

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

## Gerbang API

NewLife.ChatAI mengandungi gerbang AI berbilang protokol terbina dalam. Sistem pihak ketiga boleh berintegrasi tanpa pengubahsuaian — semua laluan melalui suntikan memori dan pengukuhan kemahiran.

| Protokol | Laluan | Keterangan |
|----------|-------|-------------|
| OpenAI ChatCompletions | `POST /v1/chat/completions` | Penstriman / bukan penstriman / panggilan fungsi / vision |
| OpenAI Responses | `POST /v1/responses` | Model penaakulan o3 / gpt-5 |
| Anthropic Messages | `POST /v1/messages` | Siri Claude |
| Google Gemini | `POST /v1/gemini/...` | Siri Gemini |
| Penjanaan Imej | `POST /v1/images/generations` | Teks-ke-Imej |
| Suntingan Imej | `POST /v1/images/edits` | Inpainting (multipart/form-data) |
| Penemuan Model | `GET /v1/models` | Senarai model tersedia |

**Pengesahan**: `Authorization: Bearer sk-xxxx` (AppKey)

**Ciri**: cubaan semula backoff eksponen 429 huluan (jitter rawak, sehingga 5 cubaan); rakaman penggunaan Token automatik; statistik dua dimensi mengikut AppKey + Pengguna

---

## Sambungan VS Code: NewLife AI Provider

Bawa DeepSeek, Alibaba Cloud Bailian, Tencent Hunyuan, Volcengine Ark, SiliconFlow, Moonshot, Zhipu, **NewLife AI Gateway** (titik akhir ChatAI serasi OpenAI) dan sehingga 3 titik akhir serasi OpenAI tersuai ke dalam **VS Code Chat / Copilot Chat**. Gunakan kunci anda sendiri, pilih model daripada pemilih bergroup, dan semak **penggunaan per-request serta kos anggaran** dalam papan pemuka setempat — tiada proksi, tiada telemetri, kunci kekal dalam `SecretStorage`.

- **Pelbagai penyedia, satu pemilih**: setiap penyedia ialah satu kumpulan; model dikongsi (cth. DeepSeek pada beberapa awan) memaparkan sumbernya.
- **Penemuan model automatik**: `GET /models`, tiga bentuk respons (OpenAI / tatasusunan kosong / Ollama); model tidak diketahui ditanda "perlu parameter", bukan diteka.
- **Lejar per-request**: satu baris JSONL setiap permintaan (mengikut bulan, setiap tetingkap); penggunaan sebenar diutamakan, data hilang dipaparkan sebagai *tidak diketahui*, bukan 0.
- **Harga waktu puncak / luar puncak**: DeepSeek dicaj mengikut waktu sibuk waktu Beijing; luar puncak separuh harga dan dikenakan pada masa permintaan.
- **Analisis sesi**: membaca stor sesi Copilot setempat (baca sahaja) untuk memaparkan tajuk sesi sebenar, perubahan kod (+/-/fail) dan tahap pemikiran; permintaan dikaitkan mengikut id sesi atau tetingkap masa.
- **Alat web DeepSeek**: pilihan `deepseek_web_search` / `deepseek_read_url` pihak pelayan untuk `deepseek-flash`.
- **Makluman belanjawan**: belanjawan harian/bulanan memberi amaran pada 80% / 100% tanpa menyekat permintaan.

![Papan pemuka penggunaan NewLife AI Provider](Doc/vscode-dashboard.en.png)

![Pengurusan penyedia model](Doc/vscode-manage-models.en.png)

Pasang daripada Marketplace (**penerbit `NewLife`, sambungan `newlife-ai-provider`**) atau VSIX, kemudian jalankan `NewLife AI: Manage Model Providers` daripada palet arahan. Memerlukan VS Code desktop 1.104+ dengan Copilot Chat. Lihat [README sambungan](NewLife.AI.VSCode/README.en.md) untuk butiran.

---

---

## Pembangunan Sambungan

### Menambah Penyedia AI Baharu

Warisi `OpenAIChatClient`, tambah atribut `[AiClient]` — `AiClientRegistry` mengimbas secara automatik semasa permulaan:

```csharp
[AiClient("MyAI", "My Service", "https://api.myai.com/v1",
    Description = "Perkhidmatan AI Tersuai")]
[AiClientModel("myai-latest", "MyAI Latest", Code = "MyAI",
    FunctionCalling = true, Vision = true)]
public class MyAiChatClient : OpenAIChatClient
{
    public MyAiChatClient() { }
    public MyAiChatClient(String apiKey, String? model = null, String? endpoint = null)
        : base(apiKey, model, endpoint) { }
}
```

### Menambah Alat Baharu

```csharp
public class MyTools
{
    /// <summary>Dapatkan masa semasa</summary>
    [ToolDescription("get_current_time")]
    public String GetCurrentTime()
        => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
}
var registry = new ToolRegistry();
registry.AddTools<MyTools>(new MyTools());
```

### Menambah IChatHandler Baharu

Suntik logik tersuai sebelum (OnBefore) atau selepas (OnAfter) sembang — contohnya suntikan konteks, audit, pengelogan:

```csharp
[ChatHandlerOrder(150)]
public class CurrentTimeHandler : ChatHandlerBase
{
    public override Task OnBefore(IChatContext context, CancellationToken cancellationToken)
    {
        context.ContextMessages.Insert(0,
            new ChatMessage { Role = "system", Content = $"Masa semasa: {DateTime.Now:yyyy-MM-dd HH:mm}" });
        return Task.CompletedTask;
    }
}

// Pendaftaran DI — MessageFlow mengisih secara automatik mengikut ChatHandlerOrderAttribute
services.AddSingleton<IChatHandler, CurrentTimeHandler>();
```

### Menambah Penapis Baharu

Model cincin bawang untuk menyuntik pengelogan, audit dan penyederhanaan kandungan sebelum/selepas sembang:

```csharp
public class AuditFilter : IChatFilter
{
    public async Task OnChatAsync(ChatFilterContext ctx, Func<ChatFilterContext, CancellationToken, Task> next, CancellationToken ct)
    {
        // sebelum: log input / tapis kandungan sensitif
        await next(ctx, ct); // selepas: log output / tulis log audit
    }

    public Task OnStreamCompletedAsync(ChatFilterContext ctx, CancellationToken ct) => Task.CompletedTask;
}
```

---

## Dokumentasi

| Dokumen | Keterangan |
|----------|-------------|
| [Spesifikasi Keperluan](Doc/需求规格说明.md) | Matlamat produk, senarai ciri, keperluan bukan fungsi |
| [Reka Bentuk Seni Bina](Doc/架构设计.md) | Seni bina empat lapisan, butiran reka bentuk modul |
| [Rangka Kerja Orkestrasi AI](Doc/AI编排框架需求.md) | Reka bentuk Alat / Ejen / Perancang |
| [Keperluan Gerbang API](Doc/API网关需求.md) | Butiran penyesuaian protokol gerbang |
| [Seni Bina MCP](Doc/MCP架构.md) | Reka bentuk klien dan pelayan MCP |
| [Pengurusan Kemahiran](Doc/技能管理需求.md) | Reka bentuk terperinci sistem kemahiran |
| [Sistem Pembelajaran Kendiri](Doc/自学习系统需求.md) | Analisis perbualan + pengekstrakan memori |
| [Aliran Penyimpanan Data Sembang](Doc/对话数据保存流程.md) | Proses terperinci MessageFlow |
| [Keserasian AOT](Doc/AOT兼容性分析.md) | Sempadan sokongan NativeAOT, matriks smoke dan liputan platform/seni bina |
| [Penyetempatan Runtime](Doc/多语言本地化.md) | 31 bahasa runtime, jadual lokal dan aliran kerja sumbangan |
| [Senarai Modul Ciri](Doc/功能清单.md) | Inventori ciri lengkap |

---

## Peta Ekosistem

NewLife ialah ekosistem berlapis yang terdiri daripada projek sumber terbuka berversi secara bebas. Peta di bawah dikongsi secara verbatim oleh setiap repositori NewLife; setiap projek memaut ke repositorinya dan pakej NuGet utamanya.

| Projek | Fungsi | Muat Turun |
| --- | --- | --- |
| **Asas** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | Pengelogan, konfigurasi, cache, rangkaian, serialisasi, penjadualan dan penjejakan APM. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | Middleware data: jadual tunggal pada skala puluhan bilion, penserpihan automatik, pemisahan baca-tulis, 10+ pangkalan data. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | Pustaka rangkaian berprestasi tinggi: 1.77 juta pps / 14.5 Gbps pada satu mesin (TCP 1KB, 2026-10), 4 juta sambungan TCP jangka panjang. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | Komunikasi protokol dan rangka kerja RPC untuk aplikasi klien/pelayan dan peranti IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | Memasang aplikasi .NET sebagai daemon OS: perkhidmatan Windows dan systemd Linux. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | Templat projek `dotnet new` untuk projek konsol, web, API, perkhidmatan, data dan IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **Data & Pemesejan** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | Klien Redis dengan kependaman mikrosaat, berjuta operasi/s dan baris gilir mesej terbina dalam. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | Klien RocketMQ terurus sepenuhnya untuk Apache RocketMQ dan Alibaba Cloud Message Queue. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | Klien dan pelayan MQTT, termasuk kesambungan Alibaba Cloud IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | Pangkalan data hibrid dalam C#: terbenam atau berangkaian, relasional, siri masa, baris gilir mesej dan KV dalam satu. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | Pemacu MySql dan lapisan pembantu yang dibina di atas timbunan data NewLife. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | Pemacu ADO.NET TDengine terurus sepenuhnya dengan pengangkutan REST, WebSocket dan RPC asli, tanpa kebergantungan asli. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | Pemacu ADO.NET Presto/Trino C# tulen tanpa kebergantungan pihak ketiga dan integrasi ORM XCode. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **Web & Teragih** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | Rangka kerja platform pentadbir pantas: kebenaran, SSO, pelayan OAuth dan perancah CRUD. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | Contoh bahagian hadapan terpisah untuk Cube: bahagian belakang WebAPI dengan Swagger serta klien React, Vue dan Blazor. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | Platform perkhidmatan teragih: pengurusan nod, APM, pusat konfigurasi, pendaftaran dan pusat pelepasan. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | Platform penjadualan tugas teragih dan data masa nyata dengan penserpihan, cubaan semula dan backfill. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **AI & Penglihatan** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | Klien bersatu untuk 46 penyedia LLM serta ChatAI, aplikasi sembang web sedia guna. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | Asas pengimejan terurus sepenuhnya: model piksel, kontrak codec, lukisan dan metadata tanpa kebergantungan asli. | — |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | Algoritma penglihatan: OCR, kod bar, pengesanan objek dan pengecaman wajah di atas NewLife.Imaging. | — |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | Pembelajaran mesin jadual untuk .NET: tukar jadual pangkalan data dan helaian Excel menjadi model ramalan dan pengelasan yang boleh diguna pakai. | — |
| **Industri & IoT** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | Pustaka piawai IoT yang mentakrifkan kontrak protokol dan abstraksi peranti. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | Pelaksanaan Modbus TCP/RTU/ASCII di atas NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | Protokol PLC Siemens di atas NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | Protokol PLC Omron di atas NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | Protokol PLC Mitsubishi Melsec di atas NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | Pemacu komunikasi PLC Schneider yang dibina di atas Modbus TCP. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | Klien OPC untuk capaian data industri. | — |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | Timbunan protokol automasi bangunan BACnet. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | Protokol luas kawasan berkuasa rendah LoRaWAN untuk kesambungan IoT jarak jauh. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | Platform IoT sumber terbuka ringan dengan pengurusan gerbang dan peranti. | — |
| **Telematik Kenderaan** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | Protokol kedudukan kenderaan JT/T 808: 70+ badan mesej, 2011/2013/2019. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | Protokol platform-ke-platform JT/T 809 untuk pihak berkuasa pengangkutan. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | Video dalam kenderaan JT/T 1078: penghuraian RTP, remux FLV/fMP4 dan penstriman langsung. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **Komponen Domain** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | Satu pakej untuk Excel, Word, PPT, PDF dan 15+ format dokumen. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | Audio merentas platform: codec, I/O peranti, DSP, kontena dan penstriman. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | Codec video, format kontena, pemprosesan bingkai dan penstriman. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | Antara muka bersatu untuk Baidu, AMap, Tencent dan Tianditu dengan geokod dan penukaran koordinat. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | Geolokasi IPv4 dengan pangkalan data terpeta memori luar talian dan API dalam talian sebagai sandaran. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | Pustaka pengenalpastian cuti China dan hari bekerja larasan dengan data tahunan terbina dalam dan sokongan perayaan lunar, sepenuhnya luar talian. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **Alat & Produk** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | Kotak alat pembangun: rangkaian, port bersiri, kripto, regex, Modbus dan MQTT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | Sambungan ujian unit: kelas asas ujian, ujian dipacu data dan pembantu suntikan kebergantungan. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | Sistem pengurusan kod sumber Git yang dihoskan sendiri. | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | Memasang runtime .NET yang sepadan secara automatik apabila dilancarkan daripada hos lama. | — |

> Lencana menunjukkan pakej utama setiap projek; pakej tema, sambungan dan satelit disenaraikan pada halaman NuGet masing-masing. 30+ pakej yang tidak disenaraikan di sini (FTP, sambungan Office, pemacu protokol dan banyak lagi) tersedia di bawah [organisasi NewLifeX](https://github.com/NewLifeX) dan di [newlifex.com](https://newlifex.com).

## Pasukan

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

Ditubuhkan pada 2002, pasukan NewLife telah menghabiskan lebih dua dekad dalam ekosistem .NET dan IoT, menyelia hampir 100 projek sumber terbuka (44 daripadanya teras kepada peta ini), dan menyampaikan penyelesaian perisian serta perkakasan bersepadu untuk industri tenaga, logistik, penjagaan kesihatan, kawalan industri dan internet. Kami berpegang pada moto "ilmu tiada pangkat — penguasaan meraih penghormatan".

Komponen sumber terbuka telah dimuat turun <!--nuget-total:start-->6.48M<!--nuget-total:end--> kali daripada NuGet (seluruh ekosistem, setakat 2026-10).

Laman web: https://newlifex.com · Organisasi sumber terbuka: https://github.com/NewLifeX

<details>
<summary>Akaun Rasmi WeChat: 智能大石头 (imbas untuk mengikuti)</summary>

![智能大石头](https://newlifex.com/stone.jpg)

</details>

## Lesen

[Lesen MIT](LICENSE)

Isu dan Pull Request dialu-alukan.

- GitHub: https://github.com/NewLifeX/NewLife.AI
- Laman web: https://newlifex.com
- Kumpulan QQ: 1600800

## Projek Berkaitan

- [NewLife.Core](https://github.com/NewLifeX/X) — Pustaka Asas .NET
- [XCode](https://github.com/NewLifeX/X) — Rangka Kerja Data ORM
- [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) — Platform Pembangunan Pantas
