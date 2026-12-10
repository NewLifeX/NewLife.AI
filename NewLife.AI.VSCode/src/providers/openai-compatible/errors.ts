import { HttpError, NetworkError, TimeoutError } from '../../shared/http';
import { t } from '../../shared/i18n';
import { ProtocolError, ToolArgumentError } from './stream';

/** 错误分类 */
export type ErrorKind =
  | 'auth'
  | 'permission'
  | 'not_found'
  | 'rate_limit'
  | 'invalid_request'
  | 'content_filter'
  | 'server'
  | 'timeout'
  | 'network'
  | 'cancelled'
  | 'protocol'
  | 'tool_arguments'
  | 'unknown';

export interface ErrorInfo {
  kind: ErrorKind;
  status?: number;
  /** 建议的重试等待毫秒数 */
  retryAfterMs?: number;
  /** 服务商返回的原始说明 */
  providerMessage?: string;
  /** 展示给用户的可读说明 */
  userMessage: string;
  /** 是否适合在未见任何输出前重试 */
  retryable: boolean;
}

/** 把任意异常归类为可读错误 */
export function classifyError(error: unknown): ErrorInfo {
  if (error instanceof HttpError) return classifyStatus(error.status, error.bodyText, error.headers);
  if (error instanceof TimeoutError) {
    return {
      kind: 'timeout',
      providerMessage: error.message,
      userMessage: t('请求超时：{0}', 'Request timed out: {0}', error.message),
      retryable: false,
    };
  }
  if (error instanceof NetworkError) {
    if (error.code === 'ABORT_ERR') {
      return { kind: 'cancelled', providerMessage: error.message, userMessage: t('请求已取消', 'Request cancelled'), retryable: false };
    }
    return {
      kind: 'network',
      providerMessage: error.message,
      userMessage: t('网络连接失败：{0}', 'Network error: {0}', error.message),
      retryable: false,
    };
  }
  if (error instanceof ToolArgumentError) {
    return {
      kind: 'tool_arguments',
      providerMessage: error.message,
      userMessage: t(
        '模型返回的工具参数不是合法 JSON（{0}），已中止本次请求',
        'The model returned invalid JSON tool arguments ({0}); the request was aborted',
        error.toolName
      ),
      retryable: false,
    };
  }
  if (error instanceof ProtocolError) {
    return {
      kind: 'protocol',
      providerMessage: error.message,
      userMessage: t('服务商返回了无法识别的数据：{0}', 'Unrecognized provider response: {0}', error.message),
      retryable: false,
    };
  }
  const message = error instanceof Error ? error.message : String(error);
  return { kind: 'unknown', providerMessage: message, userMessage: message, retryable: false };
}

function classifyStatus(status: number, bodyText: string, headers: Headers): ErrorInfo {
  const providerMessage = extractProviderMessage(bodyText);
  const retryAfterMs = parseRetryAfter(headers.get('retry-after'));
  const suffix = providerMessage ? t('：{0}', ': {0}', providerMessage) : '';
  // 网关把对话协议换成 Responses / Anthropic / Gemini 后，旧端点会明确要求切换，直接给可操作提示
  const protocolHint = detectProtocolHint(bodyText);

  if (status === 401) {
    return {
      kind: 'auth',
      status,
      providerMessage,
      userMessage: t('认证失败，请检查 API Key 是否正确{0}', 'Authentication failed; check the API key{0}', suffix),
      retryable: false,
    };
  }
  if (status === 403) {
    return {
      kind: 'permission',
      status,
      providerMessage,
      userMessage: t(
        '权限不足：账号无权限或模型未授权{0}',
        'Permission denied: the account or model is not authorized{0}',
        suffix
      ),
      retryable: false,
    };
  }
  if (status === 404 && protocolHint) {
    return {
      kind: 'not_found',
      status,
      providerMessage,
      userMessage: t('端点或模型不存在{0}。{1}', 'Endpoint or model not found{0}. {1}', suffix, protocolHint),
      retryable: false,
    };
  }
  if (status === 404) {
    return {
      kind: 'not_found',
      status,
      providerMessage,
      userMessage: t('端点或模型不存在{0}', 'Endpoint or model not found{0}', suffix),
      retryable: false,
    };
  }
  if (status === 429) {
    const wait = retryAfterMs ? t('，建议 {0} 秒后重试', '; retry after {0}s', Math.ceil(retryAfterMs / 1000)) : '';
    return {
      kind: 'rate_limit',
      status,
      retryAfterMs,
      providerMessage,
      userMessage: t('请求过于频繁或额度不足{0}{1}', 'Rate limited or quota exceeded{0}{1}', wait, suffix),
      retryable: true,
    };
  }
  if (status === 408) {
    return {
      kind: 'timeout',
      status,
      providerMessage,
      userMessage: t('服务商处理超时{0}', 'Provider timed out{0}', suffix),
      retryable: false,
    };
  }
  if (status >= 500) {
    return {
      kind: 'server',
      status,
      providerMessage,
      userMessage: t('服务商服务器错误（HTTP {0}）{1}', 'Provider server error (HTTP {0}){1}', status, suffix),
      retryable: false,
    };
  }
  const lower = bodyText.toLowerCase();
  if (lower.includes('content_filter') || lower.includes('content filter') || lower.includes('safety')) {
    return {
      kind: 'content_filter',
      status,
      providerMessage,
      userMessage: t('内容被服务商安全策略拦截{0}', 'Blocked by the provider content policy{0}', suffix),
      retryable: false,
    };
  }
  if (lower.includes('context length') || lower.includes('maximum context') || lower.includes('too many tokens')) {
    return {
      kind: 'invalid_request',
      status,
      providerMessage,
      userMessage: t('超出模型上下文长度{0}', 'Exceeds the model context window{0}', suffix),
      retryable: false,
    };
  }
  return {
    kind: 'invalid_request',
    status,
    providerMessage,
    userMessage: protocolHint
      ? t(
          '请求被服务商拒绝（HTTP {0}）{1}。{2}',
          'Request rejected by the provider (HTTP {0}){1}. {2}',
          status,
          suffix,
          protocolHint
        )
      : t('请求被服务商拒绝（HTTP {0}）{1}', 'Request rejected by the provider (HTTP {0}){1}', status, suffix),
    retryable: false,
  };
}

/**
 * 识别“协议不匹配”的拒绝信息。
 * 典型场景：网关停用 /chat/completions，要求改用 /responses（Responses API）。
 */
export function detectProtocolHint(bodyText: string): string | undefined {
  if (!bodyText) return undefined;
  const lower = bodyText.toLowerCase();
  if (lower.includes('/responses') || lower.includes('responses api') || lower.includes('responses endpoint')) {
    return t(
      '该服务商要求 OpenAI Responses 协议，请在“管理模型服务商”里把接口协议切换为 OpenAI Responses',
      'This provider requires the OpenAI Responses API; switch the interface protocol to OpenAI Responses in Manage Model Providers'
    );
  }
  if (lower.includes('/messages') && (lower.includes('anthropic') || lower.includes('x-api-key'))) {
    return t(
      '该服务商要求 Anthropic Messages 协议，请在“管理模型服务商”里把接口协议切换为 Anthropic Messages',
      'This provider requires the Anthropic Messages API; switch the interface protocol to Anthropic Messages in Manage Model Providers'
    );
  }
  if (lower.includes('generatecontent') || lower.includes('google ai') || lower.includes('gemini api')) {
    return t(
      '该服务商要求 Gemini generateContent 协议，请在“管理模型服务商”里把接口协议切换为 Gemini generateContent',
      'This provider requires the Gemini generateContent API; switch the interface protocol to Gemini generateContent in Manage Model Providers'
    );
  }
  return undefined;
}

function extractProviderMessage(bodyText: string): string | undefined {
  if (!bodyText.trim()) return undefined;
  try {
    const payload = JSON.parse(bodyText) as Record<string, unknown>;
    const error = payload.error;
    if (typeof error === 'string') return error;
    if (error && typeof error === 'object') {
      const record = error as Record<string, unknown>;
      const message = record.message ?? record.msg ?? record.code;
      if (typeof message === 'string') return message;
    }
    const message = payload.message ?? payload.msg ?? payload.error_msg ?? payload.detail;
    if (typeof message === 'string') return message;
  } catch {
    // 非 JSON，直接截断展示
  }
  return bodyText.length > 300 ? bodyText.slice(0, 300) + '…' : bodyText;
}

function parseRetryAfter(value: string | null): number | undefined {
  if (!value) return undefined;
  const seconds = Number(value);
  if (Number.isFinite(seconds) && seconds >= 0) return Math.round(seconds * 1000);
  const date = Date.parse(value);
  if (!Number.isNaN(date)) return Math.max(0, date - Date.now());
  return undefined;
}
