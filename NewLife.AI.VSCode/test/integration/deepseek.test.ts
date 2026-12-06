import { describe, it, expect } from 'vitest';
import * as fs from 'fs';
import * as os from 'os';
import * as path from 'path';
import { discoverModels } from '../../src/providers/discovery';
import { openChatStream } from '../../src/providers/openai-compatible/client';
import { StreamAccumulator } from '../../src/providers/openai-compatible/stream';
import type { NormalizedUsage } from '../../src/shared/types';

/**
 * DeepSeek 官方真实环境集成测试。
 * 密钥读取顺序：环境变量 DEEPSEEK_API_KEY → 本仓库 Bin/UnitTest/Config/DeepSeek.key
 * → 同级 StarChat 仓库 Bin/UnitTest/config/DeepSeek.key。
 * 设置 NEWLIFE_AI_INTEGRATION=0 可完全关闭，避免离线环境误跑。
 */

const INTEGRATION_FLAG = (process.env.NEWLIFE_AI_INTEGRATION ?? '').toLowerCase();
const DISABLED = INTEGRATION_FLAG === '0' || INTEGRATION_FLAG === 'false' || INTEGRATION_FLAG === 'off';

function keyCandidates(): string[] {
  const candidates = [
    process.env.DEEPSEEK_API_KEY,
    path.join(process.cwd(), 'test', 'config', 'DeepSeek.key'),
    path.join(process.cwd(), 'Bin', 'UnitTest', 'Config', 'DeepSeek.key'),
    path.resolve(process.cwd(), '..', 'Bin', 'UnitTest', 'Config', 'DeepSeek.key'),
    path.resolve(process.cwd(), '..', '..', 'StarChat', 'Bin', 'UnitTest', 'config', 'DeepSeek.key'),
    'C:\\X\\StarChat\\Bin\\UnitTest\\config\\DeepSeek.key',
  ];
  return candidates.filter((value): value is string => typeof value === 'string' && value.length > 0);
}

function resolveApiKey(): string | undefined {
  for (const candidate of keyCandidates()) {
    try {
      if (candidate.startsWith('sk-')) return candidate.trim();
      const stat = fs.statSync(candidate);
      if (!stat.isFile()) continue;
      const text = fs.readFileSync(candidate, 'utf8').trim();
      if (text.startsWith('sk-')) return text;
    } catch {
      // 忽略不存在的候选路径
    }
  }
  return undefined;
}

const apiKey = resolveApiKey();
const enabled = !DISABLED && !!apiKey;

const BASE_URL = 'https://api.deepseek.com';
const MODEL = 'deepseek-flash';

interface ChatResult {
  text: string;
  usage?: NormalizedUsage;
  toolCalls: Array<{ id: string; name: string; input: object }>;
}

async function runChat(body: Record<string, unknown>, signal?: AbortSignal): Promise<ChatResult> {
  const handle = await openChatStream({
    baseUrl: BASE_URL,
    chatPath: '/chat/completions',
    apiKey,
    body,
    signal,
    connectTimeoutMs: 30_000,
    idleTimeoutMs: 60_000,
  });
  const accumulator = new StreamAccumulator();
  for await (const data of handle.events) {
    if (data === '[DONE]') break;
    accumulator.handleData(data);
  }
  const result = accumulator.finish();
  return { text: result.text, usage: result.usage, toolCalls: result.toolCalls };
}

describe.skipIf(!enabled)('DeepSeek 官方集成', () => {
  it('拉取模型列表并包含 deepseek-flash', async () => {
    const models = await discoverModels({
      vendor: 'deepseek',
      baseUrl: BASE_URL,
      modelsPath: '/models',
      apiKey,
    });
    const ids = models.map((model) => model.id);
    expect(ids).toContain('deepseek-flash');
    expect(ids.every((id) => typeof id === 'string' && id.length > 0)).toBe(true);
  });

  it(
    '非思考模式流式对话返回正文与真实用量',
    async () => {
      const result = await runChat({
        model: MODEL,
        messages: [{ role: 'user', content: '只回答两个字的问候语' }],
        stream: true,
        stream_options: { include_usage: true },
        thinking: { type: 'disabled' },
        max_tokens: 32,
      });
      expect(result.text.trim().length).toBeGreaterThan(0);
      expect(result.usage?.prompt).toBeGreaterThan(0);
      expect(result.usage?.completion).toBeGreaterThan(0);
      expect(result.usage?.cacheHit).toBeGreaterThanOrEqual(0);
      expect(result.usage?.cacheMiss).toBeGreaterThan(0);
      expect(result.toolCalls).toHaveLength(0);
    },
    120_000
  );

  it(
    '推理档位 low 时思考开启并返回正文与思考内容',
    async () => {
      const result = await runChat({
        model: MODEL,
        messages: [{ role: 'user', content: '只回答两个字：你好' }],
        stream: true,
        stream_options: { include_usage: true },
        thinking: { type: 'enabled' },
        reasoning_effort: 'low',
        max_tokens: 64,
      });
      expect(result.text.trim().length).toBeGreaterThan(0);
      expect(result.usage?.completion).toBeGreaterThan(0);
    },
    120_000
  );

  it(
    '联网工具声明后由服务端搜索并返回正文',
    async () => {
      const result = await runChat({
        model: MODEL,
        messages: [{ role: 'user', content: '用一句话说明当前有什么值得关注的科技新闻，并给出引用。' }],
        tools: [{ type: 'deepseek_web_search', name: 'deepseek_web_search' }],
        tool_choice: 'auto',
        stream: true,
        stream_options: { include_usage: true },
        thinking: { type: 'disabled' },
        max_tokens: 256,
      });
      expect(result.text.trim().length).toBeGreaterThan(0);
      expect(result.usage?.prompt).toBeGreaterThan(0);
    },
    120_000
  );

  it(
    '工具调用参数可被完整解析',
    async () => {
      const result = await runChat({
        model: MODEL,
        messages: [{ role: 'user', content: '北京今天天气怎么样？请调用 get_weather 工具查询。' }],
        tools: [
          {
            type: 'function',
            function: {
              name: 'get_weather',
              description: '查询城市天气',
              parameters: {
                type: 'object',
                properties: { city: { type: 'string', description: '城市名' } },
                required: ['city'],
              },
            },
          },
        ],
        tool_choice: 'auto',
        stream: true,
        stream_options: { include_usage: true },
        thinking: { type: 'disabled' },
        max_tokens: 128,
      });
      expect(result.toolCalls.length).toBeGreaterThan(0);
      const call = result.toolCalls[0];
      expect(call.name).toBe('get_weather');
      expect(call.id.length).toBeGreaterThan(0);
      expect(call.input).toHaveProperty('city');
    },
    120_000
  );

  it('无效密钥被分类为认证错误', async () => {
    await expect(
      openChatStream({
        baseUrl: BASE_URL,
        chatPath: '/chat/completions',
        apiKey: 'sk-invalid-key-for-testing-000000',
        body: { model: MODEL, messages: [{ role: 'user', content: 'hi' }], stream: true },
        connectTimeoutMs: 30_000,
      })
    ).rejects.toMatchObject({ status: 401 });
  });
});

if (!enabled) {
  describe('DeepSeek 官方集成（跳过）', () => {
    it('未配置密钥或已关闭集成测试', () => {
      expect(true).toBe(true);
    });
  });
}

// 避免未使用告警：保留 os 引用以便将来记录运行环境
void os.platform();
