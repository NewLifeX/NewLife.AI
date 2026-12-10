import { describe, it, expect } from 'vitest';
import { evaluateBudgets, spentInPeriod, BudgetWatcher, budgetMessage } from '../../src/usage/budget';
import { aggregateRecords, dayKey, monthKey, type UsageRecord } from '../../src/usage/store';

const now = new Date(2026, 11, 6, 12, 0, 0);

function record(ts: number, cost: number, currency = 'CNY'): UsageRecord {
  return {
    ts,
    vendor: 'deepseek',
    model: 'deepseek-v4-pro',
    req: `r-${ts}-${cost}`,
    kind: 'chat',
    status: 'complete',
    usage: { prompt: 10, completion: 1 },
    cost,
    cur: currency,
  };
}

describe('spentInPeriod', () => {
  it('只统计对应周期与币种', () => {
    const aggregate = aggregateRecords([
      record(new Date(2026, 11, 6, 10).getTime(), 5),
      record(new Date(2026, 11, 1, 10).getTime(), 3),
      record(new Date(2026, 10, 20, 10).getTime(), 9),
      record(new Date(2026, 11, 6, 11).getTime(), 2, 'USD'),
    ]);
    expect(spentInPeriod(aggregate, 'day', 'CNY', now)).toBe(5);
    expect(spentInPeriod(aggregate, 'month', 'CNY', now)).toBe(8);
    expect(spentInPeriod(aggregate, 'day', 'USD', now)).toBe(2);
    expect(dayKey(now)).toBe('2026-12-06');
    expect(monthKey(now)).toBe('2026-12');
  });
});

describe('evaluateBudgets', () => {
  it('80% 与 100% 阈值', () => {
    const records = [record(now.getTime(), 85)];
    const aggregate = aggregateRecords(records);
    const [status] = evaluateBudgets([{ period: 'day', limit: 100, currency: 'CNY' }], aggregate, now);
    expect(status.level).toBe('warn');
    expect(status.ratio).toBeCloseTo(0.85, 6);

    const over = evaluateBudgets([{ period: 'day', limit: 50, currency: 'CNY' }], aggregate, now)[0];
    expect(over.level).toBe('over');
  });

  it('没有规则时返回空数组', () => {
    expect(evaluateBudgets(undefined, aggregateRecords([]), now)).toEqual([]);
  });
});

describe('BudgetWatcher', () => {
  it('同一周期同一级别只提醒一次', () => {
    const watcher = new BudgetWatcher();
    const statuses = evaluateBudgets([{ period: 'day', limit: 100, currency: 'CNY' }], aggregateRecords([record(now.getTime(), 90)]), now);
    expect(watcher.check(statuses, now)).toHaveLength(1);
    expect(watcher.check(statuses, now)).toHaveLength(0);
    const later = new Date(2026, 11, 7, 8);
    expect(watcher.check(statuses, later)).toHaveLength(1);
  });
});

describe('budgetMessage', () => {
  it('包含金额与周期', () => {
    const [status] = evaluateBudgets([{ period: 'month', limit: 100, currency: 'CNY' }], aggregateRecords([record(now.getTime(), 120)]), now);
    const message = budgetMessage(status);
    expect(message).toContain('¥');
    expect(message.length).toBeGreaterThan(0);
  });
});
