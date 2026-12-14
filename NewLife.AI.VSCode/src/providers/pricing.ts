import type { ModelPricing } from '../shared/types';

/** 汇总后的价格提示，供 VS Code 模型选择器展示 */
export interface PricingHints {
  /** 价格文案，如 “¥2/1M”“$0.1/1M (≈¥0.72)” */
  pricing?: string;
  /** 输入单价（美元 / 百万 token） */
  inputCost?: number;
  /** 输出单价（美元 / 百万 token） */
  outputCost?: number;
  /** 缓存命中输入单价（美元 / 百万 token） */
  cacheCost?: number;
  /** 缓存写入单价（美元 / 百万 token） */
  cacheWriteCost?: number;
  /** 相对成本档：low / medium / high / very_high */
  priceCategory: string;
  /** 模型层级：lightweight / versatile / powerful */
  category: string;
}

export interface PricingOptions {
  /** 内置价格的计价币种；非美元且与价格币种不同时按人民币兑美元换算 */
  catalogCurrency: string;
  /** 一美元折合人民币；<= 0 或缺失按 7.2 */
  usdToCny: number;
  /** 界面语言，决定价格文案是否附另一种货币的参考价 */
  language?: 'zh-cn' | 'en';
}

const DEFAULT_USD_TO_CNY = 7.2;
/** 输入/输出每百万 token 低于该美元单价时，卡片只显示价格文案 */
const CHEAP_THRESHOLD_USD = 0.1;
const CATEGORY_ORDER = ['lightweight', 'versatile', 'powerful'] as const;

/**
 * 把内置计价（任意币种、每 perTokens 个 token）换算成 VS Code 选择器要的
 * “美元 / 百万 token”，同时给出成本档、层级标签与价格文案。
 */
export function buildPricingHints(pricing: ModelPricing | undefined, options: PricingOptions): PricingHints {
  if (!pricing) return { priceCategory: 'medium', category: 'versatile' };

  const factor = toUsdPerMillion(pricing, options);
  const input = scale(pricing.cacheMissInput ?? pricing.cacheHitInput, factor);
  const output = scale(pricing.output, factor);
  const cache = scale(pricing.cacheHitInput, factor);
  const cacheWrite = scale(pricing.cacheWriteInput, factor);

  return {
    pricing: formatPricing(pricing, options),
    inputCost: input,
    outputCost: output,
    cacheCost: cache,
    cacheWriteCost: cacheWrite,
    priceCategory: priceCategoryOf(input, output),
    category: categoryOf(pricing, options),
  };
}

/** 金额换算系数：每 perTokens 单价 → 美元 / 百万 token */
function toUsdPerMillion(pricing: ModelPricing, options: PricingOptions): number {
  const rate = options.usdToCny > 0 ? options.usdToCny : DEFAULT_USD_TO_CNY;
  const factor = 1_000_000 / (pricing.perTokens > 0 ? pricing.perTokens : 1_000_000);
  // 美元原样保留；其余币种一律视为人民币价格，按汇率折算成美元
  const currency = (pricing.currency || 'CNY').toUpperCase();
  return currency === 'USD' ? factor : factor / rate;
}

function isUsd(pricing: ModelPricing): boolean {
  return (pricing.currency || '').toUpperCase() === 'USD';
}

function isCatalogCurrency(pricing: ModelPricing, options: PricingOptions): boolean {
  const catalog = (options.catalogCurrency || 'CNY').toUpperCase();
  return (pricing.currency || catalog).toUpperCase() === catalog;
}

/** 成本档按输入与输出平均价（美元 / 百万 token）判定 */
export function priceCategoryOf(input: number | undefined, output: number | undefined): string {
  const values = [input, output].filter((value): value is number => value !== undefined);
  if (values.length === 0) return 'medium';
  const average = values.reduce((sum, value) => sum + value, 0) / values.length;
  if (average < 1) return 'low';
  if (average < 5) return 'medium';
  if (average < 20) return 'high';
  return 'very_high';
}

/** 层级标签按输入单价（人民币 / 百万 token）分区；没有价格时给通用的 versatile */
function categoryOf(pricing: ModelPricing, options: PricingOptions): (typeof CATEGORY_ORDER)[number] {
  const unit = pricing.cacheMissInput ?? pricing.cacheHitInput;
  if (unit === undefined) return 'versatile';
  const perMillion = (unit * 1_000_000) / (pricing.perTokens > 0 ? pricing.perTokens : 1_000_000);
  const rate = options.usdToCny > 0 ? options.usdToCny : DEFAULT_USD_TO_CNY;
  const cny = isUsd(pricing) ? perMillion * rate : perMillion;
  if (cny < 1) return 'lightweight';
  if (cny < 10) return 'versatile';
  return 'powerful';
}

function formatPricing(pricing: ModelPricing, options: PricingOptions): string | undefined {
  const unit = pricing.cacheMissInput ?? pricing.cacheHitInput;
  if (unit === undefined) return undefined;

  const perMillion = (unit * 1_000_000) / (pricing.perTokens > 0 ? pricing.perTokens : 1_000_000);
  const rate = options.usdToCny > 0 ? options.usdToCny : DEFAULT_USD_TO_CNY;
  // 默认（中文界面）把人民币价格原样展示，英文界面再补美元参考；美元价格反之
  if (isUsd(pricing)) {
    const main = `$${formatAmount(perMillion)}/1M`;
    return options.language === 'en' ? main : `${main} (≈¥${formatAmount(perMillion * rate)})`;
  }
  const main = `¥${formatAmount(perMillion)}/1M`;
  return options.language === 'en' ? `${main} (≈$${formatAmount(perMillion / rate)})` : main;
}

function formatAmount(value: number): string {
  const rounded = Math.round(value * 100) / 100;
  return Number.isInteger(rounded) ? String(rounded) : String(Number(rounded.toFixed(2)));
}

/**
 * BYOK 卡片的成本表只在有数字时展示：极便宜（每百万 token 不到 0.1 美元）时
 * 直接显示价格文案，避免一堆 0.0x 的脏数字。
 */
export function isCheap(pricing: PricingHints): boolean {
  const values = [pricing.inputCost, pricing.outputCost].filter((value): value is number => value !== undefined);
  if (values.length === 0) return false;
  return Math.min(...values) < CHEAP_THRESHOLD_USD;
}

function scale(value: number | undefined, factor: number): number | undefined {
  if (value === undefined || !Number.isFinite(value)) return undefined;
  return Math.round(value * factor * 1_000_000) / 1_000_000;
}
