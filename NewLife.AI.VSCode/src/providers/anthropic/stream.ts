import type { NormalizedUsage } from '../../shared/types';
import type { ParsedToolCall, StreamResult } from '../openai-compatible/stream';
import { ProtocolError, ToolArgumentError } from '../openai-compatible/stream';

/**
 * Anthropic Messages 的 SSE 累积器。
 *
 * 事件序列：message_start → content_block_start / content_block_delta … → message_delta → message_stop。
 * 增量只有三种：text_delta、thinking_delta、input_json_delta。
 */
export class AnthropicAccumulator {
  private text = '';
  private reasoning = '';
  private usage: NormalizedUsage | undefined;
  /** 按 content block index 归集 */
  private readonly blocks = new Map<number, AnthropicBlockState>();
  private finishReason: string | undefined;
  private done = false;

  /** 处理一条 SSE data；返回本次新增的正文与思考文本 */
  handleData(data: string): { text?: string; reasoning?: string } | undefined {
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

  /** 处理解析后的事件 */
  handlePayload(payload: unknown): { text?: string; reasoning?: string } | undefined {
    if (!payload || typeof payload !== 'object') return undefined;
    const event = payload as Record<string, unknown>;
    const type = typeof event.type === 'string' ? event.type : '';

    if (type === 'error') {
      const message = extractErrorMessage(event.error ?? event.message);
      const errorType = nested(event, 'error', 'type');
      if (errorType === 'overloaded_error' || errorType === 'rate_limit_error') {
        throw new ProtocolError('服务商繁忙：' + (message ?? errorType));
      }
      throw new ProtocolError(message ?? '服务商在流中返回错误');
    }
    if (type === 'message_stop') {
      this.done = true;
      return undefined;
    }

    if (type === 'message_start') {
      this.collectUsage(nested(event, 'message', 'usage'), false);
      return undefined;
    }

    if (type === 'content_block_start') {
      const index = typeof event.index === 'number' ? event.index : 0;
      const block = event.content_block;
      if (block && typeof block === 'object') {
        const record = block as Record<string, unknown>;
        const state = this.block(index);
        state.type = typeof record.type === 'string' ? record.type : 'text';
        if (typeof record.id === 'string') state.id = record.id;
        if (typeof record.name === 'string') state.name = record.name;
      }
      return undefined;
    }

    if (type === 'content_block_delta') {
      const index = typeof event.index === 'number' ? event.index : 0;
      const delta = event.delta;
      if (!delta || typeof delta !== 'object') return undefined;
      const record = delta as Record<string, unknown>;
      const deltaType = typeof record.type === 'string' ? record.type : '';
      const state = this.block(index);
      if (deltaType === 'input_json_delta') {
        const partial = typeof record.partial_json === 'string' ? record.partial_json : '';
        if (partial) state.arguments += partial;
        return undefined;
      }
      const piece = typeof record.text === 'string' ? record.text : typeof record.thinking === 'string' ? record.thinking : '';
      if (!piece) return undefined;
      if (deltaType === 'thinking_delta') {
        this.reasoning += piece;
        state.thinking += piece;
        return { reasoning: piece };
      }
      this.text += piece;
      state.text += piece;
      return { text: piece };
    }

    if (type === 'message_delta') {
      const stopReason = nested(event, 'delta', 'stop_reason');
      if (typeof stopReason === 'string') this.finishReason = stopReason;
      this.collectUsage(event.usage, true);
      return undefined;
    }

    return undefined;
  }

  /** 是否收到 message_stop */
  isDone(): boolean {
    return this.done;
  }

  /** 已收到的用量（出错时记录部分结果） */
  getUsage(): NormalizedUsage | undefined {
    return this.usage;
  }

  /** 汇总结果并校验工具参数 */
  finish(): StreamResult {
    const toolCalls: ParsedToolCall[] = [...this.blocks.entries()]
      .filter(([, state]) => state.type === 'tool_use' && state.name)
      .sort(([a], [b]) => a - b)
      .map(([index, state]) => {
        const rawArguments = state.arguments.trim();
        return {
          id: state.id || 'call_' + index,
          name: state.name,
          arguments: rawArguments,
          input: parseArguments(state.name, rawArguments),
        };
      });

    return {
      text: this.text,
      reasoning: this.reasoning,
      toolCalls,
      usage: this.usage,
      finishReason: this.finishReason,
    };
  }

  private block(index: number): AnthropicBlockState {
    let state = this.blocks.get(index);
    if (!state) {
      state = { type: 'text', id: '', name: '', arguments: '', text: '', thinking: '' };
      this.blocks.set(index, state);
    }
    return state;
  }

  private collectUsage(raw: unknown, merge: boolean): void {
    if (!raw || typeof raw !== 'object') return;
    const record = raw as Record<string, unknown>;
    const prompt = toCount(record.input_tokens);
    const completion = toCount(record.output_tokens);
    const cached = toCount(record.cache_read_input_tokens);
    const cacheMiss = toCount(record.cache_creation_input_tokens);
    const next: NormalizedUsage = merge && this.usage ? { ...this.usage } : {};
    // Anthropic 的 input_tokens 不含缓存部分，这里折算成总输入，便于与其它服务商对齐
    if (prompt !== undefined) next.prompt = prompt + (cached ?? 0) + (cacheMiss ?? 0);
    if (completion !== undefined) next.completion = completion;
    if (cached !== undefined) next.cacheHit = cached;
    if (cacheMiss !== undefined) next.cacheMiss = cacheMiss;
    else if (next.prompt !== undefined && next.cacheHit !== undefined) {
      next.cacheMiss = Math.max(0, next.prompt - next.cacheHit);
    }
    if (Object.keys(next).length > 0) this.usage = next;
  }
}

interface AnthropicBlockState {
  type: string;
  id: string;
  name: string;
  arguments: string;
  text: string;
  thinking: string;
}

function parseArguments(name: string, rawArguments: string): object {
  if (!rawArguments) return {};
  let parsed: unknown;
  try {
    parsed = JSON.parse(rawArguments);
  } catch {
    throw new ToolArgumentError('工具 ' + name + ' 的参数不是合法 JSON：' + truncate(rawArguments), name, rawArguments);
  }
  if (!parsed || typeof parsed !== 'object' || Array.isArray(parsed)) {
    throw new ToolArgumentError('工具参数不是 JSON 对象', name, rawArguments);
  }
  return parsed as object;
}

function extractErrorMessage(value: unknown): string | undefined {
  if (typeof value === 'string') return value;
  if (!value || typeof value !== 'object') return undefined;
  const message = (value as Record<string, unknown>).message ?? (value as Record<string, unknown>).type;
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
  if (typeof value === 'string' && value.trim()) {
    const parsed = Number(value);
    if (Number.isFinite(parsed) && parsed >= 0) return Math.floor(parsed);
  }
  return undefined;
}

function truncate(value: string, limit = 160): string {
  return value.length > limit ? value.slice(0, limit) + '…' : value;
}
