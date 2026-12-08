import {
  DEFAULT_IDLE_TIMEOUT_MS,
  HttpError,
  NetworkError,
  TimeoutError,
  httpRequest,
  joinUrl,
  readErrorBody,
  readWithIdleTimeout,
} from '../../shared/http';
import { SseDecoder } from '../openai-compatible/sse';

/** Anthropic 协议版本；服务端按此决定字段与工具格式 */
export const ANTHROPIC_VERSION = '2023-06-01';

export interface AnthropicStreamOptions {
  baseUrl: string;
  /** 对话端点路径，例如 /v1/messages */
  chatPath: string;
  apiKey?: string;
  headers?: Record<string, string>;
  body: Record<string, unknown>;
  signal?: AbortSignal;
  connectTimeoutMs?: number;
  idleTimeoutMs?: number;
}

export interface AnthropicStreamHandle {
  events: AsyncGenerator<string>;
  status: number;
  headers: Headers;
}

/** 发起 Anthropic Messages 流式请求；鉴权用 x-api-key，不是 Bearer */
export async function openAnthropicStream(options: AnthropicStreamOptions): Promise<AnthropicStreamHandle> {
  const url = joinUrl(options.baseUrl, options.chatPath);
  const headers: Record<string, string> = {
    'Content-Type': 'application/json',
    Accept: 'text/event-stream',
    'anthropic-version': ANTHROPIC_VERSION,
    ...options.headers,
  };
  if (options.apiKey) headers['x-api-key'] = options.apiKey;

  const response = await httpRequest(url, {
    method: 'POST',
    headers,
    body: JSON.stringify(options.body),
    signal: options.signal,
    connectTimeoutMs: options.connectTimeoutMs,
  });

  if (!response.ok) {
    const body = await readErrorBody(response);
    throw new HttpError('Anthropic 请求失败', response.status, body, response.headers);
  }

  const contentType = response.headers.get('content-type') ?? '';
  if (contentType.includes('application/json')) {
    const text = await response.text();
    return { status: response.status, headers: response.headers, events: singleEvent(text) };
  }
  if (!response.body) {
    throw new HttpError('服务商返回了空响应体', response.status, '', response.headers);
  }

  const reader = response.body.getReader();
  const idleTimeoutMs = options.idleTimeoutMs ?? DEFAULT_IDLE_TIMEOUT_MS;
  return {
    status: response.status,
    headers: response.headers,
    events: decodeEvents(reader, idleTimeoutMs, options.signal),
  };
}

export async function* decodeEvents(
  reader: ReadableStreamDefaultReader<Uint8Array>,
  idleTimeoutMs: number,
  signal?: AbortSignal
): AsyncGenerator<string> {
  const decoder = new SseDecoder();
  const abort = () => {
    void reader.cancel().catch(() => undefined);
  };
  signal?.addEventListener('abort', abort, { once: true });
  try {
    for await (const chunk of readWithIdleTimeout(reader, idleTimeoutMs, () => undefined)) {
      for (const event of decoder.push(chunk)) yield event;
    }
    if (signal?.aborted) throw new NetworkError('请求已取消', 'ABORT_ERR');
    for (const event of decoder.end()) yield event;
  } catch (error) {
    if (signal?.aborted && !(error instanceof TimeoutError)) {
      throw new NetworkError('请求已取消', 'ABORT_ERR', error);
    }
    throw error;
  } finally {
    signal?.removeEventListener('abort', abort);
    await reader.cancel().catch(() => undefined);
    try {
      reader.releaseLock();
    } catch {
      // 已有未完成的读取时 releaseLock 会抛错，忽略即可
    }
  }
}

export async function* singleEvent(text: string): AsyncGenerator<string> {
  yield text;
}
