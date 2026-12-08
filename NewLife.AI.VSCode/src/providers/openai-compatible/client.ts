import { httpRequest, HttpError, joinUrl, readErrorBody, readWithIdleTimeout, DEFAULT_IDLE_TIMEOUT_MS, NetworkError, TimeoutError } from '../../shared/http';
import { SseDecoder } from './sse';
import { StreamAccumulator } from './stream';
import { openResponsesStream } from '../responses/client';
import { openAnthropicStream } from '../anthropic/client';
import { openGeminiStream } from '../gemini/client';
import { ResponsesAccumulator } from '../responses/stream';
import { AnthropicAccumulator } from '../anthropic/stream';
import { GeminiAccumulator } from '../gemini/stream';
import { t } from '../../shared/i18n';

/** 请求使用的接口协议 */
export type RequestProtocol = 'chat' | 'responses' | 'anthropic' | 'gemini';

export interface ChatStreamOptions {
  baseUrl: string;
  chatPath: string;
  /** 接口协议；缺省按 OpenAI 兼容 Chat Completions */
  protocol?: RequestProtocol;
  apiKey?: string;
  /** 非敏感请求头 */
  headers?: Record<string, string>;
  /** 请求体（已构造好的协议结构） */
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

/** 本次请求声明的工具类型，用于决定 DeepSeek 思考开关 */
export interface ThinkingTools {
  /** VS Code 宿主提供的函数工具 */
  clientTools?: boolean;
  /** 任意 DeepSeek 服务端联网工具（搜索或抓取） */
  serverTools?: boolean;
  /** 服务端工具中是否包含 deepseek_web_search */
  webSearch?: boolean;
}

/**
 * DeepSeek 思考参数：无工具时按用户档位开启思考；工具请求关闭思考（历史思考需完整回传，开销大）。
 * 例外：客户端工具与 `deepseek_web_search` 同时声明时，官方要求必须开启思考，否则 400。
 * 返回是否因此强制开启了思考。
 */
export function configureThinking(
  body: Record<string, unknown>,
  vendor: string,
  modelId: string,
  effort?: string,
  tools: ThinkingTools = {}
): boolean {
  if (vendor !== 'deepseek') return false;
  const id = modelId.toLowerCase();
  const reasoningOnly = id.includes('reasoner') || /(^|[-_/])r1($|[-_/])/.test(id);
  if (reasoningOnly) return false;

  const { clientTools = false, serverTools = false, webSearch = false } = tools;
  if (clientTools && webSearch) {
    body.thinking = { type: 'enabled' };
    if (effort && effort !== 'none') body.reasoning_effort = effort;
    return true;
  }
  if (!clientTools && !serverTools && effort && effort !== 'none') {
    body.thinking = { type: 'enabled' };
    body.reasoning_effort = effort;
    return false;
  }
  body.thinking = { type: 'disabled' };
  return false;
}

/** 请求简短回复，未返回正文时明确报错 */
export async function testChatInference(
  options: Omit<ChatStreamOptions, 'body'>,
  vendor: string,
  modelId: string
): Promise<string> {
  const protocol = options.protocol ?? 'chat';
  const body = buildTestBody(protocol, modelId);
  if (protocol === 'chat') configureThinking(body, vendor, modelId);
  const handle = await openChatStream({ ...options, protocol, body });
  const accumulator = createTestAccumulator(protocol);
  for await (const data of handle.events) {
    if (data === '[DONE]') break;
    accumulator.handleData(data);
  }
  const result = accumulator.finish();
  if (!result.text.trim()) {
    throw new Error(t(
      '模型未返回正文（结束原因：{0}）',
      'The model returned no text (finish reason: {0})',
      result.finishReason ?? t('未知', 'unknown')
    ));
  }
  return result.text;
}

/** 各协议的最小“ping”请求体；thinking 等附加参数只对 Chat 生效 */
function buildTestBody(protocol: RequestProtocol, modelId: string): Record<string, unknown> {
  if (protocol === 'responses') {
    return {
      model: modelId,
      input: [{ type: 'message', role: 'user', content: [{ type: 'input_text', text: 'ping' }] }],
      stream: true,
      max_output_tokens: 128,
    };
  }
  if (protocol === 'anthropic') {
    return { model: modelId, messages: [{ role: 'user', content: [{ type: 'text', text: 'ping' }] }], max_tokens: 128, stream: true };
  }
  if (protocol === 'gemini') {
    return { contents: [{ role: 'user', parts: [{ text: 'ping' }] }] };
  }
  return { model: modelId, messages: [{ role: 'user', content: 'ping' }], stream: true, max_tokens: 128 };
}

/** 测试推理只关心正文，这里返回与协议匹配的累积器 */
function createTestAccumulator(protocol: RequestProtocol): {
  handleData(data: string): { text?: string } | undefined;
  finish(): { text: string; finishReason?: string };
} {
  if (protocol === 'responses') return new ResponsesAccumulator();
  if (protocol === 'anthropic') return new AnthropicAccumulator();
  if (protocol === 'gemini') return new GeminiAccumulator();
  return new StreamAccumulator();
}

/**
 * 发起流式对话请求。
 * 连接阶段失败直接抛 HttpError / NetworkError；进入流后按 SSE 事件产出。
 */
export async function openChatStream(options: ChatStreamOptions): Promise<ChatStreamHandle> {
  const protocol = options.protocol ?? 'chat';
  if (protocol === 'responses') return openResponsesStream({ ...options });
  if (protocol === 'anthropic') return openAnthropicStream({ ...options });
  if (protocol === 'gemini') return openGeminiStream({ ...options });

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
