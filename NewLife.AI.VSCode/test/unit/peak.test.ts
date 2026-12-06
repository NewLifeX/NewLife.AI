import { describe, it, expect } from 'vitest';
import { isPeak } from '../../src/shared/peak';

// 北京时间：
// 2026-12-07 是周一；2026-12-05 是周六；2026-12-06 是周日
const beijing = (y: number, mo: number, d: number, h: number, mi = 0) => new Date(Date.UTC(y, mo - 1, d, h - 8, mi));

describe('isPeak（DeepSeek 闲忙时段）', () => {
  it('工作日高峰时段为高峰', () => {
    expect(isPeak(beijing(2026, 12, 7, 9, 0))).toBe(true);
    expect(isPeak(beijing(2026, 12, 7, 11, 59))).toBe(true);
    expect(isPeak(beijing(2026, 12, 7, 14, 0))).toBe(true);
    expect(isPeak(beijing(2026, 12, 7, 17, 59))).toBe(true);
  });

  it('工作日午休与夜间为空闲', () => {
    expect(isPeak(beijing(2026, 12, 7, 12, 0))).toBe(false);
    expect(isPeak(beijing(2026, 12, 7, 13, 59))).toBe(false);
    expect(isPeak(beijing(2026, 12, 7, 18, 0))).toBe(false);
    expect(isPeak(beijing(2026, 12, 7, 8, 59))).toBe(false);
    expect(isPeak(beijing(2026, 12, 7, 0, 16))).toBe(false);
  });

  it('周末全天为空闲', () => {
    expect(isPeak(beijing(2026, 12, 5, 10, 0))).toBe(false); // 周六
    expect(isPeak(beijing(2026, 12, 6, 15, 0))).toBe(false); // 周日
  });
});
