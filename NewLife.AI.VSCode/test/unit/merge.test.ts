import { describe, it, expect } from 'vitest';
import { resolveModel } from '../../src/providers/merge';
import { findCatalogEntry } from '../../src/providers/catalog';

describe('resolveModel', () => {
  it('用户覆盖优先于服务商与目录', () => {
    const model = resolveModel({
      vendor: 'deepseek',
      modelId: 'deepseek-v4-pro',
      providerName: 'DeepSeek 官方',
      override: { maxOutputTokens: 1024, imageInput: true, name: '自定义名' },
      discovered: { id: 'deepseek-v4-pro', contextWindow: 64_000, fetchedAt: 1 },
      catalog: findCatalogEntry('deepseek', 'deepseek-v4-pro'),
    });

    expect(model.name).toBe('自定义名');
    expect(model.maxOutputTokens).toBe(1024);
    expect(model.maxInputTokens).toBe(62_976);
    expect(model.capabilities.imageInput).toBe(true);
    expect(model.metaSources.name).toBe('user');
    expect(model.metaSources.maxInputTokens).toBe('provider');
    expect(model.metaSources.maxOutputTokens).toBe('user');
    expect(model.needsConfiguration).toBe(false);
  });

  it('总上下文扣除输出上限，推理档位来自目录', () => {
    const model = resolveModel({
      vendor: 'deepseek',
      modelId: 'deepseek-v4-pro',
      providerName: 'DeepSeek 官方',
      catalog: findCatalogEntry('deepseek', 'deepseek-v4-pro'),
    });
    expect(model.maxInputTokens).toBe(699_051);
    expect(model.maxOutputTokens).toBe(349_525);
    expect(model.reasoningEfforts).toEqual(['low', 'high', 'max']);
    expect(model.defaultReasoningEffort).toBe('none');
  });

  it('支持图片的模型按输出取余额一半拆分，纯文本按输入两倍于输出', () => {
    const vision = resolveModel({
      vendor: 'deepseek',
      modelId: 'deepseek-flash',
      providerName: 'DeepSeek 官方',
      catalog: findCatalogEntry('deepseek', 'deepseek-flash'),
    });
    expect(vision.capabilities.imageInput).toBe(true);
    expect(vision.maxOutputTokens).toBe(393_216);
    expect(vision.maxInputTokens).toBe(655_360);
    // 环总计 = 输入 + 输出，与官方 1M 上下文一致
    expect(vision.maxInputTokens + vision.maxOutputTokens).toBe(1_048_576);
  });

  it('推理档位来自目录，纯文本按输入两倍于输出', () => {
    const text = resolveModel({
      vendor: 'deepseek',
      modelId: 'deepseek-v4-pro',
      providerName: 'DeepSeek 官方',
      catalog: findCatalogEntry('deepseek', 'deepseek-v4-pro'),
    });
    expect(text.reasoningEfforts).toEqual(['low', 'high', 'max']);
    expect(text.defaultReasoningEffort).toBe('none');
    expect(text.maxInputTokens).toBe(699_051);
    expect(text.maxOutputTokens).toBe(349_525);
  });

  it('未知参数保持未知并标记需要补全', () => {
    const model = resolveModel({
      vendor: 'siliconflow',
      modelId: 'unknown-model',
      providerName: '硅基流动',
    });
    expect(model.maxInputTokens).toBe(0);
    expect(model.maxOutputTokens).toBe(0);
    expect(model.needsConfiguration).toBe(true);
    expect(model.metaSources.maxInputTokens).toBe('unknown');
    expect(model.capabilities.toolCalling).toBe(false);
  });

  it('目录价格按服务商区分', () => {
    const official = resolveModel({
      vendor: 'deepseek',
      modelId: 'deepseek-v4-pro',
      providerName: 'DeepSeek 官方',
      catalog: findCatalogEntry('deepseek', 'deepseek-v4-pro'),
    });
    const aliyun = resolveModel({
      vendor: 'aliyun-bailian',
      modelId: 'deepseek-v4-pro',
      providerName: '阿里云百炼',
      catalog: findCatalogEntry('aliyun-bailian', 'deepseek-v4-pro'),
    });
    expect(official.pricing?.cacheMissInput).toBe(9);
    expect(aliyun.pricing?.cacheMissInput).toBe(12);
    expect(official.detail).toBe('DeepSeek 官方');
    expect(aliyun.detail).toBe('阿里云百炼');
  });

  it('用户价格覆盖最高优先级', () => {
    const model = resolveModel({
      vendor: 'deepseek',
      modelId: 'deepseek-v4-pro',
      providerName: 'DeepSeek 官方',
      pricingOverride: { currency: 'USD', perTokens: 1_000_000, cacheMissInput: 1, output: 2, source: 'user' },
      catalog: findCatalogEntry('deepseek', 'deepseek-v4-pro'),
    });
    expect(model.pricing?.currency).toBe('USD');
    expect(model.metaSources.pricing).toBe('user');
  });

  it('服务商返回的价格优先于内置目录', () => {
    const model = resolveModel({
      vendor: 'openrouter',
      modelId: 'deepseek-v4-pro',
      providerName: 'OpenRouter',
      discovered: {
        id: 'deepseek-v4-pro',
        pricing: { currency: 'USD', perTokens: 1_000_000, cacheMissInput: 3, output: 4, source: 'provider' },
        fetchedAt: 1,
      },
      catalog: findCatalogEntry('deepseek', 'deepseek-v4-pro'),
    });
    expect(model.pricing?.currency).toBe('USD');
    expect(model.metaSources.pricing).toBe('provider');
  });

  it('目录别名可匹配到同一条目', () => {
    const entry = findCatalogEntry('deepseek', 'deepseek-v4-flash');
    expect(entry?.id).toBe('deepseek-v4-flash');
    expect(entry?.contextWindow).toBe(1_048_576);
  });
});
describe('推理档位可见性', () => {
  it('只有 DeepSeek 官方暴露推理档位', () => {
    const catalogue = findCatalogEntry('deepseek', 'deepseek-v4-pro');
    const deepseek = resolveModel({ vendor: 'deepseek', modelId: 'deepseek-v4-pro', providerName: 'DeepSeek 官方', catalog: catalogue });
    expect(deepseek.reasoningEfforts?.length).toBeGreaterThan(0);

    const bailian = resolveModel({ vendor: 'aliyun-bailian', modelId: 'deepseek-v4-pro', providerName: '阿里云百炼', catalog: catalogue });
    expect(bailian.reasoningEfforts).toBeUndefined();
    expect(bailian.defaultReasoningEffort).toBeUndefined();
  });
});