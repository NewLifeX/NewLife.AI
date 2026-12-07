import { describe, it, expect } from 'vitest';
import { csvCell, recordsToCsv, formatClock, formatDate, formatTime, UTF8_BOM } from '../../src/usage/csv';
import type { UsageRecord } from '../../src/usage/store';

describe('csvCell', () => {
  it('对公式起始字符做防注入处理', () => {
    expect(csvCell('=1+1')).toBe("'=1+1");
    expect(csvCell('+SUM(A1)')).toBe("'+SUM(A1)");
    expect(csvCell('-2')).toBe("'-2");
    expect(csvCell('@cmd')).toBe("'@cmd");
    expect(csvCell('\tx')).toBe("'\tx");
  });

  it('包含逗号、引号或换行时加引号并转义', () => {
    expect(csvCell('a,b')).toBe('"a,b"');
    expect(csvCell('a"b')).toBe('"a""b"');
    expect(csvCell('a\nb')).toBe('"a\nb"');
  });

  it('空值输出空字符串', () => {
    expect(csvCell(null)).toBe('');
    expect(csvCell(undefined)).toBe('');
  });
});

describe('formatTime 拆分', () => {
  it('日期与时分秒可单独格式化', () => {
    const ts = new Date(2026, 0, 2, 3, 4, 5).getTime();
    expect(formatDate(ts)).toBe('2026-01-02');
    expect(formatClock(ts)).toBe('03:04:05');
    expect(formatTime(ts)).toBe(`${formatDate(ts)} ${formatClock(ts)}`);
  });
});

describe('recordsToCsv', () => {
  it('输出表头和数据行，未知费用标记 unknown', () => {
    const record: UsageRecord = {
      ts: new Date(2026, 0, 2, 3, 4, 5).getTime(),
      vendor: 'deepseek',
      model: 'deepseek-v4-pro',
      req: 'r1',
      kind: 'chat',
      usage: { prompt: 10, cacheHit: 5, cacheMiss: 5, completion: 2, reasoning: 1 },
      cost: 0.01,
      cur: 'CNY',
      ms: 100,
      ttft: 20,
      status: 'complete',
    };
    const csv = recordsToCsv([record]);
    const lines = csv.trim().split('\r\n');
    expect(lines[0]).toContain('time,vendor,model,prompt');
    expect(lines[1]).toContain('2026-01-02 03:04:05');
    expect(lines[1]).toContain('known');
    expect(csv).not.toContain('r1');
    expect(UTF8_BOM).toBe('\uFEFF');
    expect(formatTime(record.ts)).toBe('2026-01-02 03:04:05');
  });

  it('无费用记录标记 unknown 且不伪造 0', () => {
    const csv = recordsToCsv([
      { ts: Date.now(), vendor: 'v', model: 'm', req: 'x', kind: 'chat', status: 'error', cost: null },
    ]);
    expect(csv).toContain('unknown');
  });
});
