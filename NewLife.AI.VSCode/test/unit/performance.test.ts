import { describe, it, expect } from 'vitest';
import * as fs from 'fs';
import * as os from 'os';
import * as path from 'path';
import { performance } from 'perf_hooks';
import { UsageStore, aggregateRecords, aggregateDashboard, monthKey, type UsageRecord } from '../../src/usage/store';

describe('10 万条记录性能', () => {
  it('聚合与读取在可接受时间内完成', async () => {
    const now = Date.now();
    const records: UsageRecord[] = Array.from({ length: 100_000 }, (_, index) => ({
      ts: now - (index % 30) * 86_400_000,
      vendor: index % 3 === 0 ? 'deepseek' : index % 3 === 1 ? 'aliyun-bailian' : 'siliconflow',
      model: index % 2 === 0 ? 'deepseek-v4-pro' : 'deepseek-flash',
      req: `req-${index}`,
      kind: 'chat',
      usage: { prompt: 900 + (index % 100), cacheHit: 700, cacheMiss: 200 + (index % 100), completion: 100 },
      cost: 0.001,
      cur: 'CNY',
      ms: 1000,
      ttft: 200,
      status: 'complete',
    }));

    const aggregateStart = performance.now();
    const aggregate = aggregateRecords(records);
    const aggregateMs = performance.now() - aggregateStart;

    const dir = await fs.promises.mkdtemp(path.join(os.tmpdir(), 'newlife-ai-perf-'));
    try {
      const month = monthKey(new Date(now));
      const file = path.join(dir, 'usage', `${month}-perf.jsonl`);
      await fs.promises.mkdir(path.dirname(file), { recursive: true });
      const text = records.map((record) => JSON.stringify(record)).join('\n') + '\n';
      await fs.promises.writeFile(file, text, 'utf8');

      const store = new UsageStore(dir, 'perf');
      const readStart = performance.now();
      const result = await store.readMonth(month);
      const readMs = performance.now() - readStart;

      console.log(
        `[perf] 100k 聚合 ${aggregateMs.toFixed(1)}ms，读取 ${readMs.toFixed(1)}ms，文件 ${(text.length / 1024 / 1024).toFixed(1)}MB`
      );

      expect(aggregate.totals.requests).toBe(100_000);
      expect(result.records).toHaveLength(100_000);
      expect(aggregateMs).toBeLessThan(1_500);
      expect(readMs).toBeLessThan(4_000);
    } finally {
      await fs.promises.rm(dir, { recursive: true, force: true });
    }
  }, 60_000);

  it('仪表盘聚合一次遍历完成四个周期', () => {
    const now = new Date();
    const records: UsageRecord[] = Array.from({ length: 100_000 }, (_, index) => ({
      ts: now.getTime() - (index % 40) * 86_400_000,
      vendor: 'deepseek',
      model: 'deepseek-v4-pro',
      req: `dash-${index}`,
      kind: 'chat',
      usage: { prompt: 100 },
      cost: 0.0001,
      cur: 'CNY',
      status: 'complete',
    }));
    const start = performance.now();
    const dashboard = aggregateDashboard(records, 'month', now);
    const elapsed = performance.now() - start;
    console.log(`[perf] 仪表盘单遍聚合 ${elapsed.toFixed(1)}ms`);
    expect(dashboard.summaries.today.requests).toBeGreaterThan(0);
    expect(dashboard.summaries.all.requests).toBe(100_000);
    expect(dashboard.selected.totals.requests).toBe(dashboard.summaries.month.requests);
    expect(elapsed).toBeLessThan(2_000);
  }, 60_000);
});
