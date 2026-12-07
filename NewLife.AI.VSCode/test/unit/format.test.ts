import { describe, it, expect } from 'vitest';
import { formatCompact, formatPercent, rangeWindowLabel } from '../../src/usage/format';

describe('formatCompact', () => {
  it('千位与百万位使用紧凑单位', () => {
    expect(formatCompact(999)).toBe('999');
    expect(formatCompact(1_000)).toBe('1k');
    expect(formatCompact(12_800)).toBe('12.8k');
    expect(formatCompact(1_048_576)).toBe('1M');
    expect(formatCompact(1_400_000)).toBe('1.4M');
  });
});

describe('formatPercent', () => {
  it('固定保留一位小数，且未命中时不会显示成 100%', () => {
    expect(formatPercent(0.997)).toBe('99.7%');
    expect(formatPercent(0.9993)).toBe('99.9%');
    expect(formatPercent(0.9997)).toBe('99.9%');
    expect(formatPercent(1)).toBe('100%');
    expect(formatPercent(0.5)).toBe('50.0%');
    expect(formatPercent(0.1234)).toBe('12.3%');
    expect(formatPercent(0)).toBe('0.0%');
  });
});

describe('rangeWindowLabel', () => {
  const now = new Date(2026, 11, 9, 15, 30);

  it('按区间给出真实时间范围', () => {
    expect(rangeWindowLabel('today', now)).toBe('12-09');
    expect(rangeWindowLabel('week', now)).toBe('12-07~12-09');
    expect(rangeWindowLabel('month', now)).toBe('2026-12');
    expect(rangeWindowLabel('all', now)).toBe('全部时间');
  });

  it('周日属于当周起点', () => {
    const sunday = new Date(2026, 11, 13);
    expect(rangeWindowLabel('week', sunday)).toBe('12-07~12-13');
  });
});
