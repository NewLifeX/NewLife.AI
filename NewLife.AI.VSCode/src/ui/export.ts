import * as vscode from 'vscode';
import * as fs from 'fs';
import * as os from 'os';
import * as path from 'path';
import { formatTime, recordsToCsv, UTF8_BOM } from '../usage/csv';
import { rangeStartMs, type UsageRange, type UsageStore } from '../usage/store';
import { t } from '../shared/i18n';

/** 导出指定范围的用量为 CSV（UTF-8 BOM），返回导出条数；用户取消返回 undefined */
export async function exportUsageCsv(store: UsageStore, range: UsageRange): Promise<number | undefined> {
  const start = rangeStartMs(range, new Date());
  const result = await store.readRange('all');
  const records = result.records.filter((record) => record.ts >= start);
  const stamp = formatTime(Date.now()).replace(/[: ]/g, '-');
  const target = await vscode.window.showSaveDialog({
    title: t('导出用量 CSV', 'Export usage CSV'),
    filters: { CSV: ['csv'] },
    saveLabel: t('保存', 'Save'),
    defaultUri: vscode.Uri.file(path.join(os.homedir(), `newlife-ai-usage-${stamp}.csv`)),
  });
  if (!target) return undefined;
  await fs.promises.writeFile(target.fsPath, UTF8_BOM + recordsToCsv(records), 'utf8');
  return records.length;
}
