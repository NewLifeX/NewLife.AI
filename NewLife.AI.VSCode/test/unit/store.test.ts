import { describe, it, expect, beforeEach, afterEach } from 'vitest';
import * as fs from 'fs';
import * as os from 'os';
import * as path from 'path';
import { UsageStore, aggregateRecords, aggregateDashboard, dayKey, monthKey, type UsageRecord } from '../../src/usage/store';

let dir: string;

beforeEach(async () => {
  dir = await fs.promises.mkdtemp(path.join(os.tmpdir(), 'newlife-ai-usage-'));
});

afterEach(async () => {
  await fs.promises.rm(dir, { recursive: true, force: true });
});

function record(partial: Partial<UsageRecord> & Pick<UsageRecord, 'req'>): UsageRecord {
  return {
    ts: Date.now(),
    vendor: 'deepseek',
    model: 'deepseek-v4-pro',
    kind: 'chat',
    status: 'complete',
    ...partial,
  };
}

describe('UsageStore', () => {
  it('追加并读取当月记录', async () => {
    const store = new UsageStore(dir, 'w1');
    await store.append(record({ req: 'r1', ts: 1_700_000_000_000 }));
    await store.append(record({ req: 'r2', ts: 1_700_000_001_000 }));

    const result = await store.readMonth(monthKey(new Date(1_700_000_000_000)));
    expect(result.records.map((item) => item.req)).toEqual(['r1', 'r2']);
    expect(result.corruptLines).toEqual([]);
    expect(result.truncatedFiles).toEqual([]);
  });

  it('跨文件按请求 id 去重', async () => {
    const store1 = new UsageStore(dir, 'w1');
    const store2 = new UsageStore(dir, 'w2');
    const ts = 1_700_000_000_000;
    await store1.append(record({ req: 'same', ts }));
    await store2.append(record({ req: 'same', ts }));
    const result = await store1.readMonth(monthKey(new Date(ts)));
    expect(result.records).toHaveLength(1);
  });

  it('损坏行被计数，不静默忽略', async () => {
    const ts = 1_700_000_000_000;
    const month = monthKey(new Date(ts));
    const file = path.join(dir, 'usage', `${month}-w1.jsonl`);
    await fs.promises.mkdir(path.dirname(file), { recursive: true });
    await fs.promises.writeFile(
      file,
      `${JSON.stringify(record({ req: 'good', ts }))}\nnot json\n${JSON.stringify(record({ req: 'good2', ts: ts + 1 }))}\n`,
      'utf8'
    );
    const store = new UsageStore(dir, 'w1');
    const result = await store.readMonth(month);
    expect(result.records.map((item) => item.req)).toEqual(['good', 'good2']);
    expect(result.corruptLines).toHaveLength(1);
  });

  it('崩溃留下的不完整尾行被跳过并记录', async () => {
    const ts = 1_700_000_000_000;
    const month = monthKey(new Date(ts));
    const file = path.join(dir, 'usage', `${month}-w1.jsonl`);
    await fs.promises.mkdir(path.dirname(file), { recursive: true });
    await fs.promises.writeFile(file, `${JSON.stringify(record({ req: 'ok', ts }))}\n{"ts":123,"req":"hal`, 'utf8');
    const store = new UsageStore(dir, 'w1');
    const result = await store.readMonth(month);
    expect(result.records.map((item) => item.req)).toEqual(['ok']);
    expect(result.truncatedFiles.length).toBeGreaterThan(0);
  });

  it('清空当月只删除本月份文件', async () => {
    const store = new UsageStore(dir, 'w1');
    const jan = new Date(2026, 0, 15).getTime();
    const feb = new Date(2026, 1, 15).getTime();
    await store.append(record({ req: 'jan', ts: jan }));
    await store.append(record({ req: 'feb', ts: feb }));
    const cleared = await store.clearMonth('2026-01');
    expect(cleared).toBe(1);
    expect((await store.readMonth('2026-01')).records).toEqual([]);
    expect((await store.readMonth('2026-02')).records).toHaveLength(1);
  });
  it('按保留天数清理过期整月，当月与上月保留', async () => {
    const store = new UsageStore(dir, 'w1');
    const now = new Date(2026, 5, 15);
    await store.append(record({ req: 'old', ts: new Date(2026, 1, 10).getTime() }));
    await store.append(record({ req: 'recent', ts: new Date(2026, 4, 10).getTime() }));
    await store.append(record({ req: 'last', ts: new Date(2026, 3, 10).getTime() }));
    await store.append(record({ req: 'cur', ts: new Date(2026, 5, 10).getTime() }));

    const pruned = await store.pruneExpired(90, now);
    // 截止日 2026-03-17：二月过期被删，四月、五月、六月保留
    expect(pruned).toBe(1);
    expect((await store.readMonth('2026-02')).records).toEqual([]);
    expect((await store.readMonth('2026-04')).records).toHaveLength(1);
    expect((await store.readMonth('2026-05')).records).toHaveLength(1);
    expect((await store.readMonth('2026-06')).records).toHaveLength(1);
  });

  it('保留天数为 0 时不清理', async () => {
    const store = new UsageStore(dir, 'w1');
    await store.append(record({ req: 'old', ts: new Date(2020, 0, 10).getTime() }));
    expect(await store.pruneExpired(0, new Date(2026, 5, 15))).toBe(0);
    expect((await store.readMonth('2020-01')).records).toHaveLength(1);
  });
});

describe('aggregateRecords', () => {
  it('按币种分别汇总，未知费用单独计数', () => {
    const now = new Date();
    const records: UsageRecord[] = [
      record({
        req: 'r1',
        ts: now.getTime(),
        usage: { prompt: 100, cacheHit: 80, cacheMiss: 20, completion: 10 },
        cost: 1.5,
        cur: 'CNY',
      }),
      record({
        req: 'r2',
        ts: now.getTime(),
        usage: { prompt: 50, completion: 5 },
        cost: 0.5,
        cur: 'USD',
      }),
      record({ req: 'r3', ts: now.getTime(), usage: { prompt: 1, completion: 1 }, cost: null }),
    ];
    const aggregate = aggregateRecords(records);
    expect(aggregate.totals.requests).toBe(3);
    expect(aggregate.totals.costs).toEqual({ CNY: 1.5, USD: 0.5 });
    expect(aggregate.totals.unknownCostRequests).toBe(1);
    expect(aggregate.totals.prompt).toBe(151);
    expect(aggregate.totals.completion).toBe(16);
    expect(aggregate.cacheHitRatio).toBeCloseTo(0.8, 6);
    expect(aggregate.byModel[0].key).toBe('deepseek/deepseek-v4-pro');
    expect(aggregate.byDay).toHaveLength(1);
    expect(aggregate.byDay[0].date).toBe(dayKey(now));
  });

  it('没有缓存数据时命中率为未知', () => {
    const aggregate = aggregateRecords([record({ req: 'r', usage: { prompt: 10, completion: 1 } })]);
    expect(aggregate.cacheHitRatio).toBeUndefined();
    expect(aggregate.totals.tokensKnownRequests).toBe(1);
  });
});

describe('aggregateDashboard', () => {
  it('四个周期汇总与逐段聚合一致', () => {
    const now = new Date(2026, 11, 6, 12, 0, 0);
    const records: UsageRecord[] = [
      record({ req: 'a', ts: new Date(2026, 11, 6, 9).getTime(), cost: 1, cur: 'CNY', usage: { prompt: 10, cacheHit: 5, cacheMiss: 5, completion: 2 } }),
      record({ req: 'b', ts: new Date(2026, 11, 3, 9).getTime(), cost: 2, cur: 'CNY', usage: { prompt: 20, completion: 3 } }),
      record({ req: 'c', ts: new Date(2026, 10, 20, 9).getTime(), cost: 3, cur: 'USD', usage: { prompt: 30, completion: 4 } }),
    ];
    const dashboard = aggregateDashboard(records, 'week', now);
    expect(dashboard.summaries.today.requests).toBe(1);
    expect(dashboard.summaries.week.requests).toBe(2);
    expect(dashboard.summaries.all.requests).toBe(3);
    expect(dashboard.summaries.month.costs).toEqual({ CNY: 3 });
    expect(dashboard.summaries.all.costs).toEqual({ CNY: 3, USD: 3 });
    expect(dashboard.selected.totals.requests).toBe(dashboard.summaries.week.requests);
    expect(dashboard.selected.byDay.map((day) => day.date)).toEqual(['2026-12-03', '2026-12-06']);
  });
});
