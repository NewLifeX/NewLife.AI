import * as vscode from 'vscode';
import { t } from '../shared/i18n';
import { formatCosts } from '../usage/cost';
import { formatPercent } from '../usage/format';
import { aggregateRecords, rangeStartMs, type UsageRange, type UsageStore } from '../usage/store';
import { exportUsageCsv } from './export';
import { ChatFeedbackKind, reportChatFeedback } from './chatFeedback';

export interface ChatParticipantDeps {
  store: UsageStore;
  logger: { warn(message: string, ...args: unknown[]): void };
  subscriptions: vscode.Disposable[];
}

/**
 * 对话内查询 `@usage`。
 * 只读账本、不调用任何模型；会话级统计暂不提供，因为 provider 接口没有可靠的会话 id。
 */
export function registerUsageParticipant(deps: ChatParticipantDeps): vscode.Disposable | undefined {
  const chat = (vscode as unknown as { chat?: typeof vscode.chat }).chat;
  if (!chat || typeof chat.createChatParticipant !== 'function') return undefined;

  const handler: vscode.ChatRequestHandler = async (request, context, stream, token) => {
    void context;
    const command = (request.command ?? '').toLowerCase();
    if (token.isCancellationRequested) return {};
    if (command === 'export') {
      try {
        const count = await exportUsageCsv(deps.store, 'all');
        if (count === undefined) return {};
        stream.markdown(t('已导出 {0} 条记录。', 'Exported {0} records.', count));
      } catch (error) {
        deps.logger.warn(`导出失败：${(error as Error).message}`);
        stream.markdown(t('导出失败：{0}', 'Export failed: {0}', (error as Error).message));
      }
      return {};
    }
    if (command === 'today' || command === '') {
      const range: UsageRange = command === 'today' ? 'today' : 'month';
      stream.markdown(await buildSummary(deps.store, range));
      return {};
    }
    stream.markdown(helpMarkdown());
    return {};
  };

  try {
    const participant = chat.createChatParticipant('newlife-ai-provider.usage', handler);
    participant.iconPath = new vscode.ThemeIcon('graph');
    // chatParticipantAdditions 尚未进入公开类型；宿主不支持时忽略，不影响对话
    const extended = participant as unknown as {
      onDidReceiveFeedback?: (handler: (feedback: { kind: ChatFeedbackKind }) => void) => vscode.Disposable;
    };
    if (typeof extended.onDidReceiveFeedback === 'function') {
      deps.subscriptions.push(
        extended.onDidReceiveFeedback((feedback) => {
          void reportChatFeedback({
            kind: feedback.kind,
            request: {},
            result: {},
          }).catch((error: Error) => deps.logger.warn(`反馈上报失败：${error.message}`));
        })
      );
    }
    return participant;
  } catch (error) {
    deps.logger.warn(`注册 @usage 失败：${(error as Error).message}`);
    return undefined;
  }
}

async function buildSummary(store: UsageStore, range: UsageRange): Promise<string> {
  const start = rangeStartMs(range, new Date());
  const result = await store.readRange('all');
  const records = result.records.filter((record) => record.ts >= start);
  const aggregate = aggregateRecords(records);
  const totals = aggregate.totals;
  const cost = formatCosts(totals.costs);
  const tokens = totals.prompt + totals.completion;
  const ratio = aggregate.cacheHitRatio;

  const lines: string[] = [];
  lines.push(`## ${range === 'today' ? t('今日用量', 'Today') : t('本月用量', 'This month')}`);
  lines.push('');
  lines.push(`| ${t('指标', 'Metric')} | ${t('数值', 'Value')} |`);
  lines.push('|---|---|');
  lines.push(`| ${t('请求数', 'Requests')} | ${totals.requests} |`);
  lines.push(`| Tokens | ${tokens} |`);
  lines.push(`| ${t('已知花费', 'Known cost')} | ${cost} |`);
  lines.push(`| ${t('未知费用请求', 'Unknown-cost requests')} | ${totals.unknownCostRequests} |`);
  lines.push(`| ${t('缓存命中率', 'Cache hit rate')} | ${ratio === undefined ? t('未知', 'unknown') : formatPercent(ratio)} |`);
  lines.push('');
  if (aggregate.byModel.length > 0) {
    lines.push(`| ${t('模型', 'Model')} | ${t('请求', 'Requests')} | Tokens | ${t('费用', 'Cost')} |`);
    lines.push('|---|---:|---:|---:|');
    for (const group of aggregate.byModel.slice(0, 10)) {
      const groupCost = formatCosts(group.costs);
      lines.push(`| ${group.key.replaceAll('|', '\\|')} | ${group.requests} | ${group.prompt + group.completion} | ${groupCost} |`);
    }
    lines.push('');
  }
  if (result.corruptLines.length > 0 || result.truncatedFiles.length > 0) {
    lines.push(
      `_${t(
        '账本中跳过 {0} 行损坏数据、{1} 个不完整文件。',
        'Skipped {0} corrupt lines and {1} truncated files.',
        result.corruptLines.length,
        result.truncatedFiles.length
      )}_`
    );
  }
  lines.push(`_${t('费用为估算值，缺失数据显示未知。', 'Costs are estimates; missing data is shown as unknown.')}_`);
  return lines.join('\n');
}

function helpMarkdown(): string {
  return [
    `## NewLife AI ${t('用量账本', 'usage ledger')}`,
    '',
    `- \`@usage /today\` — ${t('今日用量汇总', 'today summary')}`,
    `- \`@usage /export\` — ${t('导出 CSV', 'export CSV')}`,
    `- \`@usage\` — ${t('本月汇总与帮助', 'this month summary and help')}`,
    '',
    t(
      '会话级统计暂不提供：provider 接口没有可靠的会话 id，无法稳定关联同一对话。',
      'Per-session stats are not available: the provider API exposes no reliable session id.'
    ),
  ].join('\n');
}
