import { describe, it, expect } from 'vitest';
import { convertAnthropicTools, convertToAnthropicMessages } from '../../src/providers/anthropic/messages';
import { AnthropicAccumulator } from '../../src/providers/anthropic/stream';
import { convertGeminiTools, convertToGeminiContents, sanitizeSchema } from '../../src/providers/gemini/messages';
import { GeminiAccumulator } from '../../src/providers/gemini/stream';
import { ProtocolError, ToolArgumentError } from '../../src/providers/openai-compatible/stream';

const ROLE_USER = 1;
const ROLE_ASSISTANT = 2;

describe('Anthropic 请求转换', () => {
  it('system 提升为顶层字段，工具结果包成 user 消息', () => {
    const request = convertToAnthropicMessages([
      { role: 'system', content: ['be brief'] },
      { role: ROLE_USER, content: ['hi'] },
      { role: ROLE_ASSISTANT, content: [{ callId: 'toolu_1', name: 'get', input: { a: 1 } }] },
      { role: ROLE_USER, content: [{ callId: 'toolu_1', content: [{ value: 'ok' }] }] },
    ]);
    expect(request.system).toBe('be brief');
    expect(request.messages[0]).toEqual({ role: 'user', content: [{ type: 'text', text: 'hi' }] });
    expect(request.messages[1]).toEqual({
      role: 'assistant',
      content: [{ type: 'tool_use', id: 'toolu_1', name: 'get', input: { a: 1 } }],
    });
    expect(request.messages[2]).toEqual({
      role: 'user',
      content: [{ type: 'tool_result', tool_use_id: 'toolu_1', content: 'ok' }],
    });
  });

  it('工具定义用 input_schema', () => {
    expect(convertAnthropicTools([{ name: 'get', description: 'd', inputSchema: { type: 'object' } }])).toEqual([
      { name: 'get', description: 'd', input_schema: { type: 'object' } },
    ]);
  });

  it('拿不到思考签名时不回传 thinking 块，历史结构保持合法', () => {
    const request = convertToAnthropicMessages(
      [
        { role: ROLE_USER, content: ['hi'] },
        { role: ROLE_ASSISTANT, content: ['先查天气', { callId: 'toolu_1', name: 'get', input: { a: 1 } }] },
        { role: ROLE_USER, content: [{ callId: 'toolu_1', content: [{ value: 'ok' }] }] },
      ],
      () => '上一轮的思考'
    );
    expect(request.messages[1]).toEqual({
      role: 'assistant',
      content: [
        { type: 'text', text: '先查天气' },
        { type: 'tool_use', id: 'toolu_1', name: 'get', input: { a: 1 } },
      ],
    });
  });
});

describe('Anthropic 流累积', () => {
  it('累积正文、思考与工具参数，并折算缓存用量', () => {
    const accumulator = new AnthropicAccumulator();
    let text = '';
    const push = (event: unknown) => {
      const delta = accumulator.handlePayload(event);
      if (delta?.text) text += delta.text;
    };
    push({
      type: 'message_start',
      message: { usage: { input_tokens: 10, cache_read_input_tokens: 40, cache_creation_input_tokens: 2 } },
    });
    push({ type: 'content_block_start', index: 0, content_block: { type: 'thinking' } });
    push({ type: 'content_block_delta', index: 0, delta: { type: 'thinking_delta', thinking: '想一想' } });
    push({ type: 'content_block_start', index: 1, content_block: { type: 'text' } });
    push({ type: 'content_block_delta', index: 1, delta: { type: 'text_delta', text: '你好' } });
    push({ type: 'content_block_start', index: 2, content_block: { type: 'tool_use', id: 'toolu_1', name: 'get' } });
    push({ type: 'content_block_delta', index: 2, delta: { type: 'input_json_delta', partial_json: '{"a":' } });
    push({ type: 'content_block_delta', index: 2, delta: { type: 'input_json_delta', partial_json: '1}' } });
    push({ type: 'message_delta', delta: { stop_reason: 'tool_use' }, usage: { output_tokens: 7 } });
    push({ type: 'message_stop' });

    const result = accumulator.finish();
    expect(text).toBe('你好');
    expect(result.text).toBe('你好');
    expect(result.reasoning).toBe('想一想');
    expect(result.finishReason).toBe('tool_use');
    expect(result.toolCalls).toEqual([{ id: 'toolu_1', name: 'get', arguments: '{"a":1}', input: { a: 1 } }]);
    expect(result.usage).toEqual({ prompt: 52, completion: 7, cacheHit: 40, cacheMiss: 12 });
    expect(accumulator.isDone()).toBe(true);
  });

  it('流内 error 事件转为协议错误', () => {
    const accumulator = new AnthropicAccumulator();
    expect(() => accumulator.handlePayload({ type: 'error', error: { type: 'invalid_request_error', message: 'bad' } })).toThrow(
      ProtocolError
    );
  });

  it('工具参数非法时抛错', () => {
    const accumulator = new AnthropicAccumulator();
    accumulator.handlePayload({ type: 'content_block_start', index: 0, content_block: { type: 'tool_use', id: 't', name: 'bad' } });
    accumulator.handlePayload({ type: 'content_block_delta', index: 0, delta: { type: 'input_json_delta', partial_json: '{oops' } });
    expect(() => accumulator.finish()).toThrow(ToolArgumentError);
  });
});

describe('Gemini 请求转换', () => {
  it('角色映射为 user/model，系统提示进 systemInstruction', () => {
    const request = convertToGeminiContents([
      { role: 'system', content: ['be brief'] },
      { role: ROLE_USER, content: ['hi'] },
      { role: ROLE_ASSISTANT, content: [{ callId: 'c1', name: 'get', input: { a: 1 } }] },
      { role: ROLE_USER, content: [{ callId: 'c1', content: [{ value: 'ok' }] }] },
    ]);
    expect(request.systemInstruction).toEqual({ parts: [{ text: 'be brief' }] });
    expect(request.contents[0]).toEqual({ role: 'user', parts: [{ text: 'hi' }] });
    expect(request.contents[1]).toEqual({ role: 'model', parts: [{ functionCall: { name: 'get', args: { a: 1 } } }] });
    expect(request.contents[2]).toEqual({
      role: 'user',
      parts: [{ functionResponse: { name: 'get', response: { content: 'ok' } } }],
    });
  });

  it('工具声明剔除 additionalProperties', () => {
    const tools = convertGeminiTools([
      {
        name: 'get',
        description: 'd',
        inputSchema: { type: 'object', additionalProperties: false, properties: { a: { type: 'string', additionalProperties: false } } },
      },
    ]);
    expect(tools).toEqual([
      { functionDeclarations: [{ name: 'get', description: 'd', parameters: { type: 'object', properties: { a: { type: 'string' } } } }] },
    ]);
    expect(sanitizeSchema({ $schema: 'x', type: 'object' })).toEqual({ type: 'object' });
  });

  it('剔除 oneOf/anyOf/allOf 与注解键，保留可表达的约束', () => {
    expect(
      sanitizeSchema({
        type: 'object',
        properties: {
          a: { oneOf: [{ type: 'string' }, { type: 'number' }], default: 'x' },
          b: { anyOf: [{ type: 'boolean', enum: [true, false] }] },
          c: { allOf: [{ type: 'integer', minimum: 1 }, { maximum: 9 }], examples: [3] },
        },
      })
    ).toEqual({
      type: 'object',
      properties: {
        a: { type: 'string' },
        b: { type: 'boolean', enum: [true, false] },
        c: { type: 'integer', minimum: 1 },
      },
    });
  });

  it('拿不到 thoughtSignature 时不回传思考 part', () => {
    const request = convertToGeminiContents(
      [
        { role: ROLE_USER, content: ['hi'] },
        { role: ROLE_ASSISTANT, content: ['先查', { callId: 'c1', name: 'get', input: { a: 1 } }] },
        { role: ROLE_USER, content: [{ callId: 'c1', content: [{ value: 'ok' }] }] },
      ],
      () => '上一轮的思考'
    );
    expect(request.contents[1]).toEqual({
      role: 'model',
      parts: [{ text: '先查' }, { functionCall: { name: 'get', args: { a: 1 } } }],
    });
  });
});

describe('Gemini 流累积', () => {
  it('分块累积正文、思考与工具调用，读取 usageMetadata', () => {
    const accumulator = new GeminiAccumulator();
    let text = '';
    const push = (payload: unknown) => {
      const delta = accumulator.handlePayload(payload);
      if (delta?.text) text += delta.text;
    };
    push({ candidates: [{ content: { parts: [{ text: '想一下', thought: true }] } }] });
    push({ candidates: [{ content: { parts: [{ text: '你好' }] } }] });
    push({ candidates: [{ content: { parts: [{ text: '世界' }] }, finishReason: 'STOP' }] });
    push({
      candidates: [{ content: { parts: [{ functionCall: { name: 'get', args: { a: 1 } } }] }, finishReason: 'STOP' }],
      usageMetadata: { promptTokenCount: 50, candidatesTokenCount: 12, thoughtsTokenCount: 3, cachedContentTokenCount: 10 },
    });

    const result = accumulator.finish();
    expect(text).toBe('你好世界');
    expect(result.text).toBe('你好世界');
    expect(result.reasoning).toBe('想一下');
    expect(result.finishReason).toBe('STOP');
    expect(result.toolCalls).toEqual([{ id: 'call_0', name: 'get', arguments: '{"a":1}', input: { a: 1 } }]);
    expect(result.usage).toEqual({ prompt: 50, completion: 12, reasoning: 3, cacheHit: 10, cacheMiss: 40 });
  });

  it('错误块转为协议错误', () => {
    const accumulator = new GeminiAccumulator();
    expect(() => accumulator.handlePayload({ error: { message: 'quota' } })).toThrow(ProtocolError);
  });
});
