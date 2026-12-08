/**
 * 真实 VS Code 扩展宿主端到端测试。
 * 使用本机已安装的 VS Code，独立的用户数据与扩展目录，不影响日常使用的 VS Code 配置。
 * 运行：pnpm run test:e2e（可用 VSCODE_EXEC 指定 Code.exe）
 */
const fs = require('fs');
const os = require('os');
const path = require('path');
const { runTests } = require('@vscode/test-electron');
const { startMockServer } = require('./mockServer.cjs');

async function main() {
  const root = path.resolve(__dirname, '..', '..');
  const temp = fs.mkdtempSync(path.join(os.tmpdir(), 'newlife-ai-e2e-'));
  const userData = path.join(temp, 'user-data');
  const extensions = path.join(temp, 'extensions');
  const storage = path.join(userData, 'User', 'globalStorage', 'newlife.newlife-ai-provider');
  fs.mkdirSync(storage, { recursive: true });
  fs.mkdirSync(extensions, { recursive: true });

  const mock = await startMockServer();
  const baseUrl = `http://127.0.0.1:${mock.port}/v1`;
  fs.writeFileSync(
    path.join(storage, 'providers.json'),
    JSON.stringify({
      version: 1,
      providers: {
        'custom-1': {
          enabled: true,
          displayName: '本地模拟网关',
          baseUrl,
          models: ['mock-chat'],
          modelOverrides: { 'mock-chat': { maxInputTokens: 32000, maxOutputTokens: 4096, toolCalling: true } },
        },
        // 同一模拟端点切到 Responses 协议：验证第二套协议的完整链路
        'custom-2': {
          enabled: true,
          displayName: '本地模拟网关（Responses）',
          baseUrl: baseUrl.replace(/\/v1$/, ''),
          protocol: 'responses',
          models: ['mock-responses'],
          modelOverrides: { 'mock-responses': { maxInputTokens: 16000, maxOutputTokens: 2048 } },
        },
        // 已勾选模型但没有密钥：必须返回空列表而不是报错
        deepseek: { enabled: true, models: ['deepseek-flash'] },
      },
    }),
    'utf8'
  );

  const vscodeExecutablePath = process.env.VSCODE_EXEC || 'C:\\Program Files\\Microsoft VS Code\\Code.exe';
  try {
    await runTests({
      vscodeExecutablePath,
      extensionDevelopmentPath: root,
      extensionTestsPath: path.join(__dirname, 'suite', 'index.cjs'),
      extensionTestsEnv: { MOCK_BASE_URL: baseUrl, E2E_STORAGE: storage },
      launchArgs: ['--user-data-dir', userData, '--extensions-dir', extensions, '--disable-workspace-trust', '--skip-welcome', '--skip-release-notes'],
    });
  } finally {
    await mock.close();
    fs.rmSync(temp, { recursive: true, force: true });
  }
}

main().catch((error) => {
  console.error(error);
  process.exit(1);
});
