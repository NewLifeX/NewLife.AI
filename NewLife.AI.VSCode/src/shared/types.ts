/** 归一化后的 token 用量。缺失字段表示未知，不表示 0 */
export interface NormalizedUsage {
  /** 输入总量 */
  prompt?: number;
  /** 缓存命中的输入 token */
  cacheHit?: number;
  /** 缓存未命中的输入 token；可由总量与命中量计算 */
  cacheMiss?: number;
  /** 输出总量（是否含思考由服务商决定） */
  completion?: number;
  /** 思考 token；计价时默认已包含在输出里 */
  reasoning?: number;
}

/** 计价货币 */
export type Currency = 'CNY' | 'USD' | string;

/** 单模型价格。单位：每 perTokens 个 token 的金额 */
export interface ModelPricing {
  currency: Currency;
  /** 计价单位，常见为 1000000（每百万 token） */
  perTokens: number;
  /** 缓存命中输入单价 */
  cacheHitInput?: number;
  /** 缓存未命中输入单价 */
  cacheMissInput?: number;
  /** 输出单价 */
  output?: number;
  /** 空闲时段价：北京时间工作日 9-12、14-18 以外（含周末与法定节假日）适用；价格通常是高峰价的一半。缺省表示不分时段 */
  offPeak?: PeakPricing;
  /** 价格来源 */
  source?: 'catalog' | 'provider' | 'user';
  /** 计价表版本 */
  version?: string;
  /** 计价表更新日期 */
  updatedAt?: string;
}

/** 分时段价格档：DeepSeek 等按闲忙计价的模型，空闲时段使用这一组单价 */
export interface PeakPricing {
  cacheHitInput?: number;
  cacheMissInput?: number;
  output?: number;
}

/** 预算规则 */
export interface BudgetRule {
  period: 'day' | 'month';
  /** 金额上限 */
  limit: number;
  /** 币种；与用量币种不一致的规则不参与判断 */
  currency: Currency;
}

/** 单模型覆盖，字段缺失表示沿用下层来源 */
export interface ModelOverride {
  name?: string;
  maxInputTokens?: number;
  maxOutputTokens?: number;
  imageInput?: boolean;
  toolCalling?: boolean;
  thinking?: boolean;
  pricing?: ModelPricing;
}

/** 接口协议：auto 表示沿用预置声明的协议 */
export type ProviderProtocol = 'auto' | 'chat' | 'responses' | 'anthropic' | 'gemini';
export type ProviderProtocol = 'auto' | 'chat' | 'responses' | 'anthropic' | 'gemini';

export interface ProviderSettings {
  enabled?: boolean;
  /** 自定义位的显示名 */
  displayName?: string;
  baseUrl?: string;
  /** 接口协议；缺省视为 auto */
  protocol?: ProviderProtocol;
  /** 仅非敏感请求头 */
  headers?: Record<string, string>;
  /** 勾选的模型 id */
  models?: string[];
  /** 最近一次成功拉取模型列表的时间 */
  lastFetchedAt?: number;
  /** 是否发送 stream_options.include_usage；缺省按预置 */
  includeUsage?: boolean;
  /** 手动覆盖的模型元数据 */
  modelOverrides?: Record<string, ModelOverride>;
}

/** providers.json 文件结构 */
export interface ProvidersFile {
  version: 1;
  providers: Record<string, ProviderSettings>;
}

/** state.json 文件结构 */
export interface AppState {
  dashboard?: { range?: string };
  budget?: BudgetRule[];
  pricingOverrides?: Record<string, ModelPricing>;
  /** 服务商返回的模型元数据缓存，键为 `vendor\u0000modelId` */
  discovered?: Record<string, DiscoveredModelCacheEntry>;
}

/** 发现结果的缓存条目 */
export interface DiscoveredModelCacheEntry {
  id: string;
  name?: string;
  contextWindow?: number;
  maxOutputTokens?: number;
  imageInput?: boolean;
  toolCalling?: boolean;
  pricing?: ModelPricing;
  fetchedAt: number;
  /** 模型形态；缺省视为文本对话模型 */
  kind?: DiscoveredModelKind;
}

/** 模型形态：语音、向量、重排、图像、视频等非对话模型会被过滤 */
export type DiscoveredModelKind = 'chat' | 'audio' | 'embedding' | 'rerank' | 'image' | 'video';
