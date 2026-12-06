import type { NormalizedUsage } from '../../shared/types';

/**
 * 归一化服务商返回的 usage。
 * 所有字段缺失都保持 undefined（未知），不补 0。
 */
export function normalizeUsage(raw: unknown): NormalizedUsage | undefined {
  if (!raw || typeof raw !== 'object') return undefined;
  const record = raw as Record<string, unknown>;

  const prompt = toCount(record.prompt_tokens) ?? toCount(record.input_tokens);
  const completion = toCount(record.completion_tokens) ?? toCount(record.output_tokens);
  const reasoning =
    toCount(nested(record, 'completion_tokens_details', 'reasoning_tokens')) ??
    toCount(nested(record, 'output_tokens_details', 'reasoning_tokens')) ??
    toCount(record.reasoning_tokens);

  const cacheHit =
    toCount(record.prompt_cache_hit_tokens) ??
    toCount(nested(record, 'prompt_tokens_details', 'cached_tokens')) ??
    toCount(nested(record, 'input_tokens_details', 'cached_tokens')) ??
    toCount(record.cache_read_input_tokens) ??
    toCount(record.cached_tokens);

  let cacheMiss = toCount(record.prompt_cache_miss_tokens);
  if (cacheMiss === undefined && prompt !== undefined && cacheHit !== undefined) {
    cacheMiss = Math.max(0, prompt - cacheHit);
  }

  if (prompt === undefined && completion === undefined && reasoning === undefined && cacheHit === undefined) {
    return undefined;
  }
  const usage: NormalizedUsage = {};
  if (prompt !== undefined) usage.prompt = prompt;
  if (cacheHit !== undefined) usage.cacheHit = cacheHit;
  if (cacheMiss !== undefined) usage.cacheMiss = cacheMiss;
  if (completion !== undefined) usage.completion = completion;
  if (reasoning !== undefined) usage.reasoning = reasoning;
  return usage;
}

function nested(value: Record<string, unknown>, ...keys: string[]): unknown {
  let current: unknown = value;
  for (const key of keys) {
    if (!current || typeof current !== 'object') return undefined;
    current = (current as Record<string, unknown>)[key];
  }
  return current;
}

function toCount(value: unknown): number | undefined {
  if (typeof value === 'number' && Number.isFinite(value) && value >= 0) return Math.floor(value);
  if (typeof value === 'string' && value.trim()) {
    const parsed = Number(value);
    if (Number.isFinite(parsed) && parsed >= 0) return Math.floor(parsed);
  }
  return undefined;
}
