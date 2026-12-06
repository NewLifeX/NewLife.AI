import * as vscode from 'vscode';
import { t } from '../shared/i18n';
import type { ConfigStore } from '../shared/config';
import type { BudgetRule } from '../shared/types';

/** 交互式设置日/月预算并写入 state.json */
export async function promptAndSaveBudget(config: ConfigStore): Promise<boolean> {
  const rules = [...(config.getState().budget ?? [])];
  const periodPick = await vscode.window.showQuickPick(
    [
      { label: t('日预算', 'Daily budget'), value: 'day' as const },
      { label: t('月预算', 'Monthly budget'), value: 'month' as const },
    ],
    { title: t('选择预算周期', 'Select budget period') }
  );
  if (!periodPick) return false;

  const existing = rules.find((rule) => rule.period === periodPick.value);
  const limitText = await vscode.window.showInputBox({
    title: t('预算上限', 'Budget limit'),
    prompt: t('输入金额上限；留空表示删除该周期预算', 'Enter the limit; leave empty to remove this budget'),
    value: existing ? String(existing.limit) : '',
    validateInput: (value) => {
      if (!value.trim()) return undefined;
      const number = Number(value);
      return Number.isFinite(number) && number > 0 ? undefined : t('请输入正数', 'Enter a positive number');
    },
  });
  if (limitText === undefined) return false;

  let currency = existing?.currency;
  if (!currency) {
    currency = await vscode.window.showQuickPick(['CNY', 'USD'], {
      title: t('预算币种', 'Budget currency'),
      placeHolder: t('选择币种', 'Select currency'),
    });
    if (!currency) return false;
  }

  const limit = Number(limitText);
  const filtered: BudgetRule[] = rules.filter((rule) => !(rule.period === periodPick.value && rule.currency === currency));
  if (limitText.trim() && Number.isFinite(limit) && limit > 0) {
    filtered.push({ period: periodPick.value, limit, currency });
  }
  await config.updateState({ budget: filtered });
  return true;
}
