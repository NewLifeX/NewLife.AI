import { describe, it, expect } from 'vitest';
import {
  convertResponsesTools,
  convertToResponsesInput,
  type ResponsesFunctionCallItem,
  type ResponsesFunctionResultItem,
  type ResponsesMessageItem,
} from '../../src/providers/responses/messages';
import { ResponsesAccumulator } from '../../src/providers/responses/stream';
import { ProtocolError, ToolArgumentError } from '../../src/providers/openai-compatible/stream';
import { classifyError } from '../../src/providers/openai-compatible/errors';
import { HttpError } from '../../src/shared/http';

const ROLE_USER = 1;
const ROLE_ASSISTANT = 2;

const user = { role: ROLE_USER, content: ['你好'] };

describe('Responses 请求转换', () => {
  it('系统提示提升到 instructions，普通消息进 input', () => {
    const request = convertToResponsesInput([{ role: 'system', content: ['be brief'] }, user]);
    expect(request.instructions).toBe('be brief');
    expect(request.input).toEqual([{ type: 'message', role: 'user', content: [{ type: 'input_text', text: '你好' }] }]);
  });

  it('工具调用与工具结果保持配对且紧随其后', () => {
    const assistant = {
      role: ROLE_ASSISTANT,
      content: [{ callId: 'call_1', name: 'get_weather', input: { city: 'sz' } }],
    };
    const toolResult = {
      role: ROLE_USER,
      content: [{ callId: 'call_1', content: [{ value: 'sunny' }] }],
    };
    const request = convertToResponsesInput([user, assistant, toolResult]);
    const call = request.input.find((item) => item.type === 'function_call') as ResponsesFunctionCallItem;
    const output = request.input.find((item) => item.type === 'function_call_output') as ResponsesFunctionResultItem;
    expect(call).toMatchObject({ call_id: 'call_1', name: 'get_weather' });
    expect(output).toMatchObject({ call_id: 'call_1', output: 'sunny' });
    const message = request.input.find((item) => item.type === 'message') as ResponsesMessageItem;
    expect(message.role).toBe('user');
    expect(request.input.indexOf(output)).toBe(request.input.indexOf(call) + 1);
  });

  it('工具定义是扁平结构', () => {
    const tools = convertResponsesTools([
      { name: 'get_weather', description: 'weather', inputSchema: { type: 'object', properties: {} } },
    ]);
    expect(tools).toEqual([
      { type: 'function', name: 'get_weather', description: 'weather', parameters: { type: 'object', properties: {} } },
    ]);
  });
});

describe('Responses 流累积', () => {
  function feed(accumulator: ResponsesAccumulator, events: unknown[]): string {
    let text = '';
    for (const event of events) {
      const delta = accumulator.handlePayload(event);
      if (delta?.text) text += delta.text;
    }
    return text;
  }

  it('累积正文与思考，并读取 response.completed 的用量', () => {
    const accumulator = new ResponsesAccumulator();
    const text = feed(accumulator, [
      { type: 'response.reasoning_text.delta', delta: '先想一下' },
      { type: 'response.output_text.delta', output_index: 0, delta: '你好，' },
      { type: 'response.output_text.delta', output_index: 0, delta: '世界' },
      {
        type: 'response.completed',
        response: {
          status: 'completed',
          usage: {
            input_tokens: 120,
            output_tokens: 30,
            input_tokens_details: { cached_tokens: 20 },
            output_tokens_details: { reasoning_tokens: 5 },
          },
        },
      },
    ]);
    expect(text).toBe('你好，世界');
    const result = accumulator.finish();
    expect(result.text).toBe('你好，世界');
    expect(result.reasoning).toBe('先想一下');
    expect(result.usage).toEqual({ prompt: 120, completion: 30, cacheHit: 20, cacheMiss: 100, reasoning: 5 });
    expect(accumulator.isDone()).toBe(true);
  });

  it('累积工具调用的参数分片', () => {
    const accumulator = new ResponsesAccumulator();
    feed(accumulator, [
      { type: 'response.output_item.added', output_index: 0, item: { type: 'function_call', id: 'fc_1', call_id: 'call_1', name: 'get' } },
      { type: 'response.function_call_arguments.delta', output_index: 0, delta: '{"city":' },
      { type: 'response.function_call_arguments.delta', output_index: 0, delta: '"sz"}' },
      { type: 'response.completed', response: { status: 'completed' } },
    ]);
    expect(accumulator.finish().toolCalls).toEqual([
      { id: 'call_1', name: 'get', arguments: '{"city":"sz"}', input: { city: 'sz' } },
    ]);
  });

  it('流内 error 事件转为协议错误', () => {
    const accumulator = new ResponsesAccumulator();
    expect(() => accumulator.handlePayload({ type: 'error', error: { message: 'No tool output found' } })).toThrow(ProtocolError);
  });

  it('工具参数非法时报错，不静默替换', () => {
    const accumulator = new ResponsesAccumulator();
    feed(accumulator, [
      { type: 'response.output_item.done', output_index: 0, item: { type: 'function_call', call_id: 'c', name: 'bad', arguments: '{oops' } },
    ]);
    expect(() => accumulator.finish()).toThrow(ToolArgumentError);
  });
});

describe('协议不匹配提示', () => {
  it('网关要求 Responses API 时给出切换建议', () => {
    const error = new HttpError(
      'Responses 请求失败',
      400,
      '{"error":{"message":"本站已停用 /v1/chat/completions 接口，请改用 /v1/responses（Responses API）"}}',
      new Headers()
    );
    const info = classifyError(error);
    expect(info.kind).toBe('invalid_request');
    expect(info.userMessage).toContain('OpenAI Responses');
  });
});
