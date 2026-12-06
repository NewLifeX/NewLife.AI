import type { NormalizedUsage } from '../../shared/types';
import { normalizeUsage } from './usage';

/** 协议层错误（SSE 分片无法解析、服务商在流中报错等） */
export class ProtocolError extends Error {
  constructor(message: string) {
    super(message);
    this.name = 'ProtocolError';
  }
}

/** 工具参数不是合法 JSON */
export class ToolArgumentError extends Error {
  constructor(
    message: string,
    readonly toolName: string,
    readonly rawArguments: string
  ) {
    super(message);
    this.name = 'ToolArgumentError';
  }
}

/** 完整工具调用 */
export interface ParsedToolCall {
  id: string;
  name: string;
  arguments: string;
  input: object;
}

/** 流式累积结果 */
export interface StreamResult {
  text: string;
  reasoning: string;
  toolCalls: ParsedToolCall[];
  usage?: NormalizedUsage;
  finishReason?: string;
}

interface ToolCallState {
  index: number;
  id: string;
  name: string;
  arguments: string;
}

/**
 * SSE 解码器。
 * 按 UTF-8 字节增量解码，兼容分片、CRLF、多行 data、注释心跳与跨块事件。
 */
export class SseDecoder {
  private readonly decoder = new TextDecoder('utf-8');
  private buffer = '';
  private dataLines: string[] = [];

  /** 输入一个字节块，返回本次完成的事件 data 列表 */
  push(chunk: Uint8Array): string[] {
    this.buffer += this.decoder.decode(chunk, { stream: true });
    return this.drain(false);
  }

  /** 输入结束，返回剩余事件 */
  end(): string[] {
    this.buffer += this.decoder.decode();
    const events = this.drain(true);
    if (this.buffer.length > 0) {
      this.consumeLine(this.buffer, events);
      this.buffer = '';
    }
    this.flushEvent(events);
    return events;
  }

  private drain(final: boolean): string[] {
    const events: string[] = [];
    let start = 0;
    for (let index = 0; index < this.buffer.length; index++) {
      const char = this.buffer[index];
      if (char !== '\n' && char !== '\r') continue;
      // 末尾单独的 \r 可能是 CRLF 的前半段，等下一块数据再判断
      if (char === '\r' && index + 1 >= this.buffer.length && !final) break;
      const line = this.buffer.slice(start, index);
      if (char === '\r' && this.buffer[index + 1] === '\n') index++;
      this.consumeLine(line, events);
      start = index + 1;
    }
    this.buffer = this.buffer.slice(start);
    return events;
  }

  private consumeLine(line: string, events: string[]): void {
    if (line === '') {
      this.flushEvent(events);
      return;
    }
    if (line.startsWith(':')) return;
    if (!line.startsWith('data:')) return;
    const value = line.slice(5);
    this.dataLines.push(value.startsWith(' ') ? value.slice(1) : value);
  }

  private flushEvent(events: string[]): void {
    if (this.dataLines.length === 0) return;
    events.push(this.dataLines.join('\n'));
    this.dataLines = [];
  }
}

/**
 * 累积流式响应：正文、思考、工具调用分片与用量。
 * 工具参数非法时抛错，绝不静默替换成 `{}`。
 */
export class StreamAccumulator {
  private readonly toolCalls = new Map<number, ToolCallState>();
  private text = '';
  private reasoning = '';
  private usage?: NormalizedUsage;
  private finishReason?: string;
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
      throw new ProtocolError(`无法解析服务商返回的数据块：${truncate(data)}`);
    }
    return this.handlePayload(payload);
  }

  /** 处理解析后的响应块 */
  handlePayload(payload: unknown): { text?: string; reasoning?: string } | undefined {
    if (!payload || typeof payload !== 'object') return undefined;
    const record = payload as Record<string, unknown>;

    if (record.error) {
      const message = extractErrorMessage(record.error);
      throw new ProtocolError(message ?? '服务商在流中返回错误');
    }

    const usage = normalizeUsage(record.usage);
    if (usage) this.usage = mergeUsage(this.usage, usage);

    const choices = record.choices;
    if (!Array.isArray(choices) || choices.length === 0) return undefined;
    const choice = choices[0];
    if (!choice || typeof choice !== 'object') return undefined;
    const choiceRecord = choice as Record<string, unknown>;

    if (typeof choiceRecord.finish_reason === 'string') this.finishReason = choiceRecord.finish_reason;

    const delta = (choiceRecord.delta ?? choiceRecord.message) as Record<string, unknown> | undefined;
    if (!delta || typeof delta !== 'object') return undefined;

    const text = extractText(delta.content);
    const reasoning = extractText(delta.reasoning_content) ?? extractText(delta.reasoning);
    if (text) this.text += text;
    if (reasoning) this.reasoning += reasoning;

    const toolCalls = delta.tool_calls;
    if (Array.isArray(toolCalls)) {
      for (const call of toolCalls) {
        if (!call || typeof call !== 'object') continue;
        const item = call as Record<string, unknown>;
        const index = typeof item.index === 'number' ? item.index : 0;
        const state = this.toolCalls.get(index) ?? { index, id: '', name: '', arguments: '' };
        const id = typeof item.id === 'string' ? item.id : undefined;
        if (id) state.id = id;
        const fn = item.function;
        if (fn && typeof fn === 'object') {
          const fnRecord = fn as Record<string, unknown>;
          if (typeof fnRecord.name === 'string' && fnRecord.name) state.name = fnRecord.name;
          const args = fnRecord.arguments;
          if (typeof args === 'string') state.arguments += args;
          else if (args && typeof args === 'object') state.arguments += JSON.stringify(args);
        }
        this.toolCalls.set(index, state);
      }
    }

    return {
      text: text || undefined,
      reasoning: reasoning || undefined,
    };
  }

  /** 当前是否收到 [DONE] */
  isDone(): boolean {
    return this.done;
  }

  /** 已收到的用量（出错时用于记录部分结果） */
  getUsage(): NormalizedUsage | undefined {
    return this.usage;
  }

  /** 汇总结果并校验工具参数 */
  finish(): StreamResult {
    const toolCalls: ParsedToolCall[] = [...this.toolCalls.values()]
      .sort((a, b) => a.index - b.index)
      .map((state) => {
        if (!state.name) {
          throw new ProtocolError(`服务商返回了缺少名称的工具调用（index=${state.index}）`);
        }
        const id = state.id || `call_${state.index}`;
        const rawArguments = state.arguments.trim();
        let input: object;
        if (!rawArguments) {
          input = {};
        } else {
          try {
            const parsed = JSON.parse(rawArguments);
            input = parsed && typeof parsed === 'object' ? parsed : {};
            if (!parsed || typeof parsed !== 'object') {
              throw new ToolArgumentError('工具参数不是 JSON 对象', state.name, rawArguments);
            }
          } catch (error) {
            if (error instanceof ToolArgumentError) throw error;
            throw new ToolArgumentError(
              `工具 ${state.name} 的参数不是合法 JSON：${truncate(rawArguments)}`,
              state.name,
              rawArguments
            );
          }
        }
        return { id, name: state.name, arguments: rawArguments, input };
      });

    return {
      text: this.text,
      reasoning: this.reasoning,
      toolCalls,
      usage: this.usage,
      finishReason: this.finishReason,
    };
  }
}

function extractText(value: unknown): string {
  if (typeof value === 'string') return value;
  if (Array.isArray(value)) {
    const pieces: string[] = [];
    for (const item of value) {
      if (typeof item === 'string') pieces.push(item);
      else if (item && typeof item === 'object') {
        const text = (item as Record<string, unknown>).text;
        if (typeof text === 'string') pieces.push(text);
      }
    }
    return pieces.join('');
  }
  return '';
}

function extractErrorMessage(error: unknown): string | undefined {
  if (typeof error === 'string') return error;
  if (!error || typeof error !== 'object') return undefined;
  const record = error as Record<string, unknown>;
  const message = record.message ?? record.msg ?? record.error_msg ?? record.code;
  return typeof message === 'string' ? message : undefined;
}

function mergeUsage(previous: NormalizedUsage | undefined, next: NormalizedUsage): NormalizedUsage {
  if (!previous) return next;
  return {
    prompt: next.prompt ?? previous.prompt,
    cacheHit: next.cacheHit ?? previous.cacheHit,
    cacheMiss: next.cacheMiss ?? previous.cacheMiss,
    completion: next.completion ?? previous.completion,
    reasoning: next.reasoning ?? previous.reasoning,
  };
}

function truncate(value: string, limit = 160): string {
  return value.length > limit ? value.slice(0, limit) + '…' : value;
}
