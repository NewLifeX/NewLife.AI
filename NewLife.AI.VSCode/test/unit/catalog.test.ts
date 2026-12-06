import { describe, it, expect } from 'vitest';
import { findCatalogEntry, CATALOG_VERSION } from '../../src/providers/catalog';

describe('catalog', () => {
  it('DeepSeek 官方价格按预期命中', () => {
    const entry = findCatalogEntry('deepseek', 'deepseek-v4-pro');
    expect(entry?.pricing).toMatchObject({ currency: 'CNY', cacheMissInput: 9.108, output: 27.324 });
    expect(entry?.maxInputTokens).toBe(1_048_576);
    expect(entry?.maxOutputTokens).toBe(393_216);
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
});
