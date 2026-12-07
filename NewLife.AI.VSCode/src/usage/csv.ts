import type { UsageRecord } from './store';

/** CSV 单元格转义；防止电子表格公式注入 */
export function csvCell(value: unknown): string {
  let text = value === null || value === undefined ? '' : String(value);
  if (/^[=+\-@\t\r]/.test(text)) text = `'${text}`;
  if (/[",\r\n]/.test(text)) text = `"${text.replace(/"/g, '""')}"`;
  return text;
}

const COLUMNS = [
  'time',
  'vendor',
  'model',
  'prompt',
  'cacheHit',
  'cacheMiss',
  'completion',
  'reasoning',
  'cost',
  'currency',
  'costStatus',
  'ms',
  'ttft',
  'status',
] as const;

/** 用量记录导出为 CSV。不含提示词与任何请求内容 */
export function recordsToCsv(records: readonly UsageRecord[]): string {
  const lines = [COLUMNS.join(',')];
  for (const record of records) {
    const usage = record.usage;
    const costStatus =
      record.cost === null || record.cost === undefined || !record.cur ? 'unknown' : record.estimated ? 'estimated' : 'known';
    lines.push(
      [
        csvCell(formatTime(record.ts)),
        csvCell(record.vendor),
        csvCell(record.model),
        csvCell(usage?.prompt),
        csvCell(usage?.cacheHit),
        csvCell(usage?.cacheMiss),
        csvCell(usage?.completion),
        csvCell(usage?.reasoning),
        csvCell(record.cost),
        csvCell(record.cur),
        csvCell(costStatus),
        csvCell(record.ms),
        csvCell(record.ttft),
        csvCell(record.status),
      ].join(',')
    );
  }
  return lines.join('\r\n') + '\r\n';
}

/** 本地时间文本 */
export function formatTime(ts: number): string {
  return `${formatDate(ts)} ${formatClock(ts)}`;
}

/** 本地日期文本，如 2026-12-07 */
export function formatDate(ts: number): string {
  const date = new Date(ts);
  const pad = (value: number) => String(value).padStart(2, '0');
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
}

/** 本地时分秒文本，如 18:33:13 */
export function formatClock(ts: number): string {
  const date = new Date(ts);
  const pad = (value: number) => String(value).padStart(2, '0');
  return `${pad(date.getHours())}:${pad(date.getMinutes())}:${pad(date.getSeconds())}`;
}

/** UTF-8 BOM，Excel 打开中文不乱码 */
export const UTF8_BOM = '\uFEFF';
