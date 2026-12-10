import { describe, it, expect, beforeEach, vi } from 'vitest';
import { DashboardPanel } from '../../src/ui/dashboard';
import type { ReadResult, UsageRecord } from '../../src/usage/store';
import { mockState } from '../mocks/vscode';

function record(): UsageRecord {
  return {
    ts: Date.now(),
    vendor: 'deepseek',
    model: 'deepseek-flash',
    req: 'req-dashboard',
    kind: 'chat',
    usage: { prompt: 1_000, completion: 500, cacheHit: 200, cacheMiss: 800 },
    cost: 0.01,
    cur: 'CNY',
    status: 'complete',
  };
}

const deps = {
  store: {
    readRange: async (): Promise<ReadResult> => ({ records: recordsSource(), corruptLines: [], truncatedFiles: [] }),
  } as never,
  config: {
    getState: () => ({}),
    updateState: async () => undefined,
  } as never,
  logger: { error() {} } as never,
  openManageModels() {},
};

/** 每轮读取返回的记录；用例可按需替换，模拟不同数据量 */
let recordsSource: () => UsageRecord[] = () => [record()];

beforeEach(() => {
  mockState.reset();
  recordsSource = () => [record()];
});

describe('用量仪表盘', () => {
  /**
   * 渲染一次并返回 HTML。面板是静态单例，首次用例创建后一直复用；
   * dashboard 的 beforeEach 会清空 mock 记录，因此这里用闭包保存首个面板的引用。
   */
  let panel: any;
  async function render(): Promise<string> {
    DashboardPanel.show(deps);
    await new Promise((resolve) => setTimeout(resolve, 20));
    panel ??= mockState.webviewPanels[0];
    await new Promise((resolve) => setTimeout(resolve, 20));
    return panel.webview.html as string;
  }

  it('渲染真实日期范围、可折叠趋势与紧凑数字', async () => {
    const html = await render();

    expect(html).toContain('class="window"');
    expect(html).toContain('1.5k tokens');
    expect(html).toContain('<details class="trend" open>');
    expect(html).toContain('反馈价格');
    expect(html).toContain('只有 1 天有记录');
    expect(html).toContain('deepseek-flash');
    expect(html).toContain('https://newlifex.com');
    expect(html).toContain('issues/new?title=');
  });

  it('概览 KPI 与请求序列图按设计稿渲染', async () => {
    const html = await render();

    expect(html).toContain('<div class="kpis">');
    expect(html).toContain('缓存命中率');
    expect(html).toContain('峰值上下文 1k');
    expect(html).toContain('命中 200 / 未命中 800');
    // 请求序列图：四条折线共用一张 SVG，含左轴 token 与右轴费用刻度
    const chart = html.slice(html.indexOf('请求级 token 与费用趋势'));
    expect(chart).toContain('class="line-swatch"');
    expect(chart).toContain('¥');
    expect((chart.match(/<line /g) ?? []).length).toBeGreaterThanOrEqual(5);
    expect(html).toContain('<h2 class="section">概览</h2>');
    expect(html).toContain('<h2 class="section">关键趋势</h2>');
  });

  it('多条请求时未命中线以虚线绘制并带时间刻度', async () => {
    const base = record();
    recordsSource = () => [
      { ...base, ts: base.ts - 60_000, req: 'req-a', usage: { prompt: 900, completion: 100, cacheHit: 100, cacheMiss: 800 }, cost: 0.02 },
      { ...base, ts: base.ts - 30_000, req: 'req-b', usage: { prompt: 1_400, completion: 200, cacheHit: 400, cacheMiss: 1_000 }, cost: 0.03 },
      base,
    ];
    const html = await render();

    const chart = html.slice(html.indexOf('请求级 token 与费用趋势'));
    expect(chart).toContain('stroke-dasharray="3 2"');
    expect((chart.match(/<polyline /g) ?? []).length).toBe(4);
  });

  it('会话卡片用 chevron 结构折叠请求明细', async () => {
    const html = await render();

    expect(html).toContain('<details class="session-card">');
    expect(html).toContain('<div class="session-detail">');
  });

  it('请求明细合并耗时/首字列，错误记录直接显示错误摘要', async () => {
    const base = record();
    recordsSource = () => [
      { ...base, req: 'req-ok', ms: 1676, ttft: 1676 },
      { ...base, req: 'req-err', ts: base.ts + 1000, status: 'error', err: '401 Unauthorized: invalid api key' },
    ];
    const html = await render();

    expect(html).toContain('耗时/首字ms');
    expect(html).toContain('1676/1676');
    expect(html).toContain('401 Unauthorized: invalid api key');
  });

  it('请求明细时间列同一基准日只写时分秒', async () => {
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(new Date(2026, 0, 2, 12, 0, 0));
    try {
      const mine = { ...record(), req: 'req-time', ts: new Date(2026, 0, 2, 3, 4, 5).getTime() };
      recordsSource = () => [mine];
      const html = await render();
      expect(html).toContain('<td>03:04:05</td>');
    } finally {
      vi.useRealTimers();
    }
  });
});
