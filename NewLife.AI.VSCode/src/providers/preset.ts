import { t } from '../shared/i18n';
import type { ProviderProtocol } from '../shared/types';

/** 服务商特殊行为标记 */
export type ProviderQuirk =
  /** 模型 id 可能是推理接入点编号（ep-xxx） */
  | 'endpoint-id'
  /** 无模型列表端点，只能手动添加模型 */
  | 'no-models-endpoint'
  /** 工具请求需要回传 reasoning_content */
  | 'reasoning-field'
  /** 不返回缓存用量明细 */
  | 'no-cache-usage'
  /** NewLife 自建网关：模型列表带 context_length 与 support_* 能力字段 */
  | 'newlife-gateway';

/** 预置服务商定义。首版支持的端点在这里静态声明 */
export interface ProviderPreset {
  vendor: string;
  displayName: string;
  /** 默认 Base URL；自定义位为空 */
  baseUrl: string;
  /** 是否必须配置密钥 */
  requiresKey: boolean;
  /** 模型列表端点 */
  modelsPath: string;
  /** 对话端点 */
  chatPath: string;
  /** 切换协议时使用的服务商根地址；缺省同 baseUrl */
  rootUrl?: string;
  /** 预置默认协议；缺省按 OpenAI 兼容对话 */
  protocol?: Exclude<ProviderProtocol, 'auto'>;
  /** 是否公开模型列表；少数服务商不公开时只能手动添加模型 */
  forceModelList?: boolean;
  quirks: readonly ProviderQuirk[];
  docsUrl?: string;
  description: string;
  /** 用户自定义位 */
  custom: boolean;
}

const MODEL_LIST = '/models';
const CHAT = '/chat/completions';

/** 首版预置服务商（顺序即选择器中的顺序） */
export const PRESETS: readonly ProviderPreset[] = [
  {
    vendor: 'deepseek',
    displayName: 'DeepSeek 官方',
    baseUrl: 'https://api.deepseek.com',
    requiresKey: true,
    modelsPath: MODEL_LIST,
    chatPath: CHAT,
    quirks: ['reasoning-field'],
    docsUrl: 'https://api-docs.deepseek.com/',
    description: 'DeepSeek 官方 API，支持缓存命中计价',
    custom: false,
  },
  {
    vendor: 'aliyun-bailian',
    displayName: '阿里云百炼',
    baseUrl: 'https://dashscope.aliyuncs.com/compatible-mode/v1',
    requiresKey: true,
    modelsPath: MODEL_LIST,
    chatPath: CHAT,
    quirks: ['reasoning-field'],
    docsUrl: 'https://help.aliyun.com/zh/model-studio/developer-reference/compatibility-of-openai-with-dashscope',
    description: 'DashScope OpenAI 兼容模式，托管 Qwen、DeepSeek、GLM 等模型',
    custom: false,
  },
  {
    vendor: 'tencent-hunyuan',
    displayName: '腾讯混元',
    baseUrl: 'https://api.hunyuan.cloud.tencent.com/v1',
    requiresKey: true,
    modelsPath: MODEL_LIST,
    chatPath: CHAT,
    quirks: ['reasoning-field'],
    docsUrl: 'https://cloud.tencent.com/document/product/1729/111007',
    description: '混元 Hy4 / Hy3 系列，兼容 OpenAI 协议',
    custom: false,
  },
  {
    vendor: 'volcengine-ark',
    displayName: '火山引擎方舟',
    baseUrl: 'https://ark.cn-beijing.volces.com/api/v3',
    requiresKey: true,
    modelsPath: MODEL_LIST,
    chatPath: CHAT,
    forceModelList: false,
    quirks: ['endpoint-id'],
    docsUrl: 'https://www.volcengine.com/docs/82379',
    description: '豆包系列模型；部分模型使用推理接入点 ID（ep-xxx）',
    custom: false,
  },
  {
    vendor: 'siliconflow',
    displayName: '硅基流动',
    baseUrl: 'https://api.siliconflow.cn/v1',
    requiresKey: true,
    modelsPath: MODEL_LIST,
    chatPath: CHAT,
    forceModelList: false,
    quirks: [],
    docsUrl: 'https://docs.siliconflow.cn/',
    description: '聚合多家开源模型的 OpenAI 兼容端点',
    custom: false,
  },
  {
    vendor: 'moonshot',
    displayName: '月之暗面',
    baseUrl: 'https://api.moonshot.cn/v1',
    requiresKey: true,
    modelsPath: MODEL_LIST,
    chatPath: CHAT,
    quirks: [],
    docsUrl: 'https://platform.moonshot.cn/docs',
    description: 'Kimi 系列模型',
    custom: false,
  },
  {
    vendor: 'zhipu',
    displayName: '智谱',
    baseUrl: 'https://open.bigmodel.cn/api/paas/v4',
    requiresKey: true,
    modelsPath: MODEL_LIST,
    chatPath: CHAT,
    quirks: ['no-cache-usage'],
    docsUrl: 'https://docs.bigmodel.cn/',
    description: 'GLM 系列模型',
    custom: false,
  },
  {
    vendor: 'newlife-ai',
    displayName: 'NewLife AI',
    baseUrl: 'https://ai.newlifex.com/v1',
    requiresKey: false,
    modelsPath: MODEL_LIST,
    chatPath: CHAT,
    quirks: ['newlife-gateway'],
    docsUrl: 'https://github.com/NewLifeX/NewLife.AI',
    description: 'NewLife AI 公共网关，OpenAI 兼容；API Key 可选，模型列表带上下文与能力',
    custom: false,
  },
  {
    vendor: 'custom-1',
    displayName: '自定义 1',
    baseUrl: '',
    requiresKey: false,
    modelsPath: MODEL_LIST,
    chatPath: CHAT,
    quirks: [],
    description: '任意 OpenAI 兼容端点，可自定义显示名',
    custom: true,
  },
  {
    vendor: 'custom-2',
    displayName: '自定义 2',
    baseUrl: '',
    requiresKey: false,
    modelsPath: MODEL_LIST,
    chatPath: CHAT,
    quirks: [],
    description: '任意 OpenAI 兼容端点，可自定义显示名',
    custom: true,
  },
  {
    vendor: 'custom-3',
    displayName: '自定义 3',
    baseUrl: '',
    requiresKey: false,
    modelsPath: MODEL_LIST,
    chatPath: CHAT,
    quirks: [],
    description: '任意 OpenAI 兼容端点，可自定义显示名',
    custom: true,
  },
];

const PRESET_MAP = new Map(PRESETS.map((preset) => [preset.vendor, preset]));

/** 按 vendor 取预置定义 */
export function getPreset(vendor: string): ProviderPreset | undefined {
  return PRESET_MAP.get(vendor);
}

/** 历史默认 Base URL：用户旧版保存过且从未改动时，升级后自动迁移到新默认 */
export const LEGACY_DEFAULT_BASE_URLS: Record<string, readonly string[]> = {
  'newlife-ai': ['http://localhost:5080'],
};

/** NewLife 网关：Base URL 缺少版本段时补上的默认后缀 */
export const VERSION_SUFFIXES: Record<string, string> = {
  'newlife-ai': '/v1',
};

/** 全部 vendor 标识 */
export function allVendors(): string[] {
  return PRESETS.map((preset) => preset.vendor);
}

/** 补全缺失的版本段：仅用于完整预置的网关地址，避免误伤自定义路径 */
export function withVersionHint(baseUrl: string): string {
  const trimmed = baseUrl.trim().replace(/\/+$/, '');
  if (/\/v\d+$/i.test(trimmed)) return trimmed;
  // 只对预置默认地址补版本段；用户填写的其它地址原样返回
  const preset = PRESETS.find((item) => item.baseUrl === baseUrl);
  if (!preset) return baseUrl;
  const suffix = VERSION_SUFFIXES[preset.vendor];
  return suffix ? trimmed + suffix : baseUrl;
}

/** VS Code 服务商标识，配置与密钥仍使用原有 vendor */
export function vscodeVendor(vendor: string): string {
  return `newlife-ai-${vendor}`;
}

/** 服务商显示名：自定义位优先取用户命名 */
export function providerDisplayName(preset: ProviderPreset | undefined, customName?: string): string {
  if (customName?.trim()) return customName.trim();
  return preset?.displayName ?? t('未知服务商', 'Unknown provider');
}

/** 服务商提示文案（含差异说明） */
export function providerHint(preset: ProviderPreset): string {
  const parts = [preset.description];
  if (preset.forceModelList === false) {
    parts.push(t('该端点不公开模型列表，请手动添加模型 id', 'This endpoint does not publish a model list; add model ids manually'));
  }
  if (preset.quirks.includes('endpoint-id')) {
    parts.push(t('模型 id 可能是 ep- 开头的接入点编号', 'Model ids may be endpoint ids starting with ep-'));
  }
  if (preset.quirks.includes('no-models-endpoint')) {
    parts.push(t('该端点不支持模型列表，请手动添加模型 id', 'This endpoint has no model list; add model ids manually'));
  }
  if (preset.quirks.includes('reasoning-field')) {
    parts.push(t('思考内容按服务商协议处理，首版不承诺思考回传', 'Reasoning passthrough is not promised in this version'));
  }
  if (preset.quirks.includes('newlife-gateway')) {
    parts.push(
      t(
        'NewLife AI 网关：默认 https://ai.newlifex.com/v1，API Key 可选；只拉取文本对话模型，模型列表自动带上下文与视觉/工具能力',
        'NewLife AI gateway: defaults to https://ai.newlifex.com/v1, API key optional; text chat models only; model list carries context and vision/tool capabilities'
      )
    );
  }
  return parts.join('；');
}
