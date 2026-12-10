/**
 * HTTP 工具：统一超时、错误封装与明文地址校验。
 * 只依赖 Node 内置能力，随扩展打包时不引入第三方依赖。
 */

import { t } from './i18n';

/** 标准化后的 HTTP 错误 */
export class HttpError extends Error {
  constructor(
    message: string,
    readonly status: number,
    readonly bodyText: string,
    readonly headers: Headers
  ) {
    super(message);
    this.name = 'HttpError';
  }
}

/** 网络层错误（DNS、连接拒绝、超时等） */
export class NetworkError extends Error {
  constructor(
    message: string,
    readonly code: string,
    readonly cause?: unknown
  ) {
    super(message);
    this.name = 'NetworkError';
  }
}

/** 请求超时 */
export class TimeoutError extends NetworkError {
  constructor(message: string, code = 'ETIMEDOUT') {
    super(message, code);
    this.name = 'TimeoutError';
  }
}

export interface HttpRequestOptions {
  method?: string;
  headers?: Record<string, string>;
  body?: string;
  signal?: AbortSignal;
  /** 建立连接（等待响应头）超时 */
  connectTimeoutMs?: number;
  /** 单次读取空闲超时 */
  idleTimeoutMs?: number;
}

export const DEFAULT_CONNECT_TIMEOUT_MS = 30_000;
export const DEFAULT_IDLE_TIMEOUT_MS = 60_000;

/** 组合外部取消信号与超时信号 */
export function combineSignals(...signals: Array<AbortSignal | undefined>): { signal: AbortSignal; dispose(): void } {
  const controller = new AbortController();
  const listeners: Array<() => void> = [];
  for (const signal of signals) {
    if (!signal) continue;
    if (signal.aborted) {
      controller.abort(signal.reason);
      break;
    }
    const listener = () => controller.abort(signal.reason);
    signal.addEventListener('abort', listener, { once: true });
    listeners.push(() => signal.removeEventListener('abort', listener));
  }
  return {
    signal: controller.signal,
    dispose: () => listeners.forEach((remove) => remove()),
  };
}

/** 发起请求并统一抛出 HttpError / NetworkError / TimeoutError */
export async function httpRequest(url: string, options: HttpRequestOptions = {}): Promise<Response> {
  const controller = new AbortController();
  const connectTimeout = options.connectTimeoutMs ?? DEFAULT_CONNECT_TIMEOUT_MS;
  const timer = setTimeout(() => controller.abort(new TimeoutError(`连接 ${hostOf(url)} 超时`)), connectTimeout);
  const combined = combineSignals(options.signal, controller.signal);
  try {
    return await fetch(url, {
      method: options.method ?? 'GET',
      headers: options.headers,
      body: options.body,
      signal: combined.signal,
      redirect: 'manual',
    });
  } catch (error) {
    if (controller.signal.aborted) {
      const reason = controller.signal.reason;
      if (reason instanceof TimeoutError) throw reason;
      throw new NetworkError('请求已取消', 'ABORT_ERR', reason);
    }
    if (options.signal?.aborted) throw new NetworkError('请求已取消', 'ABORT_ERR', error);
    throw toNetworkError(error);
  } finally {
    clearTimeout(timer);
    combined.dispose();
  }
}

/** 读取响应体并转成可读文本（截断超长内容） */
export async function readErrorBody(response: Response, limit = 2000): Promise<string> {
  try {
    const text = await response.text();
    return text.length > limit ? text.slice(0, limit) + '…' : text;
  } catch {
    return '';
  }
}

/** 带空闲超时地读取流。每次 read 超过 idleTimeoutMs 未返回即中止 */
export async function* readWithIdleTimeout(
  reader: ReadableStreamDefaultReader<Uint8Array>,
  idleTimeoutMs: number,
  onTimeout: (message: string) => void
): AsyncGenerator<Uint8Array, void, unknown> {
  while (true) {
    let timer: NodeJS.Timeout | undefined;
    const timeout = new Promise<never>((_, reject) => {
      timer = setTimeout(() => {
        const error = new TimeoutError(`等待响应数据超时（${Math.round(idleTimeoutMs / 1000)} 秒无数据）`);
        onTimeout(error.message);
        reject(error);
      }, idleTimeoutMs);
    });
    try {
      const result = await Promise.race([reader.read(), timeout]);
      if (result.done) return;
      yield result.value;
    } catch (error) {
      if (error instanceof TimeoutError) throw error;
      throw toNetworkError(error);
    } finally {
      if (timer) clearTimeout(timer);
    }
  }
}

/** 校验 Base URL：默认只允许 HTTPS，本机地址可用 HTTP；其它明文地址需显式允许 */
export function validateBaseUrl(raw: string, allowInsecureHttp: boolean): { ok: boolean; message?: string } {
  const value = raw.trim();
  if (!value) return { ok: false, message: t('Base URL 不能为空', 'Base URL is required') };
  let url: URL;
  try {
    url = new URL(value);
  } catch {
    return { ok: false, message: t('Base URL 不是合法地址', 'Base URL is not a valid URL') };
  }
  if (url.protocol === 'https:') return { ok: true };
  if (url.protocol === 'http:') {
    const host = url.hostname.toLowerCase();
    if (host === 'localhost' || host === '127.0.0.1' || host === '[::1]' || host === '::1') return { ok: true };
    if (allowInsecureHttp) return { ok: true };
    return {
      ok: false,
      message: t(
        '默认只允许 HTTPS；连接其它明文 HTTP 端点需要在设置中开启 allowInsecureHttp',
        'HTTPS is required by default; enable allowInsecureHttp to use other plaintext endpoints'
      ),
    };
  }
  return { ok: false, message: t('不支持的协议：{0}', 'Unsupported protocol: {0}', url.protocol) };
}

/** 拼接 Base URL 与接口路径，避免重复的版本段 */
export function joinUrl(baseUrl: string, endpoint: string): string {
  const base = baseUrl.trim().replace(/\/+$/, '');
  const path = endpoint.startsWith('/') ? endpoint : `/${endpoint}`;
  if (!base) return path;
  const baseVersion = base.match(/\/v\d+$/)?.[0];
  if (baseVersion && path.startsWith(`${baseVersion}/`)) return base + path.slice(baseVersion.length);
  return base + path;
}

function hostOf(url: string): string {
  try {
    return new URL(url).host;
  } catch {
    return url;
  }
}

function toNetworkError(error: unknown): NetworkError {
  if (error instanceof NetworkError) return error;
  const err = error as { code?: string; message?: string; name?: string; cause?: unknown };
  const code = err?.code ?? err?.name ?? 'NETWORK_ERROR';
  if (code === 'ABORT_ERR' || err?.name === 'AbortError') return new NetworkError('请求已取消', 'ABORT_ERR', error);
  const cause = err?.cause as { code?: string; message?: string } | undefined;
  const message = cause?.message ?? err?.message ?? '网络请求失败';
  return new NetworkError(message, cause?.code ?? code, error);
}
