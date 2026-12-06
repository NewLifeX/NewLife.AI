import { describe, it, expect, afterEach } from 'vitest';
import * as http from 'http';
import type { AddressInfo } from 'net';
import { openChatStream } from '../../src/providers/openai-compatible/client';
import { HttpError, TimeoutError, NetworkError } from '../../src/shared/http';

const servers: http.Server[] = [];

async function startServer(handler: http.RequestListener): Promise<string> {
  const server = http.createServer(handler);
  servers.push(server);
  await new Promise<void>((resolve) => server.listen(0, '127.0.0.1', resolve));
  const address = server.address() as AddressInfo;
  return `http://127.0.0.1:${address.port}`;
}

afterEach(async () => {
  for (const server of servers.splice(0)) {
    server.closeAllConnections?.();
    await new Promise<void>((resolve) => server.close(() => resolve()));
  }
});

describe('openChatStream', () => {
  it('非 2xx 抛出 HttpError 并保留响应体', async () => {
    const base = await startServer((_req, res) => {
      res.writeHead(401, { 'content-type': 'application/json' });
      res.end(JSON.stringify({ error: { message: 'invalid key' } }));
    });

    await expect(
      openChatStream({
        baseUrl: base,
        chatPath: '/chat/completions',
        apiKey: 'sk-test',
        body: { model: 'm', messages: [], stream: true },
      })
    ).rejects.toMatchObject({ status: 401, bodyText: expect.stringContaining('invalid key') });
  });

  it('服务端返回 JSON 而不是流时作为单个事件处理', async () => {
    const base = await startServer((_req, res) => {
      res.writeHead(200, { 'content-type': 'application/json' });
      res.end(JSON.stringify({ choices: [{ message: { content: 'hi' } }] }));
    });
    const handle = await openChatStream({
      baseUrl: base,
      chatPath: '/chat/completions',
      body: { model: 'm', messages: [], stream: true },
    });
    const events: string[] = [];
    for await (const event of handle.events) events.push(event);
    expect(events).toHaveLength(1);
    expect(events[0]).toContain('"hi"');
  });

  it('流式 SSE 分块按事件产出', async () => {
    const base = await startServer((_req, res) => {
      res.writeHead(200, { 'content-type': 'text/event-stream' });
      res.write('data: {"choices":[{"delta":{"content":"你"}}]}\n\n');
      setTimeout(() => {
        res.write('data: {"choices":[{"delta":{"content":"好"}}]}\n\n');
        res.end('data: [DONE]\n\n');
      }, 20);
    });
    const handle = await openChatStream({
      baseUrl: base,
      chatPath: '/chat/completions',
      body: { model: 'm', messages: [], stream: true },
    });
    const events: string[] = [];
    for await (const event of handle.events) events.push(event);
    expect(events).toHaveLength(3);
    expect(events[2]).toBe('[DONE]');
  });

  it('空闲超时后抛出 TimeoutError', async () => {
    const base = await startServer((_req, res) => {
      res.writeHead(200, { 'content-type': 'text/event-stream' });
      res.write(': ping\n\n');
      // 故意不结束响应，触发空闲超时
    });
    const handle = await openChatStream({
      baseUrl: base,
      chatPath: '/chat/completions',
      body: { model: 'm', messages: [], stream: true },
      idleTimeoutMs: 150,
    });
    await expect(
      (async () => {
        for await (const event of handle.events) void event;
      })()
    ).rejects.toBeInstanceOf(TimeoutError);
  });

  it('用户取消后停止读取并报取消错误', async () => {
    const base = await startServer((_req, res) => {
      res.writeHead(200, { 'content-type': 'text/event-stream' });
      const timer = setInterval(() => res.write('data: {"choices":[{"delta":{"content":"x"}}]}\n\n'), 20);
      res.on('close', () => clearInterval(timer));
    });
    const controller = new AbortController();
    const handle = await openChatStream({
      baseUrl: base,
      chatPath: '/chat/completions',
      body: { model: 'm', messages: [], stream: true },
      signal: controller.signal,
      idleTimeoutMs: 5_000,
    });
    await expect(
      (async () => {
        for await (const event of handle.events) {
          void event;
          controller.abort();
        }
      })()
    ).rejects.toSatisfy((error: unknown) => {
      expect(error).toBeInstanceOf(NetworkError);
      expect((error as NetworkError).code).toBe('ABORT_ERR');
      return true;
    });
  });

  it('HTTP 错误类型可被区分', async () => {
    expect(new HttpError('x', 429, '', new Headers()).status).toBe(429);
  });
});
