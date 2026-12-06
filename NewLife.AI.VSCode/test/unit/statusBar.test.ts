import { describe, it, expect, afterEach } from 'vitest';
import { UsageStatusBar } from '../../src/ui/statusBar';
import type { ReadResult, UsageRecord } from '../../src/usage/store';
import { mockState } from '../mocks/vscode';

function record(prompt: number, completion: number): UsageRecord {
  return {
    ts: Date.now(),
    vendor: 'deepseek',
    model: 'deepseek-flash',
    req: `req-${Math.random().toString(16).slice(2)}`,
    kind: 'chat',
    usage: { prompt, completion, cacheHit: 0, cacheMiss: prompt },
    cost: 0.001,
    cur: 'CNY',
    status: 'complete',
  };
}

function storeOf(records: UsageRecord[]) {
  return {
    readRange: async (): Promise<ReadResult> => ({ records: [...records], corruptLines: [], truncatedFiles: [] }),
  } as never;
}

afterEach(() => {
  mockState.reset();
});

describe('UsageStatusBar', () => {
  it('闪现单次用量时同步刷新今日计数，避免与仪表盘不一致', async () => {
    const records = [record(10, 10)];
    const bar = new UsageStatusBar(storeOf(records));
    await bar.initialize();
    const item = mockState.statusBarItems[0];
    expect(item.tooltip).toContain('1 次请求');

    records.push(record(5, 5));
    bar.flash(records[1]);
    await new Promise((resolve) => setTimeout(resolve, 0));

    expect(item.text).toContain('deepseek-flash');
    expect(item.tooltip).toContain('2 次请求');
    bar.dispose();
  });
});
