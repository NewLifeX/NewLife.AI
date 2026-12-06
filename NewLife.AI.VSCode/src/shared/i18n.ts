/**
 * 轻量界面文案。源码用英文标识，默认中文；未命中时回英文。
 * 语言由 `newlife-ai-provider.language` 或 VS Code 显示语言决定。
 */

export type UiLanguage = 'zh-cn' | 'en';

let current: UiLanguage = 'zh-cn';

/** 设置当前界面语言 */
export function setLanguage(language: UiLanguage): void {
  current = language;
}

/** 读取当前界面语言 */
export function getLanguage(): UiLanguage {
  return current;
}

/** 根据 VS Code 语言标识与用户配置解析界面语言 */
export function resolveLanguage(setting: string | undefined, vscodeLanguage: string): UiLanguage {
  if (setting === 'zh-cn') return 'zh-cn';
  if (setting === 'en') return 'en';
  return vscodeLanguage.toLowerCase().startsWith('zh') ? 'zh-cn' : 'en';
}

/**
 * 取一条界面文案。
 * @param zh 中文文案，可含 `{0}` 形式的占位符
 * @param en 英文文案
 * @param args 占位符参数
 */
export function t(zh: string, en: string, ...args: Array<string | number>): string {
  const template = current === 'zh-cn' ? zh : en;
  return args.length === 0
    ? template
    : template.replace(/\{(\d+)\}/g, (match, index: string) => {
        const value = args[Number(index)];
        return value === undefined ? match : String(value);
      });
}

/** 按当前语言在两组文案中选择 */
export function pick<T>(zh: T, en: T): T {
  return current === 'zh-cn' ? zh : en;
}
