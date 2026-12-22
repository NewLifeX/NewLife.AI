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
🌐 [English](README.md) | [简体中文](README.zh-CN.md) | [繁體中文](README.zh-TW.md) | [Español](README.es.md) | [Deutsch](README.de.md) | [日本語](README.ja.md) | [Français](README.fr.md) | [Português](README.pt.md) | [Русский](README.ru.md) | [Italiano](README.it.md) | [Nederlands](README.nl.md) | [Polski](README.pl.md) | [Türkçe](README.tr.md) | [Bahasa Indonesia](README.id.md) | [فارسی](README.fa.md) | [한국어](README.ko.md) | [العربية](README.ar.md) | [ไทย](README.th.md) | [Bahasa Melayu](README.ms.md)
<!-- lang:end -->

> ⚠️ Bản dịch này có thể chậm hơn bản gốc; nội dung chuẩn là [English README](README.md).

## Giới thiệu

**NewLife.AI** là thư viện nền tảng AI mã nguồn mở cho hệ sinh thái .NET, cung cấp giao diện `IChatClient` thống nhất bao bọc **46 nhà cung cấp LLM phổ biến**. Thư viện tích hợp sẵn gọi hàm, giao thức MCP, đầu ra streaming, hỗ trợ đa phương thức và năng lực đa tác nhân; có thể nhúng dưới dạng gói NuGet vào bất kỳ dự án .NET nào (`net45 → net11.0`, sẵn sàng NativeAOT).

Thư viện hỗ trợ **31 ngôn ngữ chạy** (nguồn tiếng Anh, tự động dự phòng) và chạy trên Windows, Linux, macOS, Android và iOS với các kiến trúc x64 / x86 / arm64 / arm / loongarch64 / riscv64 / s390x.

**NewLife.ChatAI** là ứng dụng chat web hoàn chỉnh xây trên NewLife.AI (ASP.NET Core), cung cấp giao diện chat đa mô hình dùng được ngay, cổng AI thống nhất và khả năng tiến hóa bộ nhớ tự động. Ứng dụng có thể triển khai độc lập hoặc nhúng vào dự án ASP.NET Core hiện có qua NuGet.

---

## Tính năng chính

- **Sẵn sàng NativeAOT**: `IsAotCompatible` trên net8.0/net10.0/net11.0, ma trận smoke NativeAOT 41 kịch bản trên Windows / Linux / macOS và x64 / arm64 / loongarch64
- **31 ngôn ngữ chạy**: thông điệp nguồn tiếng Anh kèm bảng ngôn ngữ biên dịch sẵn; bản dịch thiếu tự động quay về tiếng Anh, thêm ngôn ngữ mới không cần sửa mã
- **46 nhà cung cấp AI, 6 giao thức**: OpenAI / Anthropic / Gemini / Tongyi DashScope / Ollama / AWS Bedrock — đổi chỉ bằng một dòng mã
- **Giao diện `IChatClient` thống nhất**: theo chuẩn MEAI — trò chuyện một lượt, streaming, gọi hàm và đa phương thức đều qua một API duy nhất
- **Gọi hàm (công cụ)**: thuộc tính `[ToolDescription]` tự sinh JSON Schema; vòng lặp nhiều lượt của `ToolChatClient`; sẵn công cụ tìm kiếm / thời tiết / dịch thuật / thu thập web / định vị IP
- **Hỗ trợ MCP hai chiều**: client kết nối tới MCP Server bên ngoài (stdio / HTTP SSE); server công bố công cụ cục bộ thành dịch vụ MCP chuẩn
- **Turn & Step Runtime**: `TurnRun` / `ITurnHost` for turn events and continuation, `TurnProfile` with ten narrow plugin slots, and `ToolStepLoop` with per-step `IStepRequestPolicy` shaping; legacy `IChatHandler` / `IChatFilter` APIs are removed
- **Tiến hóa bộ nhớ**: tự động trích 10 nhóm ký ức có cấu trúc từ hội thoại — càng trò chuyện càng hiểu bạn hơn; dịch vụ củng cố bộ nhớ với khử trùng/hợp nhất/hết hạn, bộ nhớ học tập tự trích tri thức có cấu trúc từ hội thoại
- **Cổng AI thống nhất**: tương thích giao thức OpenAI / Anthropic / Gemini; tự chuyển đổi snake_case/camelCase; đa người thuê theo AppKey; thử lại backoff lũy thừa khi thượng nguồn trả 429
- **Hệ thống kỹ năng**: tái sử dụng prompt Markdown, tham chiếu đệ quy `@`, tự kích hoạt theo từ khóa
- **Đa tác nhân**: `ConversableAgent` / `GroupChat` / `ParallelGroupChat` / `FunctionCallingPlanner`; thêm ReflectionAgent và ReviewAgent, phân rã tác vụ phức tạp và tổng hợp kết quả song song từ tác nhân con
- **Frontend React 19**: streaming SSE + bộ thiết lập sẵn cuộc trò chuyện + xem trước Artifact thời gian thực (HTML/SVG/Mermaid) + phân nhánh hội thoại + trực quan hóa lời gọi công cụ + đo thời gian suy luận + đa phương thức
- **Tầng tiến hóa tri thức**: tự động chưng cất tri thức từ hội thoại, xây cơ sở tri thức tra cứu được với duyệt mục lục và tìm kiếm ngữ nghĩa vector
- **Tổng hợp giọng nói TTS**: hỗ trợ DashScope TTS và CosyVoice V3.5; tổng hợp giọng nói streaming; API TTS riêng cho frontend
- **Embedding / truy xuất vector**: sẵn HashTextEmbedder v2 và kho vector; vector hóa tài liệu cơ sở tri thức và tìm kiếm ngữ nghĩa
- **Điểm kiểm soát có con người tham gia**: người dùng chọn trực tiếp giữa nhiều phương án của AI; điểm kiểm soát quyết định theo nhóm câu hỏi
- **Nâng cao gọi công cụ**: lan truyền ngữ cảnh ToolCallContext; cầu dao (circuit breaker) cho Provider của công cụ; lọc khả năng hiển thị công cụ theo phiên; trả lỗi có cấu trúc với hệ thống phân quyền ba cấp

---

## Nhà cung cấp AI được hỗ trợ

46 nhà cung cấp: **9 client giao thức độc lập + 37 bộ chuyển đổi tương thích OpenAI**.

### Triển khai giao thức độc lập (9)

| Nhà cung cấp | Giao thức | Tính năng |
|----------|----------|----------|
| OpenAI | ChatCompletions / Responses | Vision / gọi hàm / sinh ảnh / suy luận o3 |
| DeepSeek | DeepSeek API | reasoning_content / tham số riêng của DeepSeek v4 |
| Anthropic | Messages | Claude 3.5 / Claude 4 |
| Google | Gemini | Gemini 1.5 / 2.0 / 2.5 |
| Alibaba Cloud | DashScope | qwen-plus / qwen-max / Omni đa phương thức / Files API |
| Azure AI | Azure OpenAI | URL tên triển khai + api-key |
| Ollama | Ollama API | llama / deepseek / qwen cục bộ |
| AWS Bedrock | Chữ ký SigV4 | Claude / Llama / Titan / Mistral |
| NewLifeAI | Proxy phân tầng | Tổng hợp nhiều nhà cung cấp |
| (Khác) | Tương thích OpenAI | 37 nền tảng tương thích |

### Nhóm tương thích OpenAI (37)

Doubao (Volcano Engine), Zhipu Qingyan (GLM), Wenxin Yiyan, Moonshot (Kimi), MiniMax, StepFun, Baichuan, iFlytek Spark, 01.AI, Mistral, Perplexity, Cohere, Together AI, Fireworks, OpenRouter, SiliconCloud, DeepInfra, Groq, Cerebras, Hyperbolic, Nebius, Novita, Lepton, 302.AI, xAI (Grok)… và các nền tảng tương thích OpenAI khác.

Mọi nhà cung cấp được khai báo qua thuộc tính `[AiClient]`; `AiClientRegistry` tự quét và đăng ký khi khởi động — không cần cấu hình cho nhà cung cấp mới.

---

## Bắt đầu nhanh

### 1. Chỉ dùng AI SDK

```bash
dotnet add package NewLife.AI
```

```csharp
using NewLife.AI.Clients;

// Chat một lượt
using var client = new DashScopeChatClient("your-api-key", "qwen-plus");
var reply = await client.ChatAsync("Giải thích mô hình ngôn ngữ lớn trong ba câu");
Console.WriteLine(reply);

// Tin nhắn đa vai trò (mảng tuple, không cần tự dựng ChatMessage)
var reply2 = await client.ChatAsync([
    ("system", "Bạn là trợ lý phát triển C# chuyên nghiệp"),
    ("user", "Giải thích sự khác nhau giữa ValueTask và Task"),
]);

// Đầu ra streaming
await foreach (var chunk in client.GetStreamingResponseAsync([
    new ChatMessage { Role = "user", Content = "Viết một bài thơ ngắn về lập trình" }
], new ChatOptions()))
{
    Console.Write(chunk.Text);
}
```

### 2. Tiêm phụ thuộc trong ASP.NET Core

```bash
dotnet add package NewLife.AI.Extensions
```

```csharp
// Đăng ký dịch vụ
builder.Services.AddDashScope("your-api-key", "qwen-plus");

// Nhiều nhà cung cấp cùng tồn tại theo key
builder.Services.AddOpenAI("openai-key", serviceKey: "openai");
builder.Services.AddAnthropic("anthropic-key", serviceKey: "anthropic");

// Tiêm và sử dụng
public class MyService(IChatClient chatClient)
{
    public Task<String> ChatAsync(String question)
        => chatClient.ChatAsync(question);
}
```

### 3. Gọi hàm (công cụ)

```csharp
public class MyTools
{
    /// <summary>Lấy thời tiết của thành phố chỉ định</summary>
    [ToolDescription("get_weather")]
    public async Task<String> GetWeatherAsync(
        [Description("Tên thành phố")] String city)
        => $"{city}: Nắng, 22°C hôm nay";
}

// Đăng ký công cụ
var registry = new ToolRegistry();
registry.AddTools<MyTools>(new MyTools());

// Thêm vào pipeline — tự động lặp gọi công cụ nhiều lượt
var client = rawClient.AsBuilder()
    .UseTools(registry)
    .Build();

// Mô hình tự gọi get_weather("Bắc Kinh") rồi trả về câu trả lời cuối cùng
var reply = await client.ChatAsync("Hôm nay thời tiết Bắc Kinh thế nào?");
```

### 4. Suy luận có ràng buộc (mẫu ReAct)

Khi AI có xu hướng đoán hoặc đi tắt với bài toán phức tạp, hãy dùng **định dạng ReAct** trong System Prompt để buộc suy luận từng bước. `ToolChatClient` có sẵn vòng lặp `while` (`MaxIterations = 10`) — không cần tự viết Agent; kết hợp System Prompt ReAct để siết hướng suy luận ở từng bước.

```csharp
var client = rawClient.AsBuilder()
    .UseTools(registry)
    .Build();

var reply = await client.ChatAsync([
    ("system",
        "Bạn phải suy luận từng bước theo định dạng sau. Không bỏ qua bước nào và không đoán trực tiếp:\n" +
        "Thought: <phân tích việc cần làm>\n" +
        "Action: <gọi công cụ nào và tham số ra sao>\n" +
        "Observation: <phân tích kết quả công cụ>\n" +
        "(Lặp lại Thought/Action/Observation cho đến khi đủ thông tin)\n" +
        "Answer: <kết luận cuối cùng dựa trên các quan sát trên>\n\n" +
        "Quy tắc: Không đưa ra Answer khi chưa gọi công cụ."),
    ("user", "Thời tiết Bắc Kinh hôm nay có phù hợp để tập thể thao ngoài trời không?"),
]);
```

### 5. Chạy toàn bộ ứng dụng chat web

```bash
git clone https://github.com/NewLifeX/NewLife.AI.git
cd NewLife.AI

# Build frontend (cần Node.js + pnpm)
cd Web && pnpm install && pnpm build && cd ..

# Khởi động
cd NewLife.ChatAI
dotnet run --framework net8.0
```

Mở `http://localhost:5000` trên trình duyệt — mặc định dùng SQLite, chạy được ngay. Lần khởi động đầu tiên, cấu hình khóa API của nhà cung cấp tại `/Admin`.

Bạn cũng có thể nhúng `NewLife.ChatAI` vào dự án hiện có qua NuGet:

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

## Cổng API

NewLife.ChatAI tích hợp sẵn cổng AI đa giao thức. Hệ thống bên thứ ba có thể tích hợp mà không cần sửa đổi — mọi đường dẫn đều đi qua tiêm bộ nhớ và tăng cường kỹ năng.

| Giao thức | Đường dẫn | Mô tả |
|----------|-------|-------------|
| OpenAI ChatCompletions | `POST /v1/chat/completions` | Streaming / không streaming / gọi hàm / vision |
| OpenAI Responses | `POST /v1/responses` | Mô hình suy luận o3 / gpt-5 |
| Anthropic Messages | `POST /v1/messages` | Dòng Claude |
| Google Gemini | `POST /v1/gemini/...` | Dòng Gemini |
| Sinh ảnh | `POST /v1/images/generations` | Text-to-Image |
| Chỉnh sửa ảnh | `POST /v1/images/edits` | Inpainting (multipart/form-data) |
| Khám phá mô hình | `GET /v1/models` | Danh sách mô hình khả dụng |

**Xác thực**: `Authorization: Bearer sk-xxxx` (AppKey)

**Tính năng**: Thử lại backoff lũy thừa khi thượng nguồn trả 429 (jitter ngẫu nhiên, tối đa 5 lần); tự ghi nhận lượng Token sử dụng; thống kê hai chiều theo AppKey + Người dùng

---

## Tiện ích mở rộng VS Code: NewLife AI Provider

Đưa DeepSeek, Alibaba Cloud Bailian, Tencent Hunyuan, Volcengine Ark, SiliconFlow, Moonshot, Zhipu, **NewLife AI Gateway** (điểm cuối ChatAI tương thích OpenAI) và tối đa 3 điểm cuối tương thích OpenAI tự định nghĩa vào **VS Code Chat / Copilot Chat**. Dùng khóa API của chính bạn, chọn mô hình từ bộ chọn theo nhóm, và xem **mức sử dụng theo từng yêu cầu cùng chi phí ước tính** trên bảng điều khiển cục bộ — không qua trung gian, không gửi dữ liệu lên máy chủ, khóa chỉ lưu trong `SecretStorage`.

- **Nhiều nhà cung cấp, một bộ chọn**: mỗi nhà cung cấp là một nhóm riêng; các mô hình dùng chung đều ghi rõ nguồn gốc.
- **Tự động phát hiện mô hình**: gọi `GET /models`, hỗ trợ ba dạng phản hồi; mô hình chưa biết được đánh dấu "cần bổ sung tham số" thay vì đoán.
- **Sổ cái theo từng yêu cầu**: mỗi yêu cầu một dòng JSONL, ưu tiên số liệu sử dụng thật, dữ liệu thiếu hiển thị là "không rõ" chứ không phải 0.
- **Giá cao điểm / thấp điểm**: DeepSeek tính phí theo giờ cao điểm giờ Bắc Kinh; giờ thấp điểm bằng nửa giá và áp dụng theo thời điểm gửi yêu cầu.
- **Phân tích phiên làm việc**: đọc chỉ-đọc kho phiên Copilot cục bộ, hiển thị tiêu đề phiên thật, thay đổi mã (+/-/tệp) và mức suy luận; yêu cầu được quy về theo id phiên hoặc khoảng thời gian.
- **Công cụ web DeepSeek**: cung cấp tùy chọn công cụ tìm kiếm/đọc trang phía máy chủ cho `deepseek-flash`.
- **Cảnh báo ngân sách**: cảnh báo ở mức 80% / 100% ngân sách ngày/tháng, không chặn yêu cầu.

![NewLife AI Provider usage dashboard](Doc/vscode-dashboard.en.png)

![Manage model providers](Doc/vscode-manage-models.en.png)

Cài đặt từ Marketplace (**publisher `NewLife`, extension `newlife-ai-provider`**) hoặc từ tệp VSIX, sau đó chạy `NewLife AI: Manage Model Providers` trong bảng lệnh. Yêu cầu VS Code bản máy tính 1.104+ có Copilot Chat. Chi tiết xem tại [README của tiện ích](NewLife.AI.VSCode/README.en.md).

---

## Phát triển tiện ích mở rộng

### Thêm nhà cung cấp AI mới

Kế thừa `OpenAIChatClient` và thêm thuộc tính `[AiClient]` — `AiClientRegistry` tự quét khi khởi động:

```csharp
[AiClient("MyAI", "Dịch vụ của tôi", "https://api.myai.com/v1",
    Description = "Dịch vụ AI tùy chỉnh")]
[AiClientModel("myai-latest", "MyAI Latest", Code = "MyAI",
    FunctionCalling = true, Vision = true)]
public class MyAiChatClient : OpenAIChatClient
{
    public MyAiChatClient() { }
    public MyAiChatClient(String apiKey, String? model = null, String? endpoint = null)
        : base(apiKey, model, endpoint) { }
}
```

### Thêm công cụ mới

```csharp
public class MyTools
{
    /// <summary>Truy vấn thời gian hiện tại</summary>
    [ToolDescription("get_current_time")]
    public String GetCurrentTime()
        => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
}

var registry = new ToolRegistry();
registry.AddTools<MyTools>(new MyTools());

// Kịch bản DI
services.AddSingleton<IToolProvider>(_ => registry);
```

### Updated extension guide

The legacy IChatHandler / IChatFilter extension examples were removed. Use the Turn plugin and IStepRequestPolicy examples in [README.md](README.md) or [README.zh-CN.md](README.zh-CN.md); current architecture is in [New Architecture Core Data Flow](../Doc/新架构-核心数据流说明.md).


---

## Tài liệu

| Tài liệu | Mô tả |
|----------|-------------|
| [Đặc tả yêu cầu](Doc/需求文档.md) | Mục tiêu sản phẩm, danh sách tính năng, yêu cầu phi chức năng |
| [Thiết kế kiến trúc](Doc/架构设计.md) | Kiến trúc bốn lớp, chi tiết thiết kế mô-đun |
| [Khung điều phối AI](Doc/AI编排框架需求.md) | Thiết kế công cụ / tác nhân / planner |
| [Yêu cầu cổng API](Doc/API网关需求.md) | Chi tiết thích ứng giao thức của cổng |
| [Kiến trúc MCP](Doc/MCP架构.md) | Thiết kế client và server MCP |
| [Quản lý kỹ năng](Doc/技能管理需求.md) | Thiết kế chi tiết hệ thống kỹ năng |
| [Hệ thống tự học](Doc/自学习系统需求.md) | Phân tích hội thoại + trích xuất bộ nhớ |
| [Quy trình lưu dữ liệu hội thoại](../Doc/新架构-核心数据流说明.md) | Quy trình chi tiết của MessageFlow |
| [Tương thích AOT](Doc/AOT兼容性分析.md) | Ranh giới hỗ trợ NativeAOT, ma trận smoke và phạm vi nền tảng/kiến trúc |
| [Bản địa hóa thời gian chạy](Doc/多语言本地化.md) | 31 ngôn ngữ chạy, bảng ngôn ngữ và quy trình đóng góp |
| [Danh sách mô-đun tính năng](Doc/功能清单.md) | Danh mục tính năng đầy đủ |

---

## Bản đồ hệ sinh thái

NewLife là một hệ sinh thái phân tầng gồm các dự án mã nguồn mở được đánh phiên bản độc lập. Bản đồ dưới đây được dùng nguyên văn ở mọi kho NewLife; mỗi dự án liên kết tới kho của nó và gói NuGet chính.

| Dự án | Chức năng | Lượt tải |
| --- | --- | --- |
| **Nền tảng** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | Ghi log, cấu hình, cache, mạng, tuần tự hóa, lập lịch và tracing APM. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | Middleware dữ liệu: bảng đơn ở quy mô hàng chục tỷ dòng, tự động phân mảnh, tách đọc-ghi, hơn 10 cơ sở dữ liệu. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | Thư viện mạng hiệu năng cao: 1,77 triệu pps / 14,5 Gbps trên một máy (TCP 1KB, 2026-10), 4 triệu kết nối TCP dài hạn. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | Giao tiếp giao thức và khung RPC cho ứng dụng client/server và thiết bị IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | Cài đặt ứng dụng .NET như daemon của hệ điều hành: dịch vụ Windows và systemd trên Linux. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | Mẫu dự án `dotnet new` cho console, web, API, dịch vụ, dữ liệu và IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **Dữ liệu & nhắn tin** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | Client Redis với độ trễ micro giây, hàng triệu thao tác/giây và hàng đợi thông điệp tích hợp. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | Client RocketMQ thuần managed cho Apache RocketMQ và Alibaba Cloud Message Queue. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | Client và máy chủ MQTT, bao gồm kết nối Alibaba Cloud IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | Cơ sở dữ liệu lai viết bằng C#: nhúng hoặc qua mạng, quan hệ, chuỗi thời gian, hàng đợi thông điệp và KV trong một. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | Trình điều khiển MySql và lớp trợ giúp xây trên ngăn xếp dữ liệu NewLife. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | Trình điều khiển TDengine ADO.NET thuần managed với truyền tải REST, WebSocket và RPC gốc, không phụ thuộc native. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | Trình điều khiển Presto/Trino ADO.NET thuần C# không phụ thuộc bên thứ ba, tích hợp ORM XCode. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **Web & phân tán** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | Khung nền tảng quản trị nhanh: phân quyền, SSO, máy chủ OAuth và khung CRUD. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | Mẫu front-end tách rời cho Cube: backend WebAPI kèm Swagger cùng client React, Vue và Blazor. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | Nền tảng dịch vụ phân tán: quản lý nút, APM, trung tâm cấu hình, đăng ký và trung tâm phát hành. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | Nền tảng lập lịch tác vụ phân tán và dữ liệu thời gian thực với phân mảnh, thử lại và backfill. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **AI & thị giác** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | Client thống nhất cho 46 nhà cung cấp LLM cùng ChatAI, ứng dụng chat web sẵn sàng chạy. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | Nền tảng xử lý ảnh thuần managed: mô hình pixel, khế ước codec, vẽ và siêu dữ liệu không phụ thuộc native. | — |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | Thuật toán thị giác: OCR, mã vạch, phát hiện đối tượng và nhận diện khuôn mặt trên nền NewLife.Imaging. | — |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | Học máy dạng bảng cho .NET: biến bảng cơ sở dữ liệu và trang tính Excel thành mô hình dự đoán và phân loại có thể triển khai. | — |
| **Công nghiệp & IoT** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | Thư viện chuẩn IoT định nghĩa khế ước giao thức và trừu tượng thiết bị. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | Triển khai Modbus TCP/RTU/ASCII trên nền NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | Giao thức PLC Siemens trên nền NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | Giao thức PLC Omron trên nền NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | Giao thức PLC Mitsubishi Melsec trên nền NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | Trình điều khiển giao tiếp PLC Schneider xây trên Modbus TCP. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | Client OPC cho truy cập dữ liệu công nghiệp. | — |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | Ngăn xếp giao thức tự động hóa tòa nhà BACnet. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | Giao thức diện rộng công suất thấp LoRaWAN cho kết nối IoT tầm xa. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | Nền tảng IoT mã nguồn mở nhẹ với quản lý gateway và thiết bị. | — |
| **Telematics xe cộ** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | Giao thức định vị xe JT/T 808: hơn 70 thân thông điệp, 2011/2013/2019. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | Giao thức nền tảng-nền tảng JT/T 809 cho cơ quan quản lý giao thông. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | Video trên xe JT/T 1078: phân tích RTP, remux FLV/fMP4 và phát trực tiếp. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **Thành phần miền** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | Một gói cho Excel, Word, PPT, PDF và hơn 15 định dạng tài liệu. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | Âm thanh đa nền tảng: codec, I/O thiết bị, DSP, container và streaming. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | Codec video, định dạng container, xử lý khung hình và streaming. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | Giao diện thống nhất trên Baidu, AMap, Tencent và Tianditu với mã hóa địa lý và chuyển đổi tọa độ. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | Định vị địa lý IPv4 với cơ sở dữ liệu ánh xạ bộ nhớ ngoại tuyến và API trực tuyến dự phòng. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | Thư viện nhận diện ngày lễ và ngày làm bù của Trung Quốc với dữ liệu theo năm tích hợp và hỗ trợ lễ âm lịch, hoàn toàn ngoại tuyến. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **Công cụ & sản phẩm** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | Hộp công cụ nhà phát triển: mạng, cổng nối tiếp, mã hóa, regex, Modbus và MQTT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | Tiện ích mở rộng kiểm thử đơn vị: lớp cơ sở test, test hướng dữ liệu và trợ giúp tiêm phụ thuộc. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | Hệ thống quản lý mã nguồn Git tự lưu trữ. | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | Tự động cài đặt .NET runtime phù hợp khi được khởi chạy từ host cũ hơn. | — |

> Huy hiệu hiển thị gói chính của mỗi dự án; các gói theme, tiện ích mở rộng và vệ tinh được liệt kê trên trang NuGet tương ứng. Hơn 30 gói không có trong danh sách này (FTP, tiện ích Office, trình điều khiển giao thức, v.v.) có tại [tổ chức NewLifeX](https://github.com/NewLifeX) và trên [newlifex.com](https://newlifex.com).

## Nhóm

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

Thành lập năm 2002, nhóm NewLife đã dành hơn hai thập kỷ cho hệ sinh thái .NET và IoT, duy trì gần 100 dự án mã nguồn mở (44 dự án là nòng cốt của bản đồ này) và cung cấp giải pháp phần cứng, phần mềm tích hợp cho các ngành điện lực, logistics, y tế, điều khiển công nghiệp và internet. Chúng tôi theo đuổi phương châm “học vấn không phân thứ bậc — tinh thông ắt được tôn trọng”.

Các thành phần mã nguồn mở đã được tải <!--nuget-total:start-->6.48M<!--nuget-total:end--> lần từ NuGet (toàn hệ sinh thái, tính đến 2026-10).

Website: https://newlifex.com · Tổ chức mã nguồn mở: https://github.com/NewLifeX

<details>
<summary>Tài khoản WeChat chính thức: 智能大石头 (quét mã để theo dõi)</summary>

![智能大石头](https://newlifex.com/stone.jpg)

</details>

## Giấy phép

[Giấy phép MIT](LICENSE)

Hoan nghênh gửi Issue và Pull Request.

- GitHub: https://github.com/NewLifeX/NewLife.AI
- Website: https://newlifex.com
- Nhóm QQ: 1600800

## Dự án liên quan

- [NewLife.Core](https://github.com/NewLifeX/X) — Thư viện nền tảng .NET
- [XCode](https://github.com/NewLifeX/X) — Khung dữ liệu ORM
- [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) — Nền tảng phát triển nhanh
