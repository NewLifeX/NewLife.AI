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

## โปรเจกต์ที่เกี่ยวข้อง

- [NewLife.Core](https://github.com/NewLifeX/X) — ไลบรารีรากฐาน .NET
- [XCode](https://github.com/NewLifeX/X) — กรอบข้อมูล ORM
- [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) — แพลตฟอร์มพัฒนาอย่างรวดเร็ว

## แผนผังระบบนิเวศ

ระบบนิเวศ NewLife แบ่งชั้นตามการพึ่งพา แต่ละโปรเจ็กต์มีเวอร์ชันและรอบการออกรุ่นเป็นของตนเอง แผนผังด้านล่างเหมือนกันทุกคำในทุกคลังของ NewLife; แต่ละโปรเจ็กต์ลิงก์ไปยังคลังโค้ดและแพ็กเกจ NuGet ที่ตรงกัน

| โปรเจ็กต์ | หน้าที่ | ดาวน์โหลด |
| --- | --- | --- |
| **รากฐาน** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | ไลบรารีหลักของระบบนิเวศ NewLife: รวมการบันทึก (logging), การกำหนดค่า, แคช, เครือข่าย, การทำให้เป็นอนุกรม (serialization), การจัดตารางเวลา และ APM tracing ไว้ในที่เดียว เน้นประสิทธิภาพสูงและการจัดสรรหน่วยความจำต่ำ | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | มิดเดิลแวร์ข้อมูล .NET ประสิทธิภาพสูง: ใช้แคชหลายระดับ การแบ่งตารางและฐานข้อมูลอัตโนมัติ และการสืบค้นแบบ strongly typed เพื่อรองรับตารางเดียวระดับหมื่นล้านแถว ทำงานร่วมกับฐานข้อมูลหลายสิบชนิด | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | ไลบรารีสื่อสารเครือข่าย .NET ประสิทธิภาพสูง รองรับ TCP/UDP และ SRMP วัดได้จริงบนเครื่องเดียว 1.77 ล้าน pps และการเชื่อมต่ออายุยาว 4 ล้านรายการ | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | กรอบการสื่อสารระยะไกล .NET แบบรวมศูนย์: ใช้ SRMP, HTTP และ WebSocket รองรับ RPC, การพุชแบบสตรีม, การส่งคำสั่งไปยังอุปกรณ์ และการอัปเดตอัตโนมัติ | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | กรอบบริการข้ามแพลตฟอร์มสำหรับแอปพลิเคชัน .NET ที่ทำงานแบบต่อเนื่อง: ติดตั้งโปรแกรมเป็นบริการของระบบ มีทั้งการเริ่ม/หยุด, การเฝ้าติดตาม, การรีสตาร์ต และการฟื้นตัวอัตโนมัติ | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | ชุดเทมเพลต dotnet new สำหรับโปรเจ็กต์ NewLife: ครอบคลุมระบบหลังบ้านผู้ดูแล, WebApi, เลเยอร์ข้อมูล, งานพื้นหลัง, ดีมอนระบบ และบริการเครือข่าย | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **ที่เก็บข้อมูลและข้อความ** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | ไคลเอนต์ Redis .NET ประสิทธิภาพสูง: ความหน่วงระดับไมโครวินาที พร้อมพูลการเชื่อมต่อและคิวข้อความในตัว รองรับ Redis ของ Alibaba Cloud, Tencent Cloud และ Huawei Cloud | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | ไคลเอนต์ RocketMQ .NET แบบ managed ล้วน: รองรับการเชื่อมต่อทั้งโปรโตคอล Remoting และ gRPC ไม่มีดีเพนเดนซีจากบุคคลที่สาม รองรับ Apache RocketMQ และคิวข้อความบนคลาวด์หลายเจ้า | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | การใช้งานโปรโตคอล MQTT ที่ไม่มีดีเพนเดนซีจากบุคคลที่สาม: แพ็กเกจเดียวมีทั้งไคลเอนต์และ Broker ครอบคลุม 3.1 ถึง 5.0 พร้อมคลัสเตอร์ การบริดจ์ และเอนจินกฎในตัว | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | ฐานข้อมูลไฮบริด C# ล้วน: ทำงานได้ทั้งแบบฝังตัวและแบบเครือข่าย เอนจินเดียวผสานรีเลชัน, อนุกรมเวลา, คิวข้อความ และคีย์-แวลู เพียงคัดลอกโฟลเดอร์ก็สำรองข้อมูลและย้ายระบบได้ | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | ไดรเวอร์ MySQL ADO.NET แบบ C# ล้วนและไม่มีดีเพนเดนซีจากบุคคลที่สาม: เพิ่มปริมาณงานด้วยการเขียนแบบกลุ่มผ่านไปป์ไลน์และการทำงานแบบอะซิงโครนัสทั้งสาย รองรับ XCode และ EF | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | ไดรเวอร์ TDengine ADO.NET แบบ C# ล้วน: เลือก REST, WebSocket หรือ RPC แบบเนทีฟอัตโนมัติตามที่อยู่ โดยสองแบบแรกไม่ต้องใช้ไลบรารีไดนามิกในเครื่อง | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | ไดรเวอร์ ADO.NET แบบ C# ล้วนและไม่มีดีเพนเดนซีจากบุคคลที่สาม: แพ็กเกจเดียวใช้ได้กับทั้ง PrestoDB และ Trino ปรับให้เข้ากับ XCode ก่อน และรองรับ EF Core/EF6 แบบอ่านอย่างเดียว | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **เว็บและระบบกระจาย** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | โครงสร้างพื้นฐานสำหรับพัฒนาระบบหลังบ้าน .NET อย่างรวดเร็ว: เพียงกำหนดเอนทิตีก็ได้ระบบหลังบ้านผู้ดูแลที่มีสิทธิ์ผู้ใช้และ API มาตรฐาน พร้อม SSO, เซิร์ฟเวอร์ OAuth และความสามารถหลายผู้เช่าในตัว | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.Vue](https://github.com/NewLifeX/NewLife.Cube/tree/master/NewLife.Cube.Vue) | สกินฟรอนต์เอนด์ Vue 3 + Element Plus ของ Cube: เมื่อแบ็กเอนด์กำหนดคอนโทรลเลอร์และเมทาดาทาของฟิลด์ ก็ได้หน้าจอ CRUD ที่ใช้งานได้ รองรับการเขียนทับบางส่วนและการประกอบแบบไมโครฟรอนต์เอนด์ | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.Vue?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.Vue) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | สกินฟรอนต์เอนด์ React 19 + Ant Design 6 ของ Cube: สร้างรายการและฟอร์มตามเมทาดาทาฟิลด์จากแบ็กเอนด์ เพียงเพิ่มแพ็กเกจคู่กับ NewLife.Cube ก็ได้ระบบหลังบ้านผู้ดูแลที่สมบูรณ์ | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | รวมการค้นหาบริการ, การกำหนดค่า, การเฝ้าติดตาม, การเผยแพร่ และเกตเวย์ของแอปพลิเคชันแบบกระจายไว้ในแพลตฟอร์มเดียว เพียงเพิ่มโค้ดสองบรรทัดในแอปและติดตั้งเอเจนต์หนึ่งตัวบนโหนดก็เชื่อมต่อได้ | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | แพลตฟอร์มจัดงานแบบกระจายและการคำนวณข้อมูลแบบเรียลไทม์บน .NET ล้วน: แบ่งงานใหญ่เป็นชาร์ดที่ประมวลผลขนานกัน ลองใหม่เมื่อล้มเหลวอัตโนมัติ ฝั่งธุรกิจเพียงเขียน Handler เดียว | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **AI ส่วนติดต่อผู้ใช้และ Vision** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | ไลบรารีพื้นฐาน AI โอเพนซอร์สสำหรับ .NET: ใช้อินเทอร์เฟซ IChatClient แบบรวมศูนย์เชื่อมต่อผู้ให้บริการโมเดล 47 ราย พร้อมความสามารถเรียกใช้ฟังก์ชัน, MCP, มัลติโมดัล และหลายเอเจนต์ | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [ChatAI](https://github.com/NewLifeX/NewLife.AI/tree/master/NewLife.ChatAI) | ระบบสนทนาเว็บมาตรฐานโอเพนซอร์สและเกตเวย์ AI ที่สร้างบน NewLife.AI: มีการสนทนาหลายโมเดล, การจัดการทักษะและการใช้งาน และติดตั้งแยกได้หรือฝังใน ASP.NET Core | [![NuGet](https://img.shields.io/nuget/dt/NewLife.ChatAI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.ChatAI) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | ไลบรารีพื้นฐานภาพ .NET แบบ managed ล้วน: เข้ารหัส/ถอดรหัสหลายรูปแบบ, ประมวลผลพิกเซล และเรนเดอร์ 2D ได้โดยไม่ต้องใช้คอมโพเนนต์กราฟิกของระบบ รองรับ NativeAOT | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Imaging?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Imaging) |
| [NewLife.UI](https://github.com/NewLifeX/NewLife.UI) | กรอบอินเทอร์เฟซข้ามแพลตฟอร์มสำหรับ HMI งานควบคุมอุตสาหกรรม, แผงเฝ้าติดตาม และสำนักงานที่ใช้เทคโนโลยีภายในประเทศ: ให้โครงสร้างอินเทอร์เฟซ, เลย์เอาต์, สไตล์ และการกำหนดเส้นทางอินพุตแบบ managed ล้วน ใช้การเชื่อมต่อเนทีฟก่อนและวาดเองเป็นทางสำรอง | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UI) |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | ไลบรารีเข้าใจภาพสำหรับ .NET: เปลี่ยนพิกเซลเป็นผลลัพธ์ข้อความ, บาร์โค้ด, วัตถุ และใบหน้าที่ค้นหาและใช้ตัดสินใจได้ โดยเปลี่ยนเอนจินการจดจำได้ | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Vision?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Vision) |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | ไลบรารีแมชชีนเลิร์นนิงสำหรับข้อมูลตารางและข้อมูลสตรีมบน .NET: เปลี่ยนตารางธุรกิจเป็นโมเดลที่นำไปใช้ได้ในสี่ขั้นตอน คือดึงข้อมูล, ฝึก, บันทึก และพยากรณ์ และใช้ผลการฝึกจากภายนอกซ้ำได้ผ่าน ONNX | [![NuGet](https://img.shields.io/nuget/dt/NewLife.ML?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.ML) |
| **อุตสาหกรรมและ IoT** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | ไลบรารีมาตรฐาน IoT: กำหนดอินเทอร์เฟซไดรเวอร์, โมเดลอุปกรณ์ และสัญญาการขนส่งแบบรวมศูนย์ แยกแพลตฟอร์ม IoT ออกจากไดรเวอร์ฮาร์ดแวร์ และมีไดรเวอร์ทั่วไปอย่างพอร์ตอนุกรม, TCP และ HTTP | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | ไลบรารีโปรโตคอล Modbus สำหรับงานภาคสนามอุตสาหกรรม: มีทั้งฝั่งมาสเตอร์และสเลฟ ครอบคลุม 19 ฟังก์ชันโค้ดและการขนส่ง TCP/UDP/RTU/ASCII รองรับการรวมที่อยู่ที่ต่อเนื่องกันเพื่อเก็บข้อมูลแบบกลุ่ม | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | ไลบรารีโปรโตคอล Siemens S7: เข้าถึงซีรีส์ S7-200 ถึง S7-1500 แบบ managed ล้วน รองรับการอ่าน/เขียน DB และพื้นที่อินพุต/เอาต์พุต มี PLC simulator ในตัว และใช้เป็นไดรเวอร์มาตรฐาน IoT ได้ | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | ไลบรารีโปรโตคอล PLC ของ Omron: รองรับทั้งรุ่นอีเทอร์เน็ตและพอร์ตอนุกรมด้วย FINS/TCP, FINS/UDP และ HostLink อ่าน/เขียนพื้นที่หน่วยความจำและเฝ้าติดตามอุปกรณ์ได้โดยไม่ต้องมีดีเพนเดนซีจากบุคคลที่สาม | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | ไลบรารีสื่อสาร PLC Mitsubishi: ครอบคลุมซีรีส์ FX, Q และ iQ-R ด้วย FxLinks ผ่านพอร์ตอนุกรมและเฟรมอีเทอร์เน็ต MC, SLMP เป็น managed ล้วนและไม่พึ่งพาไลบรารีที่ต้องซื้อลิขสิทธิ์เชิงพาณิชย์ | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | ไดรเวอร์สื่อสาร PLC Schneider: แปลงที่อยู่เนทีฟอย่าง %MW, %M, %I, %QW บน Modbus TCP ซ่อนรายละเอียดโปรโตคอลด้วยการอ่าน/เขียนแบบแท็กและการแปลงชนิดข้อมูลอัตโนมัติ | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | ไดรเวอร์โปรโตคอล OPC UA และ OPC DA: รวมเซิร์ฟเวอร์ OPC ทั้งสองแบบเป็นอินเทอร์เฟซอ่าน/เขียนจุดข้อมูล IoT เดียวกัน ส่งผลลัพธ์พร้อม quality code และ timestamp เพื่อการควบคุมกระบวนการและการเก็บข้อมูลในงานผลิต | [![OPC UA](https://img.shields.io/nuget/dt/NewLife.OpcUa?style=flat-square&logo=nuget&label=OPC%20UA)](https://www.nuget.org/packages/NewLife.OpcUa) [![OPC DA](https://img.shields.io/nuget/dt/NewLife.OpcDa?style=flat-square&logo=nuget&label=OPC%20DA)](https://www.nuget.org/packages/NewLife.OpcDa) |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | สแตกโปรโตคอล BACnet/IP สำหรับระบบอัตโนมัติในอาคาร: พัฒนาแบบ managed ล้วน รองรับการค้นหาอุปกรณ์, อ่าน/เขียนพร็อพเพอร์ตี้, การสมัครรับการเปลี่ยนแปลง COV และการจัดการสัญญาณเตือน มีทั้งไคลเอนต์และเซิร์ฟเวอร์ และใช้เป็นไดรเวอร์แพลตฟอร์ม IoT ได้ | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | สแตกครบทั้ง Network Server และ Application Server ของ LoRaWAN: พัฒนาด้วย C# ล้วน รองรับเกตเวย์ Semtech และครอบคลุมการเข้าร่วมเครือข่าย OTAA/ABP, การจัดส่งขาลง Class A/C และการบันทึกข้อมูลถาวร | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | แพลตฟอร์ม IoT และเกตเวย์เอจแบบเบา: เก็บข้อมูลอุปกรณ์ด้วยไดรเวอร์ NewLife.IoT แล้วรายงานผ่าน HTTP/MQTT พร้อมส่งคำสั่งควบคุมกลับไป ใช้เป็นโครงตั้งต้นสำหรับแพลตฟอร์มที่กำหนดเองได้ | — |
| **โทรมาติกส์ยานพาหนะ** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | ครบทั้งสายสำหรับระบุตำแหน่งและเฝ้าติดตามยานพาหนะตาม JT/T 808: ครอบคลุมโปรโตคอลสามรุ่น 2011/2013/2019 และข้อความ 70+ แบบ พร้อมเกตเวย์ TCP, ระบบจัดการบนเว็บ และบริการฝั่งรับข้อมูล | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | โปรโตคอลเชื่อมต่อแพลตฟอร์มตามมาตรฐาน JT/T 809: มีทั้งไคลเอนต์และเซิร์ฟเวอร์สำหรับแพลตฟอร์มกำกับดูแลการขนส่งระดับสูงและระดับล่าง รองรับการเข้ารหัสลิงก์ ครอบคลุมข้อความธุรกิจครบสามรุ่น 2011/2013/2019 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | โปรโตคอลวิดีโอในรถ JT/T 1078: แยกวิเคราะห์ RTP และเปลี่ยนคอนเทนเนอร์เป็น FLV/fMP4 ให้การเชื่อมต่อ TCP/UDP, การถ่ายทอดสดผ่าน HTTP/WebSocket และการเล่นไฟล์บันทึกย้อนหลัง | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **คอมโพเนนต์เฉพาะทาง** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | ไลบรารีเอกสารสำนักงานโอเพนซอร์สสำหรับ .NET: อ่านและเขียน Excel, Word, PPT, PDF และรูปแบบอื่น ๆ ได้อย่างเป็นเอกภาพโดยไม่ต้องมีดีเพนเดนซีภายนอก และมีสแนปช็อตโครงสร้างกับการแพตช์ตามจุดอ้างอิงสำหรับการแก้ไขด้วย AI | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | ไลบรารีประมวลผลเสียงข้ามแพลตฟอร์มสำหรับ .NET: เน้น managed ล้วนในการเข้ารหัส/ถอดรหัส, DSP, การประมวลผลเสียงขั้นต้น และการอ่าน/เขียนคอนเทนเนอร์ โดยประกอบห่วงโซ่สัญญาณได้อย่างอิสระ | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | ไลบรารีวิดีโอ .NET สำหรับการเฝ้าติดตาม IoT และสื่อสตรีมมิ่งแบบเรียลไทม์: จัดการการเข้ารหัส/ถอดรหัส, คอนเทนเนอร์ และการส่งสตรีมด้วย API ระดับเฟรม ครอบคลุมสถานการณ์วิดีโอเช่น ONVIF และ GB/T 28181 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | รวมบริการภูมิศาสตร์ Baidu, AMap, Tencent และ Tianditu ไว้ใต้อินเทอร์เฟซ IMap เดียว มีการแปลงพิกัดไป-กลับและการตัดวงจรสำหรับหลายคีย์ในตัว เปลี่ยนผู้ให้บริการโดยไม่ต้องแก้โค้ดธุรกิจ | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | ไลบรารีระบุถิ่นที่อยู่ IPv4 สำหรับฝั่งเซิร์ฟเวอร์: โหมดออฟไลน์ค้นหาแบบไบนารีบนไฟล์ memory-mapped เพื่อเลี่ยงการโหลดทั้งตาราง โหมดออนไลน์เป็นทางเลือกและมีแคช และไฟล์ข้อมูลอัปเดตอัตโนมัติ | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | ไลบรารีวันหยุดจีนแบบออฟไลน์สำหรับการลงเวลา, การจัดกะ และการคิดค่าบริการ: มีข้อมูลวันหยุดและวันชดเชยในตัว คำนวณปีในอนาคตได้ พร้อมปฏิทินจันทรคติและ 24 ฤดูกาลตามปฏิทินจีน | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **เครื่องมือและผลิตภัณฑ์** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | กล่องเครื่องมือออฟไลน์ข้ามแพลตฟอร์มสำหรับนักพัฒนาและฝ่ายปฏิบัติการ: รวมความสามารถทั่วไป เช่น การสร้างโค้ด, การดีบักเครือข่ายและอุปกรณ์อุตสาหกรรม, การเข้ารหัส/ถอดรหัส, regex และการประมวลผลข้อความ | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | ไลบรารีควบคุมลำดับการรันการทดสอบ xUnit: รองรับการรันตามลำดับในซอร์สโค้ด หรือระบุลำดับความสำคัญด้วยแอตทริบิวต์ TestOrder เพื่อให้เทสที่มีการพึ่งพากันทำงานตามที่คาดไว้ | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [XProxy](https://github.com/NewLifeX/XProxy) | โฮสต์เซิร์ฟเวอร์พร็อกซี: กระบวนการเดียวโฮสต์การส่งต่อพอร์ต NAT และพร็อกซี HTTP แบบไปข้างหน้าและย้อนกลับพร้อมกัน ติดตั้งเป็นบริการของระบบได้ รองรับการอัปเดตการกำหนดค่าแบบร้อนและ NativeAOT | — |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | แพลตฟอร์ม Git ที่โฮสต์เองพร้อมใช้งานทันที: รองรับคลังแบบสาธารณะและส่วนตัว พร้อมสิทธิ์สองระดับคือทีมและบุคคล มีการเรียกดูโค้ด, การตรวจสอบ Blame และการตรวจสอบการกระทำย้อนหลังในตัว | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | ตัวติดตั้งรันไทม์ .NET ที่เปิดจากโฮสต์รุ่นเก่าได้: เลือกเวอร์ชัน LTS/STS ตามระบบและติดตั้งแบบเงียบอัตโนมัติ ครอบคลุม Windows และ Linux รุ่นเก่า | — |

> ป้ายแสดงแพ็กเกจ NuGet หลักของแต่ละโปรเจ็กต์; OPC แสดงแพ็กเกจ UA และ DA เคียงกัน แพ็กเกจธีม แพ็กเกจส่วนขยาย และแพ็กเกจดาวเทียมอื่น ๆ ดูได้ที่หน้า NuGet ของแต่ละโปรเจ็กต์ คอมโพเนนต์อื่นที่ไม่ได้ระบุในตารางนี้ (ส่วนขยาย Office, ไดรเวอร์โปรโตคอลและสกินต่าง ๆ) ดูได้ที่[องค์กร NewLifeX](https://github.com/NewLifeX) และ [newlifex.com](https://newlifex.com)

## ทีมงาน

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

ทีม NewLife ก่อตั้งในปี 2002 และใช้เวลากว่าสองทศวรรษในระบบนิเวศเทคโนโลยี .NET, IoT และ AI ดูแลโปรเจ็กต์โอเพนซอร์สเกือบ 100 โปรเจ็กต์ (ในจำนวนนี้ 48 โปรเจ็กต์เป็นโครงการหลักที่อยู่ในแผนผังระบบนิเวศ) เรายึดคติว่า "การเรียนรู้ไม่มีอาวุโส ผู้เชี่ยวชาญคือผู้ที่ได้รับความนับถือ"

โปรเจ็กต์โอเพนซอร์สครอบคลุมอุตสาหกรรมต่าง ๆ เช่น พลังงาน, โลจิสติกส์และการขนส่งด่วน, การแพทย์และสุขภาพ, อิเล็กทรอนิกส์ยานยนต์, การควบคุมอุตสาหกรรม, การศึกษา, อีคอมเมิร์ซข้ามพรมแดน, การบริหารองค์กร, อินเทอร์เน็ต, บิ๊กดาต้า และเทคโนโลยีสารสนเทศภายในประเทศ โดยมอบโซลูชันแบบบูรณาการทั้งซอฟต์แวร์และฮาร์ดแวร์ให้กับอุตสาหกรรมเหล่านี้

คอมโพเนนต์โอเพนซอร์สถูกดาวน์โหลดสะสม <!--nuget-total:start-->6.97M<!--nuget-total:end--> ครั้งจาก NuGet (นับทั้งระบบนิเวศ ณ 2026-12)

เว็บไซต์: https://newlifex.com · องค์กรโอเพนซอร์ส: https://github.com/NewLifeX · NuGet: https://www.nuget.org/profiles/newlife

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
