import { describe, it, expect } from 'vitest';
import { findCatalogEntry, CATALOG_VERSION } from '../../src/providers/catalog';

describe('catalog', () => {
  it('DeepSeek 官方价格按预期命中', () => {
    const entry = findCatalogEntry('deepseek', 'deepseek-v4-pro');
    expect(entry?.pricing).toMatchObject({ currency: 'CNY', cacheMissInput: 9, output: 27 });
    expect(entry?.pricing?.offPeak).toMatchObject({ cacheMissInput: 4.5, output: 13.5 });
    expect(entry?.contextWindow).toBe(1_048_576);
    expect(entry?.maxOutputTokens).toBe(393_216);
    expect(entry?.reasoningEfforts).toEqual(['low', 'high', 'max']);
  });

  it('同名模型在不同服务商使用不同价格', () => {
    const official = findCatalogEntry('deepseek', 'deepseek-v4-pro');
    const aliyun = findCatalogEntry('aliyun-bailian', 'deepseek-v4-pro');
    expect(official?.pricing?.cacheMissInput).not.toBe(aliyun?.pricing?.cacheMissInput);
  });

  it('未收录模型返回 undefined，不做前缀推断', () => {
    expect(findCatalogEntry('deepseek', 'deepseek-foo')).toBeUndefined();
    expect(findCatalogEntry('siliconflow', 'made-up-model')).toBeUndefined();
  });

  it('知识库带版本号', () => {
    expect(CATALOG_VERSION).toMatch(/^\d{4}-\d{2}-\d{2}$/);
  });

  it('腾讯混元按服务商命中 Hy4/Hy3 价格', () => {
    const hy4 = findCatalogEntry('tencent-hunyuan', 'hy4');
    expect(hy4?.family).toBe('hunyuan');
    expect(hy4?.contextWindow).toBe(1_048_576);
    expect(hy4?.pricing).toMatchObject({ currency: 'CNY', cacheMissInput: 6, output: 18 });

    const hy3 = findCatalogEntry('tencent-hunyuan', 'hy3');
    expect(hy3?.contextWindow).toBe(262_144);
    expect(hy3?.pricing).toMatchObject({ currency: 'CNY', cacheMissInput: 1, output: 4 });
  });
});
