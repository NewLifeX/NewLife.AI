import { describe, it, expect } from 'vitest';
import { escapeHtml, renderHtml, createNonce, BASE_STYLE } from '../../src/ui/html';

describe('html', () => {
  it('转义用户内容', () => {
    expect(escapeHtml('<script>"x"&\'y\'</script>')).toBe('&lt;script&gt;&quot;x&quot;&amp;&#39;y&#39;&lt;/script&gt;');
    expect(escapeHtml(undefined)).toBe('');
  });

  it('CSP 只允许 nonce 脚本与样式', () => {
    const nonce = createNonce();
    const html = renderHtml({
      title: 'T',
      cspSource: 'vscode-resource:',
      nonce,
      style: 'body{}',
      body: '<p>hello</p>',
      script: 'console.log(1)',
    });
    expect(html).toContain(`script-src 'nonce-${nonce}'`);
    expect(html).toContain(`style-src 'nonce-${nonce}'`);
    expect(html).toContain("default-src 'none'");
    expect(html).toContain('img-src data: vscode-resource:');
    expect(html).not.toContain('unsafe-inline');
    expect(html).toContain('<p>hello</p>');
  });

  it('nonce 每次不同', () => {
    expect(createNonce()).not.toBe(createNonce());
  });

  it('基础样式使用 VS Code 主题变量', () => {
    expect(BASE_STYLE).toContain('--vscode-foreground');
    expect(BASE_STYLE).toContain('--vscode-button-background');
  });
});
