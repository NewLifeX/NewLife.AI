import { httpRequest, HttpError, readErrorBody, joinUrl, combineSignals } from '../shared/http';
import type { DiscoveredModelCacheEntry, ModelPricing } from '../shared/types';

/** 从服务商拉取到的模型元数据 */
export type DiscoveredModel = Omit<DiscoveredModelCacheEntry, 'fetchedAt'>;

export interface DiscoverOptions {
  vendor: string;
  baseUrl: string;
  modelsPath: string;
  apiKey?: string;
  headers?: Record<string, string>;
  signal?: AbortSignal;
  connectTimeoutMs?: number;
  /** 只保留可按 token 对话的模型，过滤语音、向量、图像等专用模型 */
  textOnly?: boolean;
  /** 接口支持分页时每页条数与最大页数 */
  pageSize?: number;
  maxPages?: number;
}

/** 默认分页参数：只对明确支持分页的接口生效 */
const DEFAULT_PAGE_SIZE = 100;
const DEFAULT_MAX_PAGES = 20;

/**
 * 拉取服务商模型列表。
 * 只做“问有哪些模型 + 归一化”，失败立即抛出，交给调用方展示原因。
 * 接口认 pageSize/page 参数时自动翻页，不认则第二轮即结束。
 */
export async function discoverModels(options: DiscoverOptions): Promise<DiscoveredModel[]> {
  const models = await discoverAllPages(options);
  return options.textOnly ? models.filter(isChatModel) : models;
}

async function discoverAllPages(options: DiscoverOptions): Promise<DiscoveredModel[]> {
  const pageSize = options.pageSize ?? DEFAULT_PAGE_SIZE;
  const maxPages = options.maxPages ?? DEFAULT_MAX_PAGES;
  const seen = new Set<string>();
  const models: DiscoveredModel[] = [];
  for (let page = 1; page <= maxPages; page++) {
    const pagePath = page === 1 ? options.modelsPath : withPageQuery(options.modelsPath, pageSize, page);
    const batch = await fetchModelPage(options, joinUrl(options.baseUrl, pagePath));
    if (batch.length === 0) break;

    // 先判断这批是否全是已见过的模型，再并入总数
    const repeated = batch.every((model) => seen.has(model.id));
    for (const model of batch) {
      if (seen.has(model.id)) continue;
      seen.add(model.id);
      models.push(model);
    }
    // 已到最后一页，或服务端忽略分页参数返回同一段数据时结束
    if (batch.length < pageSize || repeated) break;
  }
  return models;
}

function withPageQuery(modelsPath: string, pageSize: number, page: number): string {
  const separator = modelsPath.includes('?') ? '&' : '?';
  return `${modelsPath}${separator}page=${page}&pageSize=${pageSize}&limit=${pageSize}`;
}

async function fetchModelPage(options: DiscoverOptions, url: string): Promise<DiscoveredModel[]> {
  const headers: Record<string, string> = {
    Accept: 'application/json',
    ...options.headers,
  };
  if (options.apiKey) headers.Authorization = `Bearer ${options.apiKey}`;

  // 整个请求（含读取响应体）限时，避免服务端挂起
  const timeout = AbortSignal.timeout(Math.max(options.connectTimeoutMs ?? 30_000, 30_000));
  const combined = combineSignals(options.signal, timeout);
  try {
    const response = await httpRequest(url, {
      method: 'GET',
      headers,
      signal: combined.signal,
      connectTimeoutMs: options.connectTimeoutMs,
    });
    if (!response.ok) {
      const body = await readErrorBody(response);
      throw new HttpError(`拉取模型列表失败（HTTP ${response.status}）`, response.status, body, response.headers);
    }
    const payload = await response.json();
    return normalizeModelsPayload(payload);
  } finally {
    combined.dispose();
  }
}

/**
 * 文本对话模型：未知时保留（避免误伤不返回形态的服务商），
 * 已知为语音/向量/重排/图像/视频时过滤掉。
 */
export function isChatModel(model: DiscoveredModel): boolean {
  return model.kind === undefined || model.kind === 'chat';
}

/**
 * 归一化模型列表响应。
 * 支持 OpenAI `{data:[]}`、裸数组、Ollama `{models:[]}` 三种已验证形状；
 * 元数据字段缺失就保持未知，不做猜测。
 */
export function normalizeModelsPayload(payload: unknown): DiscoveredModel[] {
  const items = extractItems(payload);
  const models: DiscoveredModel[] = [];
  const seen = new Set<string>();

  for (const item of items) {
    if (!item || typeof item !== 'object') continue;
    const record = item as Record<string, unknown>;
    const id = firstString(record.id, record.name, record.model);
    if (!id || seen.has(id)) continue;
    seen.add(id);

    const model: DiscoveredModel = { id };
    const displayName = firstString(record.display_name, record.displayName);
    if (displayName) model.name = displayName;

    const contextWindow = firstNumber(
      record.context_length,
      record.context_window,
      record.max_context_length,
      nested(record.top_provider, 'context_length')
    );
    if (contextWindow) model.contextWindow = contextWindow;

    const maxOutput = firstNumber(
      record.max_output_tokens,
      record.max_completion_tokens,
      nested(record.top_provider, 'max_completion_tokens')
    );
    if (maxOutput) model.maxOutputTokens = maxOutput;

    const imageInput = detectImageInput(record);
    if (imageInput !== undefined) model.imageInput = imageInput;

    const toolCalling = detectToolCalling(record);
    if (toolCalling !== undefined) model.toolCalling = toolCalling;

    const pricing = detectPricing(record);
    if (pricing) model.pricing = pricing;

    const kind = detectKind(record);
    if (kind) model.kind = kind;

    models.push(model);
  }

  return models;
}

const NON_CHAT_KINDS: Record<string, DiscoveredModel['kind']> = {
  speech: 'audio',
  audio: 'audio',
  transcription: 'audio',
  tts: 'audio',
  asr: 'audio',
  realtime: 'audio',
  embedding: 'embedding',
  embed: 'embedding',
  rerank: 'rerank',
  image: 'image',
  video: 'video',
};

/** 从 pricing_mode/type 识别模型形态；缺省表示未知，由上层决定是否保留 */
function detectKind(record: Record<string, unknown>): DiscoveredModel['kind'] | undefined {
  const raw = firstString(record.pricing_mode, record.type, record.model_type, record.kind);
  if (raw) {
    const key = raw.toLowerCase().trim();
    if (key === 'token' || key === 'text' || key === 'chat' || key === 'llm') return 'chat';
    const kind = NON_CHAT_KINDS[key];
    if (kind) return kind;
  }
  const capabilities = record.capabilities;
  if (capabilities && typeof capabilities === 'object') {
    const caps = capabilities as Record<string, unknown>;
    for (const [key, kind] of Object.entries(NON_CHAT_KINDS)) {
      if (caps[key] === true) return kind;
    }
  }
  return undefined;
}

function extractItems(payload: unknown): unknown[] {
  if (Array.isArray(payload)) return payload;
  if (!payload || typeof payload !== 'object') return [];
  const record = payload as Record<string, unknown>;
  if (Array.isArray(record.data)) return record.data;
  if (Array.isArray(record.models)) return record.models;
  if (Array.isArray(record.result)) return record.result;
  return [];
}

/** OpenRouter 等返回按 token 计价的美元字符串，转换为每百万 token */
function detectPricing(record: Record<string, unknown>): ModelPricing | undefined {
  const raw = record.pricing;
  if (!raw || typeof raw !== 'object') return undefined;
  const pricing = raw as Record<string, unknown>;
  const prompt = toNumber(pricing.prompt);
  const completion = toNumber(pricing.completion);
  if (prompt === undefined && completion === undefined) return undefined;
  const cacheHit = toNumber(pricing.input_cache_read) ?? toNumber(pricing.input_cache_read_tokens);
  return {
    currency: 'USD',
    perTokens: 1_000_000,
    cacheMissInput: prompt === undefined ? undefined : round(prompt * 1_000_000),
    output: completion === undefined ? undefined : round(completion * 1_000_000),
    cacheHitInput: cacheHit === undefined ? undefined : round(cacheHit * 1_000_000),
    source: 'provider',
  };
}

function detectImageInput(record: Record<string, unknown>): boolean | undefined {
  if (typeof record.support_vision === 'boolean') return record.support_vision;
  const architecture = record.architecture;
  if (architecture && typeof architecture === 'object') {
    const modalities = (architecture as Record<string, unknown>).input_modalities;
    if (Array.isArray(modalities)) return modalities.includes('image');
  }
  const capabilities = record.capabilities;
  if (capabilities && typeof capabilities === 'object') {
    const vision = (capabilities as Record<string, unknown>).vision;
    if (typeof vision === 'boolean') return vision;
  }
  return undefined;
}

function detectToolCalling(record: Record<string, unknown>): boolean | undefined {
  if (typeof record.support_function === 'boolean') return record.support_function;
  const parameters = record.supported_parameters;
  if (Array.isArray(parameters)) return parameters.includes('tools');
  const capabilities = record.capabilities;
  if (capabilities && typeof capabilities === 'object') {
    const value = (capabilities as Record<string, unknown>).tool_calling ?? (capabilities as Record<string, unknown>).tools;
    if (typeof value === 'boolean') return value;
  }
  return undefined;
}

function nested(value: unknown, key: string): unknown {
  if (!value || typeof value !== 'object') return undefined;
  return (value as Record<string, unknown>)[key];
}

function firstString(...values: unknown[]): string | undefined {
  for (const value of values) {
    if (typeof value === 'string' && value.trim()) return value.trim();
  }
  return undefined;
}

function firstNumber(...values: unknown[]): number | undefined {
  for (const value of values) {
    const number = toNumber(value);
    if (number !== undefined && number > 0) return Math.floor(number);
  }
  return undefined;
}

function toNumber(value: unknown): number | undefined {
  if (typeof value === 'number' && Number.isFinite(value)) return value;
  if (typeof value === 'string' && value.trim()) {
    const parsed = Number(value);
    if (Number.isFinite(parsed)) return parsed;
  }
  return undefined;
}

function round(value: number): number {
  return Math.round(value * 1e6) / 1e6;
}
