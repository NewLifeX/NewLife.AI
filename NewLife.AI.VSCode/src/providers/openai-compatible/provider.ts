import * as vscode from 'vscode';
import { HttpError, validateBaseUrl } from '../../shared/http';
import { getLanguage, t } from '../../shared/i18n';
import { LogLevel, type Logger } from '../../shared/logger';
import { probeFeatures, type FeatureSupport } from '../../shared/featureProbe';
import type { NormalizedUsage } from '../../shared/types';
import type { UsageRecorder } from '../../usage/recorder';
import type { ProviderRegistry } from '../registry';
import type { ResolvedModel } from '../merge';
import { estimateMessageTokens, estimateTokens } from '../tokenCount';
import { configureThinking, openChatStream, type ChatStreamHandle, type ChatStreamOptions, type RequestProtocol } from './client';
import { classifyError, type ErrorInfo } from './errors';
import { attachReasoningContent, convertMessages, convertTools, ReasoningStore } from './messages';
import { StreamAccumulator } from './stream';
import { buildUsagePayload } from './usagePart';
import { effectiveProtocol } from '../endpoints';
import { buildProtocolRequest, type RequestBuildResult } from '../protocolRequest';
import { openWithProtocolFallback, type OpenedStream } from '../protocolFallback';
import type { ProviderRuntime } from '../registry';
import { buildPricingHints, type PricingOptions } from '../pricing';
import { ResponsesAccumulator } from '../responses/stream';
import { AnthropicAccumulator } from '../anthropic/stream';
import { GeminiAccumulator } from '../gemini/stream';
import type { StreamResult } from './stream';

/** 带上合并元数据的模型信息，供提供方内部使用 */
export interface ResolvedModelInformation extends vscode.LanguageModelChatInformation {
  resolved: ResolvedModel;
}

/**
 * OpenAI 兼容服务商实现。
 * 一次请求的完整生命周期都在这里：转换消息、拉流、上报正文与工具调用、记账。
 */
export class OpenAICompatibleProvider implements vscode.LanguageModelChatProvider<ResolvedModelInformation> {
  private readonly changeEmitter = new vscode.EventEmitter<void>();
  private readonly resolvedModels = new Map<string, ResolvedModel>();
  private readonly unableModelsLogged = new Set<string>();
  /** 服务商拒绝 stream_options 时记住，避免每次请求都失败一次 */
  private readonly usageOptionDisabled = new Set<string>();
  /** 已提示过“工具请求会关闭思考”的服务商 */
  private readonly reasoningToolWarned = new Set<string>();
  /** 本进程内捕获的思考内容，供下一次带工具请求回传 */
  private readonly reasoning = new ReasoningStore();
  /** 宿主能力探测结果；缺省视为不支持数据部件 */
  private readonly features: FeatureSupport;
  /** 价格换算设置；初始化时读一次，配置变更后由宿主重新拉取模型信息 */
  private readonly pricing: PricingOptions;

  /** 模型列表变化事件 */
  readonly onDidChangeLanguageModelChatInformation = this.changeEmitter.event;

  constructor(
    private readonly vendor: string,
    private readonly registry: ProviderRegistry,
    private readonly logger: Logger,
    private readonly recorder: UsageRecorder,
    features: FeatureSupport = probeFeatures(),
    pricing: PricingOptions = readPricingOptions()
  ) {
    this.features = features;
    this.pricing = pricing;
  }

  /** 通知宿主重新拉取模型列表 */
  fireChange(): void {
    this.changeEmitter.fire();
  }

  /** 返回已勾选且参数完整的模型 */
  async provideLanguageModelChatInformation(
    options: vscode.PrepareLanguageModelChatModelOptions,
    token: vscode.CancellationToken
  ): Promise<ResolvedModelInformation[]> {
    void token;
    const runtime = await this.registry.runtime(this.vendor);
    if (!runtime || !runtime.configured) return [];

    const models = this.registry.resolveSelected(this.vendor);
    const result: ResolvedModelInformation[] = [];
    this.resolvedModels.clear();
    for (const model of models) {
      if (model.needsConfiguration) {
        if (!this.unableModelsLogged.has(model.id)) {
          this.unableModelsLogged.add(model.id);
          this.logger.warn(
            t(
              '模型 {0} 缺少上下文或输出上限，暂不注册；请在“管理模型服务商”中补全参数',
              'Model {0} lacks context/output limits and is not registered; fill them in Manage Model Providers',
              model.id
            )
          );
        }
        continue;
      }
      this.resolvedModels.set(model.id, model);
      result.push(this.toInformation(model, options.silent));
    }
    return result;
  }

  /** 发起一次对话请求 */
  async provideLanguageModelChatResponse(
    model: ResolvedModelInformation,
    messages: readonly vscode.LanguageModelChatRequestMessage[],
    options: vscode.ProvideLanguageModelChatResponseOptions,
    progress: vscode.Progress<vscode.LanguageModelResponsePart>,
    token: vscode.CancellationToken
  ): Promise<void> {
    const runtime = await this.registry.runtime(this.vendor);
    if (!runtime) throw new Error(t('未知的服务商', 'Unknown provider'));
    if (!runtime.configured) {
      throw new Error(
        t('服务商尚未配置，请先填写 Base URL 和 API Key', 'Provider is not configured; set the Base URL and API key first')
      );
    }
    const validation = validateBaseUrl(runtime.baseUrl, runtime.allowInsecureHttp);
    if (!validation.ok) throw new Error(validation.message ?? 'Base URL 无效');

    const resolved = this.resolvedModels.get(model.id) ?? this.registry.resolve(this.vendor, model.id);
    if (resolved.needsConfiguration) {
      throw new Error(t('模型 {0} 缺少上下文或输出上限', 'Model {0} lacks context/output limits', resolved.id));
    }

    const protocol = effectiveProtocol(runtime.settings.protocol, runtime.preset);
    const effort = readReasoningEffort(options);
    const build = (target: RequestProtocol): RequestBuildResult =>
      buildProtocolRequest({
        protocol: target,
        model: resolved,
        messages,
        tools: options.tools as readonly unknown[] | undefined,
        toolMode: options.toolMode,
        reasoning: this.reasoning,
        attachReasoning:
          this.vendor === 'deepseek' || resolved.family === 'deepseek' || target === 'responses' || target === 'anthropic',
        // 只有 DeepSeek 支持思考档位，其它服务商传了也不会被识别
        reasoningEffort: this.vendor === 'deepseek' ? effort : undefined,
      });
    const request = build(protocol);
    const body = request.body;
    if (protocol === 'chat') this.applyChatExtras(body, request, resolved, options, runtime.includeUsage);
    this.logRequest(protocol, resolved, request);

    const controller = new AbortController();
    const cancelSubscription = token.onCancellationRequested(() => controller.abort(new Error('cancelled')));
    const recorderContext = this.recorder.begin(this.vendor, resolved.id, resolved.pricing, readSessionHints(options));
    const startedAt = Date.now();
    let ttft: number | undefined;
    const accumulator = createAccumulator(protocol);
    let activeProtocol = protocol;
    let activeRequest = request;

    try {
      const opened = await this.openProtocolStream(runtime, protocol, request, controller.signal);
      if (opened.protocol !== protocol) {
        // 自动回落成功后把生效协议写回配置，后续请求不再多花一次往返
        await this.registry.adoptProtocol(this.vendor, opened.protocol);
        activeProtocol = opened.protocol;
        activeRequest = build(activeProtocol);
      }

      for await (const data of opened.stream.events) {
        const delta = accumulator.handleData(data);
        if (delta?.text) {
          if (ttft === undefined) ttft = Date.now() - startedAt;
          progress.report(new vscode.LanguageModelTextPart(delta.text));
        }
      }

      const result = accumulator.finish();
      const usage = result.usage ?? estimateUsage(activeRequest.chatMessages, result.text, result.reasoning);
      // 宿主拿到原始 usage 才会在“响应详情”里显示输入/输出 token；这是非公开约定，探测不到就跳过
      if (this.features.dataPart) {
        const payload = buildUsagePayload(usage);
        if (payload) progress.report(new vscode.LanguageModelDataPart(encodeJson(payload), 'usage'));
      }
      this.reasoning.record(
        result.toolCalls.map((call) => call.id),
        result.text,
        result.reasoning
      );
      for (const call of result.toolCalls) {
        if (ttft === undefined) ttft = Date.now() - startedAt;
        progress.report(new vscode.LanguageModelToolCallPart(call.id, call.name, call.input));
      }
      this.logger.debug(
        t(
          '请求完成：正文 {0} 字，工具 {1} 个，用时 {2}ms',
          'Request done: {0} chars, {1} tool calls, {2}ms',
          result.text.length,
          result.toolCalls.length,
          Date.now() - startedAt
        )
      );
      await this.recorder.finish(recorderContext, { status: 'complete', usage, ttft });
    } catch (error) {
      if (token.isCancellationRequested || isAbortError(error)) {
        this.logger.info(t('请求已取消', 'Request cancelled'));
        await this.recorder.finish(recorderContext, { status: 'cancelled', usage: accumulator.getUsage(), ttft });
        return;
      }
      const info = classifyError(error);
      this.logger.error(
        t('请求失败（{0}）：{1}', 'Request failed ({0}): {1}', info.kind, info.userMessage),
        error instanceof Error ? error.stack : undefined
      );
      await this.recorder.finish(recorderContext, {
        status: 'error',
        usage: accumulator.getUsage(),
        ttft,
        error: info.providerMessage ?? info.userMessage,
      });
      throw toVscodeError(info);
    } finally {
      cancelSubscription.dispose();
    }
  }

  /** 粗略 token 计数，覆盖文本、工具与图片 */
  async provideTokenCount(
    model: ResolvedModelInformation,
    text: string | vscode.LanguageModelChatRequestMessage,
    token: vscode.CancellationToken
  ): Promise<number> {
    void model;
    void token;
    return typeof text === 'string' ? estimateTokens(text) : estimateMessageTokens(text);
  }

  dispose(): void {
    this.changeEmitter.dispose();
  }

  private toInformation(model: ResolvedModel, silent: boolean): ResolvedModelInformation {
    void silent;
    const capabilities: vscode.LanguageModelChatCapabilities = {
      imageInput: model.capabilities.imageInput,
      toolCalling: model.capabilities.toolCalling,
    };
    const tooltip = this.buildTooltip(model);
    const hints = buildPricingHints(model.pricing, this.pricing);
    // isUserSelectable 尚未进入 VS Code 公开类型；各版本判定为 !== false，这里显式声明避免语义漂移
    // isBYOK / pricing / priceCategory 等可选字段同样是非公开约定：宿主认识就展示，不认识就忽略，
    // 但 isBYOK 必须声明，否则新版宿主会把自建 Key 的模型当成 Copilot 套餐模型渲染
    const info = {
      id: model.id,
      name: model.name,
      family: model.family,
      version: model.version,
      detail: model.detail,
      tooltip,
      maxInputTokens: model.maxInputTokens,
      maxOutputTokens: model.maxOutputTokens,
      capabilities,
      isUserSelectable: true,
      isBYOK: true,
      pricing: hints.pricing,
      inputCost: hints.inputCost,
      outputCost: hints.outputCost,
      cacheCost: hints.cacheCost,
      cacheWriteCost: hints.cacheWriteCost,
      priceCategory: hints.priceCategory,
      category: hints.category,
      infoText: { 'newlife-ai': t('由 NewLife AI Provider 提供，Key 由你自己配置', 'Served by NewLife AI Provider with your own API key') },
      resolved: model,
    } as ResolvedModelInformation;

    const lang = getLanguage();
    // 非公开字段：宿主据此渲染推理档位（configurationSchema）并在请求时通过 modelConfiguration 回传；
    // defaults 决定当前档位，缺了它宿主不展示档位、请求里也读不到档位与上下文大小
    const nonPublic = info as unknown as Record<string, unknown>;
    nonPublic.configurationSchema = reasoningConfiguration(model, lang);
    nonPublic.defaults = { reasoningEffort: defaultReasoningEffort(model) };
    return info;
  }

  private buildTooltip(model: ResolvedModel): string {
    const lines = [
      `${model.name} (${model.id})`,
      t('来源：{0}', 'Provider: {0}', model.detail),
      t(
        '上下文 {0} · 输出上限 {1}',
        'Context {0} · Max output {1}',
        model.maxInputTokens + model.maxOutputTokens,
        model.maxOutputTokens
      ),
    ];
    const caps: string[] = [];
    if (model.capabilities.imageInput) caps.push(t('图片输入', 'image input'));
    if (model.capabilities.toolCalling) caps.push(t('工具调用', 'tool calling'));
    if (model.thinking) caps.push(t('支持思考', 'thinking capable'));
    if (caps.length > 0) lines.push(t('能力：{0}', 'Capabilities: {0}', caps.join('、')));
    if (model.pricing) {
      lines.push(
        t(
          '估算价格：命中 {0} / 未命中 {1} / 输出 {2}（每 {3} token，{4}）',
          'Estimated price: cached {0} / input {1} / output {2} per {3} tokens ({4})',
          model.pricing.cacheHitInput ?? '-',
          model.pricing.cacheMissInput ?? '-',
          model.pricing.output ?? '-',
          model.pricing.perTokens,
          model.pricing.currency
        )
      );
    } else {
      lines.push(t('无计价数据：只统计 token', 'No pricing data: tokens only'));
    }
    if (model.notes) lines.push(model.notes);
    return lines.join('\n');
  }

  /**
   * DeepSeek 服务端联网工具：仅 deepseek-flash 支持。
   * 声明后必须 tool_choice=auto 并去掉采样类参数，否则官方接口会拒绝请求。
   * 返回已声明的工具名，供日志与“是否存在工具”判断。
   */
  private applyDeepSeekWebTools(body: Record<string, unknown>, modelId: string): string[] {
    if (this.vendor !== 'deepseek' || !/deepseek-flash/i.test(modelId)) return [];
    const config = vscode.workspace.getConfiguration('newlife-ai-provider');
    const names: string[] = [];
    if (config.get<boolean>('deepseekWebSearch', false)) names.push('deepseek_web_search');
    if (config.get<boolean>('deepseekWebFetch', false)) names.push('deepseek_read_url');
    if (names.length === 0) return [];

    const existing = Array.isArray(body.tools) ? (body.tools as unknown[]) : [];
    const kept = existing.filter((item) => {
      const type = (item as { type?: unknown } | null)?.type;
      return typeof type !== 'string' || !WEB_TOOL_TYPES.has(type);
    });
    body.tools = [...names.map((name) => ({ type: name, name })), ...kept];
    body.tool_choice = 'auto';
    for (const key of ['temperature', 'top_p', 'presence_penalty', 'frequency_penalty', 'stop', 'seed', 'n', 'parallel_tool_calls']) {
      delete body[key];
    }
    this.logger.info(t('DeepSeek 联网工具已声明：{0}', 'DeepSeek web tools declared: {0}', names.join(', ')));
    return names;
  }

  /** DeepSeek 服务端联网工具：仅 deepseek-flash 支持；并补齐 Chat 协议专属参数 */
  private applyChatExtras(
    body: Record<string, unknown>,
    request: RequestBuildResult,
    model: ResolvedModel,
    options: vscode.ProvideLanguageModelChatResponseOptions,
    includeUsage: boolean
  ): void {
    const webTools = this.applyDeepSeekWebTools(body, model.id);
    if (webTools.length > 0 && options.toolMode === vscode.LanguageModelChatToolMode.Required) {
      this.logger.info(
        t('DeepSeek 联网工具要求 tool_choice=auto，已忽略本次必选工具模式', 'DeepSeek web tools require tool_choice=auto; required mode ignored')
      );
    }
    if (includeUsage && !this.usageOptionDisabled.has(this.vendor)) body.stream_options = { include_usage: true };
    const toolsPresent = request.toolNames.length > 0 || webTools.length > 0;
    const effort = readReasoningEffort(options);
    const forcedThinking = configureThinking(body, this.vendor, model.id, effort, {
      clientTools: request.toolNames.length > 0,
      serverTools: webTools.length > 0,
      webSearch: webTools.includes('deepseek_web_search'),
    });
    // DeepSeek 要求带 tools 的请求回传全部历史 reasoning_content；缺失字段会直接 400
    if (toolsPresent && (this.vendor === 'deepseek' || model.family === 'deepseek')) {
      attachReasoningContent(request.chatMessages, this.reasoning);
    }
    if (this.vendor !== 'deepseek') return;
    if (forcedThinking && !this.reasoningToolWarned.has(`${this.vendor}/forced`)) {
      this.reasoningToolWarned.add(`${this.vendor}/forced`);
      this.logger.info(
        t('DeepSeek 联网搜索与宿主工具同时声明，已按官方要求开启思考', 'DeepSeek web search with client tools requires thinking; thinking was enabled')
      );
    } else if (!forcedThinking && toolsPresent && effort && effort !== 'none' && !this.reasoningToolWarned.has(this.vendor)) {
      this.reasoningToolWarned.add(this.vendor);
      this.logger.warn(
        t(
          'DeepSeek 工具请求会关闭思考：开启思考需回传全部历史 reasoning_content，上下文与费用开销较大',
          'DeepSeek tool requests disable thinking because replaying all historical reasoning_content is costly'
        )
      );
    }
  }

  /** 记录请求摘要；debug 级别记录完整请求体 */
  private logRequest(protocol: RequestProtocol, model: ResolvedModel, request: RequestBuildResult): void {
    if (this.logger.getLevel() >= LogLevel.Debug) {
      this.logger.debug(`请求 ${this.vendor}/${model.id}（${protocol}）`, { body: request.body, tools: request.toolNames });
      return;
    }
    this.logger.info(
      t(
        '请求 {0}/{1}（{4}）：{2} 条消息，{3} 个工具',
        'Request {0}/{1} ({4}): {2} messages, {3} tools',
        this.vendor,
        model.id,
        (request.body.input as unknown[] | undefined)?.length ?? request.chatMessages.length,
        request.toolNames.length,
        protocol
      )
    );
  }

  /**
   * 打开对话流。
   * 所有协议都先按 Retry-After 处理一次 429；Chat 另外处理 stream_options / thinking 的降级重试。
   * 首选协议被明确拒绝要求换协议时，自动回落一次。
   */
  private async openProtocolStream(
    runtime: ProviderRuntime,
    protocol: RequestProtocol,
    request: RequestBuildResult,
    signal: AbortSignal
  ): Promise<OpenedStream<ChatStreamHandle>> {
    const options = (target: RequestProtocol): ChatStreamOptions => ({
      baseUrl: runtime.baseUrl,
      chatPath: request.chatPath,
      protocol: target,
      apiKey: runtime.apiKey,
      headers: runtime.headers,
      body: request.body,
      signal,
    });
    return openWithProtocolFallback<ChatStreamHandle>({
      protocol,
      logger: this.logger,
      vendor: this.vendor,
      open: (target) => this.openWithRetry(options(target)),
    });
  }
  /**
   * 429 且未收到任何输出时按 Retry-After 有限重试一次，四种协议通用；
   * Chat 另外支持 stream_options / thinking 被拒后去掉参数重试。
   */
  private async openWithRetry(options: ChatStreamOptions): Promise<ChatStreamHandle> {
    const body = options.body;
    const protocol = options.protocol ?? 'chat';
    // 服务商拒绝 thinking / stream_options 后会改写请求体，重试必须带上改写结果
    const invoke = () => openChatStream({ ...options, protocol });
    let rateLimitRetried = false;
    let usageOptionRetried = false;
    let thinkingRetried = false;
    while (true) {
      try {
        return await invoke();
      } catch (error) {
        if (!rateLimitRetried) {
          const info = classifyError(error);
          const wait = info.retryAfterMs ?? 0;
          if (info.kind === 'rate_limit' && wait > 0 && wait <= 5_000) {
            rateLimitRetried = true;
            this.logger.warn(t('被限流，{0} 秒后重试一次', 'Rate limited; retrying once in {0}s', Math.ceil(wait / 1000)));
            await delay(wait, options.signal!);
            continue;
          }
        }
        if (protocol !== 'chat') throw error;
        if (
          !usageOptionRetried &&
          body.stream_options &&
          error instanceof HttpError &&
          error.status === 400 &&
          /stream_options|include_usage/i.test(error.bodyText)
        ) {
          // 端点不支持 stream_options：去掉参数重试，并在本次会话内记住
          usageOptionRetried = true;
          this.usageOptionDisabled.add(this.vendor);
          delete body.stream_options;
          this.logger.warn(
            t(
              '{0} 不支持 stream_options，已改为不请求用量统计',
              '{0} does not support stream_options; usage will be recorded only when returned',
              this.vendor
            )
          );
          continue;
        }
        if (
          !thinkingRetried &&
          body.thinking &&
          error instanceof HttpError &&
          error.status === 400 &&
          isThinkingParamRejected(error.bodyText)
        ) {
          // 端点不认识 thinking 参数：去掉后重试，避免影响基础对话
          thinkingRetried = true;
          delete body.thinking;
          this.logger.warn(
            t('{0} 不支持 thinking 参数，已自动去掉', '{0} does not support the thinking parameter; it was removed', this.vendor)
          );
          continue;
        }
        throw error;
      }
    }
  }
}

/** 按协议选择流累积器；四种协议最终都归一成同一个 StreamResult */
function createAccumulator(protocol: RequestProtocol): ProtocolAccumulator {
  switch (protocol) {
    case 'responses':
      return new ResponsesAccumulator();
    case 'anthropic':
      return new AnthropicAccumulator();
    case 'gemini':
      return new GeminiAccumulator();
    default:
      return new StreamAccumulator();
  }
}

/** 四种累积器的公共接口 */
interface ProtocolAccumulator {
  handleData(data: string): { text?: string; reasoning?: string } | undefined;
  getUsage(): NormalizedUsage | undefined;
  finish(): StreamResult;
}
/** 四种累积器的公共接口 */
interface ProtocolAccumulator {
  handleData(data: string): { text?: string; reasoning?: string } | undefined;
  getUsage(): NormalizedUsage | undefined;
  finish(): StreamResult;
}
/**
 * 判断 400 是否真的是“端点不认识 thinking 参数”。
 * reasoning_content 回传、思考模式要求等错误只是提到了 thinking，不能据此删掉参数。
 */
function isThinkingParamRejected(bodyText: string): boolean {
  if (/reasoning_content|thinking mode/i.test(bodyText)) return false;
  return /thinking/i.test(bodyText) &&
    /(not supported|unsupported|unrecognized|unknown field|unknown parameter|invalid (field|parameter|argument)|not permitted|extra inputs|does not support)/i.test(bodyText);
}

function isAbortError(error: unknown): boolean {
  if (!error) return false;
  const record = error as { name?: string; code?: string; message?: string };
  return (
    record.name === 'AbortError' ||
    record.code === 'ABORT_ERR' ||
    record.message === 'cancelled' ||
    (typeof record.message === 'string' && record.message.includes('请求已取消'))
  );
}

function toVscodeError(info: ErrorInfo): Error {
  if (info.kind === 'auth' || info.kind === 'permission') return vscode.LanguageModelError.NoPermissions(info.userMessage);
  if (info.kind === 'not_found') return vscode.LanguageModelError.NotFound(info.userMessage);
  if (info.kind === 'rate_limit') return vscode.LanguageModelError.Blocked(info.userMessage);
  return new Error(info.userMessage);
}

/** 读取用户选择的推理档位；VS Code 通过 modelConfiguration / configuration 回传 */
function readReasoningEffort(options: unknown): string | undefined {
  const record = options as
    | {
        modelConfiguration?: { reasoningEffort?: unknown };
        configuration?: { reasoningEffort?: unknown };
        modelOptions?: {
          reasoningEffort?: unknown;
          modelConfiguration?: { reasoningEffort?: unknown };
          configuration?: { reasoningEffort?: unknown };
        };
      }
    | undefined;
  const value =
    record?.modelConfiguration?.reasoningEffort ??
    record?.configuration?.reasoningEffort ??
    record?.modelOptions?.modelConfiguration?.reasoningEffort ??
    record?.modelOptions?.configuration?.reasoningEffort ??
    record?.modelOptions?.reasoningEffort;
  return typeof value === 'string' && value.length > 0 ? value : undefined;
}

/**
 * 保守探测会话线索。VS Code 官方类型未暴露会话 id，这里只读防御式地尝试
 * 一些可能存在的非公开字段；拿不到返回 undefined，交由时间窗归属兜底。
 */
function readSessionHints(options: unknown): { sdk?: string; thinkLevel?: string } {
  const record = options as Record<string, unknown> | undefined;
  const hints: { sdk?: string; thinkLevel?: string } = {};
  const thinkLevel = readReasoningEffort(options);
  if (thinkLevel) hints.thinkLevel = thinkLevel;
  if (record) {
    for (const key of ['sessionId', 'chatSessionId', 'conversationId', 'sdkSessionId']) {
      const value = record[key];
      if (typeof value === 'string' && value.length > 0) {
        hints.sdk = value;
        break;
      }
    }
  }
  return hints;
}

/** VS Code 非公开的配置描述：在模型卡片/配置界面渲染推理档位 */
function reasoningConfiguration(model: ResolvedModel, lang: string): unknown {
  const efforts = model.reasoningEfforts ?? [];
  const values = ['none', ...efforts];

  return {
    properties: {
      reasoningEffort: {
        type: 'string',
        title: titleOf(lang),
        enum: values,
        enumItemLabels: values.map((value) => labelOf(value, lang)),
        enumDescriptions: values.map((value) => descriptionOf(value, lang)),
        default: defaultReasoningEffort(model),
        group: 'navigation',
      },
    },
  };
}

/** 同步读取界面语言；auto 跟随已生效的 i18n 状态（启动时按 VS Code 显示语言设置） */
export function readLanguage(api: typeof vscode = vscode): 'zh-cn' | 'en' {
  const configured = api.workspace.getConfiguration('newlife-ai-provider').get<string>('language') ?? 'auto';
  if (configured === 'en' || configured === 'zh-cn') return configured;
  return getLanguage();
}

function titleOf(lang: string): string {
  return lang === 'en' ? 'Reasoning effort' : '推理强度';
}

function labelOf(value: string, lang: string): string {
  const zh: Record<string, string> = { none: '关闭', low: '低', high: '高', max: '最高' };
  const en: Record<string, string> = { none: 'Off', low: 'Low', high: 'High', max: 'Max' };
  return (lang === 'en' ? en : zh)[value] ?? value;
}

function descriptionOf(value: string, lang: string): string {
  const zh: Record<string, string> = {
    none: '不启用思考，响应最快',
    low: '较少思考，适合简单任务',
    high: '默认思考强度',
    max: '最大思考强度，可能更慢更贵',
  };
  const en: Record<string, string> = {
    none: 'Thinking disabled for the fastest response',
    low: 'Light reasoning for simple tasks',
    high: 'Default reasoning effort',
    max: 'Maximum reasoning effort; slower and costlier',
  };
  return (lang === 'en' ? en : zh)[value] ?? '';
}

/** 当前模型的默认推理档位；必须在条目的 enum 里，否则宿主按第一项处理 */
function defaultReasoningEffort(model: ResolvedModel): string {
  const values = ['none', ...(model.reasoningEfforts ?? [])];
  const preferred = model.defaultReasoningEffort ?? 'none';
  return values.includes(preferred) ? preferred : 'none';
}

/** 价格换算设置：内置计价币种、美元兑人民币汇率与界面语言，均在扩展设置里可改 */
export function readPricingOptions(api: typeof vscode = vscode): PricingOptions {
  const config = api.workspace.getConfiguration('newlife-ai-provider');
  const currency = config.get<string>('pricingCurrency') ?? 'CNY';
  const rate = config.get<number>('usdToCnyRate') ?? 7.2;
  const language = config.get<string>('language') === 'en' ? 'en' : 'zh-cn';
  return { catalogCurrency: currency, usdToCny: rate, language };
}

/** DeepSeek 服务端联网工具的类型名，用于去重 */
const WEB_TOOL_TYPES = new Set(['deepseek_web_search', 'deepseek_read_url']);

/** 服务商未回传 usage 时，用请求与已收到正文的估算值兜底，保证宿主仍能显示用量 */
function estimateUsage(messages: readonly unknown[], output: string, reasoning = ''): NormalizedUsage {
  let prompt = 0;
  for (const message of messages) prompt += estimateMessageTokens(message);
  // 思考内容也计入输出：服务商的 completion_tokens 含思考，宿主额外展示 reasoning
  return { prompt, completion: estimateTokens(output) + estimateTokens(reasoning), reasoning: estimateTokens(reasoning) };
}

function encodeJson(value: unknown): Uint8Array {
  if (typeof TextEncoder === 'function') return new TextEncoder().encode(JSON.stringify(value));
  return new Uint8Array(Buffer.from(JSON.stringify(value), 'utf8'));
}

function delay(ms: number, signal: AbortSignal): Promise<void> {
  return new Promise((resolve, reject) => {
    if (signal.aborted) {
      reject(new Error('cancelled'));
      return;
    }
    const timer = setTimeout(() => {
      signal.removeEventListener('abort', onAbort);
      resolve();
    }, ms);
    const onAbort = () => {
      clearTimeout(timer);
      reject(new Error('cancelled'));
    };
    signal.addEventListener('abort', onAbort, { once: true });
  });
}
