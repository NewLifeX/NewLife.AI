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

## Peta Ekosistem

NewLife adalah ekosistem berlapis yang terdiri dari proyek sumber terbuka dengan versi independen. Peta di bawah ini dibagikan secara identik oleh setiap repositori NewLife; setiap proyek menautkan ke repositorinya dan paket NuGet utamanya.

| Proyek | Fungsinya | Unduhan |
| --- | --- | --- |
| **Fondasi** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | Logging, konfigurasi, caching, jaringan, serialisasi, penjadwalan, dan tracing APM. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | Middleware data: tabel tunggal pada skala puluhan miliar baris, sharding otomatis, pemisahan baca-tulis, 10+ basis data. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | Pustaka jaringan berperforma tinggi: 1,77 juta pps / 14,5 Gbps pada satu mesin (TCP 1KB, 2026-10), 4 juta koneksi TCP berumur panjang. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | Komunikasi protokol dan kerangka RPC untuk aplikasi klien/server dan perangkat IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | Memasang aplikasi .NET sebagai daemon sistem operasi: layanan Windows dan systemd Linux. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | Template proyek `dotnet new` untuk proyek konsol, web, API, layanan, data, dan IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **Data & Pesan** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | Klien Redis dengan latensi mikrodetik, jutaan operasi per detik, dan antrean pesan bawaan. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | Klien RocketMQ sepenuhnya managed untuk Apache RocketMQ dan Alibaba Cloud Message Queue. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | Klien dan server MQTT, termasuk konektivitas Alibaba Cloud IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | Basis data hibrida dalam C#: tertanam atau melalui jaringan, relasional, deret waktu, antrean pesan, dan KV dalam satu. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | Driver MySql dan lapisan pembantu yang dibangun di atas tumpukan data NewLife. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | Driver ADO.NET TDengine sepenuhnya managed dengan transport REST, WebSocket, dan RPC native, tanpa dependensi native. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | Driver ADO.NET Presto/Trino C# murni tanpa dependensi pihak ketiga dengan integrasi ORM XCode. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **Web & Terdistribusi** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | Kerangka platform admin yang cepat: izin, SSO, server OAuth, dan scaffolding CRUD. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | Contoh front-end terpisah untuk Cube: backend WebAPI dengan Swagger plus klien React, Vue, dan Blazor. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | Platform layanan terdistribusi: manajemen node, APM, pusat konfigurasi, registry, dan pusat rilis. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | Platform penjadwalan tugas terdistribusi dan data real-time dengan sharding, retry, dan backfill. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **AI & Visi** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | Klien terpadu untuk 46 penyedia LLM plus ChatAI, aplikasi obrolan web siap pakai. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | Fondasi imaging sepenuhnya managed: model piksel, kontrak codec, penggambaran, dan metadata tanpa dependensi native. | — |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | Algoritma visi: OCR, barcode, deteksi objek, dan pengenalan wajah di atas NewLife.Imaging. | — |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | Machine learning tabular untuk .NET: mengubah tabel basis data dan lembar Excel menjadi model prediksi serta klasifikasi yang siap diterapkan. | — |
| **Industri & IoT** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | Pustaka standar IoT yang mendefinisikan kontrak protokol dan abstraksi perangkat. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | Implementasi Modbus TCP/RTU/ASCII di atas NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | Protokol PLC Siemens di atas NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | Protokol PLC Omron di atas NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | Protokol PLC Mitsubishi Melsec di atas NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | Driver komunikasi PLC Schneider yang dibangun di atas Modbus TCP. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | Klien OPC untuk akses data industri. | — |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | Tumpukan protokol otomasi gedung BACnet. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | Protokol area luas berdaya rendah LoRaWAN untuk konektivitas IoT jarak jauh. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | Platform IoT sumber terbuka yang ringan dengan manajemen gateway dan perangkat. | — |
| **Telematika Kendaraan** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | Protokol penentuan posisi kendaraan JT/T 808: 70+ badan pesan, 2011/2013/2019. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | Protokol platform-ke-platform JT/T 809 untuk otoritas transportasi. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | Video dalam kendaraan JT/T 1078: parsing RTP, remuxing FLV/fMP4, dan streaming langsung. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **Komponen Domain** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | Satu paket untuk Excel, Word, PPT, PDF, dan 15+ format dokumen. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | Audio lintas platform: codec, I/O perangkat, DSP, kontainer, dan streaming. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | Codec video, format kontainer, pemrosesan frame, dan streaming. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | Antarmuka terpadu atas Baidu, AMap, Tencent, dan Tianditu dengan geocoding dan konversi koordinat. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | Geolokasi IPv4 dengan basis data offline memory-mapped dan API online sebagai fallback. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | Pustaka identifikasi hari libur Tiongkok dan hari kerja pengganti dengan data tahunan bawaan serta dukungan festival lunar, sepenuhnya offline. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **Perkakas & Produk** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | Kotak alat pengembang: jaringan, port serial, kripto, regex, Modbus, dan MQTT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | Ekstensi unit test: kelas dasar pengujian, pengujian berbasis data, dan pembantu injeksi dependensi. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | Sistem manajemen kode sumber Git yang dihosting sendiri. | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | Memasang runtime .NET yang sesuai secara otomatis saat diluncurkan dari host yang lebih lama. | — |

> Badge menampilkan paket utama setiap proyek; paket tema, ekstensi, dan satelit tercantum di halaman NuGet masing-masing. 30+ paket yang tidak tercantum di sini (FTP, ekstensi Office, driver protokol, dan lainnya) tersedia di [organisasi NewLifeX](https://github.com/NewLifeX) dan di [newlifex.com](https://newlifex.com).

## Tim

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

Didirikan pada tahun 2002, tim NewLife telah berkecimpung lebih dari dua dekade di ekosistem .NET dan IoT, memelihara hampir 100 proyek sumber terbuka (44 di antaranya menjadi inti peta ini), dan menghadirkan solusi perangkat lunak serta perangkat keras terintegrasi untuk industri energi, logistik, kesehatan, kendali industri, dan internet. Kami berpegang pada semboyan "belajar tidak mengenal senioritas — penguasaan yang mendatangkan rasa hormat".

Komponen sumber terbuka telah diunduh <!--nuget-total:start-->6.48M<!--nuget-total:end--> kali dari NuGet (seluruh ekosistem, per 2026-10).

Situs web: https://newlifex.com · Organisasi sumber terbuka: https://github.com/NewLifeX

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

## Proyek Terkait

- [NewLife.Core](https://github.com/NewLifeX/X) — Pustaka Fondasi .NET
- [XCode](https://github.com/NewLifeX/X) — Kerangka Data ORM
- [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) — Platform Pengembangan Cepat
