import { describe, it, expect, afterEach } from 'vitest';
import * as http from 'http';
import type { AddressInfo } from 'net';
import { OpenAICompatibleProvider } from '../../src/providers/openai-compatible/provider';
import { LanguageModelChatToolMode, LanguageModelTextPart, LanguageModelToolCallPart, mockState } from '../mocks/vscode';
import { buildProtocolRequest } from '../../src/providers/protocolRequest';

const servers: http.Server[] = [];
const bodies: Array<Record<string, unknown>> = [];

interface MockResponse {
  status?: number;
  contentType?: string;
  body: string;
  headers?: Record<string, string>;
}

type Responder = (body: Record<string, unknown>, index: number) => MockResponse;

const PONG: MockResponse = {
  contentType: 'text/event-stream',
  body:
    'data: {"choices":[{"delta":{"content":"pong"}}]}\n\n' +
    'data: {"choices":[],"usage":{"prompt_tokens":1,"completion_tokens":1}}\n\n' +
    'data: [DONE]\n\n',
};

async function startServer(respond?: Responder): Promise<string> {
  const server = http.createServer((req, res) => {
    let raw = '';
    req.on('data', (chunk: Buffer) => (raw += chunk.toString()));
    req.on('end', () => {
      const body = JSON.parse(raw) as Record<string, unknown>;
      bodies.push(body);
      const response = respond?.(body, bodies.length - 1) ?? PONG;
      res.writeHead(response.status ?? 200, { ...(response.headers ?? {}), 'content-type': response.contentType ?? 'text/event-stream' });
      res.end(response.body);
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
  mockState.configurations = {};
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

const protocolBase = {
  messages: [{ role: 1, content: [new LanguageModelTextPart('ping')] }],
  tools: undefined,
  toolMode: LanguageModelChatToolMode.Auto,
  reasoning: { find: () => undefined, record: () => undefined },
  attachReasoning: false,
} as never;

describe('协议请求构造', () => {
  it('Responses 带 max_output_tokens 与顶层 reasoning_effort', () => {
    const request = buildProtocolRequest({ ...(protocolBase as object), protocol: 'responses', model: resolved as never, reasoningEffort: 'high' } as never);
    expect(request.body.max_output_tokens).toBe(393_216);
    expect(request.body.reasoning_effort).toBe('high');
  });

  it('Anthropic 带 max_tokens 与 thinking 预算，且预算小于 max_tokens', () => {
    const request = buildProtocolRequest({ ...(protocolBase as object), protocol: 'anthropic', model: resolved as never, reasoningEffort: 'high' } as never);
    expect(request.body.max_tokens).toBe(393_216);
    expect(request.body.thinking).toEqual({ type: 'enabled', budget_tokens: 8192 });
  });

  it('Gemini 思考预算不超过输出上限，max 交给模型决定', () => {
    const small = { ...resolved, id: 'gemini-small', maxOutputTokens: 2048 };
    const capped = buildProtocolRequest({ ...(protocolBase as object), protocol: 'gemini', model: small as never, reasoningEffort: 'high' } as never);
    expect(capped.body.generationConfig).toEqual({ maxOutputTokens: 2048, thinkingConfig: { includeThoughts: true, thinkingBudget: 512 } });
    const auto = buildProtocolRequest({ ...(protocolBase as object), protocol: 'gemini', model: small as never, reasoningEffort: 'max' } as never);
    expect((auto.body.generationConfig as Record<string, unknown>).thinkingConfig).toEqual({ includeThoughts: true, thinkingBudget: -1 });
  });

  it('未传思考档位时不写任何思考字段', () => {
    const request = buildProtocolRequest({ ...(protocolBase as object), protocol: 'chat', model: resolved as never } as never);
    expect(request.body.thinking).toBeUndefined();
    expect(request.body.reasoning_effort).toBeUndefined();
  });
});


let currentProtocol = 'chat';

async function setup(
  model: typeof resolved = resolved,
  captured?: { begin?: { sdk?: string; thinkLevel?: string } },
  respond?: Responder,
  testProtocol: 'chat' | 'responses' | 'anthropic' | 'gemini' = 'chat',
  modelId?: string,
  pricing = { catalogCurrency: 'CNY', usdToCny: 7.2 }
) {
  const baseUrl = await startServer(respond);
  const activeModel = (modelId ? { ...model, id: modelId } : model) as typeof resolved;
  currentProtocol = testProtocol;
  const activeRegistry = {
    runtime: async () => ({
      preset: { chatPath: '/chat/completions' },
      baseUrl,
      apiKey: 'sk-test',
      headers: {},
      includeUsage: false,
      allowInsecureHttp: false,
      configured: true,
      protocol: currentProtocol,
      settings: {},
    }),
    resolveSelected: () => [activeModel],
    resolve: () => activeModel,
  };
  const logger = { getLevel: () => 0, debug() {}, info() {}, warn() {}, error() {} };
  const recorder = {
    begin: (_v: string, _m: string, _p: unknown, extra?: { sdk?: string; thinkLevel?: string }) => {
      if (captured) captured.begin = extra;
      return { id: 'test', vendor: 'deepseek', model: 'deepseek-flash', startedAt: Date.now() };
    },
    finish: async () => ({}),
  };
  const createProvider = () =>
    new OpenAICompatibleProvider('deepseek', activeRegistry as never, logger as never, recorder as never, {
      thinkingPart: false,
      jsonDataPart: true,
      dataPart: true,
      chatParticipant: false,
      languageModelProvider: true,
    }, pricing);
  const resolve = async () => {
    const provider = createProvider();
    const info = (await provider.provideLanguageModelChatInformation({ silent: true } as never, token as never))[0];
    return { provider, info };
  };
  const { provider, info } = await resolve();
  return { provider, info, createProvider };
}

const userMessage = { role: 1, content: [new LanguageModelTextPart('ping')] };

describe('DeepSeek 推理档位映射', () => {
  it('模型信息声明 BYOK 与成本档，推理档位进入模型卡片', async () => {
    const { info } = await setup();
    const extended = info as unknown as {
      isBYOK?: boolean;
      priceCategory?: string;
      category?: string;
      pricing?: string;
      inputCost?: number;
      infoText?: unknown;
      configurationSchema?: { properties: { reasoningEffort?: { group?: string; enum?: string[] } } };
    };
    expect(extended.isBYOK).toBe(true);
    expect(extended.priceCategory).toBe('medium');
    expect(extended.infoText).toEqual(expect.objectContaining({ 'newlife-ai': expect.any(String) }));
    if (extended.category !== undefined) expect(['lightweight', 'versatile', 'powerful']).toContain(extended.category);    expect(extended.configurationSchema?.properties.reasoningEffort?.group).toBe('navigation');
    expect(extended.configurationSchema?.properties.reasoningEffort?.enum).toEqual(['none', 'low', 'high', 'max']);
  });

  it("有价格时按汇率换算成本表并给出价格文案", async () => {
    const priced = {
      ...resolved,
      pricing: { currency: "CNY", perTokens: 1_000_000, cacheHitInput: 0.5, cacheMissInput: 2, output: 8 },
    };
    const { info } = await setup(priced as typeof resolved, undefined, undefined, "chat", undefined, {
      catalogCurrency: "CNY",
      usdToCny: 7.2,
    });
    const extended = info as unknown as { pricing?: string; inputCost?: number; outputCost?: number; priceCategory?: string; category?: string };
    expect(extended.pricing).toBe("¥2/1M");
    expect(extended.inputCost).toBeCloseTo(2 / 7.2, 4);
    expect(extended.outputCost).toBeCloseTo(8 / 7.2, 4);
    // 每百万输入 2 元（约 0.28 美元）、输出 8 元（约 1.1 美元）→ 平均约 0.69 美元，低档成本
    expect(extended.priceCategory).toBe('low');
    expect(extended.category).toBe('versatile');
  });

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
        toolMode: LanguageModelChatToolMode.Required,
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

describe('DeepSeek 联网工具', () => {
  it('开启网页搜索时声明服务端工具、强制 auto 并关闭思考', async () => {
    mockState.configurations.deepseekWebSearch = true;
    const { provider, info } = await setup();
    await provider.provideLanguageModelChatResponse(
      info as never,
      [userMessage] as never,
      { modelConfiguration: { reasoningEffort: 'high' } } as never,
      { report() {} } as never,
      token as never
    );
    const body = bodies.at(-1)!;
    expect(body.tools).toEqual([{ type: 'deepseek_web_search', name: 'deepseek_web_search' }]);
    expect(body.tool_choice).toBe('auto');
    expect(body.thinking).toEqual({ type: 'disabled' });
    provider.dispose();
  });

  it('同时开启搜索与抓取时保留宿主工具，且必选工具模式被改为 auto', async () => {
    mockState.configurations.deepseekWebSearch = true;
    mockState.configurations.deepseekWebFetch = true;
    const { provider, info } = await setup();
    const tools = [{ name: 'get_weather', description: 'weather', inputSchema: { type: 'object', properties: {} } }];
    await provider.provideLanguageModelChatResponse(
      info as never,
      [userMessage] as never,
      { toolMode: 1, tools } as never,
      { report() {} } as never,
      token as never
    );
    const body = bodies.at(-1)!;
    expect((body.tools as Array<{ type: string }>).map((tool) => tool.type)).toEqual([
      'deepseek_web_search',
      'deepseek_read_url',
      'function',
    ]);
    expect(body.tool_choice).toBe('auto');
    // 客户端工具与联网搜索同时声明时，DeepSeek 要求必须处于思考模式
    expect(body.thinking).toEqual({ type: 'enabled' });
    provider.dispose();
  });

  it('联网搜索与宿主工具并存时为助手历史补齐 reasoning_content', async () => {
    mockState.configurations.deepseekWebSearch = true;
    const { provider, info } = await setup();
    const tools = [{ name: 'get_weather', description: 'weather', inputSchema: { type: 'object', properties: {} } }];
    const history = [
      { role: 1, content: [new LanguageModelTextPart('查天气')] },
      { role: 2, content: [new LanguageModelToolCallPart('call_1', 'get_weather', { city: '北京' })] },
      { role: 1, content: [{ callId: 'call_1', content: [{ value: '晴' }] }] },
    ];
    await provider.provideLanguageModelChatResponse(
      info as never,
      history as never,
      { tools } as never,
      { report() {} } as never,
      token as never
    );

    const body = bodies.at(-1)!;
    expect(body.thinking).toEqual({ type: 'enabled' });
    const messages = body.messages as Array<Record<string, unknown>>;
    const assistant = messages.find((message) => message.role === 'assistant');
    expect(assistant?.reasoning_content).toBe('');
    provider.dispose();
  });

  it('非 deepseek-flash 模型即使开关打开也不声明联网工具', async () => {
    mockState.configurations.deepseekWebSearch = true;
    const { provider, info } = await setup({ ...resolved, id: 'deepseek-reasoner' });
    await provider.provideLanguageModelChatResponse(
      info as never,
      [userMessage] as never,
      {} as never,
      { report() {} } as never,
      token as never
    );
    expect(bodies.at(-1)?.tools).toBeUndefined();
    provider.dispose();
  });
});

describe('DeepSeek 思考内容回传', () => {
  const tools = [{ name: 'get_weather', description: 'weather', inputSchema: { type: 'object', properties: {} } }];

  it('带工具请求为无思考记录的助手历史补齐空串', async () => {
    const { provider, info } = await setup();
    const history = [
      { role: 1, content: [new LanguageModelTextPart('查天气')] },
      { role: 2, content: [new LanguageModelToolCallPart('call_1', 'get_weather', { city: '北京' })] },
      { role: 1, content: [{ callId: 'call_1', content: [{ value: '晴' }] }] },
    ];
    await provider.provideLanguageModelChatResponse(
      info as never,
      history as never,
      { tools } as never,
      { report() {} } as never,
      token as never
    );

    const messages = bodies.at(-1)!.messages as Array<Record<string, unknown>>;
    const assistant = messages.find((message) => message.role === 'assistant');
    expect(assistant?.reasoning_content).toBe('');
    provider.dispose();
  });

  it('流式返回的思考内容在下一轮工具请求中回传', async () => {
    const respond: Responder = (_body, index) =>
      index === 0
        ? {
            body:
              'data: {"choices":[{"delta":{"reasoning_content":"先查天气"}}]}\n\n' +
              'data: {"choices":[{"delta":{"tool_calls":[{"index":0,"id":"call_9","function":{"name":"get_weather","arguments":"{}"}}]}}]}\n\n' +
              'data: [DONE]\n\n',
          }
        : PONG;
    const { provider, info } = await setup(resolved, undefined, respond);
    await provider.provideLanguageModelChatResponse(
      info as never,
      [{ role: 1, content: [new LanguageModelTextPart('查天气')] }] as never,
      { tools } as never,
      { report() {} } as never,
      token as never
    );
    await provider.provideLanguageModelChatResponse(
      info as never,
      [
        { role: 1, content: [new LanguageModelTextPart('查天气')] },
        { role: 2, content: [new LanguageModelToolCallPart('call_9', 'get_weather', {})] },
        { role: 1, content: [{ callId: 'call_9', content: [{ value: '晴' }] }] },
      ] as never,
      { tools } as never,
      { report() {} } as never,
      token as never
    );

    const messages = bodies[1].messages as Array<Record<string, unknown>>;
    const assistant = messages.find((message) => message.role === 'assistant');
    expect(assistant?.reasoning_content).toBe('先查天气');
    provider.dispose();
  });

  it('reasoning_content 回传错误不会被误判为 thinking 参数不支持', async () => {
    const respond: Responder = () => ({
      status: 400,
      contentType: 'application/json',
      body: JSON.stringify({
        error: { message: 'The `reasoning_content` in the thinking mode must be passed back to the API.' },
      }),
    });
    const { provider, info } = await setup(resolved, undefined, respond);
    await expect(
      provider.provideLanguageModelChatResponse(
        info as never,
        [{ role: 1, content: [new LanguageModelTextPart('ping')] }] as never,
        { tools } as never,
        { report() {} } as never,
        token as never
      )
    ).rejects.toThrow('reasoning_content');

    expect(bodies).toHaveLength(1);
    expect(bodies[0].thinking).toEqual({ type: 'disabled' });
    provider.dispose();
  });
});

describe('用量回传给宿主', () => {
  async function run(respond?: Responder): Promise<Array<{ mimeType: string; data: Uint8Array }>> {
    const base = await setup(resolved, undefined, respond);
    const parts: Array<{ mimeType: string; data: Uint8Array }> = [];
    await base.provider.provideLanguageModelChatResponse(
      base.info as never,
      [userMessage] as never,
      {} as never,
      { report: (part: { mimeType?: string; data?: Uint8Array }) => parts.push(part as never) } as never,
      token as never
    );
    base.provider.dispose();
    return parts;
  }

  function decode(parts: Array<{ mimeType: string; data: Uint8Array }>): unknown {
    const part = parts.find((item) => item.mimeType === 'usage');
    return part ? JSON.parse(Buffer.from(part.data).toString('utf8')) : undefined;
  }

  it('服务商回传 usage 时按 OpenAI 原始结构上报', async () => {
    const payload = decode(await run());
    expect(payload).toMatchObject({ prompt_tokens: 1, completion_tokens: 1 });
  });

  it('服务商未回传 usage 时用估算值兜底，输出不为 0', async () => {
    const respond: Responder = () => ({
      body: 'data: {"choices":[{"delta":{"content":"这是一段没有 usage 的回答"}}]}\n\ndata: [DONE]\n\n',
    });
    const payload = decode(await run(respond)) as { prompt_tokens: number; completion_tokens: number };
    expect(payload.prompt_tokens).toBeGreaterThan(0);
    // 服务商没给 usage 时，输出部分用本地估算补齐，环的用量才不会停在 0
    expect(payload.completion_tokens).toBeGreaterThan(0);
  });

  it('宿主不支持数据部件时不上报，不影响正文', async () => {
    const parts: Array<{ mimeType: string; data: Uint8Array }> = [];
    const registry = {
      runtime: async () => ({
        preset: { chatPath: '/chat/completions' },
        baseUrl: await startServer(),
        apiKey: 'sk-test',
        headers: {},
        includeUsage: false,
        allowInsecureHttp: false,
        configured: true,
        protocol: 'chat',
        settings: {},
      }),
      resolveSelected: () => [resolved],
      resolve: () => resolved,
    };
    const logger = { getLevel: () => 0, debug() {}, info() {}, warn() {}, error() {} };
    const recorder = { begin: () => ({ id: 'test', startedAt: Date.now() }), finish: async () => ({}) };
    const provider = new OpenAICompatibleProvider(resolved.vendor, registry as never, logger as never, recorder as never, {
      thinkingPart: false,
      jsonDataPart: false,
      dataPart: false,
      chatParticipant: false,
      languageModelProvider: true,
    });
    const info = (await provider.provideLanguageModelChatInformation({ silent: true } as never, token as never))[0];
    await provider.provideLanguageModelChatResponse(
      info as never,
      [userMessage] as never,
      {} as never,
      { report: (part: { mimeType?: string; data?: Uint8Array }) => parts.push(part as never) } as never,
      token as never
    );
    expect(parts.some((item) => item.mimeType === 'usage')).toBe(false);
    provider.dispose();
  });
});

describe('会话线索探测', () => {
  it('无会话字段时 begin 只带思考档位', async () => {
    const captured: { begin?: { sdk?: string; thinkLevel?: string } } = {};
    const { provider, info } = await setup(resolved, captured);
    await provider.provideLanguageModelChatResponse(
      info as never,
      [userMessage] as never,
      { modelConfiguration: { reasoningEffort: 'high' } } as never,
      { report() {} } as never,
      token as never
    );
    expect(captured.begin?.thinkLevel).toBe('high');
    expect(captured.begin?.sdk).toBeUndefined();
    provider.dispose();
  });

  it('运行时存在 sessionId 时作为 sdk 传入', async () => {
    const captured: { begin?: { sdk?: string; thinkLevel?: string } } = {};
    const { provider, info } = await setup(resolved, captured);
    await provider.provideLanguageModelChatResponse(
      info as never,
      [userMessage] as never,
      { modelConfiguration: { reasoningEffort: 'low' }, sessionId: 'sess-123' } as never,
      { report() {} } as never,
      token as never
    );
    expect(captured.begin?.sdk).toBe('sess-123');
    expect(captured.begin?.thinkLevel).toBe('low');
    provider.dispose();
  });
});

describe('新协议的限流重试', () => {
  const ANTHROPIC_SSE: MockResponse = {
    contentType: 'text/event-stream',
    body:
      'data: {"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}\n\n' +
      'data: {"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"pong"}}\n\n' +
      'data: {"type":"message_stop"}\n\n',
  };

  it('Anthropic 未产生输出时按 Retry-After 重试一次', async () => {
    let calls = 0;
    const respond: Responder = () => {
      calls++;
      if (calls === 1) {
        return {
          status: 429,
          contentType: 'application/json',
          body: '{"error":"busy"}',
          headers: { 'retry-after': '1' },
        } as MockResponse;
      }
      return ANTHROPIC_SSE;
    };
    const { provider, info } = await setup(resolved, undefined, respond, 'anthropic');
    await provider.provideLanguageModelChatResponse(
      info as never,
      [userMessage] as never,
      {} as never,
      { report() {} } as never,
      token as never
    );
    provider.dispose();
    expect(calls).toBe(2);
  });
});