import * as crypto from 'crypto';

/** 生成 webview CSP nonce */
export function createNonce(): string {
  return crypto.randomBytes(16).toString('base64');
}

/** HTML 转义 */
export function escapeHtml(value: unknown): string {
  return String(value ?? '')
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
    .replace(/'/g, '&#39;');
}

export interface HtmlOptions {
  title: string;
  cspSource: string;
  nonce: string;
  style: string;
  body: string;
  script: string;
}

/** 组装带 CSP 的 webview HTML。禁止外部资源，脚本只允许 nonce */
export function renderHtml(options: HtmlOptions): string {
  return `<!DOCTYPE html>
<html lang="zh-CN">
<head>
<meta charset="UTF-8">
<meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'nonce-${options.nonce}'; script-src 'nonce-${options.nonce}'; img-src data: ${options.cspSource}; font-src 'none';">
<meta name="viewport" content="width=device-width, initial-scale=1.0">
<title>${escapeHtml(options.title)}</title>
<style nonce="${options.nonce}">
${options.style}
</style>
</head>
<body>
${options.body}
<script nonce="${options.nonce}">
${options.script}
</script>
</body>
</html>`;
}

/** 基础样式，沿用 VS Code 主题变量 */
export const BASE_STYLE = `
:root { color-scheme: light dark; }
* { box-sizing: border-box; }
body {
  font-family: var(--vscode-font-family);
  font-size: var(--vscode-font-size);
  color: var(--vscode-foreground);
  background: var(--vscode-editor-background);
  margin: 0;
  padding: 16px;
}
h1 { font-size: 1.35em; margin: 0 0 4px; font-weight: 600; }
h2 { font-size: 1.05em; margin: 20px 0 8px; font-weight: 600; }
h3 { font-size: 0.95em; margin: 14px 0 6px; font-weight: 600; }
.muted { color: var(--vscode-descriptionForeground); }
.small { font-size: 0.9em; }
a { color: var(--vscode-textLink-foreground); text-decoration: none; }
a:hover { color: var(--vscode-textLink-activeForeground); text-decoration: underline; }
.footer {
  margin-top: 28px;
  padding-top: 10px;
  border-top: 1px solid var(--vscode-panel-border, rgba(128,128,128,0.25));
  display: flex;
  flex-direction: column;
  gap: 4px;
}
button {
  font-family: inherit;
  font-size: 12px;
  color: var(--vscode-button-foreground);
  background: var(--vscode-button-background);
  border: none;
  border-radius: 3px;
  padding: 5px 10px;
  cursor: pointer;
}
button:hover { background: var(--vscode-button-hoverBackground); }
button.secondary {
  color: var(--vscode-button-secondaryForeground);
  background: var(--vscode-button-secondaryBackground);
}
button.secondary:hover { background: var(--vscode-button-secondaryHoverBackground); }
button:disabled { opacity: 0.5; cursor: default; }
input[type=text], input[type=password], input[type=number], select {
  font-family: inherit;
  font-size: 12px;
  color: var(--vscode-input-foreground);
  background: var(--vscode-input-background);
  border: 1px solid var(--vscode-input-border, transparent);
  border-radius: 3px;
  padding: 4px 6px;
  width: 100%;
}
input:focus, select:focus { outline: 1px solid var(--vscode-focusBorder); }
label { font-size: 12px; }
table { border-collapse: collapse; width: 100%; font-size: 12px; }
th, td { text-align: left; padding: 4px 8px; border-bottom: 1px solid var(--vscode-panel-border, rgba(128,128,128,0.25)); }
th { color: var(--vscode-descriptionForeground); font-weight: 600; }
.num { text-align: right; font-variant-numeric: tabular-nums; }
.card {
  border: 1px solid var(--vscode-panel-border, rgba(128,128,128,0.25));
  border-radius: 6px;
  padding: 10px 12px;
  background: var(--vscode-editorWidget-background);
}
button:focus-visible, input:focus-visible { outline: 1px solid var(--vscode-focusBorder); outline-offset: 1px; }
`;
