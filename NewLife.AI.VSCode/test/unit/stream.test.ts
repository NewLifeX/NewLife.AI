import { describe, it, expect } from 'vitest';
import { SseDecoder } from '../../src/providers/openai-compatible/sse';
import { StreamAccumulator, ProtocolError, ToolArgumentError } from '../../src/providers/openai-compatible/stream';
import { normalizeUsage } from '../../src/providers/openai-compatible/usage';

const encoder = new TextEncoder();

describe('SseDecoder', () => {
  it('解析单个完整事件', () => {
    const decoder = new SseDecoder();
    const events = decoder.push(encoder.encode('data: {"a":1}\n\n'));
    expect(events).toEqual(['{"a":1}']);
  });

  it('处理分片、CRLF 与心跳注释', () => {
    const decoder = new SseDecoder();
    const events: string[] = [];
    const chunks = [
      ': ping\r\n\r\nda',
      'ta: {"x":',
      '1}\r\n\r\ndata: [DONE]\r\n\r\n',
    ];
    for (const chunk of chunks) events.push(...decoder.push(encoder.encode(chunk)));
    expect(events).toEqual(['{"x":1}', '[DONE]']);
  });

  it('多行 data 用换行拼接', () => {
    const decoder = new SseDecoder();
    const events = decoder.push(encoder.encode('data: line1\ndata: line2\n\n'));
    expect(events).toEqual(['line1\nline2']);
  });

  it('UTF-8 字符被拆分到两个字节块时仍能正确解码', () => {
    const decoder = new SseDecoder();
    const bytes = encoder.encode('data: 中文\n\n');
    const cut = 7; // 落在“中”字的字节中间
    const first = decoder.push(bytes.slice(0, cut));
    const second = decoder.push(bytes.slice(cut));
    expect(first).toEqual([]);
    expect(second).toEqual(['中文']);
  });

  it('最后一行没有空行结尾时在 end() 输出', () => {
    const decoder = new SseDecoder();
    expect(decoder.push(encoder.encode('data: tail'))).toEqual([]);
    expect(decoder.end()).toEqual(['tail']);
  });
});

describe('normalizeUsage', () => {
  it('识别 DeepSeek 的缓存字段', () => {
    const usage = normalizeUsage({
      prompt_tokens: 100,
      prompt_cache_hit_tokens: 80,
      prompt_cache_miss_tokens: 20,
      completion_tokens: 30,
      completion_tokens_details: { reasoning_tokens: 10 },
    });
    expect(usage).toEqual({ prompt: 100, cacheHit: 80, cacheMiss: 20, completion: 30, reasoning: 10 });
  });

  it('识别 OpenAI 的 cached_tokens 并计算未命中', () => {
    const usage = normalizeUsage({
      prompt_tokens: 100,
      prompt_tokens_details: { cached_tokens: 60 },
      completion_tokens: 30,
    });
    expect(usage).toEqual({ prompt: 100, cacheHit: 60, cacheMiss: 40, completion: 30 });
  });

  it('无用量时返回 undefined，不补零', () => {
    expect(normalizeUsage(undefined)).toBeUndefined();
    expect(normalizeUsage({})).toBeUndefined();
  });
});

describe('StreamAccumulator', () => {
  it('累积正文并读取末块的 usage', () => {
    const accumulator = new StreamAccumulator();
    accumulator.handleData(JSON.stringify({ choices: [{ delta: { content: '你' } }] }));
    accumulator.handleData(JSON.stringify({ choices: [{ delta: { content: '好' } }] }));
    accumulator.handleData(
      JSON.stringify({
        choices: [],
        usage: { prompt_tokens: 10, completion_tokens: 2 },
      })
    );
    const result = accumulator.finish();
    expect(result.text).toBe('你好');
    expect(result.usage).toEqual({ prompt: 10, completion: 2 });
    expect(accumulator.getUsage()).toEqual({ prompt: 10, completion: 2 });
  });

  it('按 index 累积工具调用分片', () => {
    const accumulator = new StreamAccumulator();
    accumulator.handleData(
      JSON.stringify({
        choices: [
          {
            delta: {
              tool_calls: [
                { index: 0, id: 'call_a', function: { name: 'get_weather', arguments: '{"ci' } },
                { index: 1, id: 'call_b', function: { name: 'get_time', arguments: '' } },
              ],
            },
          },
        ],
      })
    );
    accumulator.handleData(
      JSON.stringify({
        choices: [{ delta: { tool_calls: [{ index: 0, function: { arguments: 'ty":"北京"}' } }, { index: 1, function: { arguments: '{}' } }] } }],
      })
    );
    const result = accumulator.finish();
    expect(result.toolCalls).toHaveLength(2);
    expect(result.toolCalls[0]).toMatchObject({ id: 'call_a', name: 'get_weather', input: { city: '北京' } });
    expect(result.toolCalls[1]).toMatchObject({ id: 'call_b', name: 'get_time', input: {} });
  });

  it('非法工具参数抛错，不静默替换为 {}', () => {
    const accumulator = new StreamAccumulator();
    accumulator.handleData(
      JSON.stringify({
        choices: [{ delta: { tool_calls: [{ index: 0, id: 'c1', function: { name: 'bad', arguments: '{"x":' } }] } }],
      })
    );
    expect(() => accumulator.finish()).toThrow(ToolArgumentError);
  });

  it('工具缺少名称时抛协议错误', () => {
    const accumulator = new StreamAccumulator();
    accumulator.handleData(JSON.stringify({ choices: [{ delta: { tool_calls: [{ index: 0, id: 'c1', function: { arguments: '{}' } }] } }] }));
    expect(() => accumulator.finish()).toThrow(ProtocolError);
  });

  it('无法解析的数据块抛协议错误', () => {
    const accumulator = new StreamAccumulator();
    expect(() => accumulator.handleData('not-json')).toThrow(ProtocolError);
  });

  it('流中的 error 对象被识别', () => {
    const accumulator = new StreamAccumulator();
    expect(() => accumulator.handleData(JSON.stringify({ error: { message: 'quota exceeded' } }))).toThrow('quota exceeded');
  });

  it('记录 finish_reason 与思维链增量', () => {
    const accumulator = new StreamAccumulator();
    accumulator.handleData(JSON.stringify({ choices: [{ delta: { reasoning_content: '思考中' } }] }));
    accumulator.handleData(JSON.stringify({ choices: [{ delta: { content: '答' }, finish_reason: 'stop' }] }));
    const result = accumulator.finish();
    expect(result.reasoning).toBe('思考中');
    expect(result.finishReason).toBe('stop');
  });
});
