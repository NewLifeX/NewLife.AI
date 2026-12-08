import * as vscode from 'vscode';
import type { ProviderProtocol } from '../shared/types';
import { joinUrl } from '../shared/http';
import { t } from '../shared/i18n';
import type { ProviderPreset } from './preset';

/** 实际生效的协议：auto 时沿用预置声明的协议 */
export type EffectiveProtocol = Exclude<ProviderProtocol, 'auto'>;

/** 用户可选的协议及显示名 */
export const PROTOCOL_OPTIONS: ReadonlyArray<{ value: ProviderProtocol; label: string; english: string }> = [
  { value: 'auto', label: '自动（跟随服务商默认）', english: 'Auto (provider default)' },
  { value: 'chat', label: 'OpenAI 兼容（Chat Completions）', english: 'OpenAI compatible (Chat Completions)' },
  { value: 'responses', label: 'OpenAI Responses', english: 'OpenAI Responses' },
  { value: 'anthropic', label: 'Anthropic Messages', english: 'Anthropic Messages' },
  { value: 'gemini', label: 'Gemini generateContent', english: 'Gemini generateContent' },
];

/** 是否为合法协议值，用于清洗配置文件与界面消息中的脏数据 */
export function isProviderProtocol(value: unknown): value is ProviderProtocol {
  return value === 'auto' || value === 'chat' || value === 'responses' || value === 'anthropic' || value === 'gemini';
}

/** 生效协议：auto / 空值回落到预置协议，预置也缺省时按 OpenAI 兼容对话 */
export function effectiveProtocol(protocol: ProviderProtocol | undefined, preset: ProviderPreset): EffectiveProtocol {
  if (!protocol || protocol === 'auto') return preset.protocol ?? 'chat';
  return protocol;
}

/**
 * 展开 Base URL 里的 `${env:KEY}` 与 `${input:KEY}` 变量。
 * 变量缺失或宿主不支持时保留原文，交给后续校验统一报错。
 */
export function expandUrlVariables(raw: string): string {
  if (!raw.includes('${')) return raw;
  return raw.replace(/\$\{(env|input):([^}]+)\}/g, (match, kind: string, key: string) => {
    try {
      const value =
        kind === 'env'
          ? process.env[key]
          : typeof vscode.workspace.getConfiguration === 'function'
            ? vscode.workspace.getConfiguration('newlife-ai-provider').get<string>(key)
            : undefined;
      return typeof value === 'string' && value ? value : match;
    } catch {
      return match;
    }
  });
}

/** Base URL 生效值：先展开变量，再按协议补默认版本段；预置服务商切协议时回到服务商根地址 */
export function adjustBaseUrl(
  effectiveUrl: string,
  savedUrl: string | undefined,
  protocol: ProviderProtocol,
  preset: ProviderPreset
): string {
  const trimmed = expandUrlVariables(effectiveUrl).trim().replace(/\/+$/, '');
  if (!trimmed) return trimmed;
  void savedUrl;
  if (!preset.custom) return withProtocolVersion(trimmed, protocol, preset);
  return appendVersion(trimmed, protocol === 'auto' ? effectiveProtocol(undefined, preset) : protocol);
}

/** 预置服务商：按协议补版本段；切换协议时回到服务商声明的根地址 */
export function withProtocolVersion(baseUrl: string, protocol: ProviderProtocol, preset: ProviderPreset): string {
  const trimmed = baseUrl.trim().replace(/\/+$/, '');
  if (!trimmed) return trimmed;
  const effective: EffectiveProtocol = !protocol || protocol === 'auto' ? effectiveProtocol(undefined, preset) : protocol;
  if (effective !== (preset.protocol ?? 'chat')) {
    const root = preset.rootUrl ?? preset.baseUrl;
    if (root && (trimmed === preset.baseUrl || trimmed === preset.baseUrl.replace(/\/+$/, ''))) {
      return appendVersion(root.replace(/\/+$/, ''), effective);
    }
  }
  return appendVersion(trimmed, effective);
}

/** 协议显示名，供提示文案与协议下拉复用 */
export function protocolLabel(protocol: ProviderProtocol): string {
  switch (protocol) {
    case 'auto':
      return t('自动', 'Auto');
    case 'responses':
      return 'OpenAI Responses';
    case 'anthropic':
      return 'Anthropic Messages';
    case 'gemini':
      return 'Gemini generateContent';
    default:
      return t('OpenAI 兼容（Chat Completions）', 'OpenAI compatible (Chat Completions)');
  }
}

/** 已带版本段时不再追加 */
export function hasVersionSegment(baseUrl: string): boolean {
  try {
    const pathname = new URL(baseUrl).pathname;
    return /\/v\d+[a-z]*\//i.test(pathname) || /\/v\d+[a-z]*$/i.test(pathname);
  } catch {
    return false;
  }
}

const DEFAULT_VERSION: Record<EffectiveProtocol, string> = {
  chat: '/v1',
  responses: '/v1',
  anthropic: '/v1',
  gemini: '/v1beta',
};

function appendVersion(baseUrl: string, protocol: EffectiveProtocol): string {
  if (hasVersionSegment(baseUrl)) return baseUrl;
  const suffix = DEFAULT_VERSION[protocol];
  return suffix ? baseUrl + suffix : baseUrl;
}

/** 对话端点路径：Gemini 的模型 id 也是路径的一部分 */
export function chatEndpoint(protocol: ProviderProtocol | undefined, modelId: string): string {
  switch (protocol) {
    case 'responses':
      return '/responses';
    case 'anthropic':
      return '/messages';
    case 'gemini':
      return '/models/' + encodeURIComponent(modelId) + ':streamGenerateContent?alt=sse';
    default:
      return '/chat/completions';
  }
}

/** 模型列表端点路径 */
export function modelsEndpoint(protocol: ProviderProtocol | undefined, modelsPath: string): string {
  switch (protocol) {
    case 'anthropic':
      return '/models';
    case 'gemini':
      return '/models';
    default:
      return modelsPath;
  }
}

/** 拼接最终 URL */
export function resolveChatUrl(baseUrl: string, protocol: ProviderProtocol | undefined, modelId: string): string {
  return joinUrl(baseUrl, chatEndpoint(protocol, modelId));
}