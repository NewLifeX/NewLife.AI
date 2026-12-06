import { describe, it, expect, afterEach } from 'vitest';
import * as http from 'http';
import type { AddressInfo } from 'net';
import { OpenAICompatibleProvider } from '../../src/providers/openai-compatible/provider';
import { LanguageModelTextPart } from '../mocks/vscode';

const servers: http.Server[] = [];
const bodies: Array<Record<string, unknown>> = [];

async function startServer(): Promise<string> {
  const server = http.createServer((req, res) => {
    let raw = '';
    req.on('data', (chunk: Buffer) => (raw += chunk.toString()));
    req.on('end', () => {
      bodies.push(JSON.parse(raw) as Record<string, unknown>);
      res.writeHead(200, { 'content-type': 'text/event-stream' });
      res.end(
        'data: {"choices":[{"delta":{"content":"pong"}}]}\n\n' +
          'data: {"choices":[],"usage":{"prompt_tokens":1,"completion_tokens":1}}\n\n' +
          'data: [DONE]\n\n'
      );
    });
  });
  servers.push(server);
  await new Promise<void>((resolve) => server.listen(0, '127.0.0.1', resolve));
  return `http://127.0.0.1:${(server.address() as AddressInfo).port}`;
}

afterEach(async () => {
  for (const server of servers.splice(0)) {
    server.closeAllConnections?.();
    await new Promise<void>((resolve) => server.close(() => resolve()));
  }
  bodies.length = 0;
});

const resolved = {
  vendor: 'deepseek',
  id: 'deepseek-flash',
  name: 'DeepSeek Flash',
  detail: 'DeepSeek 官方',
  family: 'deepseek',
  version: '1',
  maxInputTokens: 655_360,
  maxOutputTokens: 393_216,
  capabilities: { imageInput: true, toolCalling: true },
  thinking: true,
  reasoningEfforts: ['low', 'high', 'max'],
  defaultReasoningEffort: 'none',
  metaSources: {
    name: 'catalog',
    maxInputTokens: 'catalog',
    maxOutputTokens: 'catalog',
    imageInput: 'catalog',
    toolCalling: 'catalog',
    pricing: 'unknown',
  },
  needsConfiguration: false,
};

const token = { isCancellationRequested: false, onCancellationRequested: () => ({ dispose() {} }) };

async function setup() {
  const baseUrl = await startServer();
  const registry = {
    runtime: async () => ({
      preset: { chatPath: '/chat/completions' },
      baseUrl,
      apiKey: 'sk-test',
      headers: {},
      includeUsage: false,
      allowInsecureHttp: false,
      configured: true,
    }),
    resolveSelected: () => [resolved],
    resolve: () => resolved,
  };
  const logger = { getLevel: () => 0, debug() {}, info() {}, warn() {}, error() {} };
  const recorder = {
    begin: () => ({ id: 'test', vendor: 'deepseek', model: 'deepseek-flash', startedAt: Date.now() }),
    finish: async () => ({}),
  };
  const provider = new OpenAICompatibleProvider('deepseek', registry as never, logger as never, recorder as never);
  const info = (await provider.provideLanguageModelChatInformation({ silent: true } as never, token as never))[0];
  return { provider, info };
}

const userMessage = { role: 1, content: [new LanguageModelTextPart('ping')] };

describe('DeepSeek 推理档位映射', () => {
  it('无工具时按 modelConfiguration 开启思考并传 reasoning_effort', async () => {
    const { provider, info } = await setup();
    expect((info as unknown as { configurationSchema: unknown }).configurationSchema).toBeDefined();
    await provider.provideLanguageModelChatResponse(
      info as never,
      [userMessage] as never,
      { modelConfiguration: { reasoningEffort: 'high' } } as never,
      { report() {} } as never,
      token as never
    );
    expect(bodies.at(-1)?.thinking).toEqual({ type: 'enabled' });
    expect(bodies.at(-1)?.reasoning_effort).toBe('high');
    provider.dispose();
  });

  it('工具请求即使选择档位也强制关闭思考', async () => {
    const { provider, info } = await setup();
    const tools = [{ name: 'get_weather', description: 'weather', inputSchema: { type: 'object', properties: {} } }];
    await provider.provideLanguageModelChatResponse(
      info as never,
      [userMessage] as never,
      {
        modelConfiguration: { reasoningEffort: 'max' },
        toolMode: 1,
        tools,
      } as never,
      { report() {} } as never,
      token as never
    );
    expect(bodies.at(-1)?.thinking).toEqual({ type: 'disabled' });
    expect(bodies.at(-1)?.reasoning_effort).toBeUndefined();
    provider.dispose();
  });
});
