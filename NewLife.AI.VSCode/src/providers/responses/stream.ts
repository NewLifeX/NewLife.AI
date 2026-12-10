import type { NormalizedUsage } from '../../shared/types';
import type { ParsedToolCall, StreamResult } from '../openai-compatible/stream';
import { ProtocolError, ToolArgumentError } from '../openai-compatible/stream';

/**
 * OpenAI Responses API 的 SSE 事件累积器。
 *
 * 与 Chat Completions 的差异：
 * - 文本、思考、工具参数都是带 item_id / output_index 的增量事件；
 * - 结束信号是 response.completed 而不是 [DONE]（部分网关两者都给）；
 * - 错误可能在 HTTP 200 的流里以 error / response.failed 事件返回。
 */
export class ResponsesAccumulator {
  private text = '';
  private reasoning = '';
  private usage?: NormalizedUsage;
  private status?: string;
  private done = false;
  /** 按 output_index 归集输出项；缺少索引时退回 item_id */
  private readonly items = new Map<string, ResponsesItemState>();
  private readonly toolCalls: ParsedToolCall[] = [];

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

    if (type === 'error' || type === 'response.failed') {
      throw new ProtocolError(extractErrorMessage(event) ?? '服务商在流中返回错误');
    }
    if (type === 'response.completed' || type === 'response.done' || type === 'response.incomplete') {
      this.done = true;
      const response = event.response;
      if (response && typeof response === 'object') this.collectResponse(response as Record<string, unknown>);
      return undefined;
    }

    if (type === 'response.output_text.delta') {
      const delta = typeof event.delta === 'string' ? event.delta : '';
      if (!delta) return undefined;
      this.text += delta;
      this.item(this.itemKey(event)).text += delta;
      return { text: delta };
    }

    if (type === 'response.refusal.delta') {
      const delta = typeof event.delta === 'string' ? event.delta : '';
      if (!delta) return undefined;
      this.text += delta;
      return { text: delta };
    }

    if (type === 'response.reasoning_summary_text.delta' || type === 'response.reasoning_text.delta') {
      const delta = typeof event.delta === 'string' ? event.delta : '';
      if (!delta) return undefined;
      this.reasoning += delta;
      return { reasoning: delta };
    }

    if (type === 'response.output_item.added' || type === 'response.output_item.done') {
      const item = event.item;
      if (item && typeof item === 'object') this.registerItem(item as Record<string, unknown>, this.itemKey(event));
      return undefined;
    }

    if (type === 'response.function_call_arguments.delta') {
      const delta = typeof event.delta === 'string' ? event.delta : '';
      if (delta) this.item(this.itemKey(event)).arguments += delta;
      return undefined;
    }

    if (type === 'response.function_call_arguments.done') {
      const args = typeof event.arguments === 'string' ? event.arguments : '';
      if (args) this.item(this.itemKey(event)).arguments = args;
      return undefined;
    }

    return undefined;
  }

  /** 是否收到完成事件 */
  isDone(): boolean {
    return this.done;
  }

  /** 已收到的用量（出错时记录部分结果） */
  getUsage(): NormalizedUsage | undefined {
    return this.usage;
  }

  /** 汇总结果并校验工具参数 */
  finish(): StreamResult {
    if (this.toolCalls.length === 0) this.flushToolCalls();
    let text = this.text;
    if (!text) {
      for (const item of this.items.values()) {
        if (item.type === 'message' || item.type === 'text') text += item.text;
      }
    }
    return {
      text,
      reasoning: this.reasoning,
      toolCalls: this.toolCalls,
      usage: this.usage,
      finishReason: this.status,
    };
  }

  private flushToolCalls(): void {
    const states = [...this.items.values()]
      .filter((item) => item.type === 'function_call' && item.name)
      .sort((a, b) => a.order - b.order);
    for (const item of states) {
      const rawArguments = item.arguments.trim();
      this.toolCalls.push({
        id: item.callId || item.key || 'call_' + item.name,
        name: item.name,
        arguments: rawArguments,
        input: parseArguments(item.name, rawArguments),
      });
    }
  }

  private itemKey(event: Record<string, unknown>): string {
    const index = event.output_index;
    if (typeof index === 'number') return '#' + index;
    const id = event.item_id;
    if (typeof id === 'string' && id) return id;
    return '#0';
  }

  private item(key: string): ResponsesItemState {
    let state = this.items.get(key);
    if (!state) {
      state = { key, order: this.items.size, type: 'unknown', name: '', callId: '', arguments: '', text: '' };
      this.items.set(key, state);
    }
    return state;
  }

  private registerItem(item: Record<string, unknown>, key: string): void {
    const state = this.item(key);
    const type = typeof item.type === 'string' ? item.type : '';
    if (type) state.type = type;
    if (typeof item.name === 'string') state.name = item.name;
    const callId = item.call_id ?? item.id;
    if (typeof callId === 'string' && callId) state.callId = callId;
    const args = item.arguments;
    if (typeof args === 'string' && args) state.arguments = args;
    const content = item.content;
    if (Array.isArray(content)) {
      for (const part of content) {
        const text = nested(part, 'text');
        if (typeof text === 'string') state.text += text;
      }
    }
    if (typeof item.text === 'string') state.text += item.text;
  }

  private collectResponse(response: Record<string, unknown>): void {
    if (typeof response.status === 'string') this.status = response.status;

    const rawUsage = response.usage;
    if (rawUsage && typeof rawUsage === 'object') {
      const record = rawUsage as Record<string, unknown>;
      const prompt = toCount(record.input_tokens);
      const completion = toCount(record.output_tokens);
      const cached = toCount(nested(record, 'input_tokens_details', 'cached_tokens'));
      const reasoning = toCount(nested(record, 'output_tokens_details', 'reasoning_tokens'));
      const normalized: NormalizedUsage = {};
      if (prompt !== undefined) normalized.prompt = prompt;
      if (completion !== undefined) normalized.completion = completion;
      if (cached !== undefined) normalized.cacheHit = cached;
      if (prompt !== undefined && cached !== undefined) normalized.cacheMiss = Math.max(0, prompt - cached);
      if (reasoning !== undefined) normalized.reasoning = reasoning;
      if (Object.keys(normalized).length > 0) this.usage = normalized;
    }

    if (!this.reasoning) {
      const summary = response.reasoning;
      if (Array.isArray(summary)) {
        for (const part of summary) {
          const text = nested(part, 'text');
          if (typeof text === 'string') this.reasoning += text;
        }
      }
    }

    const output = response.output;
    if (Array.isArray(output)) {
      output.forEach((item, index) => {
        if (!item || typeof item !== 'object') return;
        const record = item as Record<string, unknown>;
        this.registerItem(record, '#' + index);
        // function_call 的完整参数在 output_item 里，增量可能被网关省掉
        if (record.type === 'function_call' && typeof record.arguments === 'string' && record.arguments) {
          this.item('#' + index).arguments = record.arguments;
        }
      });
    }

    if (typeof response.output_text === 'string' && !this.text) this.text = response.output_text;
    this.flushToolCalls();
  }
}

interface ResponsesItemState {
  key: string;
  order: number;
  type: string;
  name: string;
  callId: string;
  arguments: string;
  text: string;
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

function extractErrorMessage(event: Record<string, unknown>): string | undefined {
  const direct = event.message ?? event.error;
  if (typeof direct === 'string') return direct;
  if (direct && typeof direct === 'object') {
    const record = direct as Record<string, unknown>;
    const message = record.message ?? record.code;
    if (typeof message === 'string') return message;
  }
  const error = nested(event, 'response', 'error');
  if (typeof error === 'string') return error;
  if (error && typeof error === 'object') {
    const message = (error as Record<string, unknown>).message ?? (error as Record<string, unknown>).code;
    if (typeof message === 'string') return message;
  }
  return undefined;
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
