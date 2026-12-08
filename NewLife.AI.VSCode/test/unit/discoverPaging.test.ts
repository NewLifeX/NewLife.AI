import { describe, it, expect, afterEach } from 'vitest';
import { createServer, type Server } from 'http';
import type { AddressInfo } from 'net';
import { discoverModels } from '../../src/providers/discovery';
import { LEGACY_DEFAULT_BASE_URLS, PRESETS, withVersionHint } from '../../src/providers/preset';

const servers: Server[] = [];

afterEach(async () => {
  await Promise.all(servers.splice(0).map((server) => new Promise<void>((resolve) => server.close(() => resolve()))));
});

/** 启动本地服务，返回 baseUrl 与收到的请求 URL */
async function startServer(handler: (url: URL) => unknown): Promise<{ baseUrl: string; requests: URL[] }> {
  const requests: URL[] = [];
  const server = createServer((req, res) => {
    const url = new URL(req.url ?? '/', 'http://localhost');
    requests.push(url);
    const body = JSON.stringify(handler(url));
    res.setHeader('content-type', 'application/json');
    res.setHeader('content-length', String(body.length));
    res.end(body);
  });
  servers.push(server);
  await new Promise<void>((resolve) => server.listen(0, '127.0.0.1', resolve));
  const { port } = server.address() as AddressInfo;
  return { baseUrl: `http://127.0.0.1:${port}/v1`, requests };
}

describe('discoverModels 分页', () => {
  it('接口认 pageSize/page 时逐页拉取直到不满页', async () => {
    const { baseUrl, requests } = await startServer((url) => {
      const page = Number(url.searchParams.get('page') ?? 0);
      // 第 3 页只返回 1 条（不满一页），模拟最后一页
      if (page === 3) return { object: 'list', data: [{ id: 'page-3' }] };
      return { object: 'list', data: [{ id: page === 0 ? 'first' : `page-${page}` }, { id: `filler-${page}` }] };
    });

    const models = await discoverModels({ vendor: 'x', baseUrl, modelsPath: '/models', pageSize: 2 });
    expect(models.map((model) => model.id)).toEqual(['first', 'filler-0', 'page-2', 'filler-2', 'page-3']);
    expect(requests.map((url) => url.searchParams.get('page'))).toEqual([null, '2', '3']);
  });

  it('接口忽略分页参数时第二轮即停止，不重复请求', async () => {
    const data = Array.from({ length: 120 }, (_, index) => ({ id: `m${index}` }));
    const { baseUrl, requests } = await startServer(() => ({ object: 'list', data }));

    const models = await discoverModels({ vendor: 'x', baseUrl, modelsPath: '/models' });
    expect(models).toHaveLength(120);
    expect(requests).toHaveLength(2);
  });
});

describe('带版本段的网关地址', () => {
  it('预置地址缺少 /v1 时补全，已带版本段不重复追加', () => {
    const gateway = PRESETS.find((preset) => preset.vendor === 'newlife-ai')!;
    expect(withVersionHint(gateway.baseUrl)).toBe('https://ai.newlifex.com/v1');
    expect(withVersionHint('https://ai.newlifex.com/v1')).toBe('https://ai.newlifex.com/v1');
    expect(withVersionHint('https://ai.newlifex.com/v1/')).toBe('https://ai.newlifex.com/v1');
  });

  it('自定义地址与其它服务商不受影响', () => {
    expect(withVersionHint('https://my.gateway.example/api')).toBe('https://my.gateway.example/api');
    expect(withVersionHint('https://api.deepseek.com')).toBe('https://api.deepseek.com');
  });

  it('历史默认地址可被识别用于升级迁移', () => {
    expect(LEGACY_DEFAULT_BASE_URLS['newlife-ai']).toContain('http://localhost:5080');
  });
});
