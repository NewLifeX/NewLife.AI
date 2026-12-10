import { describe, it, expect } from 'vitest';
import {
  attachReasoningContent,
  convertMessages,
  convertTools,
  ReasoningStore,
} from '../../src/providers/openai-compatible/messages';

const ROLE_USER = 1;
const ROLE_ASSISTANT = 2;

describe('convertMessages', () => {
  it('把纯文本用户与助手消息转换为字符串内容', () => {
    const result = convertMessages([
      { role: ROLE_USER, content: [{ value: '你好' }], name: undefined },
      { role: ROLE_ASSISTANT, content: [{ value: '你好，有什么可以帮你？' }], name: undefined },
    ]);

    expect(result).toEqual([
      { role: 'user', content: '你好' },
      { role: 'assistant', content: '你好，有什么可以帮你？' },
    ]);
  });

  it('把图片片段转换为 data URL', () => {
    const bytes = new Uint8Array([1, 2, 3]);
    const result = convertMessages([
      {
        role: ROLE_USER,
        content: [{ value: '看图' }, { mimeType: 'image/png', data: bytes }],
        name: undefined,
      },
    ]);

    expect(result).toHaveLength(1);
    expect(result[0].role).toBe('user');
    expect(Array.isArray(result[0].content)).toBe(true);
    const parts = result[0].content as Array<{ type: string; text?: string; image_url?: { url: string } }>;
    expect(parts[0]).toEqual({ type: 'text', text: '看图' });
    expect(parts[1].type).toBe('image_url');
    expect(parts[1].image_url?.url).toBe(`data:image/png;base64,${Buffer.from(bytes).toString('base64')}`);
  });

  it('工具调用与工具结果成对，且工具结果排在用户文本之前', () => {
    const result = convertMessages([
      { role: ROLE_USER, content: [{ value: '查一下北京天气' }], name: undefined },
      {
        role: ROLE_ASSISTANT,
        content: [
          { callId: 'call_1', name: 'get_weather', input: { city: '北京' } },
        ],
        name: undefined,
      },
      {
        role: ROLE_USER,
        content: [
          { callId: 'call_1', content: [{ value: '晴，26 度' }] },
          { value: '谢谢' },
        ],
        name: undefined,
      },
    ]);

    expect(result).toHaveLength(4);
    expect(result[1].role).toBe('assistant');
    expect(result[1].tool_calls).toEqual([
      { id: 'call_1', type: 'function', function: { name: 'get_weather', arguments: '{"city":"北京"}' } },
    ]);
    expect(result[2]).toEqual({ role: 'tool', tool_call_id: 'call_1', content: '晴，26 度' });
    expect(result[3]).toEqual({ role: 'user', content: '谢谢' });
  });

  it('工具结果中的图片用占位文字保留，并把图片补到后续用户消息', () => {
    const result = convertMessages([
      {
        role: ROLE_USER,
        content: [
          { callId: 'call_2', content: [{ value: '结果' }, { mimeType: 'image/jpeg', data: new Uint8Array([9]) }] },
        ],
        name: undefined,
      },
    ]);

    expect(result).toHaveLength(2);
    expect(result[0]).toEqual({ role: 'tool', tool_call_id: 'call_2', content: '结果\n[image]' });
    const parts = result[1].content as Array<{ type: string; image_url?: { url: string } }>;
    expect(result[1].role).toBe('user');
    expect(parts[0].type).toBe('image_url');
    expect(parts[0].image_url?.url).toContain('data:image/jpeg;base64,');
  });

  it('忽略无法识别的片段', () => {
    const result = convertMessages([
      { role: ROLE_USER, content: [{ foo: 'bar' } as unknown, { value: '有效文本' }], name: undefined },
    ]);
    expect(result).toEqual([{ role: 'user', content: '有效文本' }]);
  });

  it('空内容的消息被丢弃', () => {
    expect(convertMessages([{ role: ROLE_USER, content: [], name: undefined }])).toEqual([]);
  });
});

describe('attachReasoningContent', () => {
  it('按工具调用 id 回传捕获到的思考内容', () => {
    const store = new ReasoningStore();
    store.record(['call_1'], '', '先查天气再回答');
    const messages = convertMessages([
      { role: ROLE_USER, content: [{ value: '查天气' }], name: undefined },
      {
        role: ROLE_ASSISTANT,
        content: [{ callId: 'call_1', name: 'get_weather', input: { city: '北京' } }],
        name: undefined,
      },
    ]);

    attachReasoningContent(messages, store);

    expect(messages.at(-1)?.reasoning_content).toBe('先查天气再回答');
  });

  it('纯文本助手消息按正文匹配思考内容', () => {
    const store = new ReasoningStore();
    store.record([], '北京晴，26 度', '天气结果已经回来');
    const messages = convertMessages([
      { role: ROLE_ASSISTANT, content: [{ value: '北京晴，26 度' }], name: undefined },
    ]);

    attachReasoningContent(messages, store);

    expect(messages[0].reasoning_content).toBe('天气结果已经回来');
  });

  it('找不到历史思考时用空串占位，且不改动非助手消息', () => {
    const messages = convertMessages([
      { role: ROLE_USER, content: [{ value: '你好' }], name: undefined },
      { role: ROLE_ASSISTANT, content: [{ value: '你好，有什么可以帮你？' }], name: undefined },
    ]);

    attachReasoningContent(messages, new ReasoningStore());

    expect(messages[0]).toEqual({ role: 'user', content: '你好' });
    expect(messages[1].reasoning_content).toBe('');
  });

  it('容量上限按最旧记录淘汰', () => {
    const store = new ReasoningStore(1);
    store.record(['call_1'], '', '第一条');
    store.record(['call_2'], '', '第二条');

    expect(store.find(['call_1'], '')).toBeUndefined();
    expect(store.find(['call_2'], '')).toBe('第二条');
  });
});

describe('convertTools', () => {
  it('转换工具定义并保留 JSON Schema', () => {
    const tools = convertTools([
      {
        name: 'get_weather',
        description: '查询天气',
        inputSchema: { type: 'object', properties: { city: { type: 'string' } }, required: ['city'] },
      },
    ]);

    expect(tools).toEqual([
      {
        type: 'function',
        function: {
          name: 'get_weather',
          description: '查询天气',
          parameters: { type: 'object', properties: { city: { type: 'string' } }, required: ['city'] },
        },
      },
    ]);
  });

  it('缺少参数 schema 时使用空对象 schema', () => {
    const tools = convertTools([{ name: 'ping', description: '' }]);
    expect(tools?.[0].function.parameters).toEqual({ type: 'object', properties: {} });
  });

  it('没有工具时返回 undefined', () => {
    expect(convertTools(undefined)).toBeUndefined();
    expect(convertTools([])).toBeUndefined();
    expect(convertTools([{ description: 'no name' }])).toBeUndefined();
  });
});
