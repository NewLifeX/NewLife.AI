import { httpRequest, HttpError, joinUrl, readErrorBody, readWithIdleTimeout, DEFAULT_IDLE_TIMEOUT_MS, NetworkError, TimeoutError } from '../../shared/http';
import { SseDecoder } from './stream';

export interface ChatStreamOptions {
  baseUrl: string;
  chatPath: string;
  apiKey?: string;
  /** 非敏感请求头 */
  headers?: Record<string, string>;
  /** 请求体（已构造好的 OpenAI 兼容结构） */
  body: Record<string, unknown>;
  signal?: AbortSignal;
  connectTimeoutMs?: number;
  idleTimeoutMs?: number;
}

export interface ChatStreamHandle {
  /** SSE data 事件；`[DONE]` 会原样产出 */
  events: AsyncGenerator<string>;
  status: number;
  headers: Headers;
}

/**
 * 发起流式对话请求。
 * 连接阶段失败直接抛 HttpError / NetworkError；进入流后按 SSE 事件产出。
 */
export async function openChatStream(options: ChatStreamOptions): Promise<ChatStreamHandle> {
  const url = joinUrl(options.baseUrl, options.chatPath);
  const headers: Record<string, string> = {
    'Content-Type': 'application/json',
    Accept: 'text/event-stream',
    ...options.headers,
  };
  if (options.apiKey) headers.Authorization = `Bearer ${options.apiKey}`;

  const response = await httpRequest(url, {
    method: 'POST',
    headers,
    body: JSON.stringify(options.body),
    signal: options.signal,
    connectTimeoutMs: options.connectTimeoutMs,
  });

  if (!response.ok) {
    const body = await readErrorBody(response);
    throw new HttpError(`对话请求失败（HTTP ${response.status}）`, response.status, body, response.headers);
  }

  const contentType = response.headers.get('content-type') ?? '';
  if (contentType.includes('application/json')) {
    // 某些端点忽略 stream=true，直接返回完整 JSON
    const text = await response.text();
    return {
      status: response.status,
      headers: response.headers,
      events: singleEvent(text),
    };
  }
  if (!response.body) {
    throw new HttpError('服务商返回了空响应体', response.status, '', response.headers);
  }

  const reader = response.body.getReader();
  const idleTimeoutMs = options.idleTimeoutMs ?? DEFAULT_IDLE_TIMEOUT_MS;
  const events = decodeEvents(reader, idleTimeoutMs, options.signal);
  return { status: response.status, headers: response.headers, events };
}

async function* decodeEvents(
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
    // 提前结束（例如收到 [DONE]）或超时时都要释放连接
    await reader.cancel().catch(() => undefined);
    try {
      reader.releaseLock();
    } catch {
      // 已有未完成的读取时 releaseLock 会抛错，忽略即可
    }
  }
}

async function* singleEvent(text: string): AsyncGenerator<string> {
  yield text;
}
