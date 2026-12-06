import { describe, it, expect, afterEach } from 'vitest';
import { getLanguage, resolveLanguage, setLanguage, t, pick } from '../../src/shared/i18n';
import { validateBaseUrl, joinUrl } from '../../src/shared/http';
import { parseLogLevel, redact, registerSecret, LogLevel } from '../../src/shared/logLevel';

afterEach(() => setLanguage('zh-cn'));

describe('i18n', () => {
  it('按 VS Code 语言或设置解析', () => {
    expect(resolveLanguage('auto', 'zh-cn')).toBe('zh-cn');
    expect(resolveLanguage('auto', 'en-US')).toBe('en');
    expect(resolveLanguage('en', 'zh-cn')).toBe('en');
    expect(resolveLanguage('zh-cn', 'en')).toBe('zh-cn');
  });

  it('替换占位符', () => {
    setLanguage('zh-cn');
    expect(t('共 {0} 个模型', 'Total {0} models', 3)).toBe('共 3 个模型');
    setLanguage('en');
    expect(t('共 {0} 个模型', 'Total {0} models', 3)).toBe('Total 3 models');
    expect(pick('中文', 'English')).toBe('English');
  });

  it('未知参数保持占位符', () => {
    setLanguage('zh-cn');
    expect(t('{0} 和 {1}', '{0} and {1}', 'a')).toBe('a 和 {1}');
  });
});

describe('validateBaseUrl', () => {
  it('默认只允许 HTTPS 与本机 HTTP', () => {
    expect(validateBaseUrl('https://api.deepseek.com', false).ok).toBe(true);
    expect(validateBaseUrl('http://localhost:11434/v1', false).ok).toBe(true);
    expect(validateBaseUrl('http://127.0.0.1:8080', false).ok).toBe(true);
    expect(validateBaseUrl('http://example.com', false).ok).toBe(false);
    expect(validateBaseUrl('http://example.com', true).ok).toBe(true);
  });

  it('拒绝非法协议与空地址', () => {
    expect(validateBaseUrl('', false).ok).toBe(false);
    expect(validateBaseUrl('ftp://x', false).ok).toBe(false);
  });
});

describe('joinUrl', () => {
  it('避免重复版本段', () => {
    expect(joinUrl('https://x/v1', '/chat/completions')).toBe('https://x/v1/chat/completions');
    expect(joinUrl('https://x/v1/', '/v1/chat/completions')).toBe('https://x/v1/chat/completions');
    expect(joinUrl('https://x', 'models')).toBe('https://x/models');
  });
});

describe('logger helpers', () => {
  it('解析日志级别', () => {
    expect(parseLogLevel('debug')).toBe(LogLevel.Debug);
    expect(parseLogLevel('off')).toBe(LogLevel.Off);
    expect(parseLogLevel(undefined)).toBe(LogLevel.Info);
  });

  it('脱敏已登记密钥与 sk- 格式', () => {
    registerSecret('secret-abc-12345');
    expect(redact('key=secret-abc-12345')).not.toContain('secret-abc-12345');
    expect(redact('Authorization: Bearer sk-1234567890abcdef')).not.toContain('sk-1234567890abcdef');
  });
});
