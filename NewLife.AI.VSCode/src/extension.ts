import * as vscode from 'vscode';
import { ConfigStore } from './shared/config';
import { probeFeatures } from './shared/featureProbe';
import { resolveLanguage, setLanguage, t } from './shared/i18n';
import { Logger, LogLevel, parseLogLevel } from './shared/logger';
import { SecretStore } from './shared/secrets';
import { allVendors, getPreset, vscodeVendor } from './providers/preset';
import { protocolLabel } from './providers/endpoints';
import { DEFAULT_RETENTION_DAYS } from './usage/store';
import { ProviderRegistry } from './providers/registry';
import { BudgetWatcher, budgetMessage, evaluateBudgets } from './usage/budget';
import { UsageRecorder } from './usage/recorder';
import { aggregateRecords, UsageStore } from './usage/store';
import { promptAndSaveBudget } from './ui/budgetUi';
import { registerUsageParticipant } from './ui/chatParticipant';
import { DashboardPanel } from './ui/dashboard';
import { exportUsageCsv } from './ui/export';
import { ManageModelsPanel } from './ui/manageModels';
import { UsageStatusBar } from './ui/statusBar';

let cleanup: (() => void) | undefined;

/** 扩展激活：注册服务商、界面与命令 */
export async function activate(context: vscode.ExtensionContext): Promise<DevelopmentApi | undefined> {
  const logger = new Logger('NewLife AI Provider', LogLevel.Info);
  applySettings(logger);
  context.subscriptions.push(logger);

  const features = probeFeatures();
  logger.info(
    `激活：VS Code ${vscode.version}，思考部件=${features.thinkingPart}，用量部件=${features.dataPart}，对话查询=${features.chatParticipant}`
  );
  if (!features.languageModelProvider) {
    void vscode.window.showErrorMessage(
      t(
        '当前 VS Code 不支持模型提供商 API（需要 1.104 及以上）',
        'This VS Code version does not support the language model provider API (1.104+ required)'
      )
    );
    return undefined;
  }

  const config = new ConfigStore(context.globalStorageUri, logger);
  await config.load();
  logger.setLevel(parseLogLevel(vscode.workspace.getConfiguration('newlife-ai-provider').get<string>('logLevel')));
  context.subscriptions.push(config);

  const secrets = new SecretStore(context.secrets);
  context.subscriptions.push(secrets);

  const store = new UsageStore(context.globalStorageUri.fsPath, undefined, logger);
  const recorder = new UsageRecorder(store);
  // 账本只增不减会越来越慢；按保留天数清理过期整月，0 表示永久保留
  void store
    .pruneExpired(vscode.workspace.getConfiguration('newlife-ai-provider').get<number>('usageRetentionDays', DEFAULT_RETENTION_DAYS))
    .then((months) => {
      if (months > 0) logger.info(t('已清理 {0} 个过期月份的用量记录', 'Pruned usage records for {0} expired months', months));
    })
    .catch((error: Error) => logger.warn(`清理过期用量失败：${error.message}`));
  const registry = new ProviderRegistry(context, config, secrets, logger, recorder);
  registry.registerAll();
  context.subscriptions.push(registry);
  await warmLanguageModels(logger);

  const statusBar = new UsageStatusBar(store);
  context.subscriptions.push(statusBar);
  await statusBar.initialize();

  const manageDeps = {
    registry,
    config,
    secrets,
    logger,
    openDashboard: () => DashboardPanel.show(dashboardDeps),
  };
  const dashboardDeps = {
    store,
    config,
    logger,
    openManageModels: () => ManageModelsPanel.show(manageDeps),
    globalStoragePath: context.globalStorageUri.fsPath,
    onDataChanged: () => {
      void refreshStatusBar();
      void updateBudgetState(false);
      DashboardPanel.refresh();
    },
  };
  const openManage = (vendor?: string) => ManageModelsPanel.show(manageDeps, vendor);
  const openDashboard = () => DashboardPanel.show(dashboardDeps);

  const budgetWatcher = new BudgetWatcher();
  let budgetTimer: NodeJS.Timeout | undefined;
  let disposed = false;

  const refreshStatusBar = async (): Promise<void> => {
    await statusBar.setConfigured(await anyProviderConfigured(registry, config));
    await statusBar.refresh();
  };

  const updateBudgetState = async (notify: boolean): Promise<void> => {
    if (disposed) return;
    try {
      const month = await store.readRange('month');
      const aggregate = aggregateRecords(month.records);
      const statuses = evaluateBudgets(config.getState().budget, aggregate);
      const worst = statuses.some((status) => status.level === 'over')
        ? 'over'
        : statuses.some((status) => status.level === 'warn')
          ? 'warn'
          : 'ok';
      statusBar.setBudgetLevel(worst);
      if (notify) {
        for (const fresh of budgetWatcher.check(statuses)) {
          void vscode.window.showWarningMessage(budgetMessage(fresh));
        }
      }
    } catch (error) {
      logger.warn(`预算检查失败：${(error as Error).message}`);
    }
  };

  const scheduleBudgetCheck = (): void => {
    if (budgetTimer) clearTimeout(budgetTimer);
    budgetTimer = setTimeout(() => {
      budgetTimer = undefined;
      void updateBudgetState(true);
    }, 1_000);
  };

  context.subscriptions.push(
    recorder.onRecorded((record) => {
      statusBar.flash(record);
      scheduleBudgetCheck();
      DashboardPanel.refresh();
    }) as unknown as vscode.Disposable
  );

  context.subscriptions.push(
    vscode.commands.registerCommand('newlife-ai-provider.manageModels', () => openManage()),
    vscode.commands.registerCommand('newlife-ai-provider.showDashboard', openDashboard),
    vscode.commands.registerCommand('newlife-ai-provider.exportUsage', async () => {
      try {
        const count = await exportUsageCsv(store, 'all');
        if (count !== undefined) {
          void vscode.window.showInformationMessage(t('已导出 {0} 条记录', 'Exported {0} records', count));
        }
      } catch (error) {
        void vscode.window.showErrorMessage(t('导出失败：{0}', 'Export failed: {0}', (error as Error).message));
      }
    }),
    vscode.commands.registerCommand('newlife-ai-provider.clearUsage', async () => {
      const now = new Date();
      const month = `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, '0')}`;
      const confirm = t('清空', 'Clear');
      const answer = await vscode.window.showWarningMessage(
        t('确定清空 {0} 的用量记录？操作不可撤销。', 'Clear usage records for {0}? This cannot be undone.', month),
        { modal: true },
        confirm
      );
      if (answer !== confirm) return;
      const cleared = await store.clearMonth(month);
      await refreshStatusBar();
      await updateBudgetState(false);
      DashboardPanel.refresh();
      void vscode.window.showInformationMessage(t('已清理 {0} 个记录文件', 'Cleared {0} record files', cleared));
    }),
    vscode.commands.registerCommand('newlife-ai-provider.setBudget', async () => {
      if (await promptAndSaveBudget(config)) {
        await updateBudgetState(false);
        DashboardPanel.refresh();
      }
    }),
    vscode.commands.registerCommand('newlife-ai-provider.editHeaders', async () => {
      const vendorPick = await vscode.window.showQuickPick(
        allVendors()
          .map((vendor) => getPreset(vendor))
          .filter((preset): preset is NonNullable<typeof preset> => !!preset)
          .map((preset) => ({
            label: preset.displayName,
            description: preset.vendor,
            detail: preset.baseUrl,
          })),
        { title: t('选择要设置请求头的服务商', 'Select a provider to set headers for') }
      );
      if (!vendorPick) return;
      const vendor = vendorPick.description;
      if (!vendor) return;
      const existing = await secrets.getSensitiveHeaders(vendor);
      const input = await vscode.window.showInputBox({
        title: t('自定义请求头', 'Custom headers'),
        prompt: t(
          '输入 JSON 对象，例如 {"X-Api-Version":"2026-01"}。值只保存在 SecretStorage；留空不修改，输入 {} 清空。',
          'Enter a JSON object, e.g. {"X-Api-Version":"2026-01"}. Values are stored only in SecretStorage; leave empty to keep, enter {} to clear.'
        ),
        placeHolder: Object.keys(existing).length
          ? t('已配置 {0} 个请求头', '{0} headers configured', Object.keys(existing).length)
          : '{}',
      });
      if (input === undefined) return;
      if (!input.trim()) return;
      let parsed: unknown;
      try {
        parsed = JSON.parse(input);
      } catch (error) {
        void vscode.window.showErrorMessage(t('请求头不是合法 JSON：{0}', 'Headers are not valid JSON: {0}', (error as Error).message));
        return;
      }
      if (!parsed || typeof parsed !== 'object' || Array.isArray(parsed)) {
        void vscode.window.showErrorMessage(t('请求头必须是 JSON 对象', 'Headers must be a JSON object'));
        return;
      }
      const headers: Record<string, string> = {};
      for (const [key, value] of Object.entries(parsed as Record<string, unknown>)) {
        if (typeof value !== 'string') {
          void vscode.window.showErrorMessage(t('请求头 {0} 的值必须是字符串', 'Header {0} must have a string value', key));
          return;
        }
        headers[key] = value;
      }
      await secrets.setSensitiveHeaders(vendor, headers);
      registry.refresh(vendor);
      void vscode.window.showInformationMessage(
        t('已保存 {0} 个请求头', 'Saved {0} headers', Object.keys(headers).length)
      );
    }),
    vscode.commands.registerCommand('newlife-ai-provider.showStatus', async () => {      const items: Array<vscode.QuickPickItem & { action?: () => void }> = [];
      for (const vendor of allVendors()) {
        const preset = getPreset(vendor);
        const settings = config.provider(vendor);
        const runtime = await registry.runtime(vendor);
        if (!preset) continue;
        if (!runtime?.configured && !settings.baseUrl && !settings.models?.length) continue;
        const status = runtime?.configured
          ? t('已配置，{0} 个模型', 'configured, {0} models', settings.models?.length ?? 0)
          : t('未完成配置', 'not fully configured');
        items.push({
          label: `${settings.displayName || preset.displayName} (${vendor})`,
          description: status,
          detail: runtime?.baseUrl,
          action: () => openManage(vendor),
        });
      }
      items.push(
        { label: t('管理模型服务商', 'Manage model providers'), description: '', action: () => openManage() },
        { label: t('打开用量仪表盘', 'Open usage dashboard'), description: '', action: openDashboard }
      );
      const picked = await vscode.window.showQuickPick(items, {
        title: t('NewLife AI 服务商状态', 'NewLife AI provider status'),
      });
      picked?.action?.();
    }),
    vscode.commands.registerCommand('newlife-ai-provider.diagnostics', async () => {
      const configuration = vscode.workspace.getConfiguration('newlife-ai-provider');
      const lines: string[] = [
        `VS Code ${vscode.version}`,
        `扩展 ${context.extension.packageJSON.version as string}`,
        `语言 ${configuration.get<string>('language', 'auto')} · 日志 ${configuration.get<string>('logLevel', 'info')}`,
        `账本保留 ${configuration.get<number>('usageRetentionDays', DEFAULT_RETENTION_DAYS)} 天`,
        '',
      ];
      const vendors = await vscode.lm.selectChatModels();
      const grouped = new Map<string, number>();
      for (const model of vendors) grouped.set(model.vendor, (grouped.get(model.vendor) ?? 0) + 1);
      for (const vendor of allVendors()) {
        const preset = getPreset(vendor);
        if (!preset) continue;
        const runtime = await registry.runtime(vendor);
        const settings = config.provider(vendor);
        const selected = settings.models?.length ?? 0;
        const exposed = grouped.get(vscodeVendor(vendor)) ?? 0;
        if (!runtime?.configured && selected === 0) continue;
        const state = runtime?.configured ? '已配置' : '未完成配置';
        lines.push(
          `${preset.displayName}（${vendor}）：${state} · ${protocolLabel(runtime?.protocol ?? 'auto')} · ${runtime?.baseUrl ?? '-'} · 勾选 ${selected} / 暴露 ${exposed}`
        );
      }
      if (lines[lines.length - 1] === '') lines.push(t('没有已配置的服务商', 'No provider configured'));
      const document = await vscode.workspace.openTextDocument({ content: lines.join('\n'), language: 'markdown' });
      await vscode.window.showTextDocument(document, { preview: true });
    })
  );

  const participant = features.chatParticipant
    ? registerUsageParticipant({ store, logger, subscriptions: context.subscriptions })
    : undefined;
  if (participant) context.subscriptions.push(participant);

  context.subscriptions.push(
    vscode.workspace.onDidChangeConfiguration((event) => {
      if (event.affectsConfiguration('newlife-ai-provider.logLevel')) {
        logger.setLevel(parseLogLevel(vscode.workspace.getConfiguration('newlife-ai-provider').get<string>('logLevel')));
      }
      if (event.affectsConfiguration('newlife-ai-provider.language')) {
        applySettings(logger);
        void refreshStatusBar();
        DashboardPanel.refresh();
        ManageModelsPanel.refresh();
      }
      if (event.affectsConfiguration('newlife-ai-provider.showStatusBar')) {
        statusBar.applyVisibility();
      }
      if (
        event.affectsConfiguration('newlife-ai-provider.allowInsecureHttp') ||
        event.affectsConfiguration('newlife-ai-provider.pricingCurrency') ||
        event.affectsConfiguration('newlife-ai-provider.usdToCnyRate')
      ) {
        registry.fireAllChange();
      }
    })
  );

  await refreshStatusBar();
  await updateBudgetState(true);

  if (!(await anyProviderConfigured(registry, config))) {
    const introKey = 'newlife-ai-provider.introShown';
    if (!context.globalState.get<boolean>(introKey)) {
      await context.globalState.update(introKey, true);
      const open = t('打开管理页面', 'Open manager');
      void vscode.window
        .showInformationMessage(
          t(
            '填一个 API Key，就能在 Copilot Chat 的模型选择器里使用 DeepSeek、阿里云百炼等服务商。',
            'Add one API key to use DeepSeek, Aliyun Bailian and other providers in the Copilot Chat model picker.'
          ),
          open
        )
        .then((choice) => {
          if (choice === open) openManage();
        });
    }
  }

  cleanup = () => {
    disposed = true;
    if (budgetTimer) clearTimeout(budgetTimer);
  };

  // 仅在开发/测试宿主中暴露：端到端测试需要把真实密钥写入 SecretStorage，生产安装不返回任何接口
  if (context.extensionMode === vscode.ExtensionMode.Production) return undefined;
  return { setApiKey: (vendor, apiKey) => secrets.setApiKey(vendor, apiKey) };
}

/** 开发/测试宿主中可用的接口 */
export interface DevelopmentApi {
  setApiKey(vendor: string, apiKey: string): Promise<void>;
}

/** 扩展停用 */
export function deactivate(): void {
  cleanup?.();
  cleanup = undefined;
}

async function anyProviderConfigured(registry: ProviderRegistry, config: ConfigStore): Promise<boolean> {
  for (const vendor of allVendors()) {
    const runtime = await registry.runtime(vendor);
    if (runtime?.configured && (config.provider(vendor).models?.length ?? 0) > 0) return true;
  }
  return false;
}

function applySettings(logger: Logger): void {
  const configuration = vscode.workspace.getConfiguration('newlife-ai-provider');
  setLanguage(resolveLanguage(configuration.get<string>('language'), vscode.env.language));
  const level = parseLogLevel(configuration.get<string>('logLevel'));
  logger.setLevel(level);
}

/** 预解析全部模型，使 Copilot Agent Host 的 BYOK 桥拿到完整服务商集合 */
async function warmLanguageModels(logger: Logger): Promise<void> {
  const vendors = ['deepseek', ...allVendors().map(vscodeVendor)];
  let count = 0;
  for (const vendor of vendors) {
    try {
      const models = await withTimeout(Promise.resolve(vscode.lm.selectChatModels({ vendor })), 5_000);
      count += models.length;
    } catch (error) {
      logger.warn(`预热模型服务商 ${vendor} 失败：${(error as Error).message}`);
    }
  }
  logger.info(`模型服务商预热完成：${count} 个可选模型`);
}

function withTimeout<T>(task: Promise<T>, ms: number): Promise<T> {
  return new Promise<T>((resolve, reject) => {
    const timer = setTimeout(() => reject(new Error(`超过 ${ms} 毫秒`)), ms);
    task.then(
      (value) => {
        clearTimeout(timer);
        resolve(value);
      },
      (error) => {
        clearTimeout(timer);
        reject(error);
      }
    );
  });
}
