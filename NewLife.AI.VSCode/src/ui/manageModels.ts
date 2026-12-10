import * as vscode from 'vscode';
import { escapeHtml, createNonce, renderHtml, BASE_STYLE } from './html';
import { t } from '../shared/i18n';
import type { ConfigStore } from '../shared/config';
import type { SecretStore } from '../shared/secrets';
import type { Logger } from '../shared/logger';
import type { DiscoveredModelKind, ModelOverride, ModelPricing, ProviderProtocol, ProviderSettings } from '../shared/types';
import type { ProviderRegistry, ProviderRuntime } from '../providers/registry';
import { PROTOCOL_OPTIONS, effectiveProtocol, isProviderProtocol, modelsEndpoint, protocolLabel, type EffectiveProtocol } from '../providers/endpoints';
import type { ResolvedModel } from '../providers/merge';
import { buildProtocolRequest } from '../providers/protocolRequest';
import { ReasoningStore } from '../providers/openai-compatible/messages';
import { PRESETS, getPreset, providerDisplayName, providerHint, withVersionHint } from '../providers/preset';
import { describeSources } from '../providers/merge';
import { discoverModels } from '../providers/discovery';
import { classifyError } from '../providers/openai-compatible/errors';
import { testChatInference } from '../providers/openai-compatible/client';
import { validateBaseUrl } from '../shared/http';
import { renderHelpFooter } from './links';

interface ManageModel {
  id: string;
  name: string;
  /** 模型形态，用于标注非对话模型 */
  kind?: DiscoveredModelKind;
  selected: boolean;
  maxInputTokens: number;
  maxOutputTokens: number;
  imageInput: boolean;
  toolCalling: boolean;
  hasPricing: boolean;
  needsConfiguration: boolean;
  sources: string;
  discovered: boolean;
  override: ModelOverride;
  pricing?: ModelPricing;
  notes?: string;
}

interface ManageVendor {
  vendor: string;
  displayName: string;
  presetName: string;
  custom: boolean;
  baseUrl: string;
  defaultBaseUrl: string;
  /** 用户选择的协议（auto 表示跟随预置） */
  protocol: ProviderProtocol;
  /** 当前生效协议 */
  effectiveProtocol: EffectiveProtocol;
  requiresKey: boolean;
  hasKey: boolean;
  enabled: boolean;
  configured: boolean;
  selectedCount: number;
  lastFetchedAt?: number;
  hint: string;
  docsUrl?: string;
  error?: string;
  busy: boolean;
  models: ManageModel[];
}

interface ManageState {
  activeVendor: string;
  vendors: ManageVendor[];
}

export interface ManageModelsDeps {
  registry: ProviderRegistry;
  config: ConfigStore;
  secrets: SecretStore;
  logger: Logger;
  openDashboard: () => void;
}

/** Manage Models 主界面，单例 */
export class ManageModelsPanel {
  private static current: ManageModelsPanel | undefined;
  private readonly panel: vscode.WebviewPanel;
  private disposables: vscode.Disposable[] = [];
  private activeVendor: string;
  private readonly errors = new Map<string, string>();
  private readonly busy = new Set<string>();

  /** 打开或聚焦管理页面 */
  static show(deps: ManageModelsDeps, vendor?: string): void {
    if (ManageModelsPanel.current) {
      if (vendor) ManageModelsPanel.current.activeVendor = vendor;
      ManageModelsPanel.current.panel.reveal();
      void ManageModelsPanel.current.update();
      return;
    }
    const panel = vscode.window.createWebviewPanel(
      'newlife-ai-provider.manageModels',
      t('管理模型服务商', 'Manage Model Providers'),
      vscode.ViewColumn.Active,
      { enableScripts: true, retainContextWhenHidden: true }
    );
    ManageModelsPanel.current = new ManageModelsPanel(panel, deps, vendor);
  }

  /** 让已打开的管理页重新渲染 */
  static refresh(): void {
    void ManageModelsPanel.current?.update();
  }

  private constructor(
    panel: vscode.WebviewPanel,
    private readonly deps: ManageModelsDeps,
    vendor?: string
  ) {
    this.panel = panel;
    this.activeVendor = vendor ?? PRESETS[0].vendor;
    this.panel.webview.onDidReceiveMessage(
      (message) => void this.onMessage(message),
      undefined,
      this.disposables
    );
    this.panel.onDidDispose(() => this.dispose(), undefined, this.disposables);
    void this.update();
  }

  /** 重新渲染 */
  async update(): Promise<void> {
    const state = await this.collectState();
    this.panel.webview.html = this.render(state);
  }

  private async collectState(): Promise<ManageState> {
    const vendors: ManageVendor[] = [];
    for (const preset of PRESETS) {
      const settings = this.deps.config.provider(preset.vendor);
      const runtime = await this.deps.registry.runtime(preset.vendor);
      const discovered = this.deps.config.discovered(preset.vendor);
      const selected = settings.models ?? [];
      const ids = new Set([...selected, ...Object.keys(discovered)]);
      const models: ManageModel[] = [];
      for (const id of ids) {
        const resolved = this.deps.registry.resolve(preset.vendor, id, undefined, settings, discovered[id]);
        models.push({
          id,
          name: resolved.name,
          kind: discovered[id]?.kind,
          selected: selected.includes(id),
          maxInputTokens: resolved.maxInputTokens,
          maxOutputTokens: resolved.maxOutputTokens,
          imageInput: resolved.capabilities.imageInput,
          toolCalling: resolved.capabilities.toolCalling,
          hasPricing: !!resolved.pricing,
          needsConfiguration: resolved.needsConfiguration,
          sources: describeSources(resolved),
          discovered: !!discovered[id],
          override: settings.modelOverrides?.[id] ?? {},
          pricing: resolved.pricing,
          notes: resolved.notes,
        });
      }
      // 保持勾选模型在前，其余按名称排序
      models.sort((a, b) => Number(b.selected) - Number(a.selected) || a.name.localeCompare(b.name));
      vendors.push({
        vendor: preset.vendor,
        displayName: providerDisplayName(preset, settings.displayName),
        presetName: preset.displayName,
        custom: preset.custom,
        baseUrl: settings.baseUrl ?? preset.baseUrl,
        defaultBaseUrl: preset.baseUrl,
        protocol: settings.protocol ?? 'auto',
        effectiveProtocol: effectiveProtocol(settings.protocol, preset),
        requiresKey: preset.requiresKey,
        hasKey: !!runtime?.hasKey,
        enabled: settings.enabled !== false,
        configured: !!runtime?.configured,
        selectedCount: selected.length,
        lastFetchedAt: settings.lastFetchedAt,
        hint: providerHint(preset),
        docsUrl: preset.docsUrl,
        error: this.errors.get(preset.vendor),
        busy: this.busy.has(preset.vendor),
        models,
      });
    }
    return { activeVendor: this.activeVendor, vendors };
  }

  private async onMessage(message: unknown): Promise<void> {
    if (!message || typeof message !== 'object') return;
    const data = message as Record<string, unknown>;
    const type = typeof data.type === 'string' ? data.type : '';
    const vendor = typeof data.vendor === 'string' ? data.vendor : this.activeVendor;
    const preset = getPreset(vendor);
    if (!preset) return;

    switch (type) {
      case 'selectVendor':
        this.activeVendor = vendor;
        await this.update();
        break;
      case 'save':
        await this.save(vendor, data);
        break;
      case 'fetch':
        await this.fetch(vendor);
        break;
      case 'fetchAll':
        await this.fetchAll();
        break;
      case 'toggle':
        await this.toggleModel(vendor, String(data.modelId ?? ''), data.selected === true);
        break;
      case 'selectAll':
        await this.selectAll(vendor, Array.isArray(data.modelIds) ? data.modelIds.map(String) : [], data.selected === true);
        break;
      case 'add':
        await this.addModel(vendor, String(data.modelId ?? '').trim());
        break;
      case 'override':
        await this.saveOverride(vendor, String(data.modelId ?? ''), data);
        break;
      case 'remove':
        await this.removeModel(vendor, String(data.modelId ?? ''));
        break;
      case 'toggleEnabled':
        await this.deps.config.updateProvider(vendor, { enabled: data.enabled === true });
        this.refresh(vendor);
        break;
      case 'clearKey':
        await this.deps.secrets.deleteApiKey(vendor);
        this.refresh(vendor);
        break;
      case 'restore':
        await this.restore(vendor);
        break;
      case 'test':
        await this.testInference(vendor);
        break;
      case 'openDashboard':
        this.deps.openDashboard();
        break;
      default:
        break;
    }
  }

  private async save(vendor: string, data: Record<string, unknown>): Promise<void> {
    const baseUrl = String(data.baseUrl ?? '').trim();
    const preset = getPreset(vendor)!;
    const effective = baseUrl || preset.baseUrl;
    if (effective) {
      const validation = validateBaseUrl(
        effective,
        vscode.workspace.getConfiguration('newlife-ai-provider').get<boolean>('allowInsecureHttp', false)
      );
      if (!validation.ok) {
        this.errors.set(vendor, validation.message ?? '');
        await this.update();
        return;
      }
    }
    const patch: Partial<ProviderSettings> = { baseUrl: baseUrl || preset.baseUrl };
    if (isProviderProtocol(data.protocol)) patch.protocol = data.protocol;
    const displayName = String(data.displayName ?? '').trim();
    if (displayName && preset.custom) patch.displayName = displayName;
    const enabled = data.enabled;
    if (typeof enabled === 'boolean') patch.enabled = enabled;

    if (typeof data.apiKey === 'string' && data.apiKey.trim()) {
      await this.deps.secrets.setApiKey(vendor, data.apiKey);
    }
    this.errors.delete(vendor);
    await this.deps.config.updateProvider(vendor, patch);
    this.refresh(vendor);
    if (data.fetch === true) await this.fetch(vendor);
    else await this.update();
  }

  private async fetch(vendor: string): Promise<void> {
    const preset = getPreset(vendor)!;
    if (preset.quirks.includes('no-models-endpoint') || preset.forceModelList === false) {
      this.errors.set(vendor, t('该端点不支持模型列表，请手动添加模型 id', 'This endpoint has no model list; add model ids manually'));
      await this.update();
      return;
    }
    const runtime = await this.deps.registry.runtime(vendor);
    if (!runtime) return;
    if (!runtime.baseUrl) {
      this.errors.set(vendor, t('请先填写 Base URL', 'Enter the Base URL first'));
      await this.update();
      return;
    }
    this.busy.add(vendor);
    this.errors.delete(vendor);
    await this.update();
    const request = {
      vendor,
      baseUrl: runtime.baseUrl,
      modelsPath: modelsEndpoint(runtime.protocol, preset.modelsPath),
      apiKey: runtime.apiKey,
      headers: runtime.headers,
      textOnly: true,
    };
    try {
      let models: Awaited<ReturnType<typeof discoverModels>>;
      try {
        models = await discoverModels(request);
      } catch (error) {
        // 预置网关地址缺版本段时补全 /v1 再试一次（含重定向被拦截的情况）
        const hinted = withVersionHint(runtime.baseUrl);
        if (hinted === runtime.baseUrl) throw error;
        this.deps.logger.info(`${vendor} 拉取失败，改用 ${hinted} 重试`);
        models = await discoverModels({ ...request, baseUrl: hinted });
        await this.deps.config.updateProvider(vendor, { baseUrl: hinted });
      }
      await this.deps.config.cacheDiscovered(
        vendor,
        models.map((model) => ({ ...model }))
      );
      await this.deps.config.updateProvider(vendor, { lastFetchedAt: Date.now() });
      this.deps.logger.info(`拉取 ${vendor} 模型列表成功：${models.length} 个`);
      if (models.length === 0) this.errors.set(vendor, t('服务商返回了空模型列表', 'The provider returned an empty model list'));
    } catch (error) {
      const info = classifyError(error);
      this.errors.set(vendor, info.userMessage);
      this.deps.logger.warn(`拉取 ${vendor} 模型列表失败：${info.userMessage}`);
    } finally {
      this.busy.delete(vendor);
      this.refresh(vendor);
      await this.update();
    }
  }

  private async fetchAll(): Promise<void> {
    for (const preset of PRESETS) {
      const runtime = await this.deps.registry.runtime(preset.vendor);
      if (!runtime) continue;
      const settings = this.deps.config.provider(preset.vendor);
      const hasSelection = (settings.models?.length ?? 0) > 0;
      if (!(runtime.configured || hasSelection)) continue;
      await this.fetch(preset.vendor);
    }
    await this.update();
  }

  private async toggleModel(vendor: string, modelId: string, selected: boolean): Promise<void> {
    if (!modelId) return;
    const settings = this.deps.config.provider(vendor);
    const models = new Set(settings.models ?? []);
    if (selected) models.add(modelId);
    else models.delete(modelId);
    await this.deps.config.updateProvider(vendor, { models: [...models] });
    this.refresh(vendor);
    await this.update();
  }

  private async selectAll(vendor: string, modelIds: string[], selected: boolean): Promise<void> {
    const settings = this.deps.config.provider(vendor);
    const models = new Set(settings.models ?? []);
    for (const id of modelIds) {
      if (selected) models.add(id);
      else models.delete(id);
    }
    await this.deps.config.updateProvider(vendor, { models: [...models] });
    this.refresh(vendor);
    await this.update();
  }

  private async addModel(vendor: string, modelId: string): Promise<void> {
    if (!modelId) return;
    const settings = this.deps.config.provider(vendor);
    const models = new Set(settings.models ?? []);
    models.add(modelId);
    await this.deps.config.updateProvider(vendor, { models: [...models] });
    this.refresh(vendor);
    await this.update();
  }

  private async removeModel(vendor: string, modelId: string): Promise<void> {
    if (!modelId) return;
    const settings = this.deps.config.provider(vendor);
    const models = (settings.models ?? []).filter((id) => id !== modelId);
    const overrides = { ...(settings.modelOverrides ?? {}) };
    delete overrides[modelId];
    await this.deps.config.updateProvider(vendor, { models, modelOverrides: overrides });
    this.refresh(vendor);
    await this.update();
  }

  private async saveOverride(vendor: string, modelId: string, data: Record<string, unknown>): Promise<void> {
    if (!modelId) return;
    const settings = this.deps.config.provider(vendor);
    const overrides = { ...(settings.modelOverrides ?? {}) };
    const override: ModelOverride = {};
    const name = String(data.name ?? '').trim();
    if (name) override.name = name;
    const maxInput = Number(data.maxInputTokens);
    if (Number.isFinite(maxInput) && maxInput > 0) override.maxInputTokens = Math.floor(maxInput);
    const maxOutput = Number(data.maxOutputTokens);
    if (Number.isFinite(maxOutput) && maxOutput > 0) override.maxOutputTokens = Math.floor(maxOutput);
    if (data.imageInput === 'true') override.imageInput = true;
    if (data.imageInput === 'false') override.imageInput = false;
    if (data.toolCalling === 'true') override.toolCalling = true;
    if (data.toolCalling === 'false') override.toolCalling = false;
    if (Object.keys(override).length > 0) overrides[modelId] = override;
    else delete overrides[modelId];

    const currency = String(data.currency ?? '').trim();
    const overridesPricing = { ...(this.deps.config.getState().pricingOverrides ?? {}) };
    const priceHit = toNumberOrUndefined(data.cacheHitInput);
    const priceMiss = toNumberOrUndefined(data.cacheMissInput);
    const priceOut = toNumberOrUndefined(data.output);
    if (currency && (priceHit !== undefined || priceMiss !== undefined || priceOut !== undefined)) {
      overridesPricing[`${vendor}/${modelId}`] = {
        currency,
        perTokens: 1_000_000,
        cacheHitInput: priceHit,
        cacheMissInput: priceMiss,
        output: priceOut,
        source: 'user',
      };
    } else {
      delete overridesPricing[`${vendor}/${modelId}`];
    }
    await this.deps.config.updateProvider(vendor, { modelOverrides: overrides });
    await this.deps.config.setPricingOverrides(overridesPricing);
    this.refresh(vendor);
    await this.update();
  }

  private async restore(vendor: string): Promise<void> {
    const answer = await vscode.window.showWarningMessage(
      t('恢复 {0} 的默认配置？已保存的密钥也会删除。', 'Restore defaults for {0}? The stored API key will be removed.', vendor),
      { modal: true },
      t('恢复', 'Restore')
    );
    if (answer !== t('恢复', 'Restore')) return;
    await this.deps.secrets.deleteApiKey(vendor);
    await this.deps.config.removeProvider(vendor);
    await this.deps.config.clearVendorState(vendor);
    this.errors.delete(vendor);
    this.refresh(vendor);
    await this.update();
  }

  private async testInference(vendor: string): Promise<void> {
    const settings = this.deps.config.provider(vendor);
    const selected = settings.models ?? [];
    if (selected.length === 0) {
      this.errors.set(vendor, t('请先勾选至少一个模型', 'Select at least one model first'));
      await this.update();
      return;
    }
    const answer = await vscode.window.showWarningMessage(
      t(
        '测试推理会真实调用模型并可能产生费用，是否继续？',
        'Testing inference calls the model and may incur cost. Continue?'
      ),
      { modal: true },
      t('继续', 'Continue')
    );
    if (answer !== t('继续', 'Continue')) return;

    const runtime = await this.deps.registry.runtime(vendor);
    if (!runtime) return;
    if (!runtime.baseUrl) {
      this.errors.set(vendor, t('请先填写 Base URL', 'Enter the Base URL first'));
      await this.update();
      return;
    }
    const modelId = selected[0];
    const resolved = this.deps.registry.resolve(vendor, modelId);
    if (resolved.needsConfiguration) {
      this.errors.set(vendor, t('模型 {0} 缺少上下文或输出上限', 'Model {0} lacks context/output limits', modelId));
      await this.update();
      return;
    }
    this.busy.add(vendor);
    this.errors.delete(vendor);
    await this.update();
    try {
      const text = await this.testProtocolInference(runtime, resolved, modelId);
      void vscode.window.showInformationMessage(
        t('测试成功：{0} 返回了内容（{1} 字）', 'Test succeeded: {0} returned content ({1} chars)', modelId, text.length)
      );
    } catch (error) {
      const info = classifyError(error);
      this.errors.set(vendor, info.userMessage);
      void vscode.window.showErrorMessage(info.userMessage);
    } finally {
      this.busy.delete(vendor);
      this.refresh(vendor);
      await this.update();
    }
  }

  private refresh(vendor: string): void {
    this.deps.registry.refresh(vendor);
  }

  /** 按服务商生效协议测试一次真实推理，覆盖四种协议的请求与解析链路 */
  private async testProtocolInference(runtime: ProviderRuntime, model: ResolvedModel, modelId: string): Promise<string> {
    const request = buildProtocolRequest({
      protocol: runtime.protocol,
      model,
      messages: [
        { role: vscode.LanguageModelChatMessageRole.User, name: undefined, content: [new vscode.LanguageModelTextPart('ping')] },
      ],
      tools: undefined,
      toolMode: vscode.LanguageModelChatToolMode.Auto,
      reasoning: new ReasoningStore(),
      attachReasoning: false,
    });
    return testChatInference(
      {
        baseUrl: runtime.baseUrl,
        chatPath: request.chatPath,
        protocol: runtime.protocol,
        apiKey: runtime.apiKey,
        headers: runtime.headers,
      },
      runtime.preset.vendor,
      modelId
    );
  }

  private dispose(): void {
    ManageModelsPanel.current = undefined;
    for (const disposable of this.disposables) disposable.dispose();
    this.disposables = [];
  }

  private render(state: ManageState): string {
    const nonce = createNonce();
    const active = state.vendors.find((vendor) => vendor.vendor === state.activeVendor) ?? state.vendors[0];
    const list = state.vendors
      .map((vendor) => {
        const dot = vendor.configured ? '●' : '○';
        const cls = vendor.vendor === active.vendor ? 'item active' : 'item';
        return `<button class="${cls}" data-action="selectVendor" data-vendor="${escapeHtml(vendor.vendor)}">
  <span class="dot">${dot}</span>
  <span class="name">${escapeHtml(vendor.displayName)}</span>
  <span class="count">${vendor.selectedCount > 0 ? vendor.selectedCount : ''}</span>
</button>`;
      })
      .join('\n');
    const modelRows = active.models.length
      ? active.models.map((model) => this.renderModel(active.vendor, model)).join('\n')
      : `<p class="muted">${escapeHtml(
          t('还没有模型。填写密钥后点击“保存并拉取”，或在下方手动添加模型 id。', 'No models yet. Save and fetch, or add a model id below.')
        )}</p>`;
    const status = active.busy
      ? t('正在请求…', 'Working…')
      : active.configured
        ? t('已配置 · 已选 {0} 个模型', 'Configured · {0} models selected', active.selectedCount)
        : active.hasKey || active.baseUrl
          ? t('尚未完成配置', 'Not fully configured')
          : t('未配置', 'Not configured');
    const lastFetched = active.lastFetchedAt
      ? t('最近拉取：{0}', 'Last fetched: {0}', new Date(active.lastFetchedAt).toLocaleString())
      : t('尚未拉取模型列表', 'Model list not fetched yet');

    const body = `
<div class="header">
  <div>
    <h1>${escapeHtml(t('模型服务商', 'Model providers'))}</h1>
    <p class="muted">${escapeHtml(
      t('勾选的模型会立即出现在 Copilot Chat 的模型选择器中。密钥只保存在 VS Code SecretStorage。', 'Selected models appear in the Copilot Chat model picker. API keys are stored only in VS Code SecretStorage.')
    )}</p>
  </div>
  <div class="header-actions">
    <button class="secondary" data-action="fetchAll">${escapeHtml(t('刷新全部', 'Fetch all'))}</button>
    <button class="secondary" data-action="openDashboard">${escapeHtml(t('用量仪表盘', 'Usage dashboard'))}</button>
  </div>
</div>
<div class="layout">
  <nav class="sidebar">${list}</nav>
  <section class="detail">
    <h2>${escapeHtml(active.displayName)}</h2>
    <p class="muted">${escapeHtml(active.hint)}</p>
    ${active.docsUrl ? `<p class="muted"><a href="${escapeHtml(active.docsUrl)}">${escapeHtml(active.docsUrl)}</a></p>` : ''}
    <div class="form-row">
      <label>${escapeHtml(t('显示名', 'Display name'))}</label>
      <input id="displayName" type="text" value="${escapeHtml(active.displayName)}" ${active.custom ? '' : 'disabled'}>
    </div>
    <div class="form-row">
      <label>Base URL</label>
      <input id="baseUrl" type="text" value="${escapeHtml(active.baseUrl)}" placeholder="${escapeHtml(active.defaultBaseUrl)}">
    </div>
    <div class="form-row">
      <label>${escapeHtml(t('接口协议', 'Interface protocol'))}</label>
      <select id="protocol">
        ${PROTOCOL_OPTIONS.map(
          (option) =>
            `<option value="${escapeHtml(option.value)}" ${active.protocol === option.value ? 'selected' : ''}>${escapeHtml(
              t(option.label, option.english)
            )}</option>`
        ).join('')}
      </select>
      <span class="muted">${escapeHtml(
        t(
          '当前生效：{0}。网关只开放 Responses、Anthropic 或 Gemini 时在此切换。',
          'Effective: {0}. Switch here when the gateway only exposes Responses, Anthropic or Gemini.',
          protocolLabel(active.effectiveProtocol)
        )
      )}</span>
    </div>
    <div class="form-row">
      <label>API Key</label>
      <input id="apiKey" type="password" autocomplete="off" placeholder="${escapeHtml(
        active.hasKey ? t('已配置，留空表示不修改', 'Configured; leave empty to keep') : t('输入 API Key', 'Enter API key')
      )}">
    </div>
    <div class="form-row inline">
      <label><input type="checkbox" id="enabled" ${active.enabled ? 'checked' : ''}> ${escapeHtml(t('启用', 'Enabled'))}</label>
      <button data-action="save" data-vendor="${escapeHtml(active.vendor)}">${escapeHtml(t('保存并拉取', 'Save and fetch'))}</button>
      <button class="secondary" data-action="fetch" data-vendor="${escapeHtml(active.vendor)}">${escapeHtml(t('重新拉取', 'Fetch models'))}</button>
      <button class="secondary" data-action="test" data-vendor="${escapeHtml(active.vendor)}">${escapeHtml(t('测试推理', 'Test inference'))}</button>
      <button class="secondary" data-action="clearKey" data-vendor="${escapeHtml(active.vendor)}">${escapeHtml(t('删除密钥', 'Delete key'))}</button>
      <button class="secondary" data-action="restore" data-vendor="${escapeHtml(active.vendor)}">${escapeHtml(t('恢复默认', 'Restore defaults'))}</button>
    </div>
    <p class="muted">${escapeHtml(status)} · ${escapeHtml(lastFetched)}</p>
    ${active.error ? `<p class="error">${escapeHtml(active.error)}</p>` : ''}
    <div class="toolbar">
      <input id="search" type="text" class="narrow" placeholder="${escapeHtml(t('搜索模型 id 或名称…', 'Search model id or name…'))}">
      <button class="secondary" data-action="selectAll" data-vendor="${escapeHtml(active.vendor)}" data-selected="true">${escapeHtml(
        t('全选当前结果', 'Select filtered')
      )}</button>
      <button class="secondary" data-action="selectAll" data-vendor="${escapeHtml(active.vendor)}" data-selected="false">${escapeHtml(
        t('取消当前结果', 'Deselect filtered')
      )}</button>
    </div>
    <div class="models" id="modelList">${modelRows}</div>
    <h3>${escapeHtml(t('手动添加模型', 'Add model manually'))}</h3>
    <div class="toolbar">
      <input id="manualId" type="text" class="wide" placeholder="${escapeHtml(t('模型 id，例如 ep-2026xxxx 或 internal-large', 'Model id, e.g. ep-2026xxxx'))}">
      <button class="secondary" data-action="add" data-vendor="${escapeHtml(active.vendor)}">${escapeHtml(t('添加', 'Add'))}</button>
    </div>
    <p class="muted">${escapeHtml(
      t(
        '上下文或输出上限未知的模型会标记为“参数待补全”，补全后才会出现在选择器中。价格单位：元/百万 token。',
        'Models without context/output limits are marked "needs configuration" and are hidden until completed. Price unit: per million tokens.'
      )
    )}</p>
  </section>
</div>
${renderHelpFooter(t('[VS Code] 模型管理问题：', '[VS Code] Model management issue: '))}`;

    return renderHtml({
      title: t('管理模型服务商', 'Manage Model Providers'),
      cspSource: this.panel.webview.cspSource,
      nonce,
      style: BASE_STYLE + MANAGE_STYLE,
      body,
      script: this.clientScript(state),
    });
  }

  private renderModel(vendor: string, model: ManageModel): string {
    const badges: string[] = [];
    badges.push(`${formatTokens(model.maxInputTokens)} ctx`);
    badges.push(`${formatTokens(model.maxOutputTokens)} out`);
    if (model.imageInput) badges.push(t('视觉', 'vision'));
    if (model.toolCalling) badges.push(t('工具', 'tools'));
    if (model.hasPricing) badges.push(t('有计价', 'priced'));
    else badges.push(t('价格未知', 'price unknown'));
    if (model.needsConfiguration) badges.push(`<span class="warn">${escapeHtml(t('参数待补全', 'needs configuration'))}</span>`);
    const kindLabel = model.kind && model.kind !== 'chat' ? KIND_LABELS[model.kind] : '';
    if (kindLabel) badges.push(`<span class="warn">${escapeHtml(t('非对话模型（{0}）', 'non-chat ({0})', kindLabel))}</span>`);

    const checked = model.selected ? 'checked' : '';
    const price = model.pricing;
    const override = model.override;
    return `<div class="model" data-search="${escapeHtml((model.id + ' ' + model.name).toLowerCase())}">
  <div class="model-head">
    <label class="check">
      <input type="checkbox" data-action="toggle" data-vendor="${escapeHtml(vendor)}" data-model-id="${escapeHtml(model.id)}" ${checked}>
      <span class="model-name">${escapeHtml(model.name)}</span>
    </label>
    <span class="badges">${badges.join(' · ')}</span>
    <button class="link" data-action="remove" data-vendor="${escapeHtml(vendor)}" data-model-id="${escapeHtml(
      model.id
    )}">${escapeHtml(t('移除', 'Remove'))}</button>
  </div>
  <div class="muted model-id">${escapeHtml(model.id)}${model.discovered ? '' : ` · ${escapeHtml(t('手动添加', 'manual'))}`}</div>
  ${model.sources ? `<div class="muted">${escapeHtml(t('元数据来源：{0}', 'Metadata sources: {0}', model.sources))}</div>` : ''}
  ${model.notes ? `<div class="muted">${escapeHtml(model.notes)}</div>` : ''}
  <details>
    <summary>${escapeHtml(t('参数与价格覆盖', 'Metadata and price override'))}</summary>
    <div class="grid">
      <label>${escapeHtml(t('显示名', 'Display name'))}<input data-field="name" type="text" value="${escapeHtml(override.name ?? '')}"></label>
      <label>${escapeHtml(t('上下文', 'Context'))}<input data-field="maxInputTokens" type="number" min="1" value="${escapeHtml(
        override.maxInputTokens ?? ''
      )}" placeholder="${escapeHtml(formatTokens(model.maxInputTokens))}"></label>
      <label>${escapeHtml(t('输出上限', 'Max output'))}<input data-field="maxOutputTokens" type="number" min="1" value="${escapeHtml(
        override.maxOutputTokens ?? ''
      )}" placeholder="${escapeHtml(formatTokens(model.maxOutputTokens))}"></label>
      <label>${escapeHtml(t('图片输入', 'Image input'))}<select data-field="imageInput">
        <option value="" ${override.imageInput === undefined ? 'selected' : ''}>${escapeHtml(t('跟随默认', 'default'))}</option>
        <option value="true" ${override.imageInput === true ? 'selected' : ''}>${escapeHtml(t('支持', 'yes'))}</option>
        <option value="false" ${override.imageInput === false ? 'selected' : ''}>${escapeHtml(t('不支持', 'no'))}</option>
      </select></label>
      <label>${escapeHtml(t('工具调用', 'Tool calling'))}<select data-field="toolCalling">
        <option value="" ${override.toolCalling === undefined ? 'selected' : ''}>${escapeHtml(t('跟随默认', 'default'))}</option>
        <option value="true" ${override.toolCalling === true ? 'selected' : ''}>${escapeHtml(t('支持', 'yes'))}</option>
        <option value="false" ${override.toolCalling === false ? 'selected' : ''}>${escapeHtml(t('不支持', 'no'))}</option>
      </select></label>
      <label>${escapeHtml(t('价格币种', 'Price currency'))}<select data-field="currency">
        <option value="" ${!price || price.source !== 'user' ? 'selected' : ''}>${escapeHtml(t('不覆盖', 'no override'))}</option>
        <option value="CNY" ${price?.source === 'user' && price.currency === 'CNY' ? 'selected' : ''}>CNY</option>
        <option value="USD" ${price?.source === 'user' && price.currency === 'USD' ? 'selected' : ''}>USD</option>
      </select></label>
      <label>${escapeHtml(t('命中价', 'Cached input'))}<input data-field="cacheHitInput" type="number" step="0.0001" min="0" value="${
        price?.source === 'user' ? escapeHtml(price.cacheHitInput ?? '') : ''
      }"></label>
      <label>${escapeHtml(t('未命中价', 'Uncached input'))}<input data-field="cacheMissInput" type="number" step="0.0001" min="0" value="${
        price?.source === 'user' ? escapeHtml(price.cacheMissInput ?? '') : ''
      }"></label>
      <label>${escapeHtml(t('输出价', 'Output'))}<input data-field="output" type="number" step="0.0001" min="0" value="${
        price?.source === 'user' ? escapeHtml(price.output ?? '') : ''
      }"></label>
    </div>
    <div class="toolbar">
      <button data-action="override" data-vendor="${escapeHtml(vendor)}" data-model-id="${escapeHtml(model.id)}">${escapeHtml(
        t('保存覆盖', 'Save override')
      )}</button>
      ${price ? `<span class="muted">${escapeHtml(
        t('当前价格来源：{0}', 'Current price source: {0}', price.source === 'user' ? t('用户', 'user') : t('内置/服务商', 'built-in/provider')
      ))}</span>` : ''}
    </div>
  </details>
</div>`;
  }

  private clientScript(state: ManageState): string {
    const encoded = JSON.stringify(state).replace(/</g, '\\u003c');
    return `const vscode = acquireVsCodeApi();
const state = ${encoded};
const post = (message) => vscode.postMessage(message);

document.addEventListener('click', (event) => {
  const target = event.target.closest('[data-action]');
  if (!target) return;
  const action = target.dataset.action;
  const vendor = target.dataset.vendor || state.activeVendor;
  if (action === 'selectVendor') { post({ type: 'selectVendor', vendor }); return; }
  if (action === 'save') {
    post({
      type: 'save',
      vendor,
      baseUrl: valueOf('baseUrl'),
      protocol: valueOf('protocol'),
      apiKey: valueOf('apiKey'),
      displayName: valueOf('displayName'),
      enabled: checkedOf('enabled'),
      fetch: true,
    });
    return;
  }
  if (action === 'fetch') { post({ type: 'fetch', vendor }); return; }
  if (action === 'fetchAll') { post({ type: 'fetchAll' }); return; }
  if (action === 'test') { post({ type: 'test', vendor }); return; }
  if (action === 'clearKey') { post({ type: 'clearKey', vendor }); return; }
  if (action === 'restore') { post({ type: 'restore', vendor }); return; }
  if (action === 'add') {
    const input = document.getElementById('manualId');
    if (input && input.value.trim()) post({ type: 'add', vendor, modelId: input.value.trim() });
    return;
  }
  if (action === 'remove') { post({ type: 'remove', vendor, modelId: target.dataset.modelId }); return; }
  if (action === 'selectAll') {
    const ids = Array.from(document.querySelectorAll('#modelList .model'))
      .filter((row) => row.style.display !== 'none')
      .map((row) => row.querySelector('[data-action="toggle"]'))
      .filter(Boolean)
      .map((input) => input.dataset.modelId);
    post({ type: 'selectAll', vendor, modelIds: ids, selected: target.dataset.selected === 'true' });
    return;
  }
  if (action === 'override') {
    const details = target.closest('details');
    const field = (name) => {
      const element = details.querySelector('[data-field="' + name + '"]');
      return element ? element.value : '';
    };
    post({
      type: 'override',
      vendor,
      modelId: target.dataset.modelId,
      name: field('name'),
      maxInputTokens: field('maxInputTokens'),
      maxOutputTokens: field('maxOutputTokens'),
      imageInput: field('imageInput'),
      toolCalling: field('toolCalling'),
      currency: field('currency'),
      cacheHitInput: field('cacheHitInput'),
      cacheMissInput: field('cacheMissInput'),
      output: field('output'),
    });
    return;
  }
  if (action === 'openDashboard') { post({ type: 'openDashboard' }); }
});

document.addEventListener('change', (event) => {
  const target = event.target;
  if (target.matches('[data-action="toggle"]')) {
    post({ type: 'toggle', vendor: target.dataset.vendor, modelId: target.dataset.modelId, selected: target.checked });
  }
});

const search = document.getElementById('search');
if (search) {
  search.addEventListener('input', () => {
    const needle = search.value.trim().toLowerCase();
    document.querySelectorAll('#modelList .model').forEach((row) => {
      row.style.display = !needle || (row.dataset.search || '').includes(needle) ? '' : 'none';
    });
  });
}

function valueOf(id) {
  const element = document.getElementById(id);
  return element ? element.value : '';
}
function checkedOf(id) {
  const element = document.getElementById(id);
  return element ? !!element.checked : false;
}`;
  }
}

/** 非对话模型的形态标签 */
const KIND_LABELS: Record<Exclude<DiscoveredModelKind, 'chat'>, string> = {
  audio: '语音',
  embedding: '向量',
  rerank: '重排',
  image: '图像',
  video: '视频',
};

const MANAGE_STYLE = `
.header { display: flex; justify-content: space-between; align-items: flex-start; gap: 12px; }
.layout { display: grid; grid-template-columns: 220px 1fr; gap: 16px; margin-top: 12px; }
.sidebar { display: flex; flex-direction: column; gap: 4px; }
.item {
  display: flex; align-items: center; gap: 8px; width: 100%;
  text-align: left; padding: 7px 10px; border-radius: 4px;
  background: transparent; color: var(--vscode-foreground);
}
.item:hover { background: var(--vscode-list-hoverBackground); }
.item.active { background: var(--vscode-list-activeSelectionBackground); color: var(--vscode-list-activeSelectionForeground); }
.item .dot { width: 12px; }
.item .name { flex: 1; }
.item .count { opacity: 0.8; font-size: 11px; }
.detail { min-width: 0; }
.form-row { display: grid; grid-template-columns: 110px 1fr; gap: 8px; align-items: center; margin: 8px 0; }
.form-row.inline { display: flex; flex-wrap: wrap; gap: 8px; align-items: center; }
.toolbar { display: flex; flex-wrap: wrap; gap: 6px; align-items: center; margin: 10px 0; }
.model { border: 1px solid var(--vscode-panel-border, rgba(128,128,128,0.25)); border-radius: 5px; padding: 8px 10px; margin: 8px 0; }
.model-head { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
.model-name { font-weight: 600; }
.badges { color: var(--vscode-descriptionForeground); font-size: 11px; flex: 1; }
.model-id { font-family: var(--vscode-editor-font-family); font-size: 11px; margin: 2px 0 6px; }
.check { display: flex; align-items: center; gap: 6px; }
details summary { cursor: pointer; font-size: 12px; color: var(--vscode-textLink-foreground); }
.grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(150px, 1fr)); gap: 8px; margin: 8px 0; }
.grid label { display: flex; flex-direction: column; gap: 3px; }
button.link { background: transparent; color: var(--vscode-textLink-foreground); padding: 2px 4px; }
button.link:hover { text-decoration: underline; background: transparent; }
.warn { color: var(--vscode-editorWarning-foreground, #d18616); }
.error { color: var(--vscode-errorForeground, #f14c4c); }
.narrow { max-width: 260px; }
.wide { max-width: 360px; }
a { color: var(--vscode-textLink-foreground); }
`;

function formatTokens(value: number): string {
  if (!value) return '?';
  if (value >= 1_000_000) return `${(value / 1_000_000).toFixed(value % 1_000_000 === 0 ? 0 : 1)}M`;
  if (value >= 1_000) return `${Math.round(value / 1_000)}k`;
  return String(value);
}

function toNumberOrUndefined(value: unknown): number | undefined {
  if (value === undefined || value === null || value === '') return undefined;
  const number = Number(value);
  return Number.isFinite(number) && number >= 0 ? number : undefined;
}
