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

export interface ResponsesStreamOptions {
  baseUrl: string;
  /** 对话端点路径，例如 /v1/responses */
  chatPath: string;
  apiKey?: string;
  headers?: Record<string, string>;
  body: Record<string, unknown>;
  signal?: AbortSignal;
  connectTimeoutMs?: number;
  idleTimeoutMs?: number;
}

export interface ResponsesStreamHandle {
  /** SSE data 事件；[DONE] 原样产出 */
  events: AsyncGenerator<string>;
  status: number;
  headers: Headers;
}

/**
 * 发起 Responses 流式请求。
 * 与 Chat Completions 共用 SSE 解码与空闲超时，只是请求体与事件语义不同。
 */
export async function openResponsesStream(options: ResponsesStreamOptions): Promise<ResponsesStreamHandle> {
  const url = joinUrl(options.baseUrl, options.chatPath);
  const headers: Record<string, string> = {
    'Content-Type': 'application/json',
    Accept: 'text/event-stream',
    ...options.headers,
  };
  if (options.apiKey) headers.Authorization = 'Bearer ' + options.apiKey;

  const response = await httpRequest(url, {
    method: 'POST',
    headers,
    body: JSON.stringify(options.body),
    signal: options.signal,
    connectTimeoutMs: options.connectTimeoutMs,
  });

  if (!response.ok) {
    const body = await readErrorBody(response);
    throw new HttpError('Responses 请求失败', response.status, body, response.headers);
  }

  const contentType = response.headers.get('content-type') ?? '';
  if (contentType.includes('application/json')) {
    // 部分网关忽略 stream=true，直接返回完整 JSON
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
