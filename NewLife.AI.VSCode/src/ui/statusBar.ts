import * as vscode from 'vscode';
import { t } from '../shared/i18n';
import { formatMoney, primaryCurrency } from '../usage/cost';
import { formatCompact, formatPercent } from '../usage/format';
import type { UsageRecord, UsageStore } from '../usage/store';
import { aggregateRecords } from '../usage/store';

/** 状态栏：今日花费、今日 token、缓存命中率；请求结束后短暂显示本次用量 */
export class UsageStatusBar implements vscode.Disposable {
  private readonly item: vscode.StatusBarItem;
  private flashTimer: NodeJS.Timeout | undefined;
  private refreshTimer: NodeJS.Timeout | undefined;
  private budgetLevel: 'ok' | 'warn' | 'over' = 'ok';
  private configured = false;
  private disposed = false;

  constructor(private readonly store: UsageStore) {
    this.item = vscode.window.createStatusBarItem(vscode.StatusBarAlignment.Right, 90);
    this.item.command = 'newlife-ai-provider.showDashboard';
    this.item.name = 'NewLife AI 用量';
  }

  /** 首次显示并刷新 */
  async initialize(): Promise<void> {
    await this.refresh();
    this.applyVisibility();
    // 其它窗口写入的记录不会触发本窗口事件，定时刷新保证摘要与账本一致
    this.refreshTimer = setInterval(() => void this.refresh(), 60_000);
    this.refreshTimer.unref?.();
  }

  /** 是否至少有服务商已配置 */
  async setConfigured(configured: boolean): Promise<void> {
    this.configured = configured;
    await this.refresh();
  }

  /** 预算告警级别影响背景色 */
  setBudgetLevel(level: 'ok' | 'warn' | 'over'): void {
    this.budgetLevel = level;
    this.applyStyle();
  }

  /** 刷新今日摘要 */
  async refresh(): Promise<void> {
    if (this.disposed) return;
    try {
      const result = await this.store.readRange('today');
      const aggregate = aggregateRecords(result.records);
      const currency = primaryCurrency(aggregate.totals.costs);
      const cost = currency ? formatMoney(aggregate.totals.costs[currency], currency) : t('未知', 'unknown');
      const tokens = aggregate.totals.prompt + aggregate.totals.completion;
      const tokenText = tokens > 0 ? formatCompact(tokens) : '-';
      const ratio = aggregate.cacheHitRatio;
      const cacheText = ratio === undefined ? t('缓存未知', 'cache n/a') : t('缓存 {0}', 'cache {0}', formatPercent(ratio));
      const costText = !this.configured
        ? t('配置模型服务商', 'Configure providers')
        : aggregate.totals.requests === 0
          ? '0'
          : cost;
      this.item.text = `$(chip) ${costText} · ${tokenText} · ${cacheText}`;
      this.applyTooltip(aggregate, cost);
      this.applyStyle();
    } catch {
      this.item.text = '$(chip) NewLife AI';
    }
  }

  /** 请求结束后闪一条本次用量；5 秒后恢复 */
  flash(record: UsageRecord): void {
    if (this.disposed) return;
    const usage = record.usage;
    const tokens = usage ? (usage.prompt ?? 0) + (usage.completion ?? 0) : 0;
    const costText = record.cost === null || record.cost === undefined ? t('费用未知', 'cost unknown') : formatMoney(record.cost, record.cur);
    this.item.text = `$(pulse) ${record.model} · ${tokens ? formatCompact(tokens) + ' tokens' : t('用量未知', 'usage unknown')} · ${costText}`;
    void this.updateTooltip();
    if (this.flashTimer) clearTimeout(this.flashTimer);
    this.flashTimer = setTimeout(() => {
      this.flashTimer = undefined;
      void this.refresh();
    }, 5_000);
  }

  /** 只刷新 tooltip，不影响正在闪现的本次用量 */
  private async updateTooltip(): Promise<void> {
    if (this.disposed) return;
    try {
      const result = await this.store.readRange('today');
      const aggregate = aggregateRecords(result.records);
      const currency = primaryCurrency(aggregate.totals.costs);
      const cost = currency ? formatMoney(aggregate.totals.costs[currency], currency) : t('未知', 'unknown');
      this.applyTooltip(aggregate, cost);
    } catch {
      // 统计失败时保留原 tooltip
    }
  }

  private applyTooltip(aggregate: ReturnType<typeof aggregateRecords>, cost: string): void {
    this.item.tooltip = [
      t('今日：{0} 次请求', 'Today: {0} requests', aggregate.totals.requests),
      t('已知花费：{0}', 'Known cost: {0}', cost),
      t('未知费用请求：{0}', 'Requests with unknown cost: {0}', aggregate.totals.unknownCostRequests),
      t('点击打开用量仪表盘', 'Click to open the usage dashboard'),
    ].join('\n');
  }

  /** 响应设置项变化 */
  applyVisibility(): void {
    const visible = vscode.workspace.getConfiguration('newlife-ai-provider').get<boolean>('showStatusBar', true);
    if (visible) this.item.show();
    else this.item.hide();
  }

  dispose(): void {
    this.disposed = true;
    if (this.flashTimer) clearTimeout(this.flashTimer);
    if (this.refreshTimer) clearInterval(this.refreshTimer);
    this.item.dispose();
  }

  private applyStyle(): void {
    if (this.budgetLevel === 'over') this.item.backgroundColor = new vscode.ThemeColor('statusBarItem.errorBackground');
    else if (this.budgetLevel === 'warn') this.item.backgroundColor = new vscode.ThemeColor('statusBarItem.warningBackground');
    else this.item.backgroundColor = undefined;
    this.item.color = undefined;
  }
}
