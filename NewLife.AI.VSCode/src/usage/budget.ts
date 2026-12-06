import { t } from '../shared/i18n';
import type { BudgetRule } from '../shared/types';
import { formatMoney } from './cost';
import type { UsageAggregate } from './store';
import { monthKey, dayKey } from './store';

export interface BudgetStatus {
  rule: BudgetRule;
  spent: number;
  limit: number;
  /** 0..n，超过 1 表示已超预算 */
  ratio: number;
  level: 'ok' | 'warn' | 'over';
}

/** 计算某周期某币种的花费 */
export function spentInPeriod(
  aggregate: UsageAggregate,
  period: BudgetRule['period'],
  currency: string,
  now = new Date()
): number {
  const today = dayKey(now);
  const month = monthKey(now);
  let total = 0;
  for (const day of aggregate.byDay) {
    if (period === 'day' && day.date !== today) continue;
    if (period === 'month' && !day.date.startsWith(month)) continue;
    total += day.costs[currency] ?? 0;
  }
  return Math.round(total * 1e6) / 1e6;
}

/** 评估所有预算规则 */
export function evaluateBudgets(rules: readonly BudgetRule[] | undefined, aggregate: UsageAggregate, now = new Date()): BudgetStatus[] {
  if (!rules || rules.length === 0) return [];
  return rules.map((rule) => {
    const spent = spentInPeriod(aggregate, rule.period, rule.currency, now);
    const ratio = rule.limit > 0 ? spent / rule.limit : 0;
    const level: BudgetStatus['level'] = ratio >= 1 ? 'over' : ratio >= 0.8 ? 'warn' : 'ok';
    return { rule, spent, limit: rule.limit, ratio, level };
  });
}

/** 预算提醒文案 */
export function budgetMessage(status: BudgetStatus): string {
  const period = status.rule.period === 'day' ? t('日预算', 'Daily budget') : t('月预算', 'Monthly budget');
  if (status.level === 'over') {
    return t(
      '{0}已用完：已花费 {1}，上限 {2}。扩展不会拦截请求。',
      '{0} exceeded: spent {1} of {2}. Requests are not blocked.',
      period,
      formatMoney(status.spent, status.rule.currency),
      formatMoney(status.limit, status.rule.currency)
    );
  }
  return t(
    '{0}已使用 {1}%：已花费 {2}，上限 {3}',
    '{0} at {1}%: spent {2} of {3}',
    period,
    Math.round(status.ratio * 100),
    formatMoney(status.spent, status.rule.currency),
    formatMoney(status.limit, status.rule.currency)
  );
}

/**
 * 预算提醒去重：同一周期、同一级别只提醒一次。
 * 只提醒，不拦截请求。
 */
export class BudgetWatcher {
  private readonly notified = new Set<string>();

  /** 返回本次需要新提醒的预算状态 */
  check(statuses: readonly BudgetStatus[], now = new Date()): BudgetStatus[] {
    const fresh: BudgetStatus[] = [];
    for (const status of statuses) {
      if (status.level === 'ok') continue;
      const key = `${status.rule.period}|${status.rule.currency}|${status.level}|${
        status.rule.period === 'day' ? dayKey(now) : monthKey(now)
      }`;
      if (this.notified.has(key)) continue;
      this.notified.add(key);
      fresh.push(status);
    }
    return fresh;
  }
}
