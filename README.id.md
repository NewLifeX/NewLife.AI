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
🌐 [English](README.md) | [简体中文](README.zh-CN.md) | [繁體中文](README.zh-TW.md) | [Español](README.es.md) | [Deutsch](README.de.md) | [日本語](README.ja.md) | [Français](README.fr.md) | [Português](README.pt.md) | [Русский](README.ru.md) | [Italiano](README.it.md) | [Nederlands](README.nl.md) | [Polski](README.pl.md) | [Türkçe](README.tr.md) | [فارسی](README.fa.md) | [한국어](README.ko.md) | [Tiếng Việt](README.vi.md) | [العربية](README.ar.md) | [ไทย](README.th.md) | [Bahasa Melayu](README.ms.md)
<!-- lang:end -->

> ⚠️ Terjemahan ini mungkin tertinggal dari versi terbaru; acuan resminya adalah [English README](README.md).

## Pendahuluan

**NewLife.AI** adalah pustaka dasar AI sumber terbuka untuk ekosistem .NET, yang menyediakan antarmuka `IChatClient` terpadu untuk membungkus **46 penyedia LLM utama**. Pustaka ini menyertakan pemanggilan fungsi bawaan, protokol MCP, keluaran streaming, dukungan multimodal, dan kemampuan multi-agen, serta dapat disematkan sebagai paket NuGet di proyek .NET mana pun (`net45 → net11.0`, siap NativeAOT).

Pustaka ini mendukung **31 bahasa runtime** (sumber bahasa Inggris dengan fallback otomatis) dan menargetkan Windows, Linux, macOS, Android, serta iOS di atas x64 / x86 / arm64 / arm / loongarch64 / riscv64 / s390x.

**NewLife.ChatAI** adalah aplikasi obrolan web lengkap yang dibangun di atas NewLife.AI (ASP.NET Core), menawarkan frontend obrolan multi-model siap pakai, gateway AI terpadu, dan evolusi memori otomatis. Aplikasi ini dapat diterapkan secara mandiri atau disematkan ke proyek ASP.NET Core yang sudah ada melalui NuGet.

---

## Fitur Utama

- **Siap NativeAOT**: `IsAotCompatible` pada net8.0/net10.0/net11.0, matriks smoke NativeAOT dengan 41 skenario di Windows / Linux / macOS dan x64 / arm64 / loongarch64
- **31 Bahasa Runtime**: pesan sumber berbahasa Inggris dengan tabel locale terkompilasi; terjemahan yang hilang kembali ke bahasa Inggris, tanpa perlu mengubah kode untuk bahasa baru
- **46 Penyedia AI, 6 Protokol**: OpenAI / Anthropic / Gemini / Tongyi DashScope / Ollama / AWS Bedrock — dapat diganti dengan satu baris kode
- **Antarmuka `IChatClient` Terpadu**: Selaras dengan spesifikasi MEAI — satu giliran, streaming, pemanggilan fungsi, dan multimodal semuanya melalui satu API
- **Pemanggilan Fungsi (Alat)**: atribut `[ToolDescription]` otomatis menghasilkan JSON Schema; loop multi-giliran `ToolChatClient`; alat bawaan untuk pencarian / cuaca / terjemahan / scraping web / geolokasi IP
- **Dukungan MCP Dua Arah**: Klien terhubung ke MCP Server eksternal (stdio / HTTP SSE); Server mengekspos alat lokal sebagai layanan MCP standar
- **Turn & Step Runtime**: `TurnRun` / `ITurnHost` for turn events and continuation, `TurnProfile` with ten narrow plugin slots, and `ToolStepLoop` with per-step `IStepRequestPolicy` shaping; legacy `IChatHandler` / `IChatFilter` APIs are removed
- **Evolusi Memori Pengguna**: Secara otomatis mengekstrak 10 kategori memori terstruktur dari percakapan — semakin sering Anda mengobrol, semakin baik ia memahami Anda
- **Gateway AI Terpadu**: Kompatibel dengan protokol OpenAI / Anthropic / Gemini; adaptasi otomatis snake_case/camelCase; multi-tenancy AppKey; retry dengan backoff eksponensial saat hulu mengembalikan 429
- **Sistem Keterampilan**: Penggunaan ulang prompt Markdown, referensi rekursif `@`, aktivasi otomatis berdasarkan kata pemicu
- **Multi-Agen**: `ConversableAgent` / `GroupChat` / `ParallelGroupChat` / `FunctionCallingPlanner`
- **Frontend Web React 19**: Streaming SSE + preset obrolan + pratinjau Artifact real-time (HTML/SVG/Mermaid) + percabangan percakapan + visualisasi pemanggilan alat + pengukuran waktu penalaran + multimodal
- **Lapisan Evolusi Pengetahuan**: Secara otomatis menyuling pengetahuan dari percakapan, membangun basis pengetahuan yang dapat dicari dengan navigasi TOC dan pencarian semantik vektor
- **Sintesis Suara TTS**: Dukungan DashScope TTS dan CosyVoice V3.5; sintesis suara streaming; API TTS khusus untuk frontend
- **Embedding / Pencarian Vektor**: HashTextEmbedder v2 dan penyimpanan vektor bawaan; vektorisasi dokumen basis pengetahuan dan pencarian semantik
- **Peningkatan Multi-Agen**: ReflectionAgent dan ReviewAgent baru; dekomposisi tugas kompleks dengan agregasi sub-agen paralel
- **Checkpoint Human-in-the-Loop**: Pemilihan manusia secara real-time di antara beberapa jalur opsi AI; checkpoint keputusan kelompok untuk banyak pertanyaan
- **Peningkatan Pemanggilan Alat**: Propagasi konteks ToolCallContext; circuit breaker pada Provider alat; pemfilteran visibilitas alat tingkat sesi; pengembalian kesalahan terstruktur dengan sistem izin tiga tingkat
- **Evolusi Memori**: Layanan konsolidasi memori dengan deduplikasi/penggabungan/kadaluarsa; memori pembelajaran otomatis mengekstrak pengetahuan terstruktur dari percakapan

---

## Penyedia AI yang Didukung

46 penyedia: **9 klien protokol independen + 37 adaptor kompatibel OpenAI**.

### Implementasi Protokol Independen (9)

| Penyedia | Protokol | Fitur |
|----------|----------|-------|
| OpenAI | ChatCompletions / Responses | Visi / Pemanggilan Fungsi / Pembuatan Gambar / Penalaran o3 |
| DeepSeek | DeepSeek API | reasoning_content / parameter eksklusif DeepSeek v4 |
| Anthropic | Messages | Claude 3.5 / Claude 4 |
| Google | Gemini | Gemini 1.5 / 2.0 / 2.5 |
| Alibaba Cloud | DashScope | qwen-plus / qwen-max / Omni multimodal / Files API |
| Azure AI | Azure OpenAI | URL nama deployment + api-key |
| Ollama | Ollama API | llama / deepseek / qwen lokal |
| AWS Bedrock | Tanda Tangan SigV4 | Claude / Llama / Titan / Mistral |
| NewLifeAI | Proksi Kaskade | Agregasi multi-penyedia |
| (Lainnya) | Kompatibel OpenAI | 37 platform kompatibel |

### Keluarga Kompatibel OpenAI (37)

Doubao (Volcano Engine), Zhipu Qingyan (GLM), Wenxin Yiyan, Moonshot (Kimi), MiniMax, StepFun, Baichuan, iFlytek Spark, 01.AI, Mistral, Perplexity, Cohere, Together AI, Fireworks, OpenRouter, SiliconCloud, DeepInfra, Groq, Cerebras, Hyperbolic, Nebius, Novita, Lepton, 302.AI, xAI (Grok)… dan platform kompatibel OpenAI lainnya.

Semua penyedia dideklarasikan melalui atribut `[AiClient]`; `AiClientRegistry` memindai dan mendaftarkannya secara otomatis saat startup — tanpa konfigurasi untuk penyedia baru.

---

## Mulai Cepat

### 1. Hanya SDK AI

```bash
dotnet add package NewLife.AI
```

```csharp
using NewLife.AI.Clients;

// Obrolan satu giliran
using var client = new DashScopeChatClient("your-api-key", "qwen-plus");
var reply = await client.ChatAsync("Jelaskan model bahasa besar dalam tiga kalimat");
Console.WriteLine(reply);

// Pesan multi-peran (array tuple, tanpa membuat ChatMessage secara manual)
var reply2 = await client.ChatAsync([
    ("system", "Anda adalah asisten pengembangan C# profesional"),
    ("user", "Jelaskan perbedaan antara ValueTask dan Task"),
]);

// Keluaran streaming
await foreach (var chunk in client.GetStreamingResponseAsync([
    new ChatMessage { Role = "user", Content = "Tulis puisi pendek tentang kode" }
], new ChatOptions()))
{
    Console.Write(chunk.Text);
}
```

### 2. Injeksi Dependensi ASP.NET Core

```bash
dotnet add package NewLife.AI.Extensions
```

```csharp
// Daftarkan layanan
builder.Services.AddDashScope("your-api-key", "qwen-plus");

// Koeksistensi multi-penyedia berbasis key
builder.Services.AddOpenAI("openai-key", serviceKey: "openai");
builder.Services.AddAnthropic("anthropic-key", serviceKey: "anthropic");

// Suntikkan dan gunakan
public class MyService(IChatClient chatClient)
{
    public Task<String> ChatAsync(String question)
        => chatClient.ChatAsync(question);
}
```

### 3. Pemanggilan Fungsi (Alat)

```csharp
public class MyTools
{
    /// <summary>Dapatkan cuaca untuk kota tertentu</summary>
    [ToolDescription("get_weather")]
    public async Task<String> GetWeatherAsync(
        [Description("Nama kota")] String city)
        => $"{city}: Cerah, 22°C hari ini";
}

// Daftarkan alat
var registry = new ToolRegistry();
registry.AddTools<MyTools>(new MyTools());

// Tambahkan ke pipeline — loop pemanggilan alat multi-giliran otomatis
var client = rawClient.AsBuilder()
    .UseTools(registry)
    .Build();

// Model akan otomatis memanggil get_weather("Beijing"), lalu mengembalikan jawaban teks akhir
var reply = await client.ChatAsync("Bagaimana cuaca di Beijing hari ini?");
```

### 4. Penalaran Terkendali (Pola ReAct)

Ketika AI cenderung menebak atau mengambil jalan pintas pada masalah kompleks, gunakan **format ReAct** dalam System Prompt untuk memaksakan penalaran langkah demi langkah. `ToolChatClient` memiliki loop `while` bawaan (`MaxIterations = 10`) — tidak perlu menulis Agent secara manual. Padukan dengan System Prompt ReAct untuk lebih membatasi arah penalaran pada setiap langkah.

```csharp
// Pipeline UseTools: ToolChatClient otomatis melakukan loop hingga model berhenti memanggil alat
var client = rawClient.AsBuilder()
    .UseTools(registry)
    .Build();

// System Prompt ReAct: Thought → Action → Observation → Answer memaksakan penalaran langkah demi langkah
var reply = await client.ChatAsync([
    ("system",
        "Anda harus bernalar langkah demi langkah dalam format berikut. Jangan lewati langkah atau menebak secara langsung:\n" +
        "Thought: <analisis apa yang perlu dilakukan>\n" +
        "Action: <alat mana yang dipanggil dan parameternya>\n" +
        "Observation: <analisis hasil alat>\n" +
        "(Ulangi Thought/Action/Observation hingga informasi yang cukup terkumpul)\n" +
        "Answer: <kesimpulan akhir berdasarkan observasi di atas>\n\n" +
        "Aturan: Jangan berikan Answer tanpa memanggil alat terlebih dahulu."),
    ("user", "Apakah cuaca di Beijing hari ini cocok untuk olahraga luar ruangan?"),
]);
```

### 5. Menjalankan Aplikasi Obrolan Web Lengkap

```bash
git clone https://github.com/NewLifeX/NewLife.AI.git
cd NewLife.AI

# Bangun frontend (memerlukan Node.js + pnpm)
cd Web && pnpm install && pnpm build && cd ..

# Jalankan
cd NewLife.ChatAI
dotnet run --framework net8.0
```

Buka `http://localhost:5000` di browser — SQLite sebagai default, siap digunakan langsung. Pada peluncuran pertama, konfigurasikan kunci API penyedia melalui `/Admin`.

Anda juga dapat menyematkan `NewLife.ChatAI` ke proyek yang sudah ada melalui NuGet:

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

NewLife.ChatAI menyertakan gateway AI multi-protokol bawaan. Sistem pihak ketiga dapat terintegrasi tanpa modifikasi — semua jalur melewati injeksi memori dan peningkatan keterampilan.

| Protokol | Rute | Deskripsi |
|----------|------|-----------|
| OpenAI ChatCompletions | `POST /v1/chat/completions` | Streaming / non-streaming / pemanggilan fungsi / visi |
| OpenAI Responses | `POST /v1/responses` | Model penalaran o3 / gpt-5 |
| Anthropic Messages | `POST /v1/messages` | Seri Claude |
| Google Gemini | `POST /v1/gemini/...` | Seri Gemini |
| Pembuatan Gambar | `POST /v1/images/generations` | Teks-ke-Gambar |
| Pengeditan Gambar | `POST /v1/images/edits` | Inpainting (multipart/form-data) |
| Penemuan Model | `GET /v1/models` | Daftar model yang tersedia |

**Autentikasi**: `Authorization: Bearer sk-xxxx` (AppKey)

**Fitur**: Retry dengan backoff eksponensial saat hulu mengembalikan 429 (jitter acak, hingga 5 percobaan); pencatatan penggunaan Token otomatis; statistik dua dimensi berdasarkan AppKey + Pengguna

---

## Ekstensi VS Code: NewLife AI Provider

Hadirkan DeepSeek, Alibaba Cloud Bailian, Tencent Hunyuan, Volcengine Ark, SiliconFlow, Moonshot, Zhipu, sebuah **NewLife AI Gateway** (endpoint ChatAI yang kompatibel dengan OpenAI) dan hingga 3 endpoint kustom yang kompatibel dengan OpenAI ke **VS Code Chat / Copilot Chat**. Gunakan API key Anda sendiri, pilih model dari pemilih yang dikelompokkan, dan tinjau **penggunaan per permintaan serta perkiraan biaya** di dasbor lokal 鈥?tanpa proxy, tanpa telemetri, kunci tetap tersimpan di `SecretStorage`.

- **Banyak penyedia, satu pemilih**: setiap penyedia menjadi grup tersendiri; model bersama menampilkan sumbernya.
- **Penemuan model otomatis**: `GET /models` dengan tiga bentuk respons (OpenAI / array murni / Ollama); model yang tidak dikenal ditandai "perlu dilengkapi", bukan ditebak.
- **Buku besar per permintaan**: satu baris JSONL per permintaan (per bulan, per jendela); data penggunaan asli diutamakan, data yang hilang ditampilkan sebagai *tidak diketahui*, bukan 0.
- **Tarif sibuk / non-sibuk**: DeepSeek ditagih berdasarkan jam sibuk waktu Beijing; di luar jam sibuk berlaku setengah harga dan diterapkan pada saat permintaan.
- **Analisis sesi**: membaca penyimpanan sesi Copilot lokal (hanya-baca) untuk menampilkan judul sesi asli, perubahan kode (+/-/berkas), dan tingkat berpikir; permintaan dikaitkan berdasarkan id sesi atau jendela waktu.
- **Alat web DeepSeek**: `deepseek_web_search` / `deepseek_read_url` opsional di sisi server untuk `deepseek-flash`.
- **Peringatan anggaran**: anggaran harian/bulanan memberi peringatan pada 80% / 100% tanpa memblokir permintaan.

![NewLife AI Provider usage dashboard](Doc/vscode-dashboard.en.png)

![Manage model providers](Doc/vscode-manage-models.en.png)

Pasang dari Marketplace (**publisher `NewLife`, ekstensi `newlife-ai-provider`**) atau dari VSIX, lalu jalankan `NewLife AI: Manage Model Providers` dari command palette. Memerlukan VS Code desktop 1.104+ dengan Copilot Chat. Lihat [README ekstensi](NewLife.AI.VSCode/README.en.md) untuk detailnya.

---

## Pengembangan Ekstensi

### Menambahkan Penyedia AI Baru

Warisi kelas `OpenAIChatClient`, tambahkan atribut `[AiClient]` — `AiClientRegistry` memindai secara otomatis saat startup:

```csharp
[AiClient("MyAI", "Layanan Saya", "https://api.myai.com/v1",
    Description = "Layanan AI Kustom")]
[AiClientModel("myai-latest", "MyAI Latest", Code = "MyAI",
    FunctionCalling = true, Vision = true)]
public class MyAiChatClient : OpenAIChatClient
{
    public MyAiChatClient() { }
    public MyAiChatClient(String apiKey, String? model = null, String? endpoint = null)
        : base(apiKey, model, endpoint) { }
}
```

### Menambahkan Alat Baru

```csharp
public class MyTools
{
    /// <summary>Kueri waktu saat ini</summary>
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

| Dokumen | Deskripsi |
|---------|-----------|
| [Spesifikasi Kebutuhan](Doc/需求文档.md) | Tujuan produk, daftar fitur, kebutuhan non-fungsional |
| [Desain Arsitektur](Doc/架构设计.md) | Arsitektur empat lapis, detail desain modul |
| [Kerangka Orkestrasi AI](Doc/AI编排框架需求.md) | Desain Alat / Agen / Planner |
| [Kebutuhan Gateway API](Doc/API网关需求.md) | Detail adaptasi protokol gateway |
| [Arsitektur MCP](Doc/MCP架构.md) | Desain klien dan server MCP |
| [Manajemen Keterampilan](Doc/技能管理需求.md) | Desain rinci sistem keterampilan |
| [Sistem Pembelajaran Mandiri](Doc/自学习系统需求.md) | Analisis percakapan + ekstraksi memori |
| [Alur Persistensi Data Obrolan](../Doc/新架构-核心数据流说明.md) | Proses rinci MessageFlow |
| [Kompatibilitas AOT](Doc/AOT兼容性分析.md) | Batas dukungan NativeAOT, matriks smoke, serta cakupan platform/arsitektur |
| [Lokalisasi Runtime](Doc/多语言本地化.md) | 31 bahasa runtime, tabel locale, dan alur kontribusi |
| [Daftar Modul Fitur](Doc/功能清单.md) | Inventaris fitur lengkap |

---

## Proyek Terkait

- [NewLife.Core](https://github.com/NewLifeX/X) — Pustaka Fondasi .NET
- [XCode](https://github.com/NewLifeX/X) — Kerangka Data ORM
- [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) — Platform Pengembangan Cepat

## Peta Ekosistem

Ekosistem NewLife disusun berlapis berdasarkan dependensi; setiap proyek memiliki versi dan jadwal rilis yang independen. Peta di bawah ini sama persis di semua repositori NewLife; setiap proyek menautkan ke repositori kode dan paket NuGet yang sesuai.

| Proyek | Fungsinya | Unduhan |
| --- | --- | --- |
| **Fondasi** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | Pustaka inti fondasi ekosistem NewLife: menyatukan logging, konfigurasi, caching, jaringan, serialisasi, penjadwalan, dan tracing APM, dengan performa tinggi serta alokasi rendah. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | Middleware data .NET berperforma tinggi: mendukung tabel tunggal berskala puluhan miliar baris melalui cache bertingkat, sharding tabel dan basis data otomatis, serta kueri bertipe kuat; kompatibel dengan puluhan basis data. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | Pustaka komunikasi jaringan .NET berperforma tinggi yang mendukung protokol TCP/UDP dan SRMP, dengan hasil pengukuran pada satu mesin sebesar 1,77 juta pps dan 4 juta koneksi berumur panjang. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | Kerangka komunikasi jarak jauh .NET yang terpadu: menangani RPC, push streaming, pengiriman perintah perangkat, dan pembaruan otomatis melalui SRMP, HTTP, dan WebSocket. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | Kerangka layanan lintas platform untuk aplikasi .NET yang berjalan lama: memasang program sebagai layanan sistem serta menyediakan operasi mulai dan berhenti, pemantauan, restart, dan pemulihan mandiri secara terpadu. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | Kumpulan templat dotnet new untuk proyek NewLife: mencakup panel admin, WebApi, lapisan data, tugas latar belakang, daemon sistem, dan layanan jaringan. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **Penyimpanan Data & Pesan** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | Klien Redis .NET berperforma tinggi: latensi mikrodetik, connection pool dan antrean pesan bawaan, serta mendukung Redis di Alibaba Cloud, Tencent Cloud, dan Huawei Cloud. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | Klien RocketMQ .NET yang sepenuhnya managed: mendukung akses melalui protokol Remoting dan gRPC, tanpa dependensi pihak ketiga, serta kompatibel dengan Apache RocketMQ dan berbagai layanan antrean pesan cloud. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | Implementasi protokol MQTT tanpa dependensi pihak ketiga: satu paket menyediakan klien dan broker, mencakup versi 3.1 hingga 5.0, dengan klaster, bridge, dan mesin aturan bawaan. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | Basis data hibrida berbasis C# murni: berjalan dalam mode tertanam atau jaringan, dengan satu mesin yang menyatukan penyimpanan relasional, deret waktu, antrean pesan, dan key-value; backup serta migrasi cukup dengan menyalin folder. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | Driver MySQL ADO.NET berbasis C# murni tanpa dependensi pihak ketiga: meningkatkan throughput melalui penulisan batch berpipeline dan asinkron menyeluruh, serta mendukung XCode dan EF. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | Driver TDengine ADO.NET berbasis C# murni: memilih REST, WebSocket, atau RPC native secara otomatis berdasarkan alamat; dua protokol pertama tidak memerlukan pustaka dinamis lokal. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | Driver ADO.NET berbasis C# murni tanpa dependensi pihak ketiga: satu paket kompatibel dengan PrestoDB dan Trino, mengutamakan XCode, serta mendukung EF Core/EF6 mode baca-saja. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **Web & Terdistribusi** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | Infrastruktur dasar pengembangan panel admin cepat untuk .NET: cukup mendefinisikan entitas untuk memperoleh panel admin dengan izin pengguna dan API standar, lengkap dengan SSO, server OAuth, dan kemampuan multi-tenant bawaan. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.Vue](https://github.com/NewLifeX/NewLife.Cube/tree/master/NewLife.Cube.Vue) | Skin front-end Cube berbasis Vue 3 + Element Plus: setelah backend mendefinisikan controller dan metadata bidang, halaman CRUD siap pakai langsung tersedia; mendukung override parsial dan perakitan micro-frontend. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.Vue?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.Vue) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | Skin front-end Cube berbasis React 19 + Ant Design 6: menghasilkan daftar dan formulir dari metadata bidang backend; cukup mereferensikan paket bersama NewLife.Cube untuk mendapatkan panel admin lengkap. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | Menyatukan registrasi dan penemuan layanan, konfigurasi, pemantauan, rilis, dan gateway aplikasi terdistribusi dalam satu platform; aplikasi cukup menambahkan dua baris kode dan memasang satu agen di setiap node untuk terhubung. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | Platform penjadwalan tugas terdistribusi dan komputasi data real-time berbasis .NET murni: memecah tugas besar menjadi shard paralel, otomatis mencoba ulang saat gagal, dan bisnis cukup menulis satu Handler. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **AI, Antarmuka & Visi** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | Pustaka dasar AI sumber terbuka untuk .NET: terhubung ke 47 penyedia layanan model melalui antarmuka IChatClient yang terpadu, serta menyediakan pemanggilan fungsi, MCP, multimodal, dan kemampuan multi-agen. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [ChatAI](https://github.com/NewLifeX/NewLife.AI/tree/master/NewLife.ChatAI) | Sistem percakapan Web standar sumber terbuka dan gateway AI yang dibangun di atas NewLife.AI: menyediakan percakapan multimodel, pengelolaan skill dan penggunaan, serta dapat diterapkan secara mandiri atau disematkan ke ASP.NET Core. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.ChatAI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.ChatAI) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | Pustaka dasar pencitraan .NET yang sepenuhnya managed: dapat melakukan encode/decode berbagai format, pemrosesan piksel, dan rendering 2D tanpa komponen grafis sistem, serta mendukung NativeAOT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Imaging?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Imaging) |
| [NewLife.UI](https://github.com/NewLifeX/NewLife.UI) | Kerangka antarmuka lintas platform untuk HMI kontrol industri, panel pemantauan, dan perkantoran berbasis inovasi teknologi informasi domestik: menyediakan pohon antarmuka, tata letak, gaya, dan perutean input dalam implementasi managed sepenuhnya, mengutamakan jembatan native dan menggunakan penggambaran sendiri sebagai cadangan. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UI) |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | Pustaka pemahaman visual untuk .NET: mengubah piksel menjadi hasil teks, kode batang, objek, dan wajah yang dapat dicari serta dijadikan dasar keputusan, dengan mesin pengenalan yang dapat diganti. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Vision?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Vision) |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | Pustaka pembelajaran mesin untuk data tabular dan data streaming di .NET: mengubah tabel bisnis menjadi model siap diterapkan melalui empat langkah, yaitu ambil data, latih, simpan, dan prediksi, serta menggunakan kembali hasil pelatihan eksternal melalui ONNX. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.ML?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.ML) |
| **Industri & IoT** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | Pustaka standar IoT: mendefinisikan antarmuka driver, model perangkat, dan kontrak transport yang terpadu, memisahkan platform IoT dari driver perangkat keras, serta menyediakan driver umum seperti serial, TCP, dan HTTP. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | Pustaka protokol Modbus untuk lapangan industri: menyediakan sisi master dan slave, mencakup 19 kode fungsi dan transport TCP/UDP/RTU/ASCII, serta mendukung akuisisi batch dengan menggabungkan alamat berurutan. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | Pustaka protokol Siemens S7: mengakses seri S7-200 hingga S7-1500 dan lainnya secara sepenuhnya managed, mendukung baca/tulis DB dan area input/output, dengan simulator PLC bawaan, serta dapat digunakan sebagai driver standar IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | Pustaka protokol PLC Omron: mendukung FINS/TCP, FINS/UDP, dan HostLink untuk model jaringan maupun serial; tanpa dependensi pihak ketiga, menyediakan baca/tulis area memori dan pemantauan perangkat. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | Pustaka komunikasi PLC Mitsubishi: menggunakan FxLinks serial serta frame Ethernet MC dan SLMP untuk mencakup seri FX, Q, iQ-R, dan lainnya; sepenuhnya managed dan tidak bergantung pada pustaka berlisensi komersial. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | Driver komunikasi PLC Schneider: berbasis Modbus TCP, mengurai alamat native seperti %MW, %M, %I, dan %QW; baca/tulis bergaya tag dan konversi tipe otomatis menyembunyikan detail protokol. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | Driver protokol OPC UA dan OPC DA: menyatukan kedua jenis server OPC ke dalam antarmuka baca/tulis tag IoT yang terpadu, mengembalikan hasil dengan kode kualitas dan stempel waktu untuk kontrol proses dan akuisisi data manufaktur. | [![OPC UA](https://img.shields.io/nuget/dt/NewLife.OpcUa?style=flat-square&logo=nuget&label=OPC%20UA)](https://www.nuget.org/packages/NewLife.OpcUa) [![OPC DA](https://img.shields.io/nuget/dt/NewLife.OpcDa?style=flat-square&logo=nuget&label=OPC%20DA)](https://www.nuget.org/packages/NewLife.OpcDa) |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | Tumpukan protokol otomasi gedung BACnet/IP: implementasi sepenuhnya managed untuk penemuan perangkat, baca/tulis properti, langganan perubahan COV, dan penanganan alarm; tersedia klien dan server serta dapat digunakan sebagai driver platform IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | Tumpukan lengkap server jaringan dan aplikasi LoRaWAN: diimplementasikan dalam C# murni, terhubung ke gateway Semtech, serta menangani join jaringan OTAA/ABP, penjadwalan downlink Class A/C, dan persistensi data. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | Platform IoT ringan dan gateway edge: sisi southbound mengumpulkan data perangkat melalui driver NewLife.IoT, sedangkan sisi northbound melaporkan data dan mengirimkan kontrol melalui HTTP/MQTT; dapat dijadikan kerangka untuk platform kustom. | — |
| **Telematika Kendaraan** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | Rantai lengkap penentuan posisi dan pemantauan kendaraan JT/T 808: mencakup protokol versi 2011/2013/2019 dan 70+ badan pesan, dilengkapi gateway TCP, manajemen Web, serta layanan konsumsi data. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | Protokol interkoneksi platform standar JT/T 809: menyediakan klien dan server untuk platform pengawasan transportasi tingkat atas dan bawah, mendukung enkripsi tautan, serta mencakup pesan bisnis versi 2011/2013/2019. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | Protokol video dalam kendaraan JT/T 1078: mengurai RTP dan melakukan remuxing ke FLV/fMP4, menyediakan akses TCP/UDP, siaran langsung HTTP/WebSocket, dan pemutaran ulang rekaman. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **Komponen Domain** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | Pustaka dokumen kantor sumber terbuka untuk .NET: membaca dan menulis format Excel, Word, PPT, PDF, dan lainnya secara terpadu tanpa dependensi eksternal, serta menyediakan snapshot struktur dan patch anchor untuk penyuntingan oleh AI. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | Pustaka pemrosesan audio lintas platform untuk .NET: mengutamakan implementasi sepenuhnya managed untuk codec, DSP, pemrosesan awal suara, serta baca/tulis kontainer, dengan rantai sinyal yang dapat dikombinasikan secara bebas. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | Pustaka video .NET untuk pemantauan IoT dan media streaming real-time: menyusun codec, kontainer, dan pengiriman stream melalui API tingkat frame, mencakup skenario video seperti ONVIF dan GB/T 28181. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | Menyatukan layanan geografis seperti Baidu, AMap, Tencent, dan Tianditu melalui satu antarmuka IMap, dengan konversi koordinat timbal balik dan pemutus sirkuit multi-key bawaan; bisnis dapat berganti vendor tanpa mengubah kode. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | Pustaka geolokasi IPv4 untuk sisi server: mode offline menggunakan pencarian biner atas data memory-mapped agar seluruh tabel tidak perlu dimuat, mode online tersedia sebagai opsi dengan cache, dan berkas data diperbarui secara otomatis. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | Pustaka hari libur Tiongkok offline untuk absensi, penjadwalan kerja, dan perhitungan biaya: memuat jadwal libur dan hari kerja pengganti untuk berbagai tahun, dapat digunakan untuk memperkirakan tahun-tahun mendatang, serta dilengkapi kalender lunar dan 24 solar terms. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **Perkakas & Produk** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | Kotak perangkat lintas platform offline untuk pengembang dan operasi: mengintegrasikan pembuatan kode, debugging jaringan dan perangkat industri, enkripsi/dekripsi, regex, pemrosesan teks, dan kemampuan umum lainnya. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | Pustaka pengendali urutan eksekusi pengujian xUnit: mendukung eksekusi sesuai urutan kode sumber atau penentuan prioritas melalui atribut TestOrder, sehingga kasus uji yang memiliki ketergantungan urutan berjalan sesuai harapan. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [XProxy](https://github.com/NewLifeX/XProxy) | Host server proxy: satu proses menghosting penerusan port NAT serta proxy HTTP maju dan balik secara bersamaan; dapat dipasang sebagai layanan sistem, mendukung hot reload konfigurasi dan NativeAOT. | — |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | Platform Git yang dihosting sendiri dan siap pakai: mendukung repositori publik dan privat dengan izin dua tingkat untuk tim dan perorangan, serta dilengkapi penelusuran kode, peninjauan Blame, dan audit operasi bawaan. | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | Penginstal runtime .NET yang dapat dijalankan dari host versi lama: memilih versi LTS/STS secara otomatis sesuai sistem dan memasangnya secara senyap, mencakup Windows dan Linux versi lama. | — |

> Lencana menampilkan paket NuGet utama setiap proyek; OPC menampilkan paket UA dan DA secara berdampingan, sedangkan paket tema, ekstensi, dan satelit lainnya tersedia di halaman NuGet masing-masing. Komponen lain yang tidak tercantum dalam tabel (ekstensi Office, berbagai driver protokol, skin, dan lainnya) tersedia di [Organisasi NewLifeX](https://github.com/NewLifeX) dan [newlifex.com](https://newlifex.com).

## Tim

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

Tim NewLife didirikan pada tahun 2002 dan selama lebih dari dua dekade berfokus pada ekosistem teknologi .NET, IoT, dan AI. Tim ini memimpin hampir 100 proyek sumber terbuka (peta ekosistem mencakup 48 proyek utama) dan menjunjung semboyan "belajar tidak mengenal senioritas — penguasaan yang mendatangkan rasa hormat".

Proyek sumber terbuka mencakup sektor ketenagalistrikan, logistik dan pengiriman ekspres, kesehatan, elektronik otomotif, kontrol industri, pendidikan, e-commerce lintas negara, manajemen perusahaan, internet, data besar, dan inovasi teknologi informasi domestik, serta menyediakan solusi terpadu perangkat lunak dan perangkat keras bagi sektor-sektor tersebut.

Komponen sumber terbuka telah diunduh <!--nuget-total:start-->6.97M<!--nuget-total:end--> kali dari NuGet (seluruh ekosistem, per 2026-12).

Situs web: https://newlifex.com · Organisasi sumber terbuka: https://github.com/NewLifeX · NuGet: https://www.nuget.org/profiles/newlife

<details>
<summary>Akun Resmi WeChat: 智能大石头 (pindai untuk mengikuti)</summary>

![智能大石头](https://newlifex.com/stone.jpg)

</details>

## Lisensi

[Lisensi MIT](LICENSE)

Issues dan Pull Request sangat diterima.

- GitHub: https://github.com/NewLifeX/NewLife.AI
- Situs web: https://newlifex.com
- Grup QQ: 1600800
