import { t } from '../shared/i18n';
import type { UsageRange } from './store';

/** 128000 → 128k，1048576 → 1M */
export function formatCompact(value: number): string {
  if (value >= 1_000_000) return `${(value / 1_000_000).toFixed(1).replace(/\.0$/, '')}M`;
  if (value >= 1_000) return `${(value / 1_000).toFixed(1).replace(/\.0$/, '')}k`;
  return String(value);
}

/** 0~1 比例转百分比：保留一位小数并向下取整，避免 99.97% 显示成 100% */
export function formatPercent(ratio: number): string {
  if (!Number.isFinite(ratio)) return '-';
  const percent = Math.min(100, Math.max(0, ratio * 100));
  if (percent >= 100) return '100%';
  const floored = Math.floor(percent * 10) / 10;
  return `${floored.toFixed(1).replace(/\.0$/, '')}%`;
}

/** 区间的时间范围，例如 12-06 / 12-01~12-07 / 2026-12 / 全部时间 */
export function rangeWindowLabel(range: UsageRange, now = new Date()): string {
  const pad = (value: number) => String(value).padStart(2, '0');
  const day = (value: Date) => `${pad(value.getMonth() + 1)}-${pad(value.getDate())}`;
  switch (range) {
    case 'today':
      return day(now);
    case 'week': {
      const start = new Date(now.getFullYear(), now.getMonth(), now.getDate());
      start.setDate(start.getDate() - ((start.getDay() + 6) % 7));
      return `${day(start)}~${day(now)}`;
    }
    case 'month':
      return `${now.getFullYear()}-${pad(now.getMonth() + 1)}`;
    default:
      return t('全部时间', 'All time');
  }
}
