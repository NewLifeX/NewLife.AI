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
🌐 [English](README.md) | [简体中文](README.zh-CN.md) | [繁體中文](README.zh-TW.md) | [Español](README.es.md) | [Deutsch](README.de.md) | [日本語](README.ja.md) | [Français](README.fr.md) | [Português](README.pt.md) | [Русский](README.ru.md) | [Italiano](README.it.md) | [Nederlands](README.nl.md) | [Polski](README.pl.md) | [Türkçe](README.tr.md) | [Bahasa Indonesia](README.id.md) | [فارسی](README.fa.md) | [한국어](README.ko.md) | [Tiếng Việt](README.vi.md) | [العربية](README.ar.md) | [ไทย](README.th.md)
<!-- lang:end -->

> ⚠️ Terjemahan ini mungkin ketinggalan daripada versi terkini; rujukan muktamad ialah [English README](README.md).

## Pengenalan

**NewLife.AI** ialah pustaka asas AI sumber terbuka untuk ekosistem .NET, menyediakan antara muka `IChatClient` bersatu yang membungkus **46 penyedia LLM utama**. Ia menampilkan panggilan fungsi terbina dalam, protokol MCP, output penstriman, sokongan multimodal, keupayaan multi-ejen, dan boleh disematkan sebagai pakej NuGet dalam mana-mana projek .NET (`net45 → net11.0`, sedia NativeAOT).

Pustaka ini menyediakan **31 bahasa runtime** (sumber bahasa Inggeris dengan sandaran automatik) dan menyasarkan Windows, Linux, macOS, Android dan iOS merentas x64 / x86 / arm64 / arm / loongarch64 / riscv64 / s390x.

**NewLife.ChatAI** ialah aplikasi sembang web lengkap yang dibina di atas NewLife.AI (ASP.NET Core), menawarkan bahagian hadapan sembang berbilang model sedia guna, gerbang AI bersatu dan evolusi memori automatik. Ia boleh dilaksanakan secara berdikari atau disematkan ke dalam projek ASP.NET Core sedia ada melalui NuGet.

---

## Ciri-ciri Utama

- **Sedia NativeAOT**: `IsAotCompatible` pada net8.0/net10.0/net11.0, matriks smoke NativeAOT 41 senario merentas Windows / Linux / macOS dan x64 / arm64 / loongarch64
- **31 Bahasa Runtime**: mesej sumber bahasa Inggeris dengan jadual lokal terkompil; terjemahan yang hilang kembali kepada bahasa Inggeris, tiada perubahan kod diperlukan untuk bahasa baharu
- **46 Penyedia AI, 6 Protokol**: OpenAI / Anthropic / Gemini / Tongyi DashScope / Ollama / AWS Bedrock — tukar dengan satu baris kod
- **Antara Muka `IChatClient` Bersatu**: Selaras dengan spesifikasi MEAI — pusingan tunggal, penstriman, panggilan fungsi, multimodal semuanya melalui satu API
- **Panggilan Fungsi (Alat)**: atribut `[ToolDescription]` menjana JSON Schema secara automatik; gelung berbilang pusingan `ToolChatClient`; alat terbina dalam carian / cuaca / terjemahan / pengikisan web / geolokasi IP
- **Sokongan MCP Dua Hala**: Klien menyambung ke Pelayan MCP luaran (stdio / HTTP SSE); Pelayan mendedahkan alat tempatan sebagai perkhidmatan MCP piawai
- **Turn & Step Runtime**: `TurnRun` / `ITurnHost` for turn events and continuation, `TurnProfile` with ten narrow plugin slots, and `ToolStepLoop` with per-step `IStepRequestPolicy` shaping; legacy `IChatHandler` / `IChatFilter` APIs are removed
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

### Updated extension guide

The legacy IChatHandler / IChatFilter extension examples were removed. Use the Turn plugin and IStepRequestPolicy examples in [README.md](README.md) or [README.zh-CN.md](README.zh-CN.md); current architecture is in [New Architecture Core Data Flow](../Doc/新架构-核心数据流说明.md).


---

## Dokumentasi

| Dokumen | Keterangan |
|----------|-------------|
| [Spesifikasi Keperluan](Doc/需求文档.md) | Matlamat produk, senarai ciri, keperluan bukan fungsi |
| [Reka Bentuk Seni Bina](Doc/架构设计.md) | Seni bina empat lapisan, butiran reka bentuk modul |
| [Rangka Kerja Orkestrasi AI](Doc/AI编排框架需求.md) | Reka bentuk Alat / Ejen / Perancang |
| [Keperluan Gerbang API](Doc/API网关需求.md) | Butiran penyesuaian protokol gerbang |
| [Seni Bina MCP](Doc/MCP架构.md) | Reka bentuk klien dan pelayan MCP |
| [Pengurusan Kemahiran](Doc/技能管理需求.md) | Reka bentuk terperinci sistem kemahiran |
| [Sistem Pembelajaran Kendiri](Doc/自学习系统需求.md) | Analisis perbualan + pengekstrakan memori |
| [Aliran Penyimpanan Data Sembang](../Doc/新架构-核心数据流说明.md) | Proses terperinci MessageFlow |
| [Keserasian AOT](Doc/AOT兼容性分析.md) | Sempadan sokongan NativeAOT, matriks smoke dan liputan platform/seni bina |
| [Penyetempatan Runtime](Doc/多语言本地化.md) | 31 bahasa runtime, jadual lokal dan aliran kerja sumbangan |
| [Senarai Modul Ciri](Doc/功能清单.md) | Inventori ciri lengkap |

---

## Projek Berkaitan

- [NewLife.Core](https://github.com/NewLifeX/X) — Pustaka Asas .NET
- [XCode](https://github.com/NewLifeX/X) — Rangka Kerja Data ORM
- [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) — Platform Pembangunan Pantas

## Peta Ekosistem

Ekosistem NewLife disusun secara berlapis mengikut kebergantungan, dan setiap projek mempunyai versi serta kitaran pelepasan tersendiri. Peta di bawah dikongsi secara verbatim oleh setiap repositori NewLife; setiap projek dipautkan kepada repositori kod dan pakej NuGet yang sepadan.

| Projek | Fungsi | Muat Turun |
| --- | --- | --- |
| **Asas** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | Pustaka teras asas ekosistem NewLife: menyediakan pengelogan, konfigurasi, cache, rangkaian, serialisasi, penjadualan dan penjejakan APM secara bersatu, dengan prestasi tinggi serta peruntukan memori yang rendah. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | Middleware data .NET berprestasi tinggi: menyokong jadual tunggal berskala puluhan bilion melalui cache berbilang peringkat, pecahan jadual dan pangkalan data automatik serta pertanyaan berjenis kuat, dan serasi dengan puluhan pangkalan data. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | Pustaka komunikasi rangkaian .NET berprestasi tinggi, menyokong TCP/UDP dan protokol SRMP; diukur pada satu mesin mencapai 1.77 juta pps dan 4 juta sambungan berterusan. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | Rangka kerja komunikasi jauh .NET yang bersatu: menggunakan SRMP, HTTP dan WebSocket untuk RPC, tolakan penstriman, penghantaran arahan peranti dan kemas kini automatik. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | Rangka kerja perkhidmatan rentas platform untuk aplikasi .NET yang berjalan lama: memasang program sebagai perkhidmatan sistem dan menyediakan pengurusan mula dan henti, pemantauan, mula semula serta pemulihan kendiri secara bersatu. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | Set templat dotnet new untuk projek NewLife: merangkumi panel pentadbir, WebApi, lapisan data, tugas latar belakang, daemon sistem dan perkhidmatan rangkaian. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **Storan Data & Pemesejan** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | Klien Redis .NET berprestasi tinggi: kependaman tahap mikrosaat, kolam sambungan dan baris gilir mesej terbina dalam, serta serasi dengan Redis Alibaba Cloud, Tencent Cloud dan Huawei Cloud. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | Klien RocketMQ .NET terurus sepenuhnya: menyokong akses dua protokol Remoting dan gRPC, sifar kebergantungan pihak ketiga, serta serasi dengan Apache RocketMQ dan pelbagai perkhidmatan baris gilir mesej awan. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | Pelaksanaan protokol MQTT tanpa kebergantungan pihak ketiga: pakej yang sama menyediakan klien dan Broker, merangkumi versi 3.1 hingga 5.0, dengan kluster, jambatan dan enjin peraturan terbina dalam. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | Pangkalan data hibrid C# tulen: beroperasi dalam mod terbenam atau berangkaian, dengan satu enjin menggabungkan pangkalan data relasional, siri masa, baris gilir mesej dan storan nilai kunci; menyalin folder sudah cukup untuk sandaran dan migrasi. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | Pemacu ADO.NET MySQL C# tulen tanpa kebergantungan pihak ketiga: meningkatkan daya pemprosesan melalui penulisan kelompok berpaip dan async hujung ke hujung, serta menyokong XCode dan EF. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | Pemacu ADO.NET TDengine C# tulen: memilih REST, WebSocket atau RPC asli secara automatik berdasarkan alamat; dua yang pertama tidak memerlukan pustaka dinamik tempatan. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | Pemacu ADO.NET C# tulen tanpa kebergantungan pihak ketiga: satu pakej serasi dengan PrestoDB dan Trino, mengutamakan keserasian dengan XCode serta menyokong EF Core/EF6 baca sahaja. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **Web & Teragih** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | Infrastruktur pembangunan pantas panel pentadbir .NET: hanya dengan mentakrifkan entiti, panel pentadbir dengan kebenaran pengguna dan API standard terus tersedia; SSO, pelayan OAuth dan keupayaan berbilang penyewa terbina dalam. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.Vue](https://github.com/NewLifeX/NewLife.Cube/tree/master/NewLife.Cube.Vue) | Kulit hadapan Vue 3 + Element Plus untuk Cube: selepas backend mentakrifkan pengawal dan metadata medan, halaman CRUD siap guna terus diperoleh; menyokong tindih ganti separa dan pemasangan mikro-frontend. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.Vue?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.Vue) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | Kulit hadapan React 19 + Ant Design 6 untuk Cube: menjana senarai dan borang mengikut metadata medan backend; bersama NewLife.Cube, cukup dengan mengimport pakej untuk memperoleh panel pentadbir yang lengkap. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | Menggabungkan pendaftaran dan penemuan, konfigurasi, pemantauan, pelepasan serta gerbang aplikasi teragih dalam satu platform; aplikasi hanya perlu menambah dua baris kod dan setiap nod memasang satu ejen untuk menyertainya. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | Platform penjadualan tugas teragih dan pengiraan data masa nyata .NET tulen: memecahkan tugas besar kepada serpihan selari, mencuba semula secara automatik apabila gagal, dan pihak perniagaan hanya perlu menulis satu Handler. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **AI, Antara Muka & Penglihatan** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | Pustaka asas AI sumber terbuka untuk .NET: menggunakan antara muka bersatu IChatClient untuk menyambung 47 pembekal perkhidmatan model, serta menyediakan panggilan fungsi, MCP, multimodal dan keupayaan berbilang agen. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [ChatAI](https://github.com/NewLifeX/NewLife.AI/tree/master/NewLife.ChatAI) | Sistem dialog Web standard sumber terbuka dan gerbang AI berasaskan NewLife.AI: menyediakan dialog berbilang model, pengurusan kemahiran dan penggunaan, serta boleh digunakan secara berasingan atau disematkan dalam ASP.NET Core. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.ChatAI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.ChatAI) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | Pustaka asas imej .NET terurus sepenuhnya: mampu melakukan pengekodan dan penyahkodan berbilang format, pemprosesan piksel serta pemaparan 2D tanpa komponen grafik sistem, dan menyokong NativeAOT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Imaging?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Imaging) |
| [NewLife.UI](https://github.com/NewLifeX/NewLife.UI) | Rangka kerja antara muka rentas platform untuk HMI kawalan industri, papan pemuka pemantauan dan pejabat dalam ekosistem inovasi teknologi domestik: menyediakan pokok antara muka, susun atur, gaya dan penghalaan input secara terurus sepenuhnya, dengan jambatan natif diutamakan dan lukisan kendiri sebagai sandaran. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UI) |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | Pustaka pemahaman visual untuk .NET: menukar piksel menjadi hasil teks, kod bar, objek dan wajah yang boleh dicari serta digunakan untuk membuat keputusan; enjin pengecaman boleh diganti. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Vision?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Vision) |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | Pustaka pembelajaran mesin untuk data berjadual dan data aliran .NET: menggunakan empat langkah iaitu pengambilan data, latihan, penyimpanan dan ramalan untuk menjadikan jadual perniagaan sebagai model yang sedia untuk digunakan, serta menggunakan ONNX untuk menggunakan semula hasil latihan luaran. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.ML?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.ML) |
| **Perindustrian & IoT** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | Pustaka standard IoT: mentakrifkan antara muka pemacu, model objek dan kontrak pengangkutan yang bersatu, memisahkan platform IoT daripada pemacu perkakasan, serta menyediakan pemacu umum seperti port bersiri, TCP dan HTTP. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | Pustaka protokol Modbus untuk industri: menyediakan kedua-dua hujung induk dan hamba, merangkumi 19 kod fungsi dan pengangkutan TCP/UDP/RTU/ASCII, serta menyokong pengumpulan kelompok dengan menggabungkan alamat berturutan. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | Pustaka protokol S7 Siemens: akses terurus sepenuhnya kepada siri S7-200 hingga S7-1500 dan lain-lain, menyokong baca tulis zon DB dan kawasan input/output, dengan simulator PLC terbina dalam serta boleh digunakan sebagai pemacu standard IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | Pustaka protokol PLC Omron: menggunakan FINS/TCP, FINS/UDP dan HostLink untuk merangkumi model antara muka rangkaian dan port bersiri, dengan sifar kebergantungan pihak ketiga untuk baca tulis kawasan memori dan pemantauan peranti. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | Pustaka komunikasi PLC Mitsubishi: menggunakan FxLinks port bersiri serta bingkai Ethernet MC dan SLMP untuk merangkumi siri FX, Q, iQ-R dan lain-lain; terurus sepenuhnya dan tidak bergantung pada pustaka lesen komersial. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | Pemacu komunikasi PLC Schneider: menghuraikan alamat asli seperti %MW, %M, %I dan %QW berdasarkan Modbus TCP, dengan baca tulis gaya tag dan penukaran jenis automatik yang menyembunyikan butiran protokol. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | Pemacu protokol OPC UA dan OPC DA: menyatukan kedua-dua jenis pelayan OPC ke dalam antara muka baca tulis titik IoT, mengembalikan hasil dengan kod kualiti dan cap masa, untuk kawalan proses serta pengumpulan data pembuatan. | [![OPC UA](https://img.shields.io/nuget/dt/NewLife.OpcUa?style=flat-square&logo=nuget&label=OPC%20UA)](https://www.nuget.org/packages/NewLife.OpcUa) [![OPC DA](https://img.shields.io/nuget/dt/NewLife.OpcDa?style=flat-square&logo=nuget&label=OPC%20DA)](https://www.nuget.org/packages/NewLife.OpcDa) |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | Timbunan protokol pengautomatan bangunan BACnet/IP: melaksanakan penemuan peranti, baca tulis sifat, langganan perubahan COV dan pengendalian penggera secara terurus sepenuhnya; menyediakan klien dan pelayan, serta boleh digunakan sebagai pemacu platform IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | Timbunan penuh pelayan rangkaian dan aplikasi LoRaWAN: dilaksanakan dalam C# tulen, menyambung gerbang Semtech serta melengkapkan penyertaan rangkaian OTAA/ABP, penjadualan pautan bawah Class A/C dan penyimpanan data. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | Platform IoT ringan dan gerbang tepi: mengumpul data peranti di arah selatan menggunakan pemacu NewLife.IoT, melaporkan dan menghantar arahan kawalan di arah utara melalui HTTP/MQTT, serta boleh dijadikan perancah untuk platform tersuai. | — |
| **Telematik Kenderaan** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | Rantaian penuh lokasi dan pemantauan kenderaan JT/T 808: merangkumi tiga versi protokol 2011/2013/2019 dan lebih 70 badan mesej, disertakan gerbang TCP, pengurusan Web dan perkhidmatan penggunaan data. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | Protokol interkoneksi platform standard JT/T 809: menyediakan klien dan pelayan untuk platform pengawalseliaan pengangkutan peringkat atasan dan bawahan, menyokong penyulitan pautan, serta merangkumi tiga versi mesej perniagaan 2011/2013/2019. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | Protokol video dalam kenderaan JT/T 1078: menghuraikan RTP dan menukar pembungkusan kepada FLV/fMP4, menyediakan capaian TCP/UDP, siaran langsung dan main semula rakaman melalui HTTP/WebSocket. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **Komponen Domain** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | Pustaka dokumen pejabat sumber terbuka untuk .NET: membaca dan menulis format Excel, Word, PPT dan PDF secara bersatu dengan sifar kebergantungan luaran, serta menyediakan snapshot struktur dan tampalan berlabuh untuk penyuntingan AI. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | Pustaka pemprosesan audio rentas platform untuk .NET: mengutamakan pelaksanaan terurus sepenuhnya untuk pengekodan dan penyahkodan, DSP, prapemprosesan pertuturan serta baca tulis kontena, dengan rantaian isyarat yang boleh digabungkan secara bebas. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | Pustaka video .NET untuk pemantauan IoT dan media penstriman masa nyata: menyusun pengekodan dan penyahkodan, kontena serta penghantaran strim melalui API peringkat bingkai, merangkumi senario video seperti ONVIF dan GB/T 28181. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | Menyatukan perkhidmatan geografi Baidu, AMap, Tencent, Tianditu dan lain-lain melalui satu set antara muka IMap, dengan penukaran koordinat dan pemutus litar berbilang kunci terbina dalam; pihak perniagaan boleh menukar pembekal tanpa mengubah kod. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | Pustaka geolokasi IPv4 untuk pelayan: mod luar talian menggunakan carian binari memori terpeta untuk mengelakkan pemuatan keseluruhan jadual, mod dalam talian adalah pilihan dan disertai cache, fail data dikemas kini secara automatik. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | Pustaka cuti China luar talian untuk kehadiran, jadual syif dan pengebilan: carta cuti dan hari bekerja ganti bagi tahun-tahun lepas terbina dalam, boleh mengunjur tahun hadapan, serta disertakan kalendar lunar dan 24 tempoh suria. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **Alat & Produk** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | Kotak alat luar talian rentas platform untuk pembangun dan operasi: mengintegrasikan penjanaan kod, penyahpepijatan rangkaian dan peranti industri, penyulitan serta penyahsulitan, regex dan pemprosesan teks, dan keupayaan biasa yang lain. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | Pustaka kawalan susunan pelaksanaan ujian xUnit: menyokong pelaksanaan mengikut susunan kod sumber dan penetapan keutamaan melalui atribut TestOrder, supaya kes ujian yang mempunyai kebergantungan urutan berjalan seperti dijangka. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [XProxy](https://github.com/NewLifeX/XProxy) | Hos pelayan proksi: menghoskan pemajuan port NAT serta proksi hadapan dan belakang HTTP secara serentak dalam satu proses; boleh dipasang sebagai perkhidmatan sistem, menyokong kemas kini panas konfigurasi dan NativeAOT. | — |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | Platform Git terhos sendiri sedia guna: menyokong repositori awam dan persendirian serta kebenaran dua peringkat iaitu pasukan dan individu, dengan pelayaran kod, semakan Blame dan audit operasi terbina dalam. | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | Pemasang runtime .NET yang boleh dilancarkan daripada hos versi lama: memilih versi LTS/STS secara automatik mengikut sistem dan memasangnya secara senyap, merangkumi Windows dan Linux yang lebih lama. | — |

> Lencana mengambil pakej NuGet utama setiap projek; OPC memaparkan pakej UA dan DA secara selari, manakala pakej tema, pakej sambungan dan pakej satelit lain boleh dilihat pada halaman NuGet masing-masing. Komponen lain yang tidak tersenarai dalam jadual (sambungan Office, pelbagai pemacu protokol, kulit dan sebagainya) boleh didapati di [organisasi NewLifeX](https://github.com/NewLifeX) dan [newlifex.com](https://newlifex.com).

## Pasukan

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

Pasukan NewLife ditubuhkan pada 2002 dan telah lebih dua puluh tahun menumpukan perhatian kepada ekosistem teknologi .NET, IoT dan AI. Pasukan ini menerajui hampir 100 projek sumber terbuka (48 projek utama disenaraikan dalam peta ekosistem) serta menjadikan “ilmu tiada peringkat, yang menguasai menjadi guru” sebagai pegangan.

Projek sumber terbuka merangkumi industri seperti tenaga elektrik, logistik dan penghantaran, penjagaan kesihatan, elektronik automotif, kawalan industri, pendidikan, e-dagang rentas sempadan, pengurusan perusahaan, internet, data besar dan inovasi teknologi domestik, serta menyediakan penyelesaian bersepadu perkakasan dan perisian untuk industri-industri tersebut.

Komponen sumber terbuka telah dimuat turun secara kumulatif <!--nuget-total:start-->6.97M<!--nuget-total:end--> kali daripada NuGet (skop seluruh ekosistem, setakat 2026-12).

Laman web: https://newlifex.com · Organisasi sumber terbuka: https://github.com/NewLifeX · NuGet: https://www.nuget.org/profiles/newlife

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
