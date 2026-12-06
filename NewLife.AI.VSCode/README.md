# NewLife AI Provider

> 新生命AI多模型 — 在 VS Code Chat 中接入多家 OpenAI 兼容模型服务商，并查看请求级用量与成本。

## 当前状态

项目骨架，尚未实现模型提供商注册、用量账本和界面。正式设计见 [Doc/Copilot多服务商模型提供商.md](../Doc/Copilot多服务商模型提供商.md)。

## 首版范围

- DeepSeek 官方
- 阿里云百炼
- 火山引擎方舟
- 硅基流动
- 月之暗面
- 智谱
- 3 个自定义 OpenAI 兼容端点位

## 目录结构

```text
NewLife.AI.VSCode/
├─ src/
│  ├─ extension.ts          激活入口
│  ├─ providers/            服务商注册、发现、元数据合并
│  │  └─ openai-compatible/ OpenAI 兼容协议实现
│  ├─ usage/                请求级账本、成本、预算
│  ├─ ui/                   Manage Models、状态栏、仪表盘、@usage
│  └─ shared/               特性探测、SecretStorage、JSON 文件、日志
├─ test/
│  ├─ unit/
│  └─ integration/
└─ media/                   Webview 静态资源
```

## 开发

```bash
pnpm install
pnpm run check
pnpm run compile
pnpm test
```

## 隐私

扩展实现后，提示词和代码上下文只会发送到用户自己配置的第三方 API；扩展不做中转、不上报。密钥只存 VS Code SecretStorage，不写入 `settings.json` 或日志。

## 许可

MIT。
