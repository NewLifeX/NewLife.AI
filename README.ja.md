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
🌐 [English](README.md) | [简体中文](README.zh-CN.md) | [繁體中文](README.zh-TW.md) | [Español](README.es.md) | [Deutsch](README.de.md) | [Français](README.fr.md) | [Português](README.pt.md) | [Русский](README.ru.md) | [Italiano](README.it.md) | [Nederlands](README.nl.md) | [Polski](README.pl.md) | [Türkçe](README.tr.md) | [Bahasa Indonesia](README.id.md) | [فارسی](README.fa.md) | [한국어](README.ko.md) | [Tiếng Việt](README.vi.md) | [العربية](README.ar.md) | [ไทย](README.th.md) | [Bahasa Melayu](README.ms.md)
<!-- lang:end -->

> ⚠️ この翻訳は最新版より遅れる場合があります。正式な内容は [English README](README.md) を参照してください。

## プロジェクト概要

**NewLife.AI** は .NET エコシステム向けの**オープンソース AI 基盤ライブラリ**です。統一された `IChatClient` インターフェースを通じて **46 の主要 LLM プロバイダー**をラップし、関数呼び出し、MCP プロトコル、ストリーミング出力、マルチモーダル、マルチエージェント機能を内蔵しています。NuGet パッケージとして任意の .NET プロジェクト（`net45 → net11.0`）に組み込めます。

**NewLife.ChatAI** は NewLife.AI 上に構築された**完全な Web チャットアプリケーション**（ASP.NET Core）で、すぐに使えるマルチモデルチャットフロントエンド、統合 AI ゲートウェイ、自動記憶進化を提供します。単独デプロイも、既存の ASP.NET Core プロジェクトへの NuGet 埋め込みも可能です。

---

## 主な機能

- **NativeAOT 対応**：net8.0/net10.0/net11.0 で `IsAotCompatible` を有効化、Windows / Linux / macOS と x64 / arm64 / loongarch64 を網羅する 41 シナリオの NativeAOT スモークマトリクス
- **31 の実行時言語**：英語を原文としコンパイル時に言語テーブルを生成、未訳は英語へフォールバックし、言語追加にコード変更は不要
- **46 の AI プロバイダー、6 つのプロトコル**：OpenAI / Anthropic / Gemini / Tongyi DashScope / Ollama / AWS Bedrock — 1 行のコードで切り替え可能
- **統一 `IChatClient` インターフェース**：MEAI 仕様に準拠 — 単一ターン、ストリーミング、関数呼び出し、マルチモーダルを単一 API で
- **関数呼び出し（ツール）**：`[ToolDescription]` 属性で JSON Schema を自動生成；`ToolChatClient` によるマルチターンループ；検索 / 天気 / 翻訳 / Web スクレイピング / IP 位置情報など組み込みツール
- **双方向 MCP サポート**：クライアントは外部 MCP Server（stdio / HTTP SSE）に接続；サーバーはローカルツールを標準 MCP サービスとして公開
- **Turn & Step Runtime**: `TurnRun` / `ITurnHost` for turn events and continuation, `TurnProfile` with ten narrow plugin slots, and `ToolStepLoop` with per-step `IStepRequestPolicy` shaping; legacy `IChatHandler` / `IChatFilter` APIs are removed
- **ユーザー記憶の進化**：会話から 10 カテゴリの構造化記憶を自動抽出 — 使えば使うほどユーザーを理解
- **統合 AI ゲートウェイ**：OpenAI / Anthropic / Gemini プロトコル互換；snake_case/camelCase 自動適応；AppKey マルチテナント；上流 429 指数バックオフリトライ
- **スキルシステム**：Markdown プロンプト再利用、`@` 再帰参照、トリガーワード自動活性化
- **マルチエージェント**：`ConversableAgent` / `GroupChat` / `ParallelGroupChat` / `FunctionCallingPlanner`
- **React 19 Web フロントエンド**：SSE ストリーミング + チャットプリセット + Artifact リアルタイムプレビュー（HTML/SVG/Mermaid）+ 会話分岐 + ツール呼び出し可視化 + 推論タイミング + マルチモーダル
- **知識進化層**：会話から知識を自動抽出し、TOC ブラウジングとベクトル意味検索を備えた検索可能な知識ベースを構築
- **TTS 音声合成**：DashScope TTS と CosyVoice V3.5 対応；ストリーミング音声合成；専用フロントエンド TTS API
- **埋め込み / ベクトル検索**：組み込み HashTextEmbedder v2 とベクトルストレージ；知識ベース文書のベクトル化と意味検索
- **マルチエージェント強化**：新規 ReflectionAgent と ReviewAgent；複雑タスクの分割と並列サブエージェント集約
- **人間参加型チェックポイント**：AI の複数パスからリアルタイムで人間が選択；多質問グループ決定チェックポイント
- **ツール呼び出し強化**：ToolCallContext コンテキスト伝播；ツール Provider サーキットブレーカー；セッションレベルのツール可視性フィルタリング；構造化エラー返却と 3 段階権限体系
- **記憶進化**：記憶統合サービス（重複排除/マージ/有効期限）；学習記憶が会話から構造化知識を自動抽出

---

## 対応 AI プロバイダー

46 プロバイダー：**9 つの独立プロトコルクライアント + 37 の OpenAI 互換アダプター**。

### 独立プロトコル実装（9 つ）

| プロバイダー | プロトコル | 特徴 |
|-------------|-----------|------|
| OpenAI | ChatCompletions / Responses | ビジョン / 関数呼び出し / 画像生成 / o3 推論 |
| DeepSeek | DeepSeek API | reasoning_content / DeepSeek v4 専用パラメータ |
| Anthropic | Messages | Claude 3.5 / Claude 4 |
| Google | Gemini | Gemini 1.5 / 2.0 / 2.5 |
| Alibaba Cloud | DashScope | qwen-plus / qwen-max / Omni 全モーダル / Files API |
| Azure AI | Azure OpenAI | デプロイ名 URL + api-key |
| Ollama | Ollama API | ローカル llama / deepseek / qwen |
| AWS Bedrock | SigV4 署名 | Claude / Llama / Titan / Mistral |
| NewLifeAI | カスケードプロキシ | マルチプロバイダー集約 |
| （その他） | OpenAI 互換 | 37 の互換プラットフォーム |

### OpenAI 互換ファミリー（37）

Doubao（Volcano Engine）、Zhipu Qingyan（GLM）、Wenxin Yiyan、Moonshot（Kimi）、MiniMax、StepFun、Baichuan、iFlytek Spark、01.AI、Mistral、Perplexity、Cohere、Together AI、Fireworks、OpenRouter、SiliconCloud、DeepInfra、Groq、Cerebras、Hyperbolic、Nebius、Novita、Lepton、302.AI、xAI（Grok）…その他 OpenAI 互換プラットフォーム。

全プロバイダーは `[AiClient]` 属性で宣言され、`AiClientRegistry` が起動時に自動スキャン・登録 — 新規プロバイダー追加はゼロ設定。

---

## クイックスタート

### 1. AI SDK のみ

```bash
dotnet add package NewLife.AI
```

```csharp
using NewLife.AI.Clients;

// 単一ターンチャット
using var client = new DashScopeChatClient("your-api-key", "qwen-plus");
var reply = await client.ChatAsync("大規模言語モデルについて3文で説明してください");
Console.WriteLine(reply);

// マルチロールメッセージ（タプル配列、手動 ChatMessage 構築不要）
var reply2 = await client.ChatAsync([
    ("system", "あなたはプロのC#開発アシスタントです"),
    ("user", "ValueTask と Task の違いを説明してください"),
]);

// ストリーミング出力
await foreach (var chunk in client.GetStreamingResponseAsync([
    new ChatMessage { Role = "user", Content = "コードについての短い詩を書いてください" }
], new ChatOptions()))
{
    Console.Write(chunk.Text);
}
```

### 2. ASP.NET Core DI

```bash
dotnet add package NewLife.AI.Extensions
```

```csharp
// サービス登録
builder.Services.AddDashScope("your-api-key", "qwen-plus");

// Keyed マルチプロバイダー共存
builder.Services.AddOpenAI("openai-key", serviceKey: "openai");
builder.Services.AddAnthropic("anthropic-key", serviceKey: "anthropic");

// 注入して使用
public class MyService(IChatClient chatClient)
{
    public Task<String> ChatAsync(String question)
        => chatClient.ChatAsync(question);
}
```

### 3. 関数呼び出し（ツール）

```csharp
public class MyTools
{
    /// <summary>指定された都市の天気を取得</summary>
    [ToolDescription("get_weather")]
    public async Task<String> GetWeatherAsync(
        [Description("都市名")] String city)
        => $"{city}：晴れ、22°C";
}

// ツール登録
var registry = new ToolRegistry();
registry.AddTools<MyTools>(new MyTools());

// パイプラインに追加 — 自動マルチターンツール呼び出しループ
var client = rawClient.AsBuilder()
    .UseTools(registry)
    .Build();

// モデルが自動的に get_weather("北京") を呼び出し、最終テキスト回答を返す
var reply = await client.ChatAsync("北京の今日の天気は？");
```

### 4. 制約付き推論（ReAct パターン）

AI が複雑な問題で推測や近道をしがちな場合、System Prompt で **ReAct 形式**を使用して段階的推論を強制します。`ToolChatClient` には組み込みの `while` ループ（`MaxIterations = 10`）があり、手動で Agent を書く必要はありません。

```csharp
var client = rawClient.AsBuilder()
    .UseTools(registry)
    .Build();

var reply = await client.ChatAsync([
    ("system",
        "以下の形式で段階的に推論してください。ステップをスキップしたり直接推測したりしないでください：\n" +
        "Thought: <何をする必要があるか分析>\n" +
        "Action: <どのツールを呼び出すか、パラメータ>\n" +
        "Observation: <ツール結果の分析>\n" +
        "（十分な情報が集まるまで Thought/Action/Observation を繰り返す）\n" +
        "Answer: <上記の観測に基づく最終結論>\n\n" +
        "ルール：ツールを呼び出さずに Answer を出さないこと。"),
    ("user", "北京の今日の天気はアウトドアスポーツに適していますか？"),
]);
```

### 5. 完全な Web チャットアプリの実行

```bash
git clone https://github.com/NewLifeX/NewLife.AI.git
cd NewLife.AI

# フロントエンドビルド（Node.js + pnpm が必要）
cd Web && pnpm install && pnpm build && cd ..

# 起動
cd NewLife.ChatAI
dotnet run --framework net8.0
```

ブラウザで `http://localhost:5000` にアクセス — デフォルト SQLite、すぐに使用可能。初回起動時に `/Admin` からプロバイダー API キーを設定。

NuGet 経由で既存プロジェクトに `NewLife.ChatAI` を埋め込むことも可能：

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

## API ゲートウェイ

NewLife.ChatAI にはマルチプロトコル AI ゲートウェイが内蔵されています。サードパーティシステムは改造なしで接続可能 — 全パスが記憶注入とスキル強化を通過します。

| プロトコル | ルート | 説明 |
|-----------|------|------|
| OpenAI ChatCompletions | `POST /v1/chat/completions` | ストリーミング / 非ストリーミング / 関数呼び出し / ビジョン |
| OpenAI Responses | `POST /v1/responses` | o3 / gpt-5 推論モデル |
| Anthropic Messages | `POST /v1/messages` | Claude シリーズ |
| Google Gemini | `POST /v1/gemini/...` | Gemini シリーズ |
| 画像生成 | `POST /v1/images/generations` | Text-to-Image |
| 画像編集 | `POST /v1/images/edits` | Inpainting（multipart/form-data）|
| モデル発見 | `GET /v1/models` | 利用可能なモデル一覧 |

**認証**：`Authorization: Bearer sk-xxxx`（AppKey）

**特徴**：上流 429 指数バックオフリトライ（ランダムジッター、最大 5 回）；Token 使用量自動記録；AppKey + ユーザーの二次元統計

---

## VS Code 拡張機能

DeepSeek、Alibaba Cloud Bailian、Tencent Hunyuan、Volcengine Ark、SiliconFlow、Moonshot、Zhipu、**NewLife AI ゲートウェイ**（OpenAI 互換の ChatAI エンドポイント）、さらに最大 3 つのカスタム OpenAI 互換エンドポイントを **VS Code Chat / Copilot Chat** で利用できます。自分の API キーを使い、グループ化された選択ツールからモデルを選び、**リクエスト単位の使用量と推定コスト**をローカルダッシュボードで確認できます — 中継なし、テレメトリなし、キーは `SecretStorage` にのみ保存されます。

- **複数プロバイダーを 1 つの選択ツールで**：プロバイダーごとにグループ化。複数クラウドで共有されるモデル（例：複数のクラウド上の DeepSeek）は提供元を表示します。
- **モデルの自動検出**：`GET /models`、3 種類のレスポンス形式（OpenAI / 素の配列 / Ollama）に対応。未知のモデルは推測せず「パラメーター未設定」と表示します。
- **リクエスト単位の台帳**：リクエストごとに 1 行の JSONL（月別・時間枠別）。実測の使用量を優先し、欠損データは 0 ではなく*不明*と表示します。
- **繁忙／閑散時間の料金**：DeepSeek は北京時間の繁忙時間帯で課金。閑散時間は半額で、リクエスト時刻に基づいて適用されます。
- **セッション分析**：ローカルの Copilot セッションストアを読み取り専用で参照し、実際のタイトル、コード変更（+/-/ファイル数）、思考レベルを表示。リクエストはセッション id または時間枠で紐付けます。
- **DeepSeek の Web ツール**：`deepseek-flash` 向けにサーバー側の `deepseek_web_search` / `deepseek_read_url` を任意で提供します。
- **予算アラート**：日次／月次の予算が 80% / 100% に達すると通知しますが、リクエストはブロックしません。

![NewLife AI Provider usage dashboard](Doc/vscode-dashboard.en.png)

![Manage model providers](Doc/vscode-manage-models.en.png)

Marketplace（**発行元 `NewLife`、拡張機能 `newlife-ai-provider`**）または VSIX からインストールし、コマンドパレットで `NewLife AI: Manage Model Providers` を実行します。デスクトップ版 VS Code 1.104+ と Copilot Chat が必要です。詳細は[拡張機能の README](NewLife.AI.VSCode/README.en.md) を参照してください。

---

## 拡張開発

### 新しい AI プロバイダーの追加

`OpenAIChatClient` を継承し、`[AiClient]` 属性を追加 — `AiClientRegistry` が起動時に自動スキャン：

```csharp
[AiClient("MyAI", "My Service", "https://api.myai.com/v1",
    Description = "Custom AI Service")]
[AiClientModel("myai-latest", "MyAI Latest", Code = "MyAI",
    FunctionCalling = true, Vision = true)]
public class MyAiChatClient : OpenAIChatClient
{
    public MyAiChatClient() { }
    public MyAiChatClient(String apiKey, String? model = null, String? endpoint = null)
        : base(apiKey, model, endpoint) { }
}
```

### 新しいツールの追加

```csharp
public class MyTools
{
    /// <summary>現在時刻を取得</summary>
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

## ドキュメント

| ドキュメント | 説明 |
|-------------|------|
| [要件仕様書](Doc/需求文档.md) | 製品目標、機能一覧、非機能要件 |
| [アーキテクチャ設計](Doc/架构设计.md) | 4 層アーキテクチャ、各モジュール設計詳細 |
| [AI オーケストレーション](Doc/AI编排框架需求.md) | ツール / エージェント / プランナー設計 |
| [API ゲートウェイ要件](Doc/API网关需求.md) | ゲートウェイプロトコル適応詳細 |
| [MCP アーキテクチャ](Doc/MCP架构.md) | MCP クライアント・サーバー設計 |
| [スキル管理](Doc/技能管理需求.md) | スキルシステム詳細設計 |
| [自己学習システム](Doc/自学习系统需求.md) | 会話分析 + 記憶抽出 |
| [会話データ保存フロー](../Doc/新架构-核心数据流说明.md) | MessageFlow 詳細プロセス |
| [機能モジュール一覧](Doc/功能清单.md) | 完全な機能一覧 |

---

## 関連プロジェクト

- [NewLife.Core](https://github.com/NewLifeX/X) — .NET 基盤ライブラリ
- [XCode](https://github.com/NewLifeX/X) — ORM データフレームワーク
- [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) — 迅速開発プラットフォーム

## エコシステムマップ

NewLife エコシステムは依存関係に基づいて階層化され、各プロジェクトは独立したバージョン管理とリリースを行います。以下のマップはすべての NewLife リポジトリで逐語的に同一であり、各プロジェクトはコードリポジトリと対応する NuGet パッケージにリンクしています。

| プロジェクト | 概要 | ダウンロード数 |
| --- | --- | --- |
| **基盤** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | NewLife エコシステムの基盤となるコアライブラリ：ログ、構成、キャッシュ、ネットワーク、シリアライズ、スケジューリング、APM トレーシングを統一的に提供し、高性能と低アロケーションを両立します。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | 高性能 .NET データミドルウェア：多層キャッシュ、自動シャーディング、型付きクエリにより単一テーブルで数百億件級のデータを支え、数十種類のデータベースに対応します。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | 高性能 .NET ネットワーク通信ライブラリ：TCP/UDP と SRMP プロトコルに対応し、単一マシンで 177 万 pps、400 万の長接続を実測しました。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | 統一された .NET リモート通信フレームワーク：SRMP、HTTP、WebSocket 上で RPC、ストリーミング配信、デバイスへのコマンド送信、自動更新を提供します。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | 長時間稼働する .NET アプリケーション向けのクロスプラットフォームサービスフレームワーク：プログラムをシステムサービスとしてインストールし、起動・停止、監視、再起動、自動復旧を統一的に提供します。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | NewLife プロジェクト向けの dotnet new テンプレート集：管理画面、Web API、データレイヤー、バックグラウンドタスク、システムデーモン、ネットワークサービスを網羅します。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **データとメッセージング** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | 高性能 .NET Redis クライアント：マイクロ秒級の遅延を実現し、接続プールとメッセージキューを内蔵。Alibaba Cloud、Tencent Cloud、Huawei Cloud の Redis にも対応します。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | 純マネージド .NET RocketMQ クライアント：Remoting と gRPC の両プロトコルに対応し、サードパーティ依存はゼロ。Apache RocketMQ と複数のクラウドメッセージキューに適合します。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | サードパーティ依存ゼロの MQTT プロトコル実装：1 つのパッケージでクライアントと Broker を提供し、3.1 から 5.0 までをカバー。クラスタリング、ブリッジ、ルールエンジンを内蔵します。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | 純 C# 製ハイブリッドデータベース：組み込みとネットワークの 2 モードで動作し、1 つのエンジンに関係型、時系列、メッセージキュー、キーバリューストアを統合。フォルダーをコピーするだけでバックアップと移行ができます。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | 純 C# かつサードパーティ依存ゼロの MySQL ADO.NET ドライバー：パイプライン化された一括書き込みとエンドツーエンドの非同期処理でスループットを高め、XCode と EF に対応します。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | 純 C# 製 TDengine ADO.NET ドライバー：アドレスに応じて REST、WebSocket、ネイティブ RPC を自動選択し、前の 2 つはローカルの動的ライブラリが不要です。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | 純 C# かつサードパーティ依存ゼロの ADO.NET ドライバー：1 つのパッケージで PrestoDB と Trino に対応し、XCode を優先的にサポート。読み取り専用の EF Core/EF6 も利用できます。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **Web と分散** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | .NET 向けの管理画面を高速開発するための基盤：エンティティを定義するだけで、ユーザー権限と標準 API を備えた管理画面が得られます。SSO、OAuth サーバー、マルチテナント機能を内蔵します。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.Vue](https://github.com/NewLifeX/NewLife.Cube/tree/master/NewLife.Cube.Vue) | Cube の Vue 3 + Element Plus フロントエンドスキン：バックエンドでコントローラーとフィールドのメタデータを定義すると、すぐに使える CRUD 画面が得られ、部分的な上書きとマイクロフロントエンドへの組み込みに対応します。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.Vue?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.Vue) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | Cube の React 19 + Ant Design 6 フロントエンドスキン：バックエンドのフィールドメタデータに従って一覧とフォームを生成し、NewLife.Cube と組み合わせてパッケージを参照するだけで完全な管理画面が得られます。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | 分散アプリケーションの登録・検出、構成、監視、リリース、ゲートウェイを 1 つのプラットフォームに集約。アプリケーションは 2 行のコードを追加し、ノードにはエージェントを 1 つインストールするだけで接続できます。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | 純 .NET 製の分散タスクスケジューリングとリアルタイムデータ計算プラットフォーム：大きなタスクを並列シャードに分割し、失敗時は自動リトライ。ビジネス側は Handler を 1 つ書くだけです。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **AI・UI・ビジョン** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | .NET 向けのオープンソース AI 基盤ライブラリ：統一された IChatClient インターフェイスで 47 社のモデルサービスプロバイダーに接続し、関数呼び出し、MCP、マルチモーダル、マルチエージェント機能を提供します。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [ChatAI](https://github.com/NewLifeX/NewLife.AI/tree/master/NewLife.ChatAI) | NewLife.AI をベースにしたオープンソースの標準 Web チャットシステム兼 AI ゲートウェイ：マルチモデル対話、スキル、使用量管理を提供し、単独でデプロイするか ASP.NET Core に組み込めます。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.ChatAI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.ChatAI) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | 純マネージド .NET 画像基盤ライブラリ：OS のグラフィックスコンポーネントなしで多形式のエンコード・デコード、ピクセル処理、2D レンダリングを実行でき、NativeAOT にも対応します。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Imaging?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Imaging) |
| [NewLife.UI](https://github.com/NewLifeX/NewLife.UI) | 産業用 HMI、監視パネル、中国の国産 IT 環境でのオフィス業務向けのクロスプラットフォーム UI フレームワーク：純マネージドで UI ツリー、レイアウト、スタイル、入力ルーティングを提供し、ネイティブブリッジを優先して自前描画をフォールバックとします。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UI) |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | .NET 向けの画像理解ライブラリ：ピクセルを、検索・判断に使えるテキスト、バーコード、検出対象、顔の結果に変換し、認識エンジンは差し替え可能です。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Vision?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Vision) |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | .NET 向けの表形式・ストリームデータ機械学習ライブラリ：データ取得、学習、保存、推論の 4 ステップで業務テーブルをデプロイ可能なモデルに変え、ONNX を通じて外部の学習成果を再利用できます。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.ML?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.ML) |
| **産業と IoT** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | IoT 標準ライブラリ：統一されたドライバーインターフェイス、物モデル、トランスポート契約を定義し、IoT プラットフォームとハードウェアドライバーを分離。シリアルポート、TCP、HTTP などの汎用ドライバーも提供します。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | 産業現場向けの Modbus プロトコルライブラリ：マスターとスレーブの両方を備え、19 個のファンクションコードと TCP/UDP/RTU/ASCII 伝送をカバー。連続アドレスをまとめて一括収集できます。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | シーメンス S7 プロトコルライブラリ：S7-200 から S7-1500 などのシリーズに純マネージドでアクセスし、DB と入出力エリアの読み書き、PLC シミュレーターの内蔵に対応。IoT 標準ドライバーとしても利用できます。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | オムロン PLC プロトコルライブラリ：FINS/TCP、FINS/UDP、HostLink で Ethernet 接続機種とシリアル接続機種をカバーし、サードパーティ依存ゼロでメモリエリアの読み書きとデバイス監視を実現します。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | 三菱 PLC 通信ライブラリ：シリアル FxLinks と MC、SLMP の Ethernet フレームで FX、Q、iQ-R などのシリーズをカバーし、純マネージドで商用ライセンスライブラリに依存しません。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | シュナイダー PLC 通信ドライバー：Modbus TCP をベースに %MW、%M、%I、%QW などのネイティブアドレスを解釈し、タグベースの読み書きと自動型変換でプロトコルの詳細を隠蔽します。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | OPC UA と OPC DA のプロトコルドライバー：2 種類の OPC サーバーを IoT ポイントの読み書きインターフェイスに統一し、品質コードとタイムスタンプ付きの結果を返します。プロセス制御と製造業のデータ収集向けです。 | [![OPC UA](https://img.shields.io/nuget/dt/NewLife.OpcUa?style=flat-square&logo=nuget&label=OPC%20UA)](https://www.nuget.org/packages/NewLife.OpcUa) [![OPC DA](https://img.shields.io/nuget/dt/NewLife.OpcDa?style=flat-square&logo=nuget&label=OPC%20DA)](https://www.nuget.org/packages/NewLife.OpcDa) |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | BACnet/IP ビルディングオートメーションプロトコルスタック：純マネージドでデバイス検出、プロパティの読み書き、COV 変更購読、アラーム処理を実装し、クライアントとサーバーの両方を備え、IoT プラットフォームのドライバーとして利用できます。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | LoRaWAN のネットワークサーバーとアプリケーションサーバーのフルスタック：純 C# 実装で、Semtech ゲートウェイに接続し、OTAA/ABP によるネットワーク参加、Class A/C のダウンリンクスケジューリング、データの永続化を行います。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | 軽量な IoT プラットフォーム兼エッジゲートウェイ：サウスバウンドでは NewLife.IoT ドライバーでデバイスデータを収集し、ノースバウンドでは HTTP/MQTT で報告と制御コマンドの送信を行います。独自プラットフォームのスキャフォールドとしても使えます。 | — |
| **車載テレマティクス** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | JT/T 808 の車両位置情報と監視をエンドツーエンドで扱うライブラリ：2011/2013/2019 の 3 バージョンと 70 以上のメッセージボディに対応し、TCP ゲートウェイ、Web 管理、メッセージ消費サービスを付属します。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | JT/T 809 プラットフォーム間相互接続プロトコル：上位・下位の運輸监管部门プラットフォーム向けのクライアントとサーバーを提供し、リンク暗号化に対応。2011/2013/2019 の 3 バージョンの業務メッセージをカバーします。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | JT/T 1078 車載ビデオプロトコル：RTP を解析して FLV/fMP4 にリマックスし、TCP/UDP 接続、HTTP/WebSocket ライブ配信、録画再生を提供します。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **ドメインコンポーネント** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | .NET 向けのオープンソースオフィス文書ライブラリ：外部依存ゼロで Excel、Word、PPT、PDF などの形式を統一的に読み書きし、AI 編集向けに構造スナップショットとアンカーパッチを提供します。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | .NET 向けのクロスプラットフォーム音声処理ライブラリ：純マネージド実装を優先してコーデック、DSP、音声前処理、コンテナの読み書きを実現し、信号チェーンを自由に組み合わせられます。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | IoT 監視とリアルタイムストリーミング向けの .NET ビデオライブラリ：フレーム単位の API でコーデック、コンテナ、ストリーム配信を構成し、ONVIF や GB/T 28181 などの映像シーンをカバーします。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | 1 つの IMap インターフェイスで百度地図、高徳地図、テンセント地図、天地図などの地理サービスを統合。座標相互変換とマルチ Key のサーキットブレーカーを内蔵し、ベンダーを切り替えてもコードを変更する必要はありません。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | サーバー向けの IPv4 ジオロケーションデータベース：オフラインではメモリマップ上の二分検索でテーブル全体の読み込みを回避し、オンライン検索は任意でキャッシュ付き。データファイルは自動更新されます。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | 勤怠、シフト管理、課金向けのオフライン中国祝日ライブラリ：例年の休日と振替休日を内蔵し、将来の年も算出可能。旧暦と二十四節気も付属します。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **ツールと製品** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | 開発者と運用担当者向けのクロスプラットフォーム・オフラインツールボックス：コード生成、ネットワークと産業機器のデバッグ、暗号化・復号、正規表現、テキスト処理などの一般的な機能を統合します。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | xUnit テストの実行順序を制御するライブラリ：ソースの順序での実行に対応し、TestOrder 属性で優先度を指定して、依存関係のあるテストケースを意図どおりに実行できます。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [XProxy](https://github.com/NewLifeX/XProxy) | プロキシサーバーホスト：1 つのプロセスで NAT ポート転送、HTTP フォワードプロキシとリバースプロキシを同時にホストし、システムサービスとしてインストール可能。構成のホットリロードと NativeAOT に対応します。 | — |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | すぐに使えるセルフホスト型 Git プラットフォーム：パブリックとプライベートのリポジトリ、チームと個人の 2 段階の権限に対応し、コード閲覧、Blame レビュー、操作監査を内蔵します。 | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | 低バージョンのホストから起動できる .NET ランタイムインストーラー：OS に応じて LTS/STS バージョンを自動選択してサイレントインストールし、古い Windows と Linux にも対応します。 | — |

> バッジは各プロジェクトの主要な NuGet パッケージを示します。OPC は UA と DA の 2 パッケージを並べて表示しています。その他のテーマパッケージ、拡張パッケージ、サテライトパッケージは各 NuGet ページを参照してください。表に掲載していないその他のコンポーネント（Office 拡張、各種プロトコルドライバー、スキンなど）は [NewLifeX 組織](https://github.com/NewLifeX) と [newlifex.com](https://newlifex.com) をご覧ください。

## 新生命開発チーム

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

新生命チーム（NewLife）は 2002 年に設立され、20 年以上にわたり .NET、IoT、AI の技術エコシステムに注力してきました。100 近いオープンソースプロジェクトを主導し（エコシステムマップには 48 の主要プロジェクトを収録）、「学問に先後なし、達する者が師である」を信条としています。

オープンソースプロジェクトは、電力、物流・宅配、医療・健康、自動車エレクトロニクス、産業制御、教育、越境 EC、企業管理、インターネット、ビッグデータ、中国の IT 国産化（信創）などの業界に広がり、これらの業界にソフトウェアとハードウェアを一体化したソリューションを提供しています。

オープンソースコンポーネントは NuGet で累計 <!--nuget-total:start-->6.97M<!--nuget-total:end--> 回ダウンロードされています（エコシステム全体、2026-12 時点）。

ウェブサイト：https://newlifex.com · オープンソース組織：https://github.com/NewLifeX · NuGet：https://www.nuget.org/profiles/newlife

<details>
<summary>WeChat 公式アカウント：智能大石头（スキャンしてフォロー）</summary>

![智能大石头](https://newlifex.com/stone.jpg)

</details>

## ライセンス

[MIT License](LICENSE)

Issue と Pull Request を歓迎します。

- GitHub：https://github.com/NewLifeX/NewLife.AI
- 公式サイト：https://newlifex.com
- QQ グループ：1600800
