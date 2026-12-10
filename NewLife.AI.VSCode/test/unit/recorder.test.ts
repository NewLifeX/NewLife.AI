import { describe, it, expect, beforeEach, afterEach } from 'vitest';
import * as fs from 'fs';
import * as os from 'os';
import * as path from 'path';
import { UsageStore, monthKey } from '../../src/usage/store';
import { UsageRecorder } from '../../src/usage/recorder';

let dir: string;

beforeEach(async () => {
  dir = await fs.promises.mkdtemp(path.join(os.tmpdir(), 'newlife-ai-recorder-'));
});

afterEach(async () => {
  await fs.promises.rm(dir, { recursive: true, force: true });
});

describe('UsageRecorder', () => {
  it('写入费用、费率快照与脱敏后的错误', async () => {
    const store = new UsageStore(dir, 'rec');
    const recorder = new UsageRecorder(store);
    const pricing = {
      currency: 'CNY',
      perTokens: 1_000_000,
      cacheHitInput: 0.1,
      cacheMissInput: 1,
      output: 2,
      source: 'catalog' as const,
    };
    const context = recorder.begin('deepseek', 'deepseek-flash', pricing);
    const record = await recorder.finish(context, {
      status: 'error',
      usage: { prompt: 1000, cacheHit: 800, cacheMiss: 200, completion: 100 },
      ttft: 123,
      error: 'Authorization: Bearer sk-1234567890abcdef failed',
    });

    expect(record.cost).toBeCloseTo(0.00048, 10);
    expect(record.cur).toBe('CNY');
    expect(record.pricing).toMatchObject({ currency: 'CNY', cacheMissInput: 1 });
    expect(record.err).not.toContain('sk-1234567890abcdef');
    expect(record.ttft).toBe(123);

    const stored = await store.readMonth(monthKey(new Date(record.ts)));
    expect(stored.records).toHaveLength(1);
    expect(stored.records[0].pricing?.output).toBe(2);
  });

  it('缺少价格时费用未知并通知订阅者', async () => {
    const store = new UsageStore(dir, 'rec');
    const recorder = new UsageRecorder(store);
    const seen: string[] = [];
    const subscription = recorder.onRecorded((record) => seen.push(record.req));
    const context = recorder.begin('custom-1', 'internal');
    const record = await recorder.finish(context, { status: 'complete', usage: { prompt: 10, completion: 1 } });
    subscription.dispose();

    expect(record.cost).toBeNull();
    expect(record.cur).toBeUndefined();
    expect(seen).toEqual([record.req]);
  });
});
