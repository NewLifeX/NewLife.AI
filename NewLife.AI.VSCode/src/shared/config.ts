import * as vscode from 'vscode';
import * as path from 'path';
import { readJsonFile, writeJsonFileAtomic } from './jsonFile';
import { LEGACY_DEFAULT_BASE_URLS, PRESETS } from '../providers/preset';
import { isProviderProtocol } from '../providers/endpoints';
import type { AppState, DiscoveredModelCacheEntry, ModelPricing, ProviderSettings, ProvidersFile } from './types';

const EMPTY_PROVIDERS: ProvidersFile = { version: 1, providers: {} };
const EMPTY_STATE: AppState = {};
const PRESET_BY_VENDOR = new Map(PRESETS.map((preset) => [preset.vendor, preset]));

/** 读取用户配置并负责落盘。providers.json 与 state.json 都在 globalStorage 下 */
export class ConfigStore implements vscode.Disposable {
  private providersFile: ProvidersFile = { version: 1, providers: {} };
  private state: AppState = {};
  private readonly onDidChangeEmitter = new vscode.EventEmitter<'providers' | 'state'>();
  private writeChain: Promise<void> = Promise.resolve();

  /** 配置变化事件；providers 表示服务商配置，state 表示界面与预算等状态 */
  readonly onDidChange = this.onDidChangeEmitter.event;

  private readonly providersPath: string;
  private readonly statePath: string;

  constructor(
    storageUri: vscode.Uri,
    private readonly logger?: { warn(message: string, ...args: unknown[]): void }
  ) {
    const root = storageUri.fsPath;
    this.providersPath = path.join(root, 'providers.json');
    this.statePath = path.join(root, 'state.json');
  }

  /** 从磁盘加载配置 */
  async load(): Promise<void> {
    const providers = await readJsonFile<ProvidersFile>(this.providersPath, EMPTY_PROVIDERS, (message) =>
      this.logger?.warn(message)
    );
    const state = await readJsonFile<AppState>(this.statePath, EMPTY_STATE, (message) => this.logger?.warn(message));
    this.providersFile = normalizeProviders(providers);
    this.state = normalizeState(state);
  }

  /** 单个服务商配置 */
  provider(vendor: string): ProviderSettings {
    // 跨版本迁移：历史默认 Base URL 因网关域名变更，按新默认对齐（用户自定义值不动）
    const saved = this.providersFile.providers[vendor];
    const legacy = LEGACY_DEFAULT_BASE_URLS[vendor];
    if (saved?.baseUrl && legacy?.includes(saved.baseUrl)) {
      const preset = PRESET_BY_VENDOR.get(vendor);
      if (preset) return { ...saved, baseUrl: preset.baseUrl };
    }

    return saved ?? {};
  }

  /** 全部服务商配置快照 */
  allProviders(): Record<string, ProviderSettings> {
    return this.providersFile.providers;
  }

  /** 当前状态 */
  getState(): AppState {
    return this.state;
  }

  /** 合并更新服务商配置 */
  async updateProvider(vendor: string, patch: Partial<ProviderSettings>): Promise<void> {
    const current = this.provider(vendor);
    const next: ProviderSettings = { ...current, ...patch };
    this.providersFile = {
      version: 1,
      providers: { ...this.providersFile.providers, [vendor]: next },
    };
    await this.persistProviders();
    this.onDidChangeEmitter.fire('providers');
  }

  /** 删除服务商配置（恢复默认） */
  async removeProvider(vendor: string): Promise<void> {
    const providers = { ...this.providersFile.providers };
    delete providers[vendor];
    this.providersFile = { version: 1, providers };
    await this.persistProviders();
    this.onDidChangeEmitter.fire('providers');
  }

  /** 清空某服务商缓存的模型元数据与价格覆盖 */
  async clearVendorState(vendor: string): Promise<void> {
    const discovered = { ...(this.state.discovered ?? {}) };
    for (const key of Object.keys(discovered)) {
      if (key.startsWith(`${vendor}\u0000`)) delete discovered[key];
    }
    const pricingOverrides = { ...(this.state.pricingOverrides ?? {}) };
    for (const key of Object.keys(pricingOverrides)) {
      if (key.startsWith(`${vendor}/`)) delete pricingOverrides[key];
    }
    await this.updateState({ discovered, pricingOverrides });
  }

  /** 合并更新状态 */
  async updateState(patch: Partial<AppState>): Promise<void> {
    this.state = normalizeState({ ...this.state, ...patch });
    await this.enqueueWrite(this.statePath, this.state);
    this.onDidChangeEmitter.fire('state');
  }

  /** 记录服务商返回的模型元数据，供后续合并使用 */
  async cacheDiscovered(vendor: string, models: Array<Omit<DiscoveredModelCacheEntry, 'fetchedAt'>>): Promise<void> {
    const now = Date.now();
    const discovered: Record<string, DiscoveredModelCacheEntry> = { ...(this.state.discovered ?? {}) };
    for (const model of models) {
      discovered[`${vendor}\u0000${model.id}`] = { ...model, fetchedAt: now };
    }
    await this.updateState({ discovered });
  }

  /** 读取某服务商已缓存的模型元数据 */
  discovered(vendor: string): Record<string, DiscoveredModelCacheEntry> {
    const result: Record<string, DiscoveredModelCacheEntry> = {};
    const prefix = `${vendor}\u0000`;
    for (const [key, value] of Object.entries(this.state.discovered ?? {})) {
      if (key.startsWith(prefix)) result[key.slice(prefix.length)] = value;
    }
    return result;
  }

  /** 价格覆盖：用户覆盖优先 */
  pricingOverride(vendor: string, modelId: string): ModelPricing | undefined {
    return this.state.pricingOverrides?.[`${vendor}/${modelId}`];
  }

  /** 写入全部价格覆盖 */
  async setPricingOverrides(overrides: Record<string, ModelPricing>): Promise<void> {
    await this.updateState({ pricingOverrides: overrides });
  }

  dispose(): void {
    this.onDidChangeEmitter.dispose();
  }

  private persistProviders(): Promise<void> {
    return this.enqueueWrite(this.providersPath, this.providersFile);
  }

  private enqueueWrite(filePath: string, value: unknown): Promise<void> {
    const run = this.writeChain.then(() => writeJsonFileAtomic(filePath, value));
    this.writeChain = run.catch((error) => {
      this.logger?.warn(`写入 ${path.basename(filePath)} 失败：${(error as Error).message}`);
    });
    return run;
  }
}

function normalizeProviders(value: ProvidersFile | undefined): ProvidersFile {
  if (!value || typeof value !== 'object' || typeof value.providers !== 'object' || value.providers === null) {
    return { version: 1, providers: {} };
  }
  const providers: Record<string, ProviderSettings> = {};
  for (const [vendor, settings] of Object.entries(value.providers)) {
    if (!settings || typeof settings !== 'object') continue;
    const clean: ProviderSettings = {};
    if (typeof settings.enabled === 'boolean') clean.enabled = settings.enabled;
    if (typeof settings.displayName === 'string') clean.displayName = settings.displayName;
    if (typeof settings.baseUrl === 'string') clean.baseUrl = settings.baseUrl;
    if (isProviderProtocol(settings.protocol)) clean.protocol = settings.protocol;
    if (typeof settings.lastFetchedAt === 'number') clean.lastFetchedAt = settings.lastFetchedAt;
    if (typeof settings.includeUsage === 'boolean') clean.includeUsage = settings.includeUsage;
    if (Array.isArray(settings.models)) clean.models = settings.models.filter((item) => typeof item === 'string');
    if (settings.headers && typeof settings.headers === 'object') {
      clean.headers = Object.fromEntries(
        Object.entries(settings.headers).filter(([, headerValue]) => typeof headerValue === 'string')
      );
    }
    if (settings.modelOverrides && typeof settings.modelOverrides === 'object') {
      clean.modelOverrides = settings.modelOverrides;
    }
    providers[vendor] = clean;
  }
  return { version: 1, providers };
}

function normalizeState(value: AppState | undefined): AppState {
  if (!value || typeof value !== 'object') return {};
  return {
    dashboard: value.dashboard && typeof value.dashboard === 'object' ? value.dashboard : undefined,
    budget: Array.isArray(value.budget) ? value.budget.filter(isBudgetRule) : undefined,
    pricingOverrides:
      value.pricingOverrides && typeof value.pricingOverrides === 'object' ? value.pricingOverrides : undefined,
    discovered: value.discovered && typeof value.discovered === 'object' ? value.discovered : undefined,
  };
}

function isBudgetRule(value: unknown): value is NonNullable<AppState['budget']>[number] {
  if (!value || typeof value !== 'object') return false;
  const rule = value as Record<string, unknown>;
  return (
    (rule.period === 'day' || rule.period === 'month') &&
    typeof rule.limit === 'number' &&
    Number.isFinite(rule.limit) &&
    rule.limit > 0 &&
    typeof rule.currency === 'string'
  );
}
