import * as vscode from 'vscode';

/** 非公开 / 可选能力的运行时探测结果 */
export interface FeatureSupport {
  /** `LanguageModelThinkingPart` 构造器存在 */
  thinkingPart: boolean;
  /** `LanguageModelDataPart.json` 可用 */
  jsonDataPart: boolean;
  /** `LanguageModelDataPart` 可携带任意 mimeType（用于回传 usage） */
  dataPart: boolean;
  /** `chat.createChatParticipant` 可用 */
  chatParticipant: boolean;
  /** `lm.registerLanguageModelChatProvider` 可用 */
  languageModelProvider: boolean;
}

/**
 * 运行时探测非公开能力。
 * 只检查可探测的构造器/函数是否存在；探测不到的能力一律关闭。
 */
export function probeFeatures(api: typeof vscode = vscode): FeatureSupport {
  const anyApi = api as unknown as Record<string, unknown>;
  const lm = anyApi.lm as Record<string, unknown> | undefined;
  const chat = anyApi.chat as Record<string, unknown> | undefined;
  const dataPart = anyApi.LanguageModelDataPart as { json?: unknown; text?: unknown } | undefined;
  return {
    thinkingPart: typeof anyApi.LanguageModelThinkingPart === 'function',
    jsonDataPart: typeof dataPart?.json === 'function',
    // 宿主只提供构造函数，没有 static text/json；按构造函数探测，否则 usage 永不上报
    dataPart: typeof dataPart === 'function',
    chatParticipant: typeof chat?.createChatParticipant === 'function',
    languageModelProvider: typeof lm?.registerLanguageModelChatProvider === 'function',
  };
}
