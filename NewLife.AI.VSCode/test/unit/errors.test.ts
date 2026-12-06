import { describe, it, expect } from 'vitest';
import { HttpError, NetworkError, TimeoutError } from '../../src/shared/http';
import { classifyError } from '../../src/providers/openai-compatible/errors';
import { ProtocolError, ToolArgumentError } from '../../src/providers/openai-compatible/stream';

function headers(map: Record<string, string>): Headers {
  return new Headers(map);
}

describe('classifyError', () => {
  it('401 认证失败不可重试', () => {
    const info = classifyError(new HttpError('fail', 401, '{"error":{"message":"invalid key"}}', headers({})));
    expect(info.kind).toBe('auth');
    expect(info.retryable).toBe(false);
    expect(info.userMessage).toContain('invalid key');
  });

  it('403 权限不足', () => {
    const info = classifyError(new HttpError('fail', 403, '', headers({})));
    expect(info.kind).toBe('permission');
  });

  it('429 解析 Retry-After 并允许重试', () => {
    const info = classifyError(
      new HttpError('fail', 429, '{"error":{"message":"slow down"}}', headers({ 'retry-after': '2' }))
    );
    expect(info.kind).toBe('rate_limit');
    expect(info.retryAfterMs).toBe(2000);
    expect(info.retryable).toBe(true);
  });

  it('429 支持 HTTP 日期格式的 Retry-After', () => {
    const date = new Date(Date.now() + 3000).toUTCString();
    const info = classifyError(new HttpError('fail', 429, '', headers({ 'retry-after': date })));
    expect(info.retryAfterMs).toBeGreaterThan(0);
  });

  it('5xx 归为服务端错误', () => {
    expect(classifyError(new HttpError('fail', 503, '', headers({}))).kind).toBe('server');
  });

  it('上下文超长与内容拦截被区分', () => {
    expect(classifyError(new HttpError('fail', 400, 'maximum context length exceeded', headers({}))).kind).toBe(
      'invalid_request'
    );
    expect(classifyError(new HttpError('fail', 400, 'blocked by content_filter', headers({}))).kind).toBe('content_filter');
  });

  it('网络错误、超时与取消', () => {
    expect(classifyError(new TimeoutError('timeout')).kind).toBe('timeout');
    expect(classifyError(new NetworkError('dns', 'ENOTFOUND')).kind).toBe('network');
    expect(classifyError(new NetworkError('cancelled', 'ABORT_ERR')).kind).toBe('cancelled');
  });

  it('工具参数错误给出明确说明', () => {
    const info = classifyError(new ToolArgumentError('bad json', 'get_weather', '{'));
    expect(info.kind).toBe('tool_arguments');
    expect(info.userMessage).toContain('get_weather');
  });

  it('协议错误与未知错误', () => {
    expect(classifyError(new ProtocolError('bad')).kind).toBe('protocol');
    expect(classifyError(new Error('boom')).kind).toBe('unknown');
  });
});
