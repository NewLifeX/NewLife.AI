import type { NormalizedUsage } from '../../shared/types';
import type { ParsedToolCall, StreamResult } from '../openai-compatible/stream';
import { ProtocolError } from '../openai-compatible/stream';

/**
 * Gemini streamGenerateContent?alt=sse 的累积器。
 *
 * 每块是 {candidates:[{content:{parts:[...]}, finishReason}], usageMetadata}，
 * 工具调用在 functionCall 里一次性给全，不流式分片。
 */
export class GeminiAccumulator {
  private text = '';
  private reasoning = '';
  private usage: NormalizedUsage | undefined;
  private finishReason: string | undefined;
  private done = false;
  private readonly toolCalls: ParsedToolCall[] = [];

  /** 处理一条 SSE data；返回本次新增的正文 */
  handleData(data: string): { text?: string } | undefined {
    if (data === '[DONE]') {
      this.done = true;
      return undefined;
    }
    let payload: unknown;
    try {
      payload = JSON.parse(data);
    } catch {
      throw new ProtocolError('无法解析服务商返回的数据块：' + truncate(data));
    }
    return this.handlePayload(payload);
  }

  /** 处理解析后的响应块 */
  handlePayload(payload: unknown): { text?: string } | undefined {
    if (!payload || typeof payload !== 'object') return undefined;
    const record = payload as Record<string, unknown>;

    if (record.error) {
      throw new ProtocolError(extractErrorMessage(record.error) ?? '服务商在流中返回错误');
    }

    const usage = normalizeGeminiUsage(record.usageMetadata);
    if (usage) this.usage = { ...this.usage, ...usage };

    const candidates = record.candidates;
    if (!Array.isArray(candidates) || candidates.length === 0) return undefined;
    const candidate = candidates[0];
    if (!candidate || typeof candidate !== 'object') return undefined;
    const candidateRecord = candidate as Record<string, unknown>;
    const finish = candidateRecord.finishReason;
    if (typeof finish === 'string') this.finishReason = finish;

    const parts = nested(candidateRecord, 'content', 'parts');
    if (!Array.isArray(parts)) return undefined;

    let added = '';
    for (const part of parts) {
      if (!part || typeof part !== 'object') continue;
      const item = part as Record<string, unknown>;
      const functionCall = item.functionCall;
      if (functionCall && typeof functionCall === 'object') {
        const call = functionCall as Record<string, unknown>;
        const name = typeof call.name === 'string' ? call.name : '';
        if (!name) throw new ProtocolError('服务商返回了缺少名称的工具调用');
        const args = isPlainObject(call.args) ? (call.args as object) : {};
        this.toolCalls.push({
          id: typeof call.id === 'string' && call.id ? call.id : 'call_' + this.toolCalls.length,
          name,
          arguments: safeStringify(args),
          input: args,
        });
        continue;
      }
      const text = typeof item.text === 'string' ? item.text : '';
      if (!text) continue;
      if (item.thought === true) this.reasoning += text;
      else {
        this.text += text;
        added += text;
      }
    }
    return added ? { text: added } : undefined;
  }

  /** 是否收到结束原因 */
  isDone(): boolean {
    return this.done;
  }

  /** 已收到的用量（出错时记录部分结果） */
  getUsage(): NormalizedUsage | undefined {
    return this.usage;
  }

  /** 汇总结果 */
  finish(): StreamResult {
    return {
      text: this.text,
      reasoning: this.reasoning,
      toolCalls: this.toolCalls,
      usage: this.usage,
      finishReason: this.finishReason,
    };
  }
}

function normalizeGeminiUsage(raw: unknown): NormalizedUsage | undefined {
  if (!raw || typeof raw !== 'object') return undefined;
  const record = raw as Record<string, unknown>;
  const prompt = toCount(record.promptTokenCount);
  const completion = toCount(record.candidatesTokenCount);
  const reasoning = toCount(record.thoughtsTokenCount);
  const cached = toCount(record.cachedContentTokenCount);
  const usage: NormalizedUsage = {};
  if (prompt !== undefined) usage.prompt = prompt;
  if (completion !== undefined) usage.completion = completion;
  if (reasoning !== undefined) usage.reasoning = reasoning;
  if (cached !== undefined) {
    usage.cacheHit = cached;
    if (prompt !== undefined) usage.cacheMiss = Math.max(0, prompt - cached);
  }
  return Object.keys(usage).length > 0 ? usage : undefined;
}

function extractErrorMessage(value: unknown): string | undefined {
  if (typeof value === 'string') return value;
  if (!value || typeof value !== 'object') return undefined;
  const message = (value as Record<string, unknown>).message;
  return typeof message === 'string' ? message : undefined;
}

function nested(value: unknown, ...keys: string[]): unknown {
  let current: unknown = value;
  for (const key of keys) {
    if (!current || typeof current !== 'object') return undefined;
    current = (current as Record<string, unknown>)[key];
  }
  return current;
}

function toCount(value: unknown): number | undefined {
  if (typeof value === 'number' && Number.isFinite(value) && value >= 0) return Math.floor(value);
  return undefined;
}

function safeStringify(value: unknown): string {
  try {
    return JSON.stringify(value);
  } catch {
    return '{}';
  }
}

function isPlainObject(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

function truncate(value: string, limit = 160): string {
  return value.length > limit ? value.slice(0, limit) + '…' : value;
}
