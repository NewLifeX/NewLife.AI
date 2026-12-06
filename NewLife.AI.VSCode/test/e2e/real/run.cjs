/**
 * 真实服务商端到端测试（不使用模拟服务）。
 * 在独立的 VS Code 实例（临时用户目录与扩展目录）里加载扩展，用真实 DeepSeek 密钥完成完整链路。
 * 密钥来源：环境变量 DEEPSEEK_API_KEY，或 test/config、Bin/UnitTest/Config 下的 DeepSeek.key；不会打印、不会落盘到仓库。
 * 运行：pnpm run compile && pnpm run test:e2e:real
 */
const fs = require('fs');
const os = require('os');
const path = require('path');
const { runTests } = require('@vscode/test-electron');

function resolveApiKey(root) {
  const candidates = [
    process.env.DEEPSEEK_API_KEY,
    path.join(root, 'test', 'config', 'DeepSeek.key'),
    path.join(root, 'Bin', 'UnitTest', 'Config', 'DeepSeek.key'),
    path.resolve(root, '..', 'Bin', 'UnitTest', 'Config', 'DeepSeek.key'),
    path.resolve(root, '..', '..', 'StarChat', 'Bin', 'UnitTest', 'config', 'DeepSeek.key'),
    process.env.DEEPSEEK_KEY_FILE,
  ];
  for (const candidate of candidates) {
    if (!candidate) continue;
    if (candidate.startsWith('sk-')) return candidate.trim();
    try {
      const text = fs.readFileSync(candidate, 'utf8').trim();
      if (text.startsWith('sk-')) return text;
    } catch {
      // 继续尝试下一个来源
    }
  }
  return undefined;
}

async function main() {
  const root = path.resolve(__dirname, '..', '..', '..');
  const apiKey = resolveApiKey(root);
  if (!apiKey) {
    console.log('未找到 DeepSeek 密钥（DEEPSEEK_API_KEY 或 DeepSeek.key），跳过真实服务商端到端测试');
    return;
  }

  const temp = fs.mkdtempSync(path.join(os.tmpdir(), 'newlife-ai-real-'));
  const userData = path.join(temp, 'user-data');
  const extensions = path.join(temp, 'extensions');
  const storage = path.join(userData, 'User', 'globalStorage', 'newlifex.newlife-ai-provider');
  fs.mkdirSync(storage, { recursive: true });
  fs.mkdirSync(extensions, { recursive: true });
  fs.writeFileSync(
    path.join(storage, 'providers.json'),
    JSON.stringify({ version: 1, providers: { deepseek: { enabled: true, models: ['deepseek-flash', 'deepseek-v4-pro'] } } }),
    'utf8'
  );

  const vscodeExecutablePath = process.env.VSCODE_EXEC || 'C:\\Program Files\\Microsoft VS Code\\Code.exe';
  try {
    await runTests({
      vscodeExecutablePath,
      extensionDevelopmentPath: root,
      extensionTestsPath: path.join(__dirname, 'suite.cjs'),
      extensionTestsEnv: { NEWLIFE_E2E_DEEPSEEK_KEY: apiKey, E2E_STORAGE: storage },
      launchArgs: ['--user-data-dir', userData, '--extensions-dir', extensions, '--disable-workspace-trust', '--skip-welcome', '--skip-release-notes'],
    });
    verifyCache(userData);
  } finally {
    fs.rmSync(temp, { recursive: true, force: true });
  }
}

/** 尽力确认隔离实例的模型缓存包含本扩展条目；环境不支持时跳过 */
function verifyCache(userData) {
  const dbPath = path.join(userData, 'User', 'globalStorage', 'state.vscdb');
  if (!fs.existsSync(dbPath)) {
    console.log('缓存断言跳过：未找到 state.vscdb');
    return;
  }
  let DatabaseSync;
  try {
    ({ DatabaseSync } = require('node:sqlite'));
  } catch {
    console.log('缓存断言跳过：当前 Node 不支持 node:sqlite');
    return;
  }
  const copy = `${dbPath}.copy`;
  try {
    fs.copyFileSync(dbPath, copy);
    const db = new DatabaseSync(copy, { readOnly: true });
    const row = db.prepare('select value from ItemTable where key = ?').get('chat.cachedLanguageModels.v2');
    db.close();
    if (!row || !row.value) {
      console.log('缓存断言跳过：缓存键不存在');
      return;
    }
    const items = JSON.parse(String(row.value));
    const own = items.filter((item) => {
      const meta = item && item.metadata ? item.metadata : item;
      return meta && String(meta.vendor || '').startsWith('newlife-ai-');
    });
    if (own.length === 0) throw new Error('模型缓存中没有任何 newlife-ai-* 条目，预热未生效');
    console.log(`缓存断言通过：newlife-ai-* 条目 ${own.length} 个`);
  } catch (error) {
    const message = String(error && error.message ? error.message : error);
    if (message.includes('预热未生效')) throw error;
    console.log(`缓存断言跳过：${message}`);
  } finally {
    fs.rmSync(copy, { force: true });
  }
}

main().catch((error) => {
  console.error(String(error && error.message ? error.message : error).replace(/sk-[A-Za-z0-9]+/g, 'sk-***'));
  process.exit(1);
});
