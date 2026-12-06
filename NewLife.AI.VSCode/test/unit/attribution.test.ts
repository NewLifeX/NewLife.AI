import { describe, it, expect } from 'vitest';
import { attributeRequests } from '../../src/usage/attribution';
import type { CopilotSession } from '../../src/usage/copilotSessions';
import type { UsageRecord } from '../../src/usage/store';

function rec(ts: number, sdk?: string): UsageRecord {
  return { ts, vendor: 'deepseek', model: 'deepseek-flash', req: `r-${ts}`, kind: 'chat', status: 'complete', cost: 0.01, cur: 'CNY', ...(sdk ? { sdk } : {}) };
}

const session = (uri: string, start: number, end: number, sdk?: string): CopilotSession => ({ uri, start, end, title: uri, ...(sdk ? { sdk } : {}) });

describe('attributeRequests', () => {
  it('单会话时间窗内全部归属', () => {
    const s = session('a', 1000, 2000);
    const { groups, unattributed } = attributeRequests([rec(1200), rec(1500), rec(1900)], [s]);
    expect(groups).toHaveLength(1);
    expect(groups[0].requests).toHaveLength(3);
    expect(unattributed).toHaveLength(0);
  });

  it('sdk 精确优先于时间窗', () => {
    const a = session('a', 1000, 3000, 'sdk-a');
    const b = session('b', 2000, 4000, 'sdk-b');
    // 2500 落在两者的时间窗，但带 sdk-b，应归 b
    const { groups } = attributeRequests([rec(2500, 'sdk-b')], [a, b]);
    expect(groups[0].session?.uri).toBe('b');
    expect(groups[0].approx).toBe(false);
  });

  it('重叠时间窗按最近 start 归属并标记近似', () => {
    const a = session('a', 1000, 5000);
    const b = session('b', 3000, 6000);
    const { groups } = attributeRequests([rec(3500)], [a, b]);
    expect(groups[0].session?.uri).toBe('b');
    expect(groups[0].approx).toBe(true);
  });

  it('窗口外的请求进入未归属', () => {
    const s = session('a', 1000, 2000);
    const { groups, unattributed } = attributeRequests([rec(999_999)], [s]);
    expect(groups).toHaveLength(0);
    expect(unattributed).toHaveLength(1);
  });
});
