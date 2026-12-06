const assert = require('assert');
const fs = require('fs');
const path = require('path');
const vscode = require('vscode');

const VENDOR = 'newlife-ai-deepseek';
const cases = [];
const test = (name, fn) => cases.push({ name, fn });
const key = process.env.NEWLIFE_E2E_DEEPSEEK_KEY;
const mask = (text) => String(text).split(key).join('sk-***');

let api;
const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

async function collect(response) {
  let text = '';
  const toolCalls = [];
  for await (const part of response.stream) {
    if (part instanceof vscode.LanguageModelTextPart) text += part.value;
    else if (part instanceof vscode.LanguageModelToolCallPart) toolCalls.push(part);
  }
  return { text, toolCalls };
}

async function flash() {
  const models = await vscode.lm.selectChatModels({ vendor: VENDOR, id: 'deepseek-flash' });
  assert.strictEqual(models.length, 1, '应能选到 deepseek-flash');
  return models[0];
}

function readLedger() {
  const dir = path.join(process.env.E2E_STORAGE, 'usage');
  const records = [];
  if (!fs.existsSync(dir)) return records;
  for (const name of fs.readdirSync(dir).filter((n) => n.endsWith('.jsonl'))) {
    for (const line of fs.readFileSync(path.join(dir, name), 'utf8').split('\n')) {
      if (line.trim()) records.push(JSON.parse(line));
    }
  }
  return records;
}

test('开发宿主暴露密钥接口并写入真实密钥', async () => {
  const ext = vscode.extensions.getExtension('NewLifeX.newlife-ai-provider');
  api = await ext.activate();
  assert.ok(api && typeof api.setApiKey === 'function', '开发模式应返回 setApiKey');
  await api.setApiKey('deepseek', key);
  await sleep(1500);
});

test('配置密钥后 DeepSeek 两个模型出现在模型列表', async () => {
  const models = await vscode.lm.selectChatModels({ vendor: VENDOR });
  const ids = models.map((m) => m.id).sort();
  assert.deepStrictEqual(ids, ['deepseek-flash', 'deepseek-v4-pro']);
  const model = models.find((m) => m.id === 'deepseek-flash');
  assert.ok(model.capabilities.supportsToolCalling);
  assert.ok(model.maxInputTokens > 100000);
});

test('启动预热后全局模型枚举仍包含 DeepSeek', async () => {
  const models = await vscode.lm.selectChatModels({});
  const own = models.filter((m) => m.vendor === VENDOR).map((m) => m.id).sort();
  assert.deepStrictEqual(own, ['deepseek-flash', 'deepseek-v4-pro']);
});

test('密钥变化触发模型变更事件（Agent Host 桥刷新依赖此信号）', async () => {
  const changed = () =>
    new Promise((resolve, reject) => {
      const timer = setTimeout(() => {
        sub.dispose();
        reject(new Error('8 秒内没有收到模型变更事件'));
      }, 8000);
      const sub = vscode.lm.onDidChangeChatModels(() => {
        clearTimeout(timer);
        sub.dispose();
        resolve();
      });
    });
  const removed = changed();
  await api.setApiKey('deepseek', '');
  await removed;
  const restored = changed();
  await api.setApiKey('deepseek', key);
  await restored;
  const models = await vscode.lm.selectChatModels({ vendor: VENDOR });
  assert.deepStrictEqual(models.map((m) => m.id).sort(), ['deepseek-flash', 'deepseek-v4-pro']);
});

test('真实流式对话返回正文，并在账本记录真实 token', async () => {
  const model = await flash();
  const before = readLedger().length;
  const { text } = await collect(
    await model.sendRequest([vscode.LanguageModelChatMessage.User('只回复两个字：你好')])
  );
  assert.ok(text.trim().length > 0, '正文不应为空');
  const deadline = Date.now() + 10000;
  let records = readLedger();
  while (Date.now() < deadline && records.length <= before) {
    await sleep(300);
    records = readLedger();
  }
  const last = records[records.length - 1];
  assert.ok(records.length > before, '应写入账本记录');
  assert.strictEqual(last.vendor, 'deepseek');
  assert.ok(last.usage && last.usage.prompt > 0 && last.usage.completion > 0, '应记录真实 prompt/completion');
});

test('真实工具调用往返：模型发起调用，回传结果后给出最终回答', async () => {
  const model = await flash();
  const tool = {
    name: 'get_weather',
    description: '查询城市当前天气',
    inputSchema: { type: 'object', properties: { city: { type: 'string' } }, required: ['city'] },
  };
  const ask = vscode.LanguageModelChatMessage.User('请调用 get_weather 工具查询上海的天气，不要自己编造。');
  const first = await collect(await model.sendRequest([ask], { tools: [tool] }));
  assert.strictEqual(first.toolCalls.length, 1, '应发起一次工具调用');
  const call = first.toolCalls[0];
  assert.strictEqual(call.name, 'get_weather');
  assert.ok(call.input && typeof call.input.city === 'string');

  const second = await collect(
    await model.sendRequest(
      [
        ask,
        vscode.LanguageModelChatMessage.Assistant([new vscode.LanguageModelToolCallPart(call.callId, call.name, call.input)]),
        vscode.LanguageModelChatMessage.User([
          new vscode.LanguageModelToolResultPart(call.callId, [new vscode.LanguageModelTextPart('上海：晴，26℃')]),
        ]),
      ],
      { tools: [tool] }
    )
  );
  assert.ok(second.text.trim().length > 0, '工具结果回传后应有最终回答');
});

test('取消请求后停止读取', async () => {
  const model = await flash();
  const source = new vscode.CancellationTokenSource();
  const started = Date.now();
  const response = await model.sendRequest(
    [vscode.LanguageModelChatMessage.User('请写一篇 3000 字的长文，主题是上海的四季。')],
    {},
    source.token
  );
  let chunks = 0;
  try {
    for await (const part of response.stream) {
      void part;
      if (++chunks === 3) source.cancel();
    }
  } catch {
    // 取消后抛错属于预期
  }
  assert.ok(chunks >= 3, '应先收到内容再取消');
  assert.ok(Date.now() - started < 60000, '取消后应尽快结束');
});

test('密钥错误时给出可读的认证失败说明，恢复密钥后可继续使用', async () => {
  const model = await flash();
  await api.setApiKey('deepseek', 'sk-invalid-0000000000000000');
  await sleep(500);
  await assert.rejects(
    async () => collect(await model.sendRequest([vscode.LanguageModelChatMessage.User('hi')])),
    (error) => /认证失败|Authentication failed|API Key|api key/i.test(mask(error.message))
  );
  await api.setApiKey('deepseek', key);
  await sleep(500);
  const { text } = await collect(await model.sendRequest([vscode.LanguageModelChatMessage.User('只回复：好')]));
  assert.ok(text.trim().length > 0);
});

test('管理页、仪表盘、状态摘要命令可用', async () => {
  await vscode.commands.executeCommand('newlife-ai-provider.manageModels');
  await vscode.commands.executeCommand('newlife-ai-provider.showDashboard');
  await sleep(800);
  const labels = vscode.window.tabGroups.all.flatMap((g) => g.tabs).map((t) => t.label).join('|');
  assert.ok(/管理模型服务商|Manage Model Providers/.test(labels), `未找到管理页：${labels}`);
  assert.ok(/仪表盘|Dashboard|用量|Usage/i.test(labels), `未找到仪表盘：${labels}`);
});

async function run() {
  const failures = [];
  for (const { name, fn } of cases) {
    try {
      await fn();
      console.log(`  ✓ ${name}`);
    } catch (error) {
      failures.push(name);
      console.log(`  ✗ ${name}\n      ${mask(error && error.stack ? error.stack : error)}`);
    }
  }
  console.log(`\n${cases.length - failures.length}/${cases.length} 通过`);
  if (failures.length > 0) throw new Error(`失败：${failures.join('；')}`);
}

module.exports = { run };
