import * as vscode from 'vscode';
import type { ConfigStore } from '../shared/config';
import type { Logger } from '../shared/logger';
import type { SecretStore } from '../shared/secrets';
import type { DiscoveredModelCacheEntry, ProviderSettings } from '../shared/types';
import { adjustBaseUrl, effectiveProtocol, type EffectiveProtocol } from './endpoints';
import type { UsageRecorder } from '../usage/recorder';
import { findCatalogEntry } from './catalog';
import { resolveModel, type ResolvedModel } from './merge';
import { OpenAICompatibleProvider } from './openai-compatible/provider';
import { allVendors, getPreset, providerDisplayName, vscodeVendor, type ProviderPreset } from './preset';

/** 服务商运行时快照 */
export interface ProviderRuntime {
  preset: ProviderPreset;
  /** 生效协议（auto 已按预置展开） */
  protocol: EffectiveProtocol;
  displayName: string;
  baseUrl: string;
  apiKey?: string;
  headers: Record<string, string>;
  includeUsage: boolean;
  allowInsecureHttp: boolean;
  settings: ProviderSettings;
  configured: boolean;
  hasKey: boolean;
}

/** 服务商注册表：读取配置、构造实例、监听变化 */
export class ProviderRegistry implements vscode.Disposable {
  private readonly instances = new Map<string, OpenAICompatibleProvider>();
  private readonly disposables: vscode.Disposable[] = [];

  constructor(
    private readonly context: vscode.ExtensionContext,
    private readonly config: ConfigStore,
    private readonly secrets: SecretStore,
    private readonly logger: Logger,
    private readonly recorder: UsageRecorder
  ) {}

  /** 注册全部预置服务商 */
  registerAll(): void {
    for (const vendor of allVendors()) {
      const preset = getPreset(vendor);
      if (!preset) continue;
      const provider = new OpenAICompatibleProvider(vendor, this, this.logger, this.recorder);
      this.instances.set(vendor, provider);
      try {
        const disposable = vscode.lm.registerLanguageModelChatProvider(vscodeVendor(vendor), provider);
        this.disposables.push(disposable, provider);
        this.logger.debug(`已注册模型服务商 ${vendor}`);
      } catch (error) {
        this.logger.warn(`注册服务商 ${vendor} 失败：${(error as Error).message}`);
        provider.dispose();
        this.instances.delete(vendor);
      }
    }

    this.disposables.push(
      this.config.onDidChange((kind) => {
        // 只有服务商配置变化需要刷新模型列表；界面状态变化不打扰宿主
        if (kind === 'providers') this.fireAllChange();
      }),
      this.secrets.onDidChange(() => this.fireAllChange())
    );
  }

  /** 服务商实例 */
  provider(vendor: string): OpenAICompatibleProvider | undefined {
    return this.instances.get(vendor);
  }

  /** 生效的配置（含预置默认值） */
  async runtime(vendor: string): Promise<ProviderRuntime | undefined> {
    const preset = getPreset(vendor);
    if (!preset) return undefined;
    const settings = this.config.provider(vendor);
    const protocol = effectiveProtocol(settings.protocol, preset);
    const savedBaseUrl = (settings.baseUrl ?? preset.baseUrl).trim();
    // 自定义位与第三方网关都可能写根地址：统一按协议补默认版本段（已带版本段的保持原样）
    const baseUrl = adjustBaseUrl(savedBaseUrl, settings.baseUrl, protocol, preset);
    const apiKey = await this.secrets.getApiKey(vendor);
    const headers = { ...(settings.headers ?? {}), ...(await this.secrets.getSensitiveHeaders(vendor)) };
    const enabled = settings.enabled !== false;
    const hasKey = !!apiKey;
    const configured = enabled && baseUrl.length > 0 && (!preset.requiresKey || hasKey);
    return {
      preset,
      protocol,
      displayName: providerDisplayName(preset, settings.displayName),
      baseUrl,
      apiKey,
      headers,
      includeUsage: settings.includeUsage !== false,
      allowInsecureHttp: vscode.workspace.getConfiguration('newlife-ai-provider').get<boolean>('allowInsecureHttp', false),
      settings,
      configured,
      hasKey,
    };
  }

  /** 协议自动回落成功后把生效协议写回配置，避免每次请求都先撞一次墙 */
  async adoptProtocol(vendor: string, protocol: NonNullable<ProviderSettings['protocol']>): Promise<void> {
    const preset = getPreset(vendor);
    if (!preset) return;
    const current = this.config.provider(vendor).protocol ?? 'auto';
    if (current === protocol) return;
    await this.config.updateProvider(vendor, { protocol });
    this.logger.info(`服务商 ${vendor} 的接口协议已自动切换为 ${protocol}`);
  }
  /** 已勾选模型合并后的元数据 */
  resolveSelected(vendor: string): ResolvedModel[] {
    const settings = this.config.provider(vendor);
    const preset = getPreset(vendor);
    if (!preset) return [];
    const displayName = providerDisplayName(preset, settings.displayName);
    const discovered = this.config.discovered(vendor);
    const models = settings.models ?? [];
    return models.map((modelId) => this.resolve(vendor, modelId, displayName, settings, discovered[modelId]));
  }

  /** 单个模型合并后的元数据 */
  resolve(
    vendor: string,
    modelId: string,
    displayName?: string,
    settings?: ProviderSettings,
    discovered?: DiscoveredModelCacheEntry
  ): ResolvedModel {
    const preset = getPreset(vendor);
    const currentSettings = settings ?? this.config.provider(vendor);
    const name = displayName ?? providerDisplayName(preset, currentSettings.displayName);
    return resolveModel({
      vendor,
      modelId,
      providerName: name,
      override: currentSettings.modelOverrides?.[modelId],
      pricingOverride: this.config.pricingOverride(vendor, modelId),
      discovered: discovered ?? this.config.discovered(vendor)[modelId],
      catalog: findCatalogEntry(vendor, modelId),
    });
  }

  /** 通知某个服务商模型列表变化 */
  refresh(vendor: string): void {
    this.instances.get(vendor)?.fireChange();
  }

  /** 通知全部服务商 */
  fireAllChange(): void {
    for (const provider of this.instances.values()) provider.fireChange();
  }

  dispose(): void {
    for (const disposable of this.disposables) disposable.dispose();
    this.disposables.length = 0;
    this.instances.clear();
  }
}
