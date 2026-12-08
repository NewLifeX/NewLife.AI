import { HttpError } from '../shared/http';
import type { Logger } from '../shared/logger';
import type { RequestProtocol } from './openai-compatible/client';
import { ProtocolError } from './openai-compatible/stream';
import { detectProtocolHint } from './openai-compatible/errors';

/** 打开流的通用返回值 */
export interface OpenedStream<T> {
  /** 实际生效的协议（自动回落时与请求协议不同） */
  protocol: RequestProtocol;
  stream: T;
}

export interface OpenWithFallbackOptions<T> {
  /** 首选协议 */
  protocol: RequestProtocol;
  logger: Logger;
  vendor: string;
  open: (protocol: RequestProtocol) => Promise<T>;
}

/** 协议回落顺序：Chat 与 Responses 同源，互为首选；Anthropic / Gemini 没有通用替代 */
const FALLBACK: Partial<Record<RequestProtocol, RequestProtocol>> = {
  chat: 'responses',
  responses: 'chat',
};

/**
 * 打开流；首选协议被拒且提示“应改用其它协议”时自动回落一次。
 *
 * 只处理确定性场景：404/400 且报文明确要求 Responses API（或反之），
 * 以及 Responses 对历史 tool 配对报错（Chat 端点通常能接受）。
 */
export async function openWithProtocolFallback<T>(options: OpenWithFallbackOptions<T>): Promise<OpenedStream<T>> {
  const { protocol, open, logger, vendor } = options;
  try {
    return { protocol, stream: await open(protocol) };
  } catch (error) {
    const next = chooseFallback(protocol, error);
    if (!next) throw error;
    logger.warn('服务商 ' + vendor + ' 拒绝 ' + protocol + ' 协议（' + describe(error) + '），自动改用 ' + next + ' 重试');
    return { protocol: next, stream: await open(next) };
  }
}

function chooseFallback(protocol: RequestProtocol, error: unknown): RequestProtocol | undefined {
  const next = FALLBACK[protocol];
  if (!next) return undefined;
  if (error instanceof HttpError) {
    if (error.status !== 400 && error.status !== 404) return undefined;
    return detectProtocolHint(error.bodyText) ? next : undefined;
  }
  if (error instanceof ProtocolError && isToolPairingError(error.message)) return next;
  return undefined;
}

/** Responses 对历史 tool 调用配对要求更严，Chat 端点常能接受 */
function isToolPairingError(message: string): boolean {
  return /no tool (output|call) found|tool_call_id/i.test(message);
}

function describe(error: unknown): string {
  if (error instanceof HttpError) return 'HTTP ' + error.status;
  if (error instanceof Error) return error.message;
  return String(error);
}
