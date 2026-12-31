namespace NewLife.AI.Clients.OpenAI;

// ── 国内外兼容 OpenAI 协议的服务商 ────────────────────────────────────────────────────
[AiClient("VolcEngine", "字节豆包", "https://ark.cn-beijing.volces.com/api/v3",
    Description = "字节跳动火山方舟平台，支持豆包等大模型", ChatPath = "/chat/completions", Order = 4)]
[AiClientModel("doubao-seed-evolving", "豆包 Seed Evolving", Code = "VolcEngine", Thinking = true, Vision = true, ContextLength = 1048576, MaxOutputTokens = 262144, InputPrice = 3, OutputPrice = 15, CachedInputPrice = 0.15)]
[AiClientModel("doubao-seed-2-2-turbo-261215", "豆包 Seed 2.2 Turbo", Code = "VolcEngine", Thinking = true, Vision = true, Audio = true, ContextLength = 1048576, MaxOutputTokens = 262144, ReasoningEfforts = "none,low,high,max", InputPrice = 3, OutputPrice = 15, CachedInputPrice = 0.15)]
[AiClientModel("doubao-seed-2-1-pro-260915", "豆包 Seed 2.1 Pro", Code = "VolcEngine", Thinking = true, Vision = true, ContextLength = 1048576, MaxOutputTokens = 262144, InputPrice = 6, OutputPrice = 30, CachedInputPrice = 1.2)]
[AiClientModel("doubao-1.5-pro-32k", "豆包 1.5 Pro", Code = "VolcEngine", Thinking = true, Vision = true)]
[AiClient("Zhipu", "智谱AI", "https://open.bigmodel.cn/api/paas/v4",
    Description = "智谱 AI，支持 GLM-5 系列模型", ChatPath = "/chat/completions", Order = 5)]
[AiClientModel("glm-5.4", "GLM-5.4", Code = "Zhipu", Thinking = true, Vision = true, ContextLength = 1048576, MaxOutputTokens = 131072, ReasoningEfforts = "low,high,max", InputPrice = 8, OutputPrice = 28, CachedInputPrice = 2)]
[AiClientModel("glm-5.3", "GLM-5.3", Code = "Zhipu", Thinking = true, ContextLength = 1048576, MaxOutputTokens = 131072, ReasoningEfforts = "low,high,max", InputPrice = 8, OutputPrice = 28, CachedInputPrice = 2)]
[AiClientModel("glm-5.3-flash", "GLM-5.3 Flash", Code = "Zhipu", Thinking = true, Vision = true, ContextLength = 1048576, MaxOutputTokens = 131072, ReasoningEfforts = "low,high,max", InputPrice = 0.8, OutputPrice = 2.8, CachedInputPrice = 0.23)]
[AiClientModel("glm-4", "GLM-4", Code = "Zhipu", Thinking = true, Vision = true)]
[AiClientModel("cogview-3", "CogView-3", Code = "Zhipu", ImageGeneration = true, FunctionCalling = false)]
[AiClient("Moonshot", "月之暗面Kimi", "https://api.moonshot.cn",
    Description = "月之暗面 Kimi 系列，支持超长上下文和推理思考", Order = 6)]
[AiClientModel("kimi-k3.2-flash", "Kimi K3.2 Flash", Code = "Moonshot", Thinking = true, Vision = true, ContextLength = 1048576, MaxOutputTokens = 1048576, ReasoningEfforts = "low,medium,high,xhigh,max", InputPrice = 2, OutputPrice = 8, CachedInputPrice = 0.04, CacheCreationPrice = 2)]
[AiClientModel("kimi-k3.1-pro", "Kimi K3.1 Pro", Code = "Moonshot", Thinking = true, Vision = true, ContextLength = 1048576, ReasoningEfforts = "low,high,max", InputPrice = 13, OutputPrice = 68, CachedInputPrice = 1.3, CacheCreationPrice = 13)]
[AiClientModel("kimi-k3", "Kimi K3", Code = "Moonshot", Thinking = true, Vision = true, ContextLength = 1048576, ReasoningEfforts = "low,high,max", InputPrice = 20, OutputPrice = 100, CachedInputPrice = 2, CacheCreationPrice = 20)]
[AiClientModel("kimi-k1.5", "Kimi K1.5", Code = "Moonshot", Thinking = true)]
[AiClient("Hunyuan", "腾讯混元", "https://api.hunyuan.cloud.tencent.com",
    Description = "腾讯混元大模型", Order = 7)]
// Hy4 限时五折延至 2027-03-31，当前实际价 3/9/0.15（目录价 6/18/0.3）
[AiClientModel("hy4", "混元 Hy4", Code = "Hunyuan", Thinking = true, Vision = true, ContextLength = 1048576, MaxOutputTokens = 65536, InputPrice = 3, OutputPrice = 9, CachedInputPrice = 0.15)]
[AiClientModel("hy3", "混元 Hy3", Code = "Hunyuan", Thinking = true, ContextLength = 262144, MaxOutputTokens = 131072, InputPrice = 1, OutputPrice = 4, CachedInputPrice = 0.25)]
[AiClientModel("hunyuan-t1", "混元 T1", Code = "Hunyuan", Thinking = true, Vision = true)]
[AiClient("Qianfan", "百度文心", "https://qianfan.baidubce.com/v2",
    Description = "百度千帆大模型平台，支持文心一言系列", ChatPath = "/chat/completions", Order = 8)]
[AiClientModel("ernie-5.5-flash-preview", "ERNIE 5.5 Flash Preview", Code = "Qianfan", Thinking = true, ContextLength = 1024000, MaxOutputTokens = 1024000, InputPrice = 0.8, OutputPrice = 3.2, CachedInputPrice = 0.08)]
[AiClientModel("ernie-5.1", "ERNIE 5.1", Code = "Qianfan", Thinking = true, ContextLength = 131072, MaxOutputTokens = 65536, InputPrice = 4, OutputPrice = 18)]
[AiClientModel("ernie-light-dt-1.0", "ERNIE Light DT 1.0", Code = "Qianfan", Thinking = true, ContextLength = 1048576, MaxOutputTokens = 131072, ReasoningEfforts = "low,high,max", InputPrice = 8, OutputPrice = 28, CachedInputPrice = 0.8)]
[AiClientModel("ernie-4.5-turbo", "ERNIE 4.5 Turbo", Code = "Qianfan", Thinking = true, Vision = true)]
[AiClient("Spark", "讯飞星火", "https://spark-api-open.xf-yun.com",
    Description = "讯飞星火认知大模型", Order = 9)]
[AiClientModel("spark-x2.6", "星火 Spark-X2.6", Code = "Spark", Thinking = true, ContextLength = 1048576, InputPrice = 0.9, OutputPrice = 3.6, CachedInputPrice = 0.08)]
[AiClientModel("spark-4.0-ultra", "星火 4.0 Ultra", Code = "Spark", Thinking = true)]
[AiClient("MiniMax", "MiniMax", "https://api.minimax.chat",
    Description = "MiniMax 大模型", Order = 10)]
[AiClientModel("MiniMax-M4", "MiniMax M4", Code = "MiniMax", Thinking = true, Vision = true, ContextLength = 1048576, MaxOutputTokens = 262144, ReasoningEfforts = "low,medium,high,xhigh,max", InputPrice = 5, OutputPrice = 20, CachedInputPrice = 0.3)]
[AiClientModel("MiniMax-M4-Highspeed", "MiniMax M4 Highspeed", Code = "MiniMax", Thinking = true, Vision = true, ContextLength = 1048576, MaxOutputTokens = 262144, ReasoningEfforts = "low,medium,high,xhigh,max", InputPrice = 10, OutputPrice = 40, CachedInputPrice = 0.6)]
[AiClientModel("MiniMax-M3.1-Flash", "MiniMax M3.1 Flash", Code = "MiniMax", Thinking = true, Vision = true, ContextLength = 1048576, MaxOutputTokens = 524288, InputPrice = 1, OutputPrice = 4, CachedInputPrice = 0.1)]
[AiClientModel("MiniMax-M3", "MiniMax M3", Code = "MiniMax", Thinking = true, Vision = true, ContextLength = 1048576, InputPrice = 2.1, OutputPrice = 8.4, CachedInputPrice = 0.42)]
[AiClient("SiliconFlow", "硅基流动", "https://api.siliconflow.cn",
    Description = "硅基流动 AI 模型推理平台", Order = 11)]
[AiClient("MiMo", "小米MiMo", "https://api.xiaomimimo.com",
    Description = "小米 MiMo 大模型", Order = 12)]
[AiClientModel("mimo-v2.6-pro", "MiMo V2.6 Pro", Code = "MiMo", Thinking = true, Vision = true, ContextLength = 1050000, MaxOutputTokens = 131072, InputPrice = 3, OutputPrice = 6, CachedInputPrice = 0.025)]
[AiClientModel("mimo-v2.6-flash", "MiMo V2.6 Flash", Code = "MiMo", Thinking = true, Vision = true, ContextLength = 1050000, MaxOutputTokens = 131072, InputPrice = 1, OutputPrice = 2, CachedInputPrice = 0.02)]
[AiClient("Infini", "无问芯穹", "https://cloud.infini-ai.com/maas",
    Description = "无问芯穹 AI 推理平台", Order = 13)]
[AiClient("XiaomaPower", "小马算力", "https://openapi.xmpower.cn",
    Description = "小马算力 GPU 算力平台", Order = 14)]
[AiClient("XAI", "xAI Grok", "https://api.x.ai",
    Description = "xAI Grok 系列大模型", Order = 15)]
[AiClientModel("grok-4.7", "Grok 4.7", Code = "XAI", Thinking = true, FunctionCalling = true, Vision = true, ContextLength = 500000, MaxOutputTokens = 450000, ReasoningEfforts = "low,medium,high,xhigh", InputPrice = 13.8, OutputPrice = 41.4, CachedInputPrice = 3.45)]
[AiClientModel("grok-4.3", "Grok 4.3", Code = "XAI", Thinking = true, FunctionCalling = true, Vision = true, ContextLength = 1048576, InputPrice = 8.625, OutputPrice = 17.25, CachedInputPrice = 1.38)]
[AiClientModel("grok-3", "Grok-3", Code = "XAI", FunctionCalling = true, Vision = true)]
[AiClient("GitHubModels", "GitHub Models", "https://models.github.ai/inference",
    Description = "GitHub 模型市场，提供商用 AI 模型体验", Order = 16)]
[AiClient("OpenRouter", "OpenRouter", "https://openrouter.ai/api",
    Description = "OpenRouter 多模型聚合平台", Order = 17)]
[AiClient("Mistral", "Mistral AI", "https://api.mistral.ai",
    Description = "Mistral AI 模型", Order = 18)]
[AiClientModel("mistral-large-latest", "Mistral Large", Code = "Mistral", FunctionCalling = true)]
[AiClientModel("mistral-small-latest", "Mistral Small", Code = "Mistral", FunctionCalling = true)]
[AiClient("Cohere", "Cohere", "https://api.cohere.com/compatibility",
    Description = "Cohere 语言模型", Order = 19)]
[AiClientModel("command-a-03-2025", "Command A", Code = "Cohere", FunctionCalling = true)]
[AiClientModel("command-r-plus", "Command R+", Code = "Cohere", FunctionCalling = true)]
[AiClient("Perplexity", "Perplexity", "https://api.perplexity.ai",
    Description = "Perplexity AI 模型", Order = 20)]
[AiClientModel("sonar-pro", "Sonar Pro", Code = "Perplexity")]
[AiClientModel("sonar", "Sonar", Code = "Perplexity")]
[AiClient("Groq", "Groq", "https://api.groq.com/openai",
    Description = "Groq 高速推理平台", Order = 21)]
[AiClientModel("llama-3.3-70b-versatile", "Llama 3.3 70B", Code = "Groq", FunctionCalling = true)]
[AiClientModel("gemma2-9b-it", "Gemma2 9B", Code = "Groq")]
[AiClientModel("deepseek-r1-distill-llama-70b", "DeepSeek R1 Distill 70B", Code = "Groq", Thinking = true)]
[AiClient("Cerebras", "Cerebras", "https://api.cerebras.ai",
    Description = "Cerebras AI 推理平台", Order = 22)]
[AiClient("TogetherAI", "Together AI", "https://api.together.xyz",
    Description = "Together AI 开源模型推理平台", Order = 23)]
[AiClient("Fireworks", "Fireworks AI", "https://api.fireworks.ai/inference",
    Description = "Fireworks AI 生成式模型平台", Order = 24)]
[AiClient("SambaNova", "SambaNova", "https://api.sambanova.ai",
    Description = "SambaNova RDU 架构 AI 推理平台", Order = 25)]
[AiClient("Yi", "零一万物", "https://api.lingyiwanwu.com",
    Description = "零一万物 Yi 系列大模型", Order = 26)]
// ── 本地/私有部署 ────────────────────────────────────────────────────────────────────
[AiClient("LMStudio", "LM Studio", "http://localhost:1234",
    Description = "LM Studio 桌面端本地模型运行工具", Order = 27)]
[AiClient("vLLM", "vLLM", "http://localhost:8000",
    Description = "vLLM 高吞吐量推理引擎，支持自部署", Order = 28)]
[AiClient("OneAPI", "OneAPI", "http://localhost:3000",
    Description = "OneAPI 开源 LLM API 管理和分发系统", Order = 29)]
// ── 补充国际服务商 ──────────────────────────────────────────────────────────────────
[AiClient("HuggingFace", "Hugging Face", "https://router.huggingface.co",
    Description = "Hugging Face 推理路由，支持数千种开源模型", Order = 30)]
[AiClient("NvidiaNIM", "Nvidia NIM", "https://integrate.api.nvidia.com",
    Description = "Nvidia NIM 推理微服务平台", Order = 31)]
[AiClientModel("meta/llama-3.3-70b-instruct", "Llama 3.3 70B", Code = "NvidiaNIM", FunctionCalling = true)]
[AiClient("DeepInfra", "DeepInfra", "https://api.deepinfra.com",
    Description = "DeepInfra 开源模型推理平台", Order = 32)]
[AiClient("Hyperbolic", "Hyperbolic", "https://api.hyperbolic.xyz",
    Description = "Hyperbolic AI 开源模型推理平台", Order = 33)]
[AiClient("NovitaAI", "Novita AI", "https://api.novita.ai",
    Description = "Novita AI 模型推理平台", Order = 34)]
[AiClient("AI21", "AI21 Labs", "https://api.ai21.com",
    Description = "AI21 Labs Jamba 系列模型", Order = 35)]
[AiClientModel("jamba-1.5-large", "Jamba 1.5 Large", Code = "AI21", FunctionCalling = true)]
// ── 补充国内服务商 ──────────────────────────────────────────────────────────────────
[AiClient("Stepfun", "阶跃星辰", "https://api.stepfun.com",
    Description = "阶跃星辰 Step 系列大模型", Order = 36)]
[AiClientModel("step-5", "Step 5", Code = "Stepfun", Thinking = true, Vision = true, ContextLength = 1000000, MaxOutputTokens = 64000, ReasoningEfforts = "low,medium,high,xhigh,max", InputPrice = 7, OutputPrice = 20, CachedInputPrice = 0.7)]
[AiClientModel("step-5-preview", "Step 5 Preview", Code = "Stepfun", Thinking = true, Vision = true, ContextLength = 1000000, MaxOutputTokens = 64000, InputPrice = 7, OutputPrice = 20, CachedInputPrice = 0.7)]
[AiClientModel("step-2-16k", "Step-2 16K", Code = "Stepfun", FunctionCalling = true)]
[AiClient("Baichuan", "百川智能", "https://api.baichuan-ai.com",
    Description = "百川智能 Baichuan 系列大模型", Order = 37)]
[AiClientModel("Baichuan4-Turbo", "百川4 Turbo", Code = "Baichuan", FunctionCalling = true)]
[AiClient("SenseNova", "商汤日日新", "https://api.sensenova.cn/compatible-mode",
    Description = "商汤科技日日新大模型平台", ChatPath = "/chat/completions", Order = 38)]
[AiClient("Doubao", "抖音豆包", "https://api.doubao.com",
    Description = "字节跳动豆包大模型消费端入口", Order = 39)]
[AiClient("CloudflareAI", "Cloudflare AI", "https://api.cloudflare.com/client/v4/accounts/{account_id}/ai",
    Description = "Cloudflare Workers AI 平台，需替换 {account_id}", Order = 40)]
partial class OpenAIChatClient
{
}
