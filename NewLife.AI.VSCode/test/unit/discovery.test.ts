import { describe, it, expect } from 'vitest';
import { isChatModel, normalizeModelsPayload } from '../../src/providers/discovery';

describe('normalizeModelsPayload', () => {
  it('识别 OpenAI 的 data 数组', () => {
    const models = normalizeModelsPayload({
      object: 'list',
      data: [
        { id: 'deepseek-v4-pro', object: 'model', owned_by: 'deepseek' },
        { id: 'deepseek-flash', object: 'model' },
      ],
    });
    expect(models.map((model) => model.id)).toEqual(['deepseek-v4-pro', 'deepseek-flash']);
  });

  it('识别裸数组和 Ollama 形状', () => {
    expect(normalizeModelsPayload([{ id: 'a' }, { id: 'b' }])).toHaveLength(2);
    expect(
      normalizeModelsPayload({
        models: [{ name: 'qwen3:8b', model: 'qwen3:8b' }, { name: 'llama3.3' }],
      })
    ).toEqual([{ id: 'qwen3:8b' }, { id: 'llama3.3' }]);
  });

  it('去重并忽略无 id 的条目', () => {
    const models = normalizeModelsPayload([{ id: 'a' }, { id: 'a' }, {}, { foo: 'bar' }]);
    expect(models).toEqual([{ id: 'a' }]);
  });

  it('转换 OpenRouter 的每 token 美元价格为每百万 token', () => {
    const models = normalizeModelsPayload({
      data: [
        {
          id: 'openai/gpt-x',
          context_length: 128000,
          top_provider: { context_length: 128000, max_completion_tokens: 8192 },
          pricing: { prompt: '0.000003', completion: '0.000015', input_cache_read: '0.0000003' },
          architecture: { input_modalities: ['text', 'image'] },
          supported_parameters: ['tools', 'temperature'],
        },
      ],
    });
    expect(models[0]).toMatchObject({
      id: 'openai/gpt-x',
      contextWindow: 128000,
      maxOutputTokens: 8192,
      imageInput: true,
      toolCalling: true,
    });
    expect(models[0].pricing).toMatchObject({
      currency: 'USD',
      perTokens: 1_000_000,
      cacheMissInput: 3,
      output: 15,
      cacheHitInput: 0.3,
      source: 'provider',
    });
  });

  it('没有元数据时不猜测能力', () => {
    const models = normalizeModelsPayload({ data: [{ id: 'mystery' }] });
    expect(models[0].contextWindow).toBeUndefined();
    expect(models[0].imageInput).toBeUndefined();
    expect(models[0].toolCalling).toBeUndefined();
    expect(models[0].pricing).toBeUndefined();
  });

  it('无 data 字段时返回空数组', () => {
    expect(normalizeModelsPayload({ object: 'list' })).toEqual([]);
    expect(normalizeModelsPayload(null)).toEqual([]);
  });

  it('识别 NewLife 网关的 context_length 与 support_* 能力', () => {
    const models = normalizeModelsPayload({
      object: 'list',
      data: [
        {
          id: 'qwen3-max',
          name: 'Qwen3 Max',
          context_length: 1_048_576,
          support_thinking: true,
          support_function: true,
          support_vision: false,
        },
        { id: 'text-only', support_function: false },
      ],
    });
    const [qwen, textOnly] = models;
    expect(qwen.id).toBe('qwen3-max');
    expect(qwen.contextWindow).toBe(1_048_576);
    expect(qwen.toolCalling).toBe(true);
    expect(qwen.imageInput).toBe(false);
    // support_* 显式为 false 时如实反映，不猜测
    expect(textOnly.toolCalling).toBe(false);
  });

  it('按 pricing_mode 标记模型形态，文本过滤只保留对话模型', () => {
    const payload = {
      object: 'list',
      data: [
        { id: 'chat-a', pricing_mode: 'Token', context_length: 131_072 },
        { id: 'tts-a', pricing_mode: 'Speech' },
        { id: 'embed-a', pricing_mode: 'Embedding' },
        { id: 'image-a', pricing_mode: 'Image' },
        { id: 'legacy' },
      ],
    };
    const models = normalizeModelsPayload(payload);
    expect(models.map((model) => [model.id, model.kind])).toEqual([
      ['chat-a', 'chat'],
      ['tts-a', 'audio'],
      ['embed-a', 'embedding'],
      ['image-a', 'image'],
      ['legacy', undefined],
    ]);
    // 未知形态保留，避免误伤不返回 pricing_mode 的服务商
    const text = discoverModelsTextOnly(payload);
    expect(text.map((model) => model.id)).toEqual(['chat-a', 'legacy']);
  });
});

/** 与 discoverModels({ textOnly: true }) 相同的过滤规则，直接喂 payload */
function discoverModelsTextOnly(payload: unknown) {
  return normalizeModelsPayload(payload).filter(isChatModel);
}
