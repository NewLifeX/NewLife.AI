import { describe, it, expect } from 'vitest';
import { calculateCost, formatMoney, formatCosts } from '../../src/usage/cost';
import type { ModelPricing } from '../../src/shared/types';

const pricing: ModelPricing = {
  currency: 'CNY',
  perTokens: 1_000_000,
  cacheHitInput: 0.1,
  cacheMissInput: 1,
  output: 2,
  source: 'catalog',
};

describe('calculateCost', () => {
  it('按命中、未命中与输出分别计价', () => {
    const result = calculateCost({ prompt: 1000, cacheHit: 800, cacheMiss: 200, completion: 500 }, pricing);
    expect(result.amount).toBeCloseTo(0.00128, 10);
    expect(result.currency).toBe('CNY');
    expect(result.estimated).toBe(false);
  });

  it('缺少命中价时按未命中价估算并标注', () => {
    const result = calculateCost({ prompt: 100, cacheHit: 50, cacheMiss: 50, completion: 0 }, {
      ...pricing,
      cacheHitInput: undefined,
    });
    expect(result.estimated).toBe(true);
    expect(result.amount).toBeCloseTo(0.0001, 10);
  });

  it('缺少缓存明细时按未命中价估算', () => {
    const result = calculateCost({ prompt: 1000, completion: 0 }, pricing);
    expect(result.estimated).toBe(true);
    expect(result.amount).toBeCloseTo(0.001, 10);
  });

  it('没有任何计价数据时返回未知', () => {
    const result = calculateCost({ prompt: 10, completion: 1 }, undefined);
    expect(result.amount).toBeNull();
    expect(result.reason).toContain('计价');
  });

  it('缺少输出价格时返回未知而不是部分金额', () => {
    const result = calculateCost({ prompt: 10, completion: 1 }, { ...pricing, output: undefined });
    expect(result.amount).toBeNull();
  });

  it('缺少输入用量时返回未知', () => {
    const result = calculateCost({ completion: 10 }, pricing);
    expect(result.amount).toBeNull();
  });

  it('没有用量时返回未知', () => {
    expect(calculateCost(undefined, pricing).amount).toBeNull();
  });

  it('整数微单位计算避免浮点累积误差', () => {
    const result = calculateCost({ prompt: 1_000_000, cacheHit: 0, cacheMiss: 1_000_000, completion: 0 }, pricing);
    expect(result.amount).toBe(1);
  });
});

describe('formatMoney', () => {
  it('按金额大小选择小数位并加币种符号', () => {
    expect(formatMoney(1.2345, 'CNY')).toBe('¥1.23');
    expect(formatMoney(0.001234, 'USD')).toBe('$0.001234');
    expect(formatMoney(0, 'CNY')).toBe('¥0');
  });

  it('未知金额显示未知', () => {
    expect(formatMoney(null, 'CNY')).toBe('未知');
    expect(formatMoney(undefined, undefined)).toBe('未知');
  });
});

describe('formatCosts', () => {
  it('多币种分开展示', () => {
    expect(formatCosts({ CNY: 1.5, USD: 0.5 })).toBe('¥1.5 + $0.5');
    expect(formatCosts({})).toBe('未知');
  });
});
