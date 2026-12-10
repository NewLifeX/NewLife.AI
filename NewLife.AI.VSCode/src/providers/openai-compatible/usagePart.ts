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

  // 宿主按「prompt + completion」计算已用上下文，两个字段缺一就要补齐：
  // 只拿到 prompt 时 completion 记 0；只拿到 completion 时 prompt 记本地估算值（至少 1，避免总用量为 0）。
  const finalPrompt = prompt ?? Math.max(1, (usage?.cacheHit ?? 0) + (usage?.cacheMiss ?? 0));
  const finalCompletion = completion ?? 0;

  const payload: Record<string, unknown> = { prompt_tokens: finalPrompt, completion_tokens: finalCompletion };
  payload.total_tokens = finalPrompt + finalCompletion;
  if (usage?.cacheHit !== undefined) payload.prompt_tokens_details = { cached_tokens: usage.cacheHit };
  if (usage?.reasoning !== undefined) payload.completion_tokens_details = { reasoning_tokens: usage.reasoning };
  return payload;
}
