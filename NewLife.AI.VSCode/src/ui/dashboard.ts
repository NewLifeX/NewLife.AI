import * as vscode from 'vscode';
import { escapeHtml, createNonce, renderHtml, BASE_STYLE } from './html';
import { t } from '../shared/i18n';
import { formatCosts, formatMoney } from '../usage/cost';
import { formatCompact, formatPercent, rangeWindowLabel } from '../usage/format';
import { aggregateDashboard, rangeStartMs, type DayBucket, type GroupTotals, type PeriodSummary, type UsageAggregate, type UsageRange, type UsageRecord } from '../usage/store';
import type { UsageStore } from '../usage/store';
import type { ConfigStore } from '../shared/config';
import type { Logger } from '../shared/logger';
import { formatClock, formatDate, formatTime } from '../usage/csv';
import { exportUsageCsv } from './export';
import { promptAndSaveBudget } from './budgetUi';
import { CATALOG_VERSION } from '../providers/catalog';
import { evaluateBudgets } from '../usage/budget';
import type { BudgetStatus } from '../usage/budget';
import { newIssueUrl, renderHelpFooter } from './links';
import { readCopilotSessions } from '../usage/copilotSessions';
import { attributeRequests, type AttributionResult, type SessionGroup } from '../usage/attribution';

/** 请求序列图最多绘制的请求数，避免数据过多时线条糊成一团 */
const SERIES_LIMIT = 120;

export interface DashboardDeps {
  store: UsageStore;
  config: ConfigStore;
  logger: Logger;
  openManageModels: () => void;
  onDataChanged?: () => void;
  /** 扩展 globalStorage 目录，用于定位 Copilot 会话库；缺省则不启用会话标题 */
  globalStoragePath?: string;
}

/** 仪表盘 Webview，单例 */
export class DashboardPanel {
  private static current: DashboardPanel | undefined;
  private readonly panel: vscode.WebviewPanel;
  private disposables: vscode.Disposable[] = [];
  private range: UsageRange = 'month';

  /** 打开或聚焦仪表盘 */
  static show(deps: DashboardDeps): void {
    if (DashboardPanel.current) {
      DashboardPanel.current.panel.reveal();
      void DashboardPanel.current.update();
      return;
    }
    const panel = vscode.window.createWebviewPanel(
      'newlife-ai-provider.dashboard',
      t('NewLife AI 用量仪表盘', 'NewLife AI Usage Dashboard'),
      vscode.ViewColumn.Active,
      { enableScripts: true, retainContextWhenHidden: true }
    );
    DashboardPanel.current = new DashboardPanel(panel, deps);
  }

  /** 让已打开的仪表盘重新渲染 */
  static refresh(): void {
    const current = DashboardPanel.current;
    if (!current || !current.panel.visible) return;
    if (current.refreshTimer) clearTimeout(current.refreshTimer);
    current.refreshTimer = setTimeout(() => {
      current.refreshTimer = undefined;
      void current.update();
    }, 1_500);
  }

  private refreshTimer: NodeJS.Timeout | undefined;
  private disposed = false;

  private constructor(
    panel: vscode.WebviewPanel,
    private readonly deps: DashboardDeps
  ) {
    this.panel = panel;
    const saved = deps.config.getState().dashboard?.range;
    if (saved === 'today' || saved === 'week' || saved === 'month' || saved === 'all') this.range = saved;

    this.panel.webview.html = this.loadingHtml();
    this.panel.webview.onDidReceiveMessage(
      (message) => void this.onMessage(message),
      undefined,
      this.disposables
    );
    this.panel.onDidChangeViewState(() => {
      if (this.panel.visible) void this.update();
    }, undefined, this.disposables);
    this.panel.onDidDispose(() => this.dispose(), undefined, this.disposables);
    void this.update();
  }

  /** 重新渲染 */
  async update(): Promise<void> {
    if (this.disposed) return;
    try {
      const all = await this.deps.store.readRange('all');
      const now = new Date();
      const dashboard = aggregateDashboard(all.records, this.range, now);
      const records = all.records.filter((record) => record.ts >= rangeStartMs(this.range, now));
      const budgets = evaluateBudgets(this.deps.config.getState().budget, dashboard.selected, now);
      const attribution = this.deps.globalStoragePath
        ? attributeRequests(
            records,
            readCopilotSessions(this.deps.globalStoragePath, this.deps.logger).sessions,
            vscode.workspace.workspaceFolders?.[0]?.uri.fsPath
          )
        : undefined;
      const html = this.render(
        records,
        dashboard.summaries,
        dashboard.selected,
        budgets,
        all.corruptLines.length,
        all.truncatedFiles.length,
        now,
        attribution
      );
      this.panel.webview.html = html;
    } catch (error) {
      this.deps.logger.error(`渲染仪表盘失败：${(error as Error).message}`);
      this.panel.webview.html = this.errorHtml((error as Error).message);
    }
  }

  private async onMessage(message: unknown): Promise<void> {
    if (!message || typeof message !== 'object') return;
    const record = message as { type?: unknown; value?: unknown };
    if (typeof record.type !== 'string') return;
    switch (record.type) {
      case 'refresh':
        await this.update();
        break;
      case 'range': {
        const value = record.value;
        if (value === 'today' || value === 'week' || value === 'month' || value === 'all') {
          this.range = value;
          await this.deps.config.updateState({ dashboard: { range: value } });
          await this.update();
        }
        break;
      }
      case 'export':
        await this.exportCsv();
        break;
      case 'clearMonth':
        await this.clearMonth();
        break;
      case 'setBudget':
        await this.setBudget();
        break;
      case 'manage':
        this.deps.openManageModels();
        break;
      case 'priceIssue':
        await vscode.env.openExternal(vscode.Uri.parse(newIssueUrl(t('计价数据异常：', 'Pricing data issue: '))));
        break;
      default:
        break;
    }
  }

  private async exportCsv(): Promise<void> {
    try {
      const count = await exportUsageCsv(this.deps.store, this.range);
      if (count === undefined) return;
      void vscode.window.showInformationMessage(t('已导出 {0} 条记录', 'Exported {0} records', count));
    } catch (error) {
      void vscode.window.showErrorMessage(t('导出失败：{0}', 'Export failed: {0}', (error as Error).message));
    }
  }

  private async clearMonth(): Promise<void> {
    const month = `${new Date().getFullYear()}-${String(new Date().getMonth() + 1).padStart(2, '0')}`;
    const answer = await vscode.window.showWarningMessage(
      t(
        '确定清空 {0} 的用量记录？其它窗口正在写入的记录可能被一并清理，操作不可撤销。',
        'Clear usage records for {0}? Records being written by other windows may also be removed. This cannot be undone.',
        month
      ),
      { modal: true },
      t('清空', 'Clear')
    );
    if (answer !== t('清空', 'Clear')) return;
    const cleared = await this.deps.store.clearMonth(month);
    this.deps.onDataChanged?.();
    await this.update();
    void vscode.window.showInformationMessage(t('已清理 {0} 个记录文件', 'Cleared {0} record files', cleared));
  }

  private async setBudget(): Promise<void> {
    if (await promptAndSaveBudget(this.deps.config)) await this.update();
  }

  private dispose(): void {
    this.disposed = true;
    DashboardPanel.current = undefined;
    if (this.refreshTimer) clearTimeout(this.refreshTimer);
    for (const disposable of this.disposables) disposable.dispose();
    this.disposables = [];
  }

  private loadingHtml(): string {
    const nonce = createNonce();
    return renderHtml({
      title: 'NewLife AI',
      cspSource: this.panel.webview.cspSource,
      nonce,
      style: BASE_STYLE,
      body: `<p class="muted">${escapeHtml(t('正在统计…', 'Loading…'))}</p>`,
      script: '',
    });
  }

  private errorHtml(message: string): string {
    const nonce = createNonce();
    return renderHtml({
      title: 'NewLife AI',
      cspSource: this.panel.webview.cspSource,
      nonce,
      style: BASE_STYLE,
      body: `<p>${escapeHtml(t('无法加载用量数据：{0}', 'Failed to load usage data: {0}', message))}</p>
<button data-action="refresh">${escapeHtml(t('重试', 'Retry'))}</button>`,
      script: `const vscode = acquireVsCodeApi();
document.addEventListener('click', (event) => {
  const target = event.target.closest('[data-action]');
  if (target) vscode.postMessage({ type: target.dataset.action });
});`,
    });
  }

  private render(
    rangeRecords: readonly UsageRecord[],
    summary: Record<UsageRange, PeriodSummary>,
    aggregate: UsageAggregate,
    budgets: BudgetStatus[],
    corruptLines: number,
    truncatedFiles: number,
    now: Date,
    attribution?: AttributionResult
  ): string {
    const nonce = createNonce();
    const chartDays = lastDays(aggregate.byDay, now, 30);
    const summaryHtml = this.renderSummary(summary, now);
    const chartHtml = this.renderSeries(rangeRecords);
    const dayChartHtml = this.renderChart(chartDays);
    const kpiHtml = this.renderKpi(aggregate, rangeRecords);
    const vendorHtml = this.renderGroups(aggregate.byVendor, t('按服务商', 'By provider'));
    const modelHtml = this.renderGroups(aggregate.byModel, t('按模型', 'By model'));
    const sessionsHtml = this.renderSessions(rangeRecords, attribution, now);
    const detailHtml = this.renderDetails(rangeRecords.slice(-200).reverse());
    const budgetHtml = this.renderBudgets(budgets);
    const rangeButtons = (['today', 'week', 'month', 'all'] as const)
      .map(
        (range) =>
          `<button class="${range === this.range ? '' : 'secondary'}" data-action="range" data-value="${range}">${escapeHtml(
            rangeLabel(range)
          )}</button>`
      )
      .join(' ');

    const body = `
<h1>${escapeHtml(t('用量仪表盘', 'Usage Dashboard'))}</h1>
<p class="muted">${escapeHtml(
      t(
        '请求级统计，费用为估算值。计价表版本 {0}，生成时间 {1}',
        'Request-level stats with estimated cost. Pricing table {0}, generated {1}',
        CATALOG_VERSION,
        now.toLocaleString()
      )
    )}</p>
<div class="toolbar">
  <button data-action="refresh">${escapeHtml(t('刷新', 'Refresh'))}</button>
  <button class="secondary" data-action="export">${escapeHtml(t('导出 CSV', 'Export CSV'))}</button>
  <button class="secondary" data-action="setBudget">${escapeHtml(t('设置预算', 'Set budget'))}</button>
  <button class="secondary" data-action="manage">${escapeHtml(t('管理模型', 'Manage models'))}</button>
  <button class="secondary" data-action="priceIssue" title="${escapeHtml(
      t('计价与实际账单不符时，到 GitHub 提交计价异常', 'Report a pricing mismatch on GitHub')
    )}">${escapeHtml(t('反馈价格', 'Report pricing'))}</button>
  <button class="secondary" data-action="clearMonth">${escapeHtml(t('清空本月', 'Clear this month'))}</button>
</div>
${summaryHtml}
<div class="toolbar" role="group" aria-label="${escapeHtml(t('统计范围', 'Range'))}">
  <span class="muted">${escapeHtml(t('统计范围', 'Range'))}</span>${rangeButtons}
</div>
${budgetHtml}
<h2 class="section">${escapeHtml(t('概览', 'Overview'))}</h2>
${kpiHtml}
<h2 class="section">${escapeHtml(t('关键趋势', 'Key trends'))}</h2>
${chartHtml}
<details class="trend" open>
  <summary>${escapeHtml(t('最近 30 天趋势', 'Last 30 days'))}</summary>
  ${dayChartHtml}
</details>
${vendorHtml}
${modelHtml}
<h2 class="section">${escapeHtml(t('最近会话', 'Recent sessions'))}</h2>
${sessionsHtml}
<h2 class="section">${escapeHtml(t('最近请求', 'Recent requests'))}</h2>
${detailHtml}
${corruptLines || truncatedFiles ? `<p class="muted">${escapeHtml(
      t('账本中跳过 {0} 行损坏数据、{1} 个不完整文件。', 'Skipped {0} corrupt lines and {1} truncated files.', corruptLines, truncatedFiles)
    )}</p>` : ''}
${renderHelpFooter(t('[VS Code] 用量仪表盘问题：', '[VS Code] Usage dashboard issue: '))}
`;
    return renderHtml({
      title: t('NewLife AI 用量仪表盘', 'NewLife AI Usage Dashboard'),
      cspSource: this.panel.webview.cspSource,
      nonce,
      style: BASE_STYLE + DASHBOARD_STYLE,
      body,
      script: `const vscode = acquireVsCodeApi();
document.addEventListener('click', (event) => {
  const target = event.target.closest('[data-action]');
  if (!target) return;
  const type = target.dataset.action;
  vscode.postMessage(type === 'range' ? { type, value: target.dataset.value } : { type });
});`,
    });
  }

  private renderSummary(summary: Record<UsageRange, PeriodSummary>, now: Date): string {
    const items = (['today', 'week', 'month', 'all'] as const).map((key) => {
      const totals = summary[key];
      const cost = totals.requests === 0 ? '0' : formatCosts(totals.costs);
      const tokens = totals.tokens;
      const ratio = totals.cacheHitRatio;
      return `<div class="card">
  <div class="muted">${escapeHtml(rangeLabel(key))} <span class="window">${escapeHtml(rangeWindowLabel(key, now))}</span></div>
  <div class="big">${escapeHtml(cost)}</div>
  <div>${escapeHtml(t('{0} 次请求 · {1} tokens', '{0} requests · {1} tokens', totals.requests, formatCompact(tokens)))}</div>
  <div class="muted">${escapeHtml(
    totals.requests === 0
      ? t('暂无数据', 'No data')
      : t(
          '缓存命中率 {0} · 未知费用 {1} 次',
          'cache hit {0} · {1} unknown-cost requests',
          ratio === undefined ? t('未知', 'unknown') : formatPercent(ratio),
          totals.unknownCostRequests
        )
  )}</div>
</div>`;
    });
    return `<div class="cards">${items.join('\n')}</div>`;
  }

  /** 概览 KPI：总费用、缓存命中率、总 Token、平均耗时 */
  private renderKpi(aggregate: UsageAggregate, records: readonly UsageRecord[]): string {
    const totals = aggregate.totals;
    const errors = records.filter((record) => record.status === 'error').length;
    const known = (totals.cacheHit ?? 0) + (totals.cacheMiss ?? 0);
    const tokenTotal = (totals.prompt ?? 0) + (totals.completion ?? 0);
    const peak = records.reduce((max, record) => Math.max(max, record.usage?.prompt ?? 0), 0);
    const avgMs = records.length > 0 ? Math.round(records.reduce((sum, record) => sum + (record.ms ?? 0), 0) / records.length) : 0;
    const items: [string, string, string][] = [
      [
        t('总费用（估算）', 'Estimated cost'),
        totals.requests === 0 ? '0' : formatCosts(totals.costs),
        t('{0} 次请求 · {1} 次失败', '{0} requests · {1} failed', totals.requests, errors),
      ],
      [
        t('缓存命中率', 'Cache hit rate'),
        known > 0 ? formatPercent(totals.cacheHit / known) : '-',
        t('命中 {0} / 未命中 {1}', 'hit {0} / miss {1}', formatCompact(totals.cacheHit), formatCompact(totals.cacheMiss)),
      ],
      [
        t('总 Token', 'Total tokens'),
        formatCompact(tokenTotal),
        t('峰值上下文 {0}', 'peak context {0}', formatCompact(peak)),
      ],
      [
        t('平均耗时', 'Avg latency'),
        `${avgMs}ms`,
        t('含首字与生成', 'incl. TTFT and generation'),
      ],
    ];
    return `<div class="kpis">${items
      .map(
        ([label, value, sub]) => `<div class="kpi"><div class="kpi-label">${escapeHtml(label)}</div><div class="kpi-big">${escapeHtml(
          value
        )}</div><div class="kpi-sub">${escapeHtml(sub)}</div></div>`
      )
      .join('')}</div>`;
  }

  private renderChart(days: DayBucket[]): string {
    if (days.length === 0) return `<p class="muted">${escapeHtml(t('暂无数据', 'No data'))}</p>`;
    const active = days.filter((day) => day.tokens > 0);
    if (active.length === 0) return `<p class="muted">${escapeHtml(t('最近 30 天暂无调用记录', 'No usage in the last 30 days'))}</p>`;
    const width = 760;
    const height = 200;
    const padding = { left: 46, right: 16, top: 12, bottom: 26 };
    const chartWidth = width - padding.left - padding.right;
    const chartHeight = height - padding.top - padding.bottom;
    const maxTokens = Math.max(1, ...days.map((day) => day.tokens));
    const barWidth = chartWidth / Math.max(days.length, 1);
    const baseline = padding.top + chartHeight;

    const grid = [1, 2 / 3, 1 / 3, 0]
      .map((level) => {
        const y = baseline - level * chartHeight;
        const label = formatCompact(Math.round(maxTokens * level));
        return `<line x1="${padding.left}" y1="${y.toFixed(1)}" x2="${width - padding.right}" y2="${y.toFixed(1)}" stroke="var(--vscode-editorWidget-border, #444)" stroke-width="1" opacity="0.35"/><text x="4" y="${(y + 3).toFixed(1)}" font-size="10" fill="var(--vscode-descriptionForeground)">${label}</text>`;
      })
      .join('');

    const bars = days
      .map((day, index) => {
        const barHeight = day.tokens > 0 ? Math.max(2, Math.round((day.tokens / maxTokens) * chartHeight)) : 0;
        const x = padding.left + index * barWidth + Math.max(1, barWidth * 0.15);
        const y = baseline - barHeight;
        return `<rect x="${x.toFixed(1)}" y="${y.toFixed(1)}" width="${Math.max(1, barWidth * 0.7).toFixed(1)}" height="${barHeight}" fill="var(--vscode-charts-blue, #3b82f6)" opacity="0.75"><title>${escapeHtml(
          t('{0}：{1} tokens，{2} 次请求', '{0}: {1} tokens, {2} requests', day.date, day.tokens, day.requests)
        )}</title></rect>`;
      })
      .join('');

    const points: string[] = [];
    days.forEach((day, index) => {
      const known = day.cacheHit + day.cacheMiss;
      if (known === 0) return;
      const x = padding.left + index * barWidth + barWidth / 2;
      const y = baseline - (day.cacheHit / known) * chartHeight;
      points.push(`${x.toFixed(1)},${y.toFixed(1)}`);
    });
    const single = points.length === 1 ? points[0].split(',') : undefined;
    const line =
      points.length > 1
        ? `<polyline points="${points.join(' ')}" fill="none" stroke="var(--vscode-charts-orange, #f59e0b)" stroke-width="2"/>`
        : single
          ? `<circle cx="${single[0]}" cy="${single[1]}" r="3" fill="var(--vscode-charts-orange, #f59e0b)"/>`
          : '';

    const marks = new Set([0, days.length - 1]);
    for (let index = 1; index < 4; index++) marks.add(Math.round((days.length - 1) * (index / 4)));
    const labels = [...marks]
      .sort((a, b) => a - b)
      .map((index) => {
        const day = days[index];
        const x = padding.left + index * barWidth + barWidth / 2;
        return `<text x="${x.toFixed(1)}" y="${height - 8}" font-size="10" text-anchor="middle" fill="var(--vscode-descriptionForeground)">${escapeHtml(
          day.date.slice(5)
        )}</text>`;
      })
      .join('');

    const hint =
      active.length === 1
        ? `<p class="muted small">${escapeHtml(t('最近 30 天只有 1 天有记录（{0}）', 'Only one day of usage in the last 30 days ({0})', active[0].date))}</p>`
        : '';
    return `${hint}<svg viewBox="0 0 ${width} ${height}" role="img" aria-label="${escapeHtml(
      t('每日 token 与缓存命中率', 'Daily tokens and cache hit rate')
    )}">${grid}${bars}${line}${labels}</svg>
<p class="legend muted small"><span class="swatch bar"></span>${escapeHtml(t('每日 tokens', 'Daily tokens'))} <span class="swatch line"></span>${escapeHtml(t('缓存命中率', 'Cache hit rate'))}</p>`;
  }

  /**
   * 请求序列图（设计稿第 2 节）：把选中范围的请求按时间顺序画成折线。
   * 左轴为 token 数（输入/命中/未命中），右轴为单次费用，最多取最近 {@link SERIES_LIMIT} 条以保证可读性。
   */
  private renderSeries(records: readonly UsageRecord[]): string {
    if (records.length === 0) return `<p class="muted">${escapeHtml(t('暂无数据', 'No data'))}</p>`;
    const series = [...records].sort((a, b) => a.ts - b.ts).slice(-SERIES_LIMIT);
    const width = 760;
    const height = 240;
    const padding = { left: 48, right: 58, top: 12, bottom: 26 };
    const innerWidth = width - padding.left - padding.right;
    const innerHeight = height - padding.top - padding.bottom;
    const baseline = padding.top + innerHeight;
    const x = (index: number) => padding.left + (series.length <= 1 ? innerWidth / 2 : (index / (series.length - 1)) * innerWidth);

    const prompt = series.map((record) => record.usage?.prompt ?? 0);
    const hit = series.map((record) => record.usage?.cacheHit ?? 0);
    const miss = series.map((record) => record.usage?.cacheMiss ?? 0);
    const costs = series.map((record) => record.cost ?? 0);
    const maxTokens = Math.max(1, ...prompt) * 1.08;
    const maxCost = Math.max(0.0001, ...costs) * 1.15;
    const yToken = (value: number) => baseline - (value / maxTokens) * innerHeight;
    const yCost = (value: number) => baseline - (value / maxCost) * innerHeight;

    const grid = [0, 0.25, 0.5, 0.75, 1]
      .map((level) => {
        const y = baseline - level * innerHeight;
        return `<line x1="${padding.left}" y1="${y.toFixed(1)}" x2="${width - padding.right}" y2="${y.toFixed(1)}" stroke="var(--vscode-editorWidget-border, #444)" stroke-width="1" opacity="0.35"/><text x="${padding.left - 6}" y="${(y + 3).toFixed(1)}" font-size="10" text-anchor="end" fill="var(--vscode-descriptionForeground)">${formatCompact(Math.round(maxTokens * level))}</text><text x="${width - padding.right + 6}" y="${(y + 3).toFixed(1)}" font-size="10" fill="var(--vscode-descriptionForeground)">${escapeHtml(formatMoney(maxCost * level, 'CNY'))}</text>`;
      })
      .join('');

    const polyline = (values: number[], toY: (value: number) => number, color: string, dash = '') =>
      values.length > 1
        ? `<polyline points="${values.map((value, index) => `${x(index).toFixed(1)},${toY(value).toFixed(1)}`).join(' ')}" fill="none" stroke="${color}" stroke-width="1.6"${dash ? ` stroke-dasharray="${dash}"` : ''}/>`
        : values.length === 1
          ? `<circle cx="${x(0).toFixed(1)}" cy="${toY(values[0]).toFixed(1)}" r="3" fill="${color}"/>`
          : '';
    const lines =
      polyline(prompt, yToken, 'var(--vscode-charts-purple, #a855f7)') +
      polyline(hit, yToken, 'var(--vscode-charts-green, #22c55e)') +
      polyline(miss, yToken, 'var(--vscode-charts-orange, #f59e0b)', '3 2') +
      polyline(costs, yCost, 'var(--vscode-charts-blue, #3b82f6)');

    const marks = new Set([0, series.length - 1]);
    for (let index = 1; index < 6; index++) marks.add(Math.round((series.length - 1) * (index / 6)));
    const labels = [...marks]
      .sort((a, b) => a - b)
      .map(
        (index) =>
          `<text x="${x(index).toFixed(1)}" y="${height - 8}" font-size="10" text-anchor="middle" fill="var(--vscode-descriptionForeground)">${escapeHtml(
            formatTime(series[index].ts).slice(11, 16)
          )}</text>`
      )
      .join('');

    const legend = [
      ['var(--vscode-charts-purple, #a855f7)', t('输入上下文', 'Prompt context')],
      ['var(--vscode-charts-green, #22c55e)', t('缓存命中', 'Cache hit')],
      ['var(--vscode-charts-orange, #f59e0b)', t('缓存未命中', 'Cache miss')],
      ['var(--vscode-charts-blue, #3b82f6)', t('单次费用', 'Cost per request')],
    ]
      .map(
        ([color, label]) =>
          `<span><i class="line-swatch" style="background:${color}"></i>${escapeHtml(label)}</span>`
      )
      .join('');
    return `<svg viewBox="0 0 ${width} ${height}" role="img" aria-label="${escapeHtml(
      t('请求级 token 与费用趋势', 'Per-request token and cost trend')
    )}">${grid}${lines}${labels}</svg>
<p class="legend-row muted small">${legend}</p>`;
  }

  private renderGroups(groups: GroupTotals[], title: string): string {
    if (groups.length === 0) return `<h2>${escapeHtml(title)}</h2><p class="muted">${escapeHtml(t('暂无数据', 'No data'))}</p>`;
    const rows = groups
      .slice(0, 20)
      .map((group) => {
        const cost = formatCosts(group.costs);
        return `<tr>
<td>${escapeHtml(displayGroupKey(group.key))}</td>
<td class="num">${group.requests}</td>
<td class="num" title="${group.prompt + group.completion}">${formatCompact(group.prompt + group.completion)}</td>
<td class="num">${escapeHtml(cost)}</td>
<td class="num">${group.unknownCostRequests}</td>
</tr>`;
      })
      .join('');
    return `<h2>${escapeHtml(title)}</h2>
<table><thead><tr>
<th>${escapeHtml(t('名称', 'Name'))}</th>
<th class="num">${escapeHtml(t('请求', 'Requests'))}</th>
<th class="num">${escapeHtml(t('Tokens', 'Tokens'))}</th>
<th class="num">${escapeHtml(t('费用', 'Cost'))}</th>
<th class="num">${escapeHtml(t('未知', 'Unknown'))}</th>
</tr></thead><tbody>${rows}</tbody></table>`;
  }

  private renderDetails(records: readonly UsageRecord[]): string {
    if (records.length === 0) return `<p class="muted">${escapeHtml(t('暂无数据', 'No data'))}</p>`;
    // 以最早一条所在日期为基准：同一基准日内只写时分秒，跨天补全日期
    const baseDay = formatDate(records[records.length - 1].ts);
    const rows = records
      .map((record) => {
        const usage = record.usage;
        const cost = record.cost === null || record.cost === undefined ? t('未知', 'unknown') : formatMoney(record.cost, record.cur);
        const rate = hitRatePercent(usage?.cacheHit, usage?.cacheMiss);
        const time = formatDate(record.ts) === baseDay ? formatClock(record.ts) : formatTime(record.ts);
        return `<tr>
<td>${escapeHtml(time)}</td>
<td>${escapeHtml(record.model)}</td>
<td class="num">${usage?.prompt ?? '-'}</td>
<td class="num">${usage?.cacheHit ?? '-'}</td>
<td class="num">${usage?.cacheMiss ?? '-'}</td>
<td class="num">${rate}</td>
<td class="num">${usage?.completion ?? '-'}</td>
<td class="num">${escapeHtml(cost)}</td>
<td class="num" title="${escapeHtml(
          t('总耗时 / 首字耗时（毫秒）；两值相同表示回复只有一次输出', 'Total / time-to-first-token in ms; equal means a single output')
        )}">${record.ms ?? '-'}/${record.ttft ?? '-'}</td>
<td>${statusCell(record)}</td>
</tr>`;
      })
      .join('');
    return `<div class="scroll"><table><thead><tr>
<th>${escapeHtml(t('时间', 'Time'))}</th>
<th>${escapeHtml(t('模型', 'Model'))}</th>
<th class="num">${escapeHtml(t('输入', 'Input'))}</th>
<th class="num">${escapeHtml(t('命中', 'Cached'))}</th>
<th class="num">${escapeHtml(t('未命中', 'Uncached'))}</th>
<th class="num">${escapeHtml(t('命中率', 'Hit rate'))}</th>
<th class="num">${escapeHtml(t('输出', 'Output'))}</th>
<th class="num">${escapeHtml(t('费用', 'Cost'))}</th>
<th class="num">${escapeHtml(t('耗时/首字ms', 'ms/TTFT'))}</th>
<th>${escapeHtml(t('状态', 'Status'))}</th>
</tr></thead><tbody>${rows}</tbody></table></div>`;
  }

  /** 会话卡片：标题、changes、思考档位、费用、缓存命中率；无 Copilot 库时退回窗口+模型分段 */
  private renderSessions(records: readonly UsageRecord[], attribution: AttributionResult | undefined, now: Date): string {
    if (records.length === 0) return `<p class="muted">${escapeHtml(t('暂无数据', 'No data'))}</p>`;

    const groups = attribution?.groups ?? fallbackGroups(records);
    const unattributed = attribution?.unattributed ?? [];
    const cards = groups
      .slice(0, 30)
      .map((group) => {
        const reqs = group.requests;
        const cost = sumCosts(reqs);
        const hit = reqs.reduce((sum, r) => sum + (r.usage?.cacheHit ?? 0), 0);
        const miss = reqs.reduce((sum, r) => sum + (r.usage?.cacheMiss ?? 0), 0);
        const rate = hitRatePercent(hit, miss);
        const avgMs = Math.round(reqs.reduce((s, r) => s + (r.ms ?? 0), 0) / Math.max(1, reqs.length));
        const session = group.session;
        const title = session?.title || t('未命名会话', 'Untitled session');
        const window = reqs.find((r) => r.win)?.win;
        const span = formatSpan(reqs[0].ts, reqs[reqs.length - 1].ts);
        const changes = session && session.files
          ? `<span class="muted">${t('变更', 'Changes')} <b style="color:var(--vscode-charts-green)">+${session.additions ?? 0}</b>/<b style="color:var(--vscode-errorForeground)">-${session.deletions ?? 0}</b> · ${session.files} ${t('文件', 'files')}</span>`
          : '';
        const think = session?.thinkingLevel ? `<span class="muted">${t('思考', 'Thinking')} <b>${escapeHtml(session.thinkingLevel)}</b></span>` : '';
        const approx = group.approx ? `<span class="muted" title="${escapeHtml(t('并发会话重叠，按时间窗近似归属', 'Overlapping sessions; approximate by time window'))}">${t('（近似）', '(approx)')}</span>` : '';
        return `<details class="session-card">
<summary><span class="session-title">${escapeHtml(title)}${approx}</span>
<span class="muted">${window ? escapeHtml(window) + ' · ' : ''}${span} · ${reqs.length} ${t('请求', 'reqs')} · ${escapeHtml(formatCosts(cost))} · ${t('缓存', 'cache')} ${rate}</span>
<span class="session-meta">${changes}${think}</span></summary>
<div class="session-detail">${this.renderDetails(reqs.slice(-50).reverse())}</div>
</details>`;
      })
      .join('');

    const fallback = attribution
      ? ''
      : `<p class="muted">${escapeHtml(t('未找到 Copilot 会话库，按窗口与模型分段显示。', 'Copilot session store not found; grouped by window and model.'))}</p>`;
    const tail = unattributed.length > 0
      ? `<p class="muted">${escapeHtml(t('{0} 条请求无法归属到会话。', '{0} requests could not be attributed to a session.', unattributed.length))}</p>`
      : '';
    return `${fallback}${cards}${tail}`;
  }

  private renderBudgets(budgets: BudgetStatus[]): string {
    if (budgets.length === 0) {
      return `<p class="muted">${escapeHtml(t('未设置预算。', 'No budget configured.'))} <button class="secondary" data-action="setBudget">${escapeHtml(
        t('设置预算', 'Set budget')
      )}</button></p>`;
    }
    const rows = budgets
      .map(
        (status) => `<tr>
<td>${escapeHtml(status.rule.period === 'day' ? t('日预算', 'Daily') : t('月预算', 'Monthly'))}</td>
<td class="num">${escapeHtml(formatMoney(status.spent, status.rule.currency))}</td>
<td class="num">${escapeHtml(formatMoney(status.limit, status.rule.currency))}</td>
<td class="num">${Math.round(status.ratio * 100)}%</td>
</tr>`
      )
      .join('');
    return `<h2>${escapeHtml(t('预算', 'Budget'))}</h2><table><thead><tr>
<th>${escapeHtml(t('周期', 'Period'))}</th><th class="num">${escapeHtml(t('已花费', 'Spent'))}</th>
<th class="num">${escapeHtml(t('上限', 'Limit'))}</th><th class="num">${escapeHtml(t('比例', 'Ratio'))}</th>
</tr></thead><tbody>${rows}</tbody></table>`;
  }
}

const DASHBOARD_STYLE = `
.toolbar { display: flex; flex-wrap: wrap; align-items: center; gap: 6px; margin: 10px 0; }
.cards { display: grid; grid-template-columns: repeat(auto-fit, minmax(180px, 1fr)); gap: 10px; margin: 14px 0; }
.big { font-size: 1.5em; font-weight: 600; margin: 4px 0; }
.window { opacity: 0.75; margin-left: 4px; }
.scroll { overflow-x: auto; }
h2.section { margin-top: 26px; padding-bottom: 6px; border-bottom: 1px solid var(--vscode-panel-border, rgba(128,128,128,0.25)); }
.kpis { display: grid; grid-template-columns: repeat(auto-fit, minmax(170px, 1fr)); gap: 10px; margin: 10px 0 4px; }
.kpi { border: 1px solid var(--vscode-panel-border, rgba(128,128,128,0.25)); border-radius: 8px; padding: 10px 12px; background: var(--vscode-editorWidget-background); }
.kpi-label { color: var(--vscode-descriptionForeground); font-size: 0.85em; }
.kpi-big { font-size: 1.5em; font-weight: 700; margin: 2px 0; font-variant-numeric: tabular-nums; }
.kpi-sub { color: var(--vscode-descriptionForeground); font-size: 0.85em; }
details.trend { margin: 12px 0; }
details.trend > summary { cursor: pointer; font-weight: 600; font-size: 1.05em; margin: 8px 0 4px; }
svg { width: 100%; height: auto; max-height: 260px; }
.legend { display: flex; align-items: center; gap: 6px; }
.legend-row { display: flex; flex-wrap: wrap; gap: 14px; margin: 4px 0 8px; }
.line-swatch { display: inline-block; width: 12px; height: 3px; margin-right: 5px; vertical-align: middle; border-radius: 1px; }
.swatch { display: inline-block; width: 10px; height: 10px; border-radius: 2px; margin-left: 8px; }
.swatch.bar { background: var(--vscode-charts-blue, #3b82f6); }
.swatch.line { background: var(--vscode-charts-orange, #f59e0b); height: 3px; }
details.session-card { background: var(--vscode-editorWidget-background, #252526); border: 1px solid var(--vscode-panel-border, rgba(128,128,128,0.25)); border-radius: 8px; margin: 8px 0; }
details.session-card > summary { cursor: pointer; display: flex; flex-wrap: wrap; gap: 10px; align-items: baseline; padding: 10px 14px; list-style: none; }
details.session-card > summary::-webkit-details-marker { display: none; }
details.session-card > summary:hover { background: var(--vscode-list-hoverBackground, rgba(128,128,128,0.1)); }
details.session-card > summary::before { content: '▶'; color: var(--vscode-descriptionForeground); font-size: 0.7em; transition: transform 0.15s; }
details.session-card[open] > summary::before { transform: rotate(90deg); }
details.session-card > summary .session-title { font-weight: 600; }
details.session-card > summary .session-meta { flex: 1 1 100%; display: flex; flex-wrap: wrap; gap: 14px; font-size: 0.85em; color: var(--vscode-descriptionForeground); }
details.session-card > .session-detail { padding: 4px 14px 12px; border-top: 1px solid var(--vscode-panel-border, rgba(128,128,128,0.25)); overflow-x: auto; }
`;

function rangeLabel(range: 'today' | 'week' | 'month' | 'all'): string {
  switch (range) {
    case 'today':
      return t('今日', 'Today');
    case 'week':
      return t('本周', 'This week');
    case 'month':
      return t('本月', 'This month');
    default:
      return t('累计', 'All time');
  }
}

function displayGroupKey(key: string): string {
  return key.includes('/') ? key.replace('/', ' / ') : key;
}

/** 缓存命中率（保留一位小数）；无数据返回 - */
function hitRatePercent(hit: number | undefined, miss: number | undefined): string {
  const h = hit ?? 0;
  const m = miss ?? 0;
  if (hit === undefined && miss === undefined) return '-';
  const total = h + m;
  if (total <= 0) return '-';
  return `${((h / total) * 100).toFixed(1)}%`;
}

/** 会话时间跨度：`2026-12-07 18:28:54–18:33:13`；跨天时结束侧补日期 */
function formatSpan(startTs: number, endTs: number): string {
  const start = formatTime(startTs);
  const end = formatDate(startTs) === formatDate(endTs) ? formatClock(endTs) : formatTime(endTs);
  return `${start}–${end}`;
}

/** 状态列：失败/取消且有错误摘要时直接显示摘要，悬停看全文；摘要已脱敏 */
function statusCell(record: UsageRecord): string {
  if (record.status !== 'complete' && record.err) {
    return `<span title="${escapeHtml(record.err)}">${escapeHtml(record.err)}</span>`;
  }
  return escapeHtml(statusLabel(record.status));
}

/** 状态文案 */
function statusLabel(status: UsageRecord['status']): string {
  switch (status) {
    case 'complete':
      return t('完成', 'done');
    case 'cancelled':
      return t('取消', 'cancelled');
    default:
      return t('失败', 'error');
  }
}

/** 多币种费用汇总 */
function sumCosts(records: readonly UsageRecord[]): Record<string, number> {
  const result: Record<string, number> = {};
  for (const record of records) {
    if (record.cost === null || record.cost === undefined || !record.cur) continue;
    result[record.cur] = Math.round(((result[record.cur] ?? 0) + record.cost) * 1e6) / 1e6;
  }
  return result;
}

/** 无 Copilot 会话库时的兜底：按窗口 + 模型 + 6 分钟间隔分段 */
function fallbackGroups(records: readonly UsageRecord[]): SessionGroup[] {
  const gap = 6 * 60 * 1000;
  const ordered = [...records].sort((a, b) => a.ts - b.ts);
  const groups: SessionGroup[] = [];
  let last: { win?: string; model: string; ts: number } | undefined;
  for (const record of ordered) {
    if (!last || last.win !== record.win || last.model !== record.model || record.ts - last.ts > gap) {
      groups.push({ requests: [], approx: true });
    }
    groups[groups.length - 1].requests.push(record);
    last = { win: record.win, model: record.model, ts: record.ts };
  }
  return groups.reverse();
}

function lastDays(byDay: DayBucket[], now: Date, count: number): DayBucket[] {
  const map = new Map(byDay.map((day) => [day.date, day]));
  const result: DayBucket[] = [];
  for (let index = count - 1; index >= 0; index--) {
    const date = new Date(now.getFullYear(), now.getMonth(), now.getDate() - index);
    const key = `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`;
    result.push(map.get(key) ?? { date: key, tokens: 0, cacheHit: 0, cacheMiss: 0, costs: {}, requests: 0, unknownRequests: 0 });
  }
  return result;
}
