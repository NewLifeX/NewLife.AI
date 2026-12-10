import type { DiscoveredModelCacheEntry, ModelOverride, ModelPricing } from '../shared/types';
import { t } from '../shared/i18n';
import type { CatalogModel } from './catalog';
import { CATALOG_VERSION } from './catalog';

/** 元数据来源 */
export type MetaSource = 'user' | 'provider' | 'catalog' | 'unknown';

/** 合并后的模型信息，用于注册到 VS Code */
export interface ResolvedModel {
  vendor: string;
  id: string;
  /** 显示名 */
  name: string;
  /** 来源说明，如“阿里云百炼” */
  detail: string;
  family: string;
  version: string;
  maxInputTokens: number;
  maxOutputTokens: number;
  capabilities: { imageInput: boolean; toolCalling: boolean };
  thinking: boolean;
  /** 可选推理档位（不含“关闭”）；由内置目录提供 */
  reasoningEfforts?: readonly string[];
  /** 默认推理档位；`none` 表示默认关闭思考 */
  defaultReasoningEffort?: string;
  pricing?: ModelPricing;
  metaSources: Record<'name' | 'maxInputTokens' | 'maxOutputTokens' | 'imageInput' | 'toolCalling' | 'pricing', MetaSource>;
  /** 缺少必要参数，需要用户确认后才能启用 */
  needsConfiguration: boolean;
  notes?: string;
}

export interface ResolveInput {
  vendor: string;
  modelId: string;
  providerName: string;
  override?: ModelOverride;
  pricingOverride?: ModelPricing;
  discovered?: DiscoveredModelCacheEntry;
  catalog?: CatalogModel;
}

/**
 * 三源合并：用户覆盖 > 服务商返回 > 内置目录 > 未知。
 * 每个字段单独记录来源，避免混合来源被一个标签掩盖。
 */
export function resolveModel(input: ResolveInput): ResolvedModel {
  const { vendor, modelId, providerName, override, pricingOverride, discovered, catalog } = input;

  // 知识库与发现接口给的是总上下文；VS Code 的上下文环 = maxInputTokens + maxOutputTokens。
  // 同时遵守 DeepSeek 官方约定：输入上限 655360、输出上限 393216（合计约 1M），
  // 这样较大的一方（候选值是 393216）不会被压成输出 token，避免环显示成「0/1M 但已用 120K」的错位。
  // 纯文本模型按官方「输入约为输出两倍」拆分；支持图片的模型官方无此约定，按「输出取余额一半」拆分。
  const contextWindow = firstPositive(discovered?.contextWindow, catalog?.contextWindow);
  const maxOutputRaw = firstPositive(override?.maxOutputTokens, discovered?.maxOutputTokens, catalog?.maxOutputTokens);
  const imageInput = firstBoolean(override?.imageInput, discovered?.imageInput, catalog?.imageInput) ?? false;
  const outputShare = imageInput ? 0.5 : 1 / 3;
  const maxOutputTokens = maxOutputRaw && contextWindow ? Math.min(maxOutputRaw, Math.floor(contextWindow * outputShare)) : maxOutputRaw;
  const derivedInput = contextWindow
    ? maxOutputTokens
      ? Math.max(contextWindow - maxOutputTokens, 1)
      : contextWindow
    : undefined;
  const maxInputTokens = firstPositive(override?.maxInputTokens, derivedInput);

  const toolCalling = firstBoolean(override?.toolCalling, discovered?.toolCalling, catalog?.toolCalling) ?? false;
  const thinking = firstBoolean(override?.thinking, catalog?.thinking) ?? false;

  const name = firstText(override?.name, catalog?.displayName, discovered?.name) ?? modelId;
  const pricing = override?.pricing ?? pricingOverride ?? discovered?.pricing ?? catalog?.pricing;

  const metaSources: ResolvedModel['metaSources'] = {
    name: sourceOf(override?.name, catalog?.displayName, discovered?.name),
    maxInputTokens:
      override?.maxInputTokens !== undefined
        ? 'user'
        : derivedInput !== undefined
          ? discovered?.contextWindow !== undefined
            ? 'provider'
            : 'catalog'
          : 'unknown',
    maxOutputTokens: sourceOf(override?.maxOutputTokens, discovered?.maxOutputTokens, catalog?.maxOutputTokens),
    imageInput: sourceOf(override?.imageInput, discovered?.imageInput, catalog?.imageInput),
    toolCalling: sourceOf(override?.toolCalling, discovered?.toolCalling, catalog?.toolCalling),
    pricing: override?.pricing
      ? 'user'
      : pricingOverride
        ? 'user'
        : discovered?.pricing
          ? 'provider'
          : catalog?.pricing
            ? 'catalog'
            : 'unknown',
  };

  return {
    vendor,
    id: modelId,
    name,
    detail: providerName,
    family: catalog?.family ?? guessedFamily(modelId),
    version: catalog ? CATALOG_VERSION : '1',
    maxInputTokens: maxInputTokens ?? 0,
    maxOutputTokens: maxOutputTokens ?? 0,
    capabilities: { imageInput, toolCalling },
    thinking,
    // 推理档位目前只有 DeepSeek 官方请求会读取；其它服务商展示了也无效，直接不暴露
    reasoningEfforts: vendor === 'deepseek' ? catalog?.reasoningEfforts : undefined,
    defaultReasoningEffort: vendor === 'deepseek' ? catalog?.defaultReasoningEffort : undefined,
    pricing,
    metaSources,
    needsConfiguration: (maxInputTokens ?? 0) <= 0 || (maxOutputTokens ?? 0) <= 0,
    notes: catalog?.notes,
  };
}

/** 生成给用户看的合并说明 */
export function describeSources(model: ResolvedModel): string {
  const labels: Record<MetaSource, string> = {
    user: t('用户设置', 'user'),
    provider: t('服务商返回', 'provider'),
    catalog: t('内置目录', 'catalog'),
    unknown: t('未知', 'unknown'),
  };
  const parts: string[] = [];
  for (const key of ['maxInputTokens', 'maxOutputTokens', 'imageInput', 'toolCalling', 'pricing'] as const) {
    const source = model.metaSources[key];
    if (source !== 'unknown') parts.push(`${key}=${labels[source]}`);
  }
  return parts.join(', ');
}

function firstPositive(...values: Array<number | undefined>): number | undefined {
  for (const value of values) {
    if (typeof value === 'number' && Number.isFinite(value) && value > 0) return value;
  }
  return undefined;
}

function firstBoolean(...values: Array<boolean | undefined>): boolean | undefined {
  for (const value of values) {
    if (typeof value === 'boolean') return value;
  }
  return undefined;
}

function firstText(...values: Array<string | undefined>): string | undefined {
  for (const value of values) {
    if (typeof value === 'string' && value.trim()) return value.trim();
  }
  return undefined;
}

function sourceOf(...values: Array<string | number | boolean | undefined>): MetaSource {
  const [user, provider, catalog] = values;
  if (user !== undefined) return 'user';
  if (provider !== undefined) return 'provider';
  if (catalog !== undefined) return 'catalog';
  return 'unknown';
}

/** 仅用于选择器分组名的兜底，不参与能力推断 */
function guessedFamily(modelId: string): string {
  const match = modelId.match(/^[A-Za-z0-9]+/);
  return match ? match[0].toLowerCase() : modelId;
}
