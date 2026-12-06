import type { ModelPricing, NormalizedUsage } from '../shared/types';
import { t } from '../shared/i18n';

/** 计价结果。amount 为 null 表示无法计算，不伪装成 0 */
export interface CostResult {
  amount: number | null;
  currency: string | null;
  /** 是否包含估算成分（如缺少缓存明细时按未命中价估算） */
  estimated: boolean;
  reason?: string;
}

/** 计价：cacheHit×命中价 + cacheMiss×未命中价 + completion×输出价 */
export function calculateCost(usage: NormalizedUsage | undefined, pricing: ModelPricing | undefined): CostResult {
  if (!pricing) return { amount: null, currency: null, estimated: false, reason: '缺少计价数据' };
  if (!usage) return { amount: null, currency: pricing.currency, estimated: false, reason: '缺少用量数据' };

  const perTokens = pricing.perTokens > 0 ? pricing.perTokens : 1_000_000;
  let estimated = false;
  const parts: Array<[number, number]> = [];
  const prompt =
    usage.prompt ??
    (usage.cacheHit !== undefined && usage.cacheMiss !== undefined ? usage.cacheHit + usage.cacheMiss : undefined);

  if (prompt !== undefined) {
    if (usage.cacheHit !== undefined && usage.cacheMiss !== undefined) {
      if (pricing.cacheMissInput === undefined) {
        return { amount: null, currency: pricing.currency, estimated: false, reason: '缺少输入未命中价格' };
      }
      let hitPrice = pricing.cacheHitInput;
      if (hitPrice === undefined) {
        hitPrice = pricing.cacheMissInput;
        estimated = true;
      }
      parts.push([usage.cacheHit, hitPrice]);
      parts.push([usage.cacheMiss, pricing.cacheMissInput]);
    } else {
      if (pricing.cacheMissInput === undefined) {
        return { amount: null, currency: pricing.currency, estimated: false, reason: '缺少输入价格' };
      }
      // 缓存明细未知：全部按未命中价估算，并明确标注
      parts.push([prompt, pricing.cacheMissInput]);
      estimated = true;
    }
  } else if (usage.completion !== undefined) {
    return { amount: null, currency: pricing.currency, estimated: false, reason: '缺少输入用量' };
  }

  if (usage.completion !== undefined) {
    if (pricing.output === undefined) {
      return { amount: null, currency: pricing.currency, estimated: false, reason: '缺少输出价格' };
    }
    parts.push([usage.completion, pricing.output]);
  }

  if (parts.length === 0) {
    return { amount: null, currency: pricing.currency, estimated: false, reason: '缺少用量数据' };
  }

  let numerator = 0;
  for (const [tokens, price] of parts) {
    numerator += Math.round(tokens) * Math.round(price * 1e6);
  }
  const amount = numerator / (perTokens * 1e6);
  return {
    amount: Math.round(amount * 1e6) / 1e6,
    currency: pricing.currency,
    estimated,
  };
}

/** 金额显示：小金额保留更多小数位，避免总是显示 0.00 */
export function formatMoney(amount: number | null | undefined, currency: string | null | undefined): string {
  if (amount === null || amount === undefined) return t('未知', 'unknown');
  const symbol = currency === 'CNY' ? '¥' : currency === 'USD' ? '$' : '';
  const abs = Math.abs(amount);
  const digits = abs === 0 ? 2 : abs < 0.01 ? 6 : abs < 1 ? 4 : 2;
  const text = amount.toFixed(digits).replace(/0+$/, '').replace(/\.$/, '');
  return symbol ? `${symbol}${text}` : `${text} ${currency ?? ''}`.trim();
}

/** 多币种一起展示，避免只显示一种货币 */
export function formatCosts(costs: Record<string, number>): string {
  const currencies = Object.keys(costs).sort();
  if (currencies.length === 0) return t('未知', 'unknown');
  return currencies.map((currency) => formatMoney(costs[currency], currency)).join(' + ');
}

/** 汇总多币种金额，避免把不同币种相加 */
export function sumMoney(target: Record<string, number>, amount: number | null | undefined, currency: string | null | undefined): void {
  if (amount === null || amount === undefined || !currency) return;
  target[currency] = Math.round(((target[currency] ?? 0) + amount) * 1e6) / 1e6;
}

/** 选择主币种用于状态栏展示 */
export function primaryCurrency(costs: Record<string, number>): string | undefined {
  const entries = Object.entries(costs);
  if (entries.length === 0) return undefined;
  entries.sort((a, b) => b[1] - a[1]);
  return entries[0][0];
}
