import type { NormalizedUsage } from '../../shared/types';

/**
 * 把用量编码成 OpenAI 原始 usage 结构，作为 `mimeType='usage'` 的数据部件回传宿主。
 * 携带原始字段而不是归一化字段，让宿主自行决定缓存命中与思考明细；
 * 没有可用 token 数时返回 undefined，避免宿主显示一排 0。
 */
export function buildUsagePayload(usage: NormalizedUsage | undefined): Record<string, unknown> | undefined {
  const prompt = usage?.prompt;
  const completion = usage?.completion;
  if (prompt === undefined && completion === undefined) return undefined;

  const payload: Record<string, unknown> = { prompt_tokens: prompt ?? 0, completion_tokens: completion ?? 0 };
  if (prompt !== undefined && completion !== undefined) payload.total_tokens = prompt + completion;
  if (usage?.cacheHit !== undefined) payload.prompt_tokens_details = { cached_tokens: usage.cacheHit };
  if (usage?.reasoning !== undefined) payload.completion_tokens_details = { reasoning_tokens: usage.reasoning };
  return payload;
}
