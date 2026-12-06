import { describe, it, expect, afterEach } from 'vitest';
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
    readRange: async (): Promise<ReadResult> => ({ records: [record()], corruptLines: [], truncatedFiles: [] }),
  } as never,
  config: {
    getState: () => ({}),
    updateState: async () => undefined,
  } as never,
  logger: { error() {} } as never,
  openManageModels() {},
};

afterEach(() => {
  mockState.reset();
});

describe('用量仪表盘', () => {
  it('渲染真实日期范围、可折叠趋势与紧凑数字', async () => {
    DashboardPanel.show(deps);
    await new Promise((resolve) => setTimeout(resolve, 20));
    const html = mockState.webviewPanels[0].webview.html as string;

    expect(html).toContain('class="window"');
    expect(html).toContain('1.5k tokens');
    expect(html).toContain('<details class="trend" open>');
    expect(html).toContain('反馈价格');
    expect(html).toContain('只有 1 天有记录');
    expect(html).toContain('deepseek-flash');
    expect(html).toContain('https://newlifex.com');
    expect(html).toContain('issues/new?title=');
  });
});
