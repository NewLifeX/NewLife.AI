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
🌐 [English](README.md) | [简体中文](README.zh-CN.md) | [繁體中文](README.zh-TW.md) | [Español](README.es.md) | [Deutsch](README.de.md) | [日本語](README.ja.md) | [Français](README.fr.md) | [Português](README.pt.md) | [Русский](README.ru.md) | [Italiano](README.it.md) | [Nederlands](README.nl.md) | [Polski](README.pl.md) | [Türkçe](README.tr.md) | [Bahasa Indonesia](README.id.md) | [فارسی](README.fa.md) | [한국어](README.ko.md) | [Tiếng Việt](README.vi.md) | [العربية](README.ar.md) | [Bahasa Melayu](README.ms.md)
<!-- lang:end -->

> ⚠️ คำแปลนี้อาจล้าสมัย ฉบับที่ถือเป็นทางการคือ [README ภาษาอังกฤษ](README.md)

## บทนำ

**NewLife.AI** เป็นไลบรารีพื้นฐานด้าน AI แบบโอเพนซอร์สสำหรับระบบนิเวศ .NET ซึ่งมีอินเทอร์เฟซ `IChatClient` แบบรวมศูนย์ที่ห่อหุ้ม**ผู้ให้บริการ LLM ชั้นนำ 46 ราย** มาพร้อมการเรียกใช้ฟังก์ชัน โปรโตคอล MCP เอาต์พุตแบบสตรีม การรองรับมัลติโหมด และความสามารถแบบหลายเอเจนต์ในตัว และสามารถฝังเป็นแพ็กเกจ NuGet ลงในโปรเจ็กต์ .NET ใดก็ได้ (`net45 → net11.0` พร้อม NativeAOT)

ไลบรารีนี้รองรับ**ภาษาในขณะรัน 31 ภาษา** (ต้นฉบับภาษาอังกฤษพร้อมการถอยกลับอัตโนมัติ) และทำงานบน Windows, Linux, macOS, Android และ iOS ทั้งสถาปัตยกรรม x64 / x86 / arm64 / arm / loongarch64 / riscv64 / s390x ส่วน **NewLife.ChatAI** คือแอปพลิเคชันแชทเว็บที่สมบูรณ์ซึ่งสร้างบน NewLife.AI (ASP.NET Core) ให้ฟรอนต์เอนด์แชทหลายโมเดลที่พร้อมใช้ เกตเวย์ AI แบบรวมศูนย์ และวิวัฒนาการความจำอัตโนมัติ สามารถติดตั้งแยกหรือฝังลงในโปรเจ็กต์ ASP.NET Core ที่มีอยู่ผ่าน NuGet

---

## คุณสมบัติหลัก

- **พร้อมสำหรับ NativeAOT**: เปิดใช้ `IsAotCompatible` บน net8.0/net10.0/net11.0, เมทริกซ์ smoke ของ NativeAOT 41 สถานการณ์ ครอบคลุม Windows / Linux / macOS และ x64 / arm64 / loongarch64
- **ภาษาในขณะรัน 31 ภาษา**: ข้อความต้นฉบับภาษาอังกฤษพร้อมตารางภาษาที่คอมไพล์แล้ว; คำแปลที่ขาดจะถอยกลับเป็นภาษาอังกฤษ ไม่ต้องแก้โค้ดเมื่อเพิ่มภาษาใหม่
- **ผู้ให้บริการ AI 46 ราย 6 โปรโตคอล**: OpenAI / Anthropic / Gemini / Tongyi DashScope / Ollama / AWS Bedrock — สลับได้ด้วยโค้ดบรรทัดเดียว
- **อินเทอร์เฟซ `IChatClient` แบบรวมศูนย์**: สอดคล้องกับข้อกำหนด MEAI — การสนทนาเดี่ยว, สตรีมมิ่ง, การเรียกใช้ฟังก์ชัน และมัลติโหมด ผ่าน API เดียว
- **การเรียกใช้ฟังก์ชัน (เครื่องมือ)**: แอตทริบิวต์ `[ToolDescription]` สร้าง JSON Schema อัตโนมัติ; ลูปหลายรอบของ `ToolChatClient`; เครื่องมือค้นหา / สภาพอากาศ / แปลภาษา / ดึงข้อมูลเว็บ / ระบุพิกัด IP ในตัว
- **รองรับ MCP สองทิศทาง**: ไคลเอนต์เชื่อมต่อ MCP Server ภายนอก (stdio / HTTP SSE); เซิร์ฟเวอร์เปิดเผยเครื่องมือภายในเป็นบริการ MCP มาตรฐาน
- **Turn & Step Runtime**: `TurnRun` / `ITurnHost` for turn events and continuation, `TurnProfile` with ten narrow plugin slots, and `ToolStepLoop` with per-step `IStepRequestPolicy` shaping; legacy `IChatHandler` / `IChatFilter` APIs are removed
- **วิวัฒนาการความจำผู้ใช้**: สกัดความจำแบบมีโครงสร้าง 10 หมวดจากบทสนทนาอัตโนมัติ — ยิ่งคุยมาก ยิ่งเข้าใจคุณมากขึ้น
- **เกตเวย์ AI แบบรวมศูนย์**: เข้ากันได้กับโปรโตคอล OpenAI / Anthropic / Gemini; ปรับ snake_case/camelCase อัตโนมัติ; หลายผู้เช่าด้วย AppKey; ลองใหม่แบบ exponential backoff เมื่อต้นทางตอบ 429
- **ระบบสกิล**: ใช้พรอมป์ Markdown ซ้ำได้, อ้างอิงแบบเรียกซ้ำด้วย `@`, เปิดใช้งานอัตโนมัติด้วยคำทริกเกอร์
- **หลายเอเจนต์**: `ConversableAgent` / `GroupChat` / `ParallelGroupChat` / `FunctionCallingPlanner`
- **ฟรอนต์เอนด์เว็บ React 19**: สตรีมมิ่ง SSE + พรีเซ็ตแชท + ตัวอย่าง Artifact แบบเรียลไทม์ (HTML/SVG/Mermaid) + การแตกแขนงบทสนทนา + การแสดงผลการเรียกเครื่องมือ + เวลาการให้เหตุผล + มัลติโหมด
- **ชั้นวิวัฒนาการความรู้**: กลั่นความรู้จากบทสนทนาอัตโนมัติ สร้างฐานความรู้ที่ค้นหาได้ พร้อมเรียกดูสารบัญและการค้นหาเชิงความหมายด้วยเวกเตอร์
- **การสังเคราะห์เสียง TTS**: รองรับ DashScope TTS และ CosyVoice V3.5; สังเคราะห์เสียงแบบสตรีมมิ่ง; API TTS สำหรับฟรอนต์เอนด์โดยเฉพาะ
- **Embedding / การค้นหาเวกเตอร์**: HashTextEmbedder v2 และที่เก็บเวกเตอร์ในตัว; แปลงเอกสารฐานความรู้เป็นเวกเตอร์และค้นหาเชิงความหมาย
- **การเสริมความสามารถหลายเอเจนต์**: ReflectionAgent และ ReviewAgent ใหม่; แยกงานซับซ้อนพร้อมรวมผลจากเอเจนต์ย่อยแบบขนาน
- **จุดตรวจสอบที่มนุษย์มีส่วนร่วม**: มนุษย์เลือกตัวเลือกหลายเส้นทางของ AI ได้แบบเรียลไทม์; จุดตรวจสอบการตัดสินใจแบบกลุ่มหลายคำถาม
- **การเสริมการเรียกเครื่องมือ**: การส่งต่อบริบท ToolCallContext; circuit breaker ของผู้ให้บริการเครื่องมือ; การกรองการมองเห็นเครื่องมือระดับเซสชัน; การคืนข้อผิดพลาดแบบมีโครงสร้างพร้อมระบบสิทธิ์สามระดับ
- **วิวัฒนาการความจำ**: บริการรวมความจำพร้อมการขจัดซ้ำ/รวม/หมดอายุ; ความจำจากการเรียนรู้สกัดความรู้เชิงโครงสร้างจากบทสนทนาอัตโนมัติ

---

## ผู้ให้บริการ AI ที่รองรับ

46 ผู้ให้บริการ: **ไคลเอนต์โปรโตคอลอิสระ 9 ตัว + อะแดปเตอร์ที่เข้ากันได้กับ OpenAI 37 ตัว**

### การใช้งานโปรโตคอลอิสระ (9)

| ผู้ให้บริการ | โปรโตคอล | คุณสมบัติ |
|----------|----------|----------|
| OpenAI | ChatCompletions / Responses | Vision / การเรียกใช้ฟังก์ชัน / การสร้างภาพ / การให้เหตุผล o3 |
| DeepSeek | DeepSeek API | reasoning_content / พารามิเตอร์เฉพาะ DeepSeek v4 |
| Anthropic | Messages | Claude 3.5 / Claude 4 |
| Google | Gemini | Gemini 1.5 / 2.0 / 2.5 |
| Alibaba Cloud | DashScope | qwen-plus / qwen-max / Omni มัลติโหมด / Files API |
| Azure AI | Azure OpenAI | URL ชื่อการปรับใช้ + api-key |
| Ollama | Ollama API | llama / deepseek / qwen ในเครื่อง |
| AWS Bedrock | ลายเซ็น SigV4 | Claude / Llama / Titan / Mistral |
| NewLifeAI | พร็อกซีแบบ cascade | รวมผู้ให้บริการหลายราย |
| (อื่น ๆ) | เข้ากันได้กับ OpenAI | แพลตฟอร์มที่เข้ากันได้ 37 แห่ง |

### ตระกูลที่เข้ากันได้กับ OpenAI (37)

Doubao (Volcano Engine), Zhipu Qingyan (GLM), Wenxin Yiyan, Moonshot (Kimi), MiniMax, StepFun, Baichuan, iFlytek Spark, 01.AI, Mistral, Perplexity, Cohere, Together AI, Fireworks, OpenRouter, SiliconCloud, DeepInfra, Groq, Cerebras, Hyperbolic, Nebius, Novita, Lepton, 302.AI, xAI (Grok)… และแพลตฟอร์มอื่น ๆ ที่เข้ากันได้กับ OpenAI ทั้งนี้ ผู้ให้บริการทั้งหมดประกาศผ่านแอตทริบิวต์ `[AiClient]`; `AiClientRegistry` สแกนและลงทะเบียนอัตโนมัติเมื่อเริ่มระบบ — ไม่ต้องกำหนดค่าใด ๆ สำหรับผู้ให้บริการรายใหม่

---

## เริ่มต้นอย่างรวดเร็ว

### 1. เฉพาะ AI SDK

```bash
dotnet add package NewLife.AI
```

```csharp
using NewLife.AI.Clients;

// แชทแบบเดี่ยว
using var client = new DashScopeChatClient("your-api-key", "qwen-plus");
var reply = await client.ChatAsync("อธิบายโมเดลภาษาขนาดใหญ่ในสามประโยค");
Console.WriteLine(reply);

// ข้อความหลายบทบาท (อาร์เรย์ทูเพิล ไม่ต้องสร้าง ChatMessage เอง)
var reply2 = await client.ChatAsync([
    ("system", "คุณคือผู้ช่วยนักพัฒนา C# มืออาชีพ"),
    ("user", "อธิบายความแตกต่างระหว่าง ValueTask กับ Task"),
]);

// เอาต์พุตแบบสตรีม
await foreach (var chunk in client.GetStreamingResponseAsync([
    new ChatMessage { Role = "user", Content = "เขียนบทกวีสั้นเกี่ยวกับโค้ด" }
], new ChatOptions()))
{
    Console.Write(chunk.Text);
}
```

### 2. Dependency Injection ของ ASP.NET Core

```bash
dotnet add package NewLife.AI.Extensions
```

```csharp
// ลงทะเบียนบริการ
builder.Services.AddDashScope("your-api-key", "qwen-plus");

// ผู้ให้บริการหลายรายอยู่ร่วมกันด้วย key
builder.Services.AddOpenAI("openai-key", serviceKey: "openai");
builder.Services.AddAnthropic("anthropic-key", serviceKey: "anthropic");

// ฉีดและใช้งาน
public class MyService(IChatClient chatClient)
{
    public Task<String> ChatAsync(String question)
        => chatClient.ChatAsync(question);
}
```

### 3. การเรียกใช้ฟังก์ชัน (เครื่องมือ)

```csharp
public class MyTools
{
    /// <summary>รับข้อมูลสภาพอากาศของเมืองที่ระบุ</summary>
    [ToolDescription("get_weather")]
    public async Task<String> GetWeatherAsync(
        [Description("ชื่อเมือง")] String city)
        => $"{city}: วันนี้แดดออก 22°C";
}

// ลงทะเบียนเครื่องมือ
var registry = new ToolRegistry();
registry.AddTools<MyTools>(new MyTools());

// เพิ่มเข้าไปป์ไลน์ — ลูปเรียกเครื่องมือหลายรอบอัตโนมัติ
var client = rawClient.AsBuilder()
    .UseTools(registry)
    .Build();

// โมเดลเรียก get_weather("Beijing") เอง แล้วคืนคำตอบสุดท้ายเป็นข้อความ
var reply = await client.ChatAsync("วันนี้กรุงปักกิ่งอากาศเป็นอย่างไร?");
```

### 4. การให้เหตุผลแบบมีข้อจำกัด (รูปแบบ ReAct)

เมื่อ AI มีแนวโน้มเดาคำตอบหรือใช้ทางลัดกับปัญหาซับซ้อน ให้ใช้**รูปแบบ ReAct**ใน System Prompt เพื่อบังคับให้ให้เหตุผลทีละขั้นตอน `ToolChatClient` มีลูป `while` ในตัว (`MaxIterations = 10`) — ไม่ต้องเขียน Agent เอง การผสานกับ ReAct System Prompt จะยิ่งจำกัดทิศทางการให้เหตุผลในแต่ละขั้น

```csharp
// ไปป์ไลน์ UseTools: ToolChatClient วนซ้ำอัตโนมัติจนกว่าโมเดลจะหยุดเรียกเครื่องมือ
var client = rawClient.AsBuilder()
    .UseTools(registry)
    .Build();

// ReAct System Prompt: Thought → Action → Observation → Answer บังคับการให้เหตุผลทีละขั้น
var reply = await client.ChatAsync([
    ("system",
        "คุณต้องให้เหตุผลทีละขั้นตอนในรูปแบบต่อไปนี้ ห้ามข้ามขั้นตอนหรือเดาคำตอบโดยตรง:\n" +
        "Thought: <วิเคราะห์ว่าต้องทำอะไร>\n" +
        "Action: <จะเรียกเครื่องมือใดและพารามิเตอร์อะไร>\n" +
        "Observation: <วิเคราะห์ผลลัพธ์จากเครื่องมือ>\n" +
        "(ทำ Thought/Action/Observation ซ้ำจนกว่าจะได้ข้อมูลเพียงพอ)\n" +
        "Answer: <ข้อสรุปสุดท้ายจากข้อสังเกตข้างต้น>\n\n" +
        "กฎ: ห้ามให้ Answer ก่อนที่จะเรียกเครื่องมือ"),
    ("user", "วันนี้กรุงปักกิ่งเหมาะกับการเล่นกีฬากลางแจ้งหรือไม่?"),
]);
```

### 5. เรียกใช้แอปพลิเคชันแชทเว็บแบบเต็ม

```bash
git clone https://github.com/NewLifeX/NewLife.AI.git
cd NewLife.AI

# บิลด์ฟรอนต์เอนด์ (ต้องมี Node.js + pnpm)
cd Web && pnpm install && pnpm build && cd ..

# เริ่มต้น
cd NewLife.ChatAI
dotnet run --framework net8.0
```

เปิด `http://localhost:5000` ในเบราว์เซอร์ — ใช้ SQLite เป็นค่าเริ่มต้น พร้อมใช้งานทันที ในการเปิดครั้งแรก ให้กำหนดคีย์ API ของผู้ให้บริการผ่าน `/Admin` คุณยังสามารถฝัง `NewLife.ChatAI` ลงในโปรเจ็กต์ที่มีอยู่ผ่าน NuGet:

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

## เกตเวย์ API

NewLife.ChatAI มีเกตเวย์ AI แบบหลายโปรโตคอลในตัว ระบบของบุคคลที่สามเชื่อมต่อได้โดยไม่ต้องแก้ไข — ทุกเส้นทางผ่านการฉีดความจำและการเสริมความสามารถด้วยสกิล

| โปรโตคอล | เส้นทาง | คำอธิบาย |
|----------|-------|-------------|
| OpenAI ChatCompletions | `POST /v1/chat/completions` | สตรีมมิ่ง / ไม่สตรีมมิ่ง / การเรียกใช้ฟังก์ชัน / vision |
| OpenAI Responses | `POST /v1/responses` | โมเดลให้เหตุผล o3 / gpt-5 |
| Anthropic Messages | `POST /v1/messages` | ซีรีส์ Claude |
| Google Gemini | `POST /v1/gemini/...` | ซีรีส์ Gemini |
| การสร้างภาพ | `POST /v1/images/generations` | แปลงข้อความเป็นภาพ |
| แก้ไขภาพ | `POST /v1/images/edits` | Inpainting (multipart/form-data) |
| ค้นหาโมเดล | `GET /v1/models` | รายการโมเดลที่ใช้ได้ |

**การยืนยันตัวตน**: `Authorization: Bearer sk-xxxx` (AppKey)

**คุณสมบัติ**: ลองใหม่แบบ exponential backoff เมื่อต้นทางตอบ 429 (jitter แบบสุ่ม สูงสุด 5 ครั้ง); บันทึกการใช้ Token อัตโนมัติ; สถิติสองมิติตาม AppKey + ผู้ใช้

---

## ส่วนขยาย VS Code: NewLife AI Provider

เชื่อมต่อ DeepSeek, Alibaba Cloud Bailian, Tencent Hunyuan, Volcengine Ark, SiliconFlow, Moonshot, Zhipu, **NewLife AI Gateway** (ปลายทาง ChatAI ที่เข้ากันได้กับ OpenAI) และปลายทางที่เข้ากันได้กับ OpenAI แบบกำหนดเองได้สูงสุด 3 รายการ เข้ากับ **VS Code Chat / Copilot Chat** ใช้คีย์ API ของคุณเอง เลือกโมเดลจากตัวเลือกแบบแบ่งกลุ่ม และดู**การใช้งานระดับคำขอพร้อมต้นทุนโดยประมาณ**บนแดชบอร์ดภายในเครื่อง — ไม่ผ่านพร็อกซี ไม่ส่งข้อมูลออก และเก็บคีย์ไว้ใน `SecretStorage` เท่านั้น

- **หลายผู้ให้บริการ ตัวเลือกเดียว**: แต่ละผู้ให้บริการเป็นหนึ่งกลุ่ม โมเดลที่ใช้ร่วมกันจะระบุแหล่งที่มา
- **ค้นหาโมเดลอัตโนมัติ**: เรียก `GET /models` รองรับรูปแบบการตอบกลับสามแบบ โมเดลที่ไม่รู้จักจะถูกทำเครื่องหมายว่า “ต้องเติมพารามิเตอร์” แทนการเดา
- **บัญชีรายคำขอ**: หนึ่งแถว JSONL ต่อหนึ่งคำขอ ใช้ข้อมูลการใช้งานจริงก่อน หากขาดข้อมูลจะแสดงว่า “ไม่ทราบ” ไม่ใช่ 0
- **คิดราคาช่วงพีค/ออฟพีค**: DeepSeek คิดค่าบริการตามช่วงเวลายุ่ง/ว่างตามเวลาปักกิ่ง ช่วงว่างราคาครึ่งเดียว และมีผลตามเวลาที่ส่งคำขอ
- **วิเคราะห์เซสชัน**: อ่านคลังเซสชัน Copilot ภายในเครื่องแบบอ่านอย่างเดียว แสดงชื่อเซสชันจริง การเปลี่ยนแปลงโค้ด (+/-/ไฟล์) และระดับการคิด แล้วระบุคำขอตาม id เซสชันหรือช่วงเวลา
- **เครื่องมือเว็บ DeepSeek**: เครื่องมือค้นหา/อ่านหน้าเว็บฝั่งเซิร์ฟเวอร์แบบเลือกได้สำหรับ `deepseek-flash`
- **แจ้งเตือนงบประมาณ**: เตือนที่ 80% / 100% ของงบรายวัน/รายเดือน โดยไม่บล็อกคำขอ

![NewLife AI Provider usage dashboard](Doc/vscode-dashboard.en.png)

![Manage model providers](Doc/vscode-manage-models.en.png)

ติดตั้งจาก Marketplace (**publisher `NewLife`, extension `newlife-ai-provider`**) หรือไฟล์ VSIX แล้วรัน `NewLife AI: Manage Model Providers` จาก Command Palette ต้องใช้ VS Code เดสก์ท็อป 1.104+ พร้อม Copilot Chat ดูรายละเอียดได้ที่ [README ของส่วนขยาย](NewLife.AI.VSCode/README.en.md)

---

## การพัฒนาส่วนขยาย

### การเพิ่มผู้ให้บริการ AI รายใหม่

สืบทอดจาก `OpenAIChatClient` แล้วเพิ่มแอตทริบิวต์ `[AiClient]` — `AiClientRegistry` จะสแกนอัตโนมัติเมื่อเริ่มระบบ:

```csharp
[AiClient("MyAI", "บริการของฉัน", "https://api.myai.com/v1",
    Description = "บริการ AI ที่กำหนดเอง")]
[AiClientModel("myai-latest", "MyAI Latest", Code = "MyAI",
    FunctionCalling = true, Vision = true)]
public class MyAiChatClient : OpenAIChatClient
{
    public MyAiChatClient() { }
    public MyAiChatClient(String apiKey, String? model = null, String? endpoint = null)
        : base(apiKey, model, endpoint) { }
}
```

### การเพิ่มเครื่องมือใหม่

```csharp
public class MyTools
{
    /// <summary>สอบถามเวลาปัจจุบัน</summary>
    [ToolDescription("get_current_time")]
    public String GetCurrentTime()
        => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
}

var registry = new ToolRegistry();
registry.AddTools<MyTools>(new MyTools());

// กรณีใช้ DI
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

## เอกสาร

| เอกสาร | คำอธิบาย |
|----------|-------------|
| [ข้อกำหนดความต้องการ](Doc/需求文档.md) | เป้าหมายผลิตภัณฑ์ รายการฟีเจอร์ ข้อกำหนดที่ไม่ใช่ฟังก์ชัน |
| [การออกแบบสถาปัตยกรรม](Doc/架构设计.md) | สถาปัตยกรรมสี่ชั้น รายละเอียดการออกแบบโมดูล |
| [กรอบการประสานงาน AI](Doc/AI编排框架需求.md) | การออกแบบเครื่องมือ / เอเจนต์ / ตัววางแผน |
| [ข้อกำหนดเกตเวย์ API](Doc/API网关需求.md) | รายละเอียดการปรับโปรโตคอลของเกตเวย์ |
| [สถาปัตยกรรม MCP](Doc/MCP架构.md) | การออกแบบไคลเอนต์และเซิร์ฟเวอร์ MCP |
| [การจัดการสกิล](Doc/技能管理需求.md) | การออกแบบระบบสกิลโดยละเอียด |
| [ระบบเรียนรู้ด้วยตนเอง](Doc/自学习系统需求.md) | การวิเคราะห์บทสนทนา + การสกัดความจำ |
| [ขั้นตอนการบันทึกข้อมูลแชท](../Doc/新架构-核心数据流说明.md) | ขั้นตอน MessageFlow โดยละเอียด |
| [ความเข้ากันได้กับ AOT](Doc/AOT兼容性分析.md) | ขอบเขตการรองรับ NativeAOT เมทริกซ์ smoke และความครอบคลุมของแพลตฟอร์ม/สถาปัตยกรรม |
| [การแปลภาษาในขณะรัน](Doc/多语言本地化.md) | ภาษาในขณะรัน 31 ภาษา ตารางภาษา และขั้นตอนการมีส่วนร่วม |
| [รายการโมดูลฟีเจอร์](Doc/功能清单.md) | รายการฟีเจอร์ทั้งหมด |

---

## แผนผังระบบนิเวศ

NewLife คือระบบนิเวศแบบหลายชั้นของโปรเจ็กต์โอเพนซอร์สที่แยกเวอร์ชันจากกัน แผนผังด้านล่างใช้ร่วมกันแบบคำต่อคำในทุกคลังของ NewLife; แต่ละโปรเจ็กต์ลิงก์ไปยังคลังของตนและแพ็กเกจ NuGet หลัก

| โปรเจ็กต์ | หน้าที่ | ดาวน์โหลด |
| --- | --- | --- |
| **รากฐาน** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | การบันทึก, การกำหนดค่า, แคช, เครือข่าย, การทำให้เป็นอนุกรม, การจัดตารางเวลา และ APM tracing | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | มิดเดิลแวร์ข้อมูล: ตารางเดี่ยวระดับหมื่นล้านแถว, sharding อัตโนมัติ, การแยกอ่าน/เขียน, ฐานข้อมูลกว่า 10 ตัว | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | ไลบรารีเครือข่ายประสิทธิภาพสูง: 1.77M pps / 14.5 Gbps บนเครื่องเดียว (TCP 1KB, 2026-10), การเชื่อมต่อ TCP อายุยาว 4M รายการ | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | การสื่อสารโปรโตคอลและกรอบ RPC สำหรับแอปพลิเคชันไคลเอนต์/เซิร์ฟเวอร์และอุปกรณ์ IoT | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | ติดตั้งแอปพลิเคชัน .NET เป็นดีมอนของระบบปฏิบัติการ: บริการ Windows และ systemd บน Linux | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | เทมเพลตโปรเจ็กต์ `dotnet new` สำหรับโปรเจ็กต์คอนโซล, เว็บ, API, บริการ, ข้อมูล และ IoT | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **ข้อมูลและข้อความ** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | ไคลเอนต์ Redis ที่มีความหน่วงระดับไมโครวินาที ล้านครั้งต่อวินาที และคิวข้อความในตัว | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | ไคลเอนต์ RocketMQ แบบ managed ล้วน สำหรับ Apache RocketMQ และ Alibaba Cloud Message Queue | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | ไคลเอนต์และเซิร์ฟเวอร์ MQTT รวมถึงการเชื่อมต่อ Alibaba Cloud IoT | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | ฐานข้อมูลไฮบริดใน C#: แบบฝังตัวหรือแบบเครือข่าย, รีเลชันแนล, อนุกรมเวลา, คิวข้อความ และ KV ในตัวเดียว | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | ไดรเวอร์ MySql และเลเยอร์ตัวช่วยที่สร้างบนสแตกข้อมูลของ NewLife | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | ไดรเวอร์ TDengine ADO.NET แบบ managed ล้วน พร้อมการขนส่ง REST, WebSocket และ RPC แบบเนทีฟ ไม่ต้องพึ่งไบนารีเนทีฟ | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | ไดรเวอร์ Presto/Trino ADO.NET แบบ C# ล้วน ไม่มีดีเพนเดนซีจากบุคคลที่สาม และผสานกับ ORM ของ XCode | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **เว็บและระบบกระจาย** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | กรอบแพลตฟอร์มผู้ดูแลระบบที่รวดเร็ว: สิทธิ์, SSO, เซิร์ฟเวอร์ OAuth และโครง CRUD | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | ตัวอย่างฟรอนต์เอนด์แบบแยกส่วนสำหรับ Cube: แบ็กเอนด์ WebAPI พร้อม Swagger และไคลเอนต์ React, Vue และ Blazor | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | แพลตฟอร์มบริการแบบกระจาย: การจัดการโหนด, APM, ศูนย์การกำหนดค่า, registry และศูนย์ Release | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | แพลตฟอร์มจัดงานแบบกระจายและการจัดตารางข้อมูลแบบเรียลไทม์ พร้อม sharding, retry และ backfill | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **AI และ Vision** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | ไคลเอนต์แบบรวมศูนย์สำหรับผู้ให้บริการ LLM 46 ราย พร้อม ChatAI แอปแชทเว็บที่พร้อมใช้งาน | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | รากฐาน imaging แบบ managed ล้วน: โมเดลพิกเซล, สัญญา codec, การวาด และเมทาดาทา โดยไม่พึ่งไบนารีเนทีฟ | — |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | อัลกอริทึม Vision: OCR, บาร์โค้ด, การตรวจจับวัตถุ และการจดจำใบหน้า บนพื้นฐาน NewLife.Imaging | — |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | แมชชีนเลิร์นนิงแบบตารางสำหรับ .NET: เปลี่ยนตารางฐานข้อมูลและชีต Excel เป็นโมเดลพยากรณ์และจำแนกที่นำไปใช้ได้จริง | — |
| **อุตสาหกรรมและ IoT** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | ไลบรารีมาตรฐาน IoT ที่กำหนดสัญญาโปรโตคอลและนามธรรมของอุปกรณ์ | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | การใช้งาน Modbus TCP/RTU/ASCII บนพื้นฐาน NewLife.IoT | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | โปรโตคอล PLC ของ Siemens บนพื้นฐาน NewLife.IoT | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | โปรโตคอล PLC ของ Omron บนพื้นฐาน NewLife.IoT | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | โปรโตคอล PLC Mitsubishi Melsec บนพื้นฐาน NewLife.IoT | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | ไดรเวอร์สื่อสาร PLC ของ Schneider ที่สร้างบน Modbus TCP | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | ไคลเอนต์ OPC สำหรับการเข้าถึงข้อมูลอุตสาหกรรม | — |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | สแตกโปรโตคอล BACnet สำหรับระบบอัตโนมัติในอาคาร | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | โปรโตคอล LoRaWAN กำลังส่งต่ำแบบเครือข่ายกว้าง สำหรับการเชื่อมต่อ IoT ระยะไกล | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | แพลตฟอร์ม IoT โอเพนซอร์สแบบเบา พร้อมการจัดการเกตเวย์และอุปกรณ์ | — |
| **โทรมาติกส์ยานพาหนะ** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | โปรโตคอลระบุตำแหน่งยานพาหนะ JT/T 808: ข้อความกว่า 70 ชนิด, 2011/2013/2019 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | โปรโตคอลแพลตฟอร์มถึงแพลตฟอร์ม JT/T 809 สำหรับหน่วยงานขนส่ง | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | วิดีโอในรถ JT/T 1078: การแยกวิเคราะห์ RTP, remux เป็น FLV/fMP4 และการสตรีมสด | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **คอมโพเนนต์เฉพาะทาง** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | แพ็กเกจเดียวสำหรับ Excel, Word, PPT, PDF และรูปแบบเอกสารกว่า 15 แบบ | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | เสียงข้ามแพลตฟอร์ม: codec, I/O อุปกรณ์, DSP, คอนเทนเนอร์ และสตรีมมิ่ง | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | codec วิดีโอ, รูปแบบคอนเทนเนอร์, การประมวลผลเฟรม และสตรีมมิ่ง | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | อินเทอร์เฟซแบบรวมศูนย์เหนือ Baidu, AMap, Tencent และ Tianditu พร้อม geocoding และการแปลงพิกัด | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | การระบุตำแหน่ง IPv4 ด้วยฐานข้อมูลออฟไลน์แบบ memory-mapped และ API ออนไลน์เป็นตัวสำรอง | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | ไลบรารีระบุวันหยุดจีนและวันทำการชดเชย พร้อมข้อมูลรายปีในตัวและรองรับเทศกาลจันทรคติ ทำงานแบบออฟไลน์ทั้งหมด | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **เครื่องมือและผลิตภัณฑ์** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | กล่องเครื่องมือนักพัฒนา: เครือข่าย, พอร์ตอนุกรม, การเข้ารหัส, regex, Modbus และ MQTT | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | ส่วนขยายการทดสอบหน่วย: คลาสฐานสำหรับทดสอบ, การทดสอบแบบขับด้วยข้อมูล และตัวช่วย dependency injection | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | ระบบจัดการซอร์สโค้ด Git ที่โฮสต์เอง | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | ติดตั้งรันไทม์ .NET ที่ตรงกันโดยอัตโนมัติเมื่อเปิดจากโฮสต์รุ่นเก่า | — |

> ป้ายแสดงแพ็กเกจหลักของแต่ละโปรเจ็กต์; แพ็กเกจธีม ส่วนขยาย และแพ็กเกจดาวเทียมแสดงอยู่ในหน้า NuGet ของแต่ละโปรเจ็กต์ แพ็กเกจกว่า 30 รายการที่ไม่ได้ระบุไว้ที่นี่ (FTP, ส่วนขยาย Office, ไดรเวอร์โปรโตคอล และอื่น ๆ) มีอยู่ใน[องค์กร NewLifeX](https://github.com/NewLifeX) และบน [newlifex.com](https://newlifex.com)

## ทีมงาน

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

ทีม NewLife ก่อตั้งในปี 2002 และใช้เวลากว่าสองทศวรรษในระบบนิเวศ .NET และ IoT ดูแลโปรเจ็กต์โอเพนซอร์สเกือบ 100 โปรเจ็กต์ (44 โปรเจ็กต์เป็นแกนของแผนผังนี้) และส่งมอบโซลูชันซอฟต์แวร์และฮาร์ดแวร์แบบครบวงจรสำหรับอุตสาหกรรมพลังงาน โลจิสติกส์ การแพทย์ การควบคุมอุตสาหกรรม และอินเทอร์เน็ต เรายึดคติว่า "การเรียนรู้ไม่มีอาวุโส ผู้เชี่ยวชาญคือผู้ที่ได้รับความนับถือ"

คอมโพเนนต์โอเพนซอร์สถูกดาวน์โหลด <!--nuget-total:start-->6.48M<!--nuget-total:end--> ครั้งจาก NuGet (ทั้งระบบนิเวศ ณ 2026-10)

เว็บไซต์: https://newlifex.com · องค์กรโอเพนซอร์ส: https://github.com/NewLifeX

<details>
<summary>บัญชีทางการ WeChat: 智能大石头 (สแกนเพื่อติดตาม)</summary>

![智能大石头](https://newlifex.com/stone.jpg)

</details>

## สัญญาอนุญาต

[สัญญาอนุญาต MIT](LICENSE)

ยินดีรับ Issue และ Pull Request

- GitHub: https://github.com/NewLifeX/NewLife.AI
- เว็บไซต์: https://newlifex.com
- กลุ่ม QQ: 1600800

## โปรเจกต์ที่เกี่ยวข้อง

- [NewLife.Core](https://github.com/NewLifeX/X) — ไลบรารีรากฐาน .NET
- [XCode](https://github.com/NewLifeX/X) — กรอบข้อมูล ORM
- [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) — แพลตฟอร์มพัฒนาอย่างรวดเร็ว
