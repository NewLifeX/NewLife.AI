const assert = require('assert');
const fs = require('fs');
const path = require('path');
const vscode = require('vscode');

const VENDOR = 'newlife-ai-custom-1';
const COMMANDS = [
  'manageModels',
  'showDashboard',
  'showStatus',
  'diagnostics',
  'exportUsage',
  'clearUsage',
  'setBudget',
  'editHeaders',
].map((name) => `newlife-ai-provider.${name}`);

const cases = [];
const test = (name, fn) => cases.push({ name, fn });
const baseUrl = process.env.MOCK_BASE_URL;
const mockRoot = baseUrl.replace(/\/v1$/, '');

async function mockRequests() {
  return (await (await fetch(`${mockRoot}/__requests`)).json());
}

async function collect(response) {
  let text = '';
  const toolCalls = [];
  for await (const part of response.stream) {
    if (part instanceof vscode.LanguageModelTextPart) text += part.value;
    else if (part instanceof vscode.LanguageModelToolCallPart) toolCalls.push(part);
  }
  return { text, toolCalls };
}

async function pickModel() {
  const models = await vscode.lm.selectChatModels({ vendor: VENDOR });
  assert.strictEqual(models.length, 1, '自定义端点应暴露 1 个模型');
  return models[0];
}

test('扩展可激活并注册全部命令', async () => {
  const ext = vscode.extensions.getExtension('NewLife.newlife-ai-provider');
  assert.ok(ext, '找不到扩展');
  await ext.activate();
  assert.ok(ext.isActive);
  const all = await vscode.commands.getCommands(true);
  for (const id of COMMANDS) assert.ok(all.includes(id), `缺少命令 ${id}`);
});

test('已配置服务商出现在模型列表，名称/能力/来源正确', async () => {
  const model = await pickModel();
  assert.strictEqual(model.id, 'mock-chat');
  assert.strictEqual(model.vendor, VENDOR);
  assert.strictEqual(model.maxInputTokens, 32000);
  assert.ok(model.capabilities.supportsToolCalling, '应支持工具调用');
});

test('Responses 协议可对话并上报用量', async () => {
  const models = await vscode.lm.selectChatModels({ vendor: 'newlife-ai-custom-2' });
  assert.strictEqual(models.length, 1, 'Responses 服务商应暴露 1 个模型');
  const { text } = await collect(await models[0].sendRequest([vscode.LanguageModelChatMessage.User('ping')]));
  assert.strictEqual(text, 'responses');
  const { requests } = await mockRequests();
  const last = requests[requests.length - 1];
  assert.strictEqual(last.protocol, 'responses');
  assert.strictEqual(last.maxOutputTokens, 2048);
});

test('已勾选但未配置密钥的 DeepSeek 返回空列表而不报错', async () => {
  const models = await vscode.lm.selectChatModels({ vendor: 'newlife-ai-deepseek' });
  assert.strictEqual(models.length, 0);
});

test('不再占用其他扩展使用的 deepseek 标识', async () => {
  const bare = (await vscode.lm.selectChatModels({ vendor: 'deepseek' })).filter((m) => m.id === 'deepseek-flash' && m.name === 'DeepSeek Flash' && m.family === 'deepseek');
  assert.strictEqual(bare.length, 0, '本扩展不应注册裸 deepseek 标识');
});

test('流式文本对话并上报用量', async () => {
  const model = await pickModel();
  const { text } = await collect(await model.sendRequest([vscode.LanguageModelChatMessage.User('ping')]));
  assert.strictEqual(text, 'pong');
  const { requests } = await mockRequests();
  const last = requests[requests.length - 1];
  assert.deepStrictEqual(last.streamOptions, { include_usage: true });
  assert.strictEqual(last.model, 'mock-chat');
});

test('用量账本写入真实文件且 token 与响应一致', async () => {
  const dir = path.join(process.env.E2E_STORAGE, 'usage');
  const deadline = Date.now() + 8000;
  let record;
  while (Date.now() < deadline && !record) {
    if (fs.existsSync(dir)) {
      for (const name of fs.readdirSync(dir).filter((n) => n.endsWith('.jsonl'))) {
        for (const line of fs.readFileSync(path.join(dir, name), 'utf8').split('\n')) {
          if (!line.trim()) continue;
          const item = JSON.parse(line);
          if (item.vendor === 'custom-1' && item.usage?.prompt === 10) record = item;
        }
      }
    }
    if (!record) await new Promise((r) => setTimeout(r, 200));
  }
  assert.ok(record, '没有找到 custom-1 的用量记录');
  assert.strictEqual(record.usage.completion, 2);
});

test('工具调用往返：模型发起调用，宿主回传结果后得到最终回答', async () => {
  const model = await pickModel();
  const tool = { name: 'get_weather', description: 'weather', inputSchema: { type: 'object', properties: { city: { type: 'string' } } } };
  const first = await collect(await model.sendRequest([vscode.LanguageModelChatMessage.User('use-tool')], { tools: [tool] }));
  assert.strictEqual(first.toolCalls.length, 1);
  assert.strictEqual(first.toolCalls[0].name, 'get_weather');
  assert.deepStrictEqual(first.toolCalls[0].input, { city: 'Shanghai' });

  const call = first.toolCalls[0];
  const second = await collect(
    await model.sendRequest(
      [
        vscode.LanguageModelChatMessage.User('use-tool'),
        vscode.LanguageModelChatMessage.Assistant([new vscode.LanguageModelToolCallPart(call.callId, call.name, call.input)]),
        vscode.LanguageModelChatMessage.User([new vscode.LanguageModelToolResultPart(call.callId, [new vscode.LanguageModelTextPart('sunny')])]),
      ],
      { tools: [tool] }
    )
  );
  assert.strictEqual(second.text, 'tool-done');
  const { requests } = await mockRequests();
  const wire = requests[requests.length - 1].messages;
  assert.ok(wire.some((m) => m.role === 'assistant' && Array.isArray(m.tool_calls) && m.tool_calls.length === 1), 'assistant tool_calls 缺失');
  assert.ok(wire.some((m) => m.role === 'tool'), 'tool 消息缺失');
});

test('401 返回可读认证错误', async () => {
  const model = await pickModel();
  await assert.rejects(
    async () => collect(await model.sendRequest([vscode.LanguageModelChatMessage.User('unauthorized')])),
    (error) => /认证失败|Authentication failed|API Key|api key/i.test(String(error.message))
  );
});

test('取消请求后停止上游读取', async () => {
  const model = await pickModel();
  const source = new vscode.CancellationTokenSource();
  const response = await model.sendRequest([vscode.LanguageModelChatMessage.User('slow')], {}, source.token);
  let chunks = 0;
  try {
    for await (const part of response.stream) {
      void part;
      if (++chunks === 3) source.cancel();
    }
  } catch {
    // 取消后抛错属于预期
  }
  const deadline = Date.now() + 5000;
  while (Date.now() < deadline && !(await mockRequests()).state.slowClosed) await new Promise((r) => setTimeout(r, 100));
  assert.ok((await mockRequests()).state.slowClosed, '服务端连接应已关闭');
  assert.ok(chunks < 50, '取消后不应继续读完全部输出');
});

test('管理页与仪表盘可打开', async () => {
  await vscode.commands.executeCommand('newlife-ai-provider.manageModels');
  await vscode.commands.executeCommand('newlife-ai-provider.showDashboard');
  await new Promise((r) => setTimeout(r, 800));
  const labels = vscode.window.tabGroups.all.flatMap((g) => g.tabs).map((t) => t.label).join('|');
  assert.ok(/管理模型服务商|Manage Model Providers/.test(labels), `未找到管理页标签：${labels}`);
  assert.ok(/仪表盘|Dashboard|用量|Usage/i.test(labels), `未找到仪表盘标签：${labels}`);
});

async function run() {
  const failures = [];
  for (const { name, fn } of cases) {
    try {
      await fn();
      console.log(`  ✓ ${name}`);
    } catch (error) {
      failures.push(name);
      console.log(`  ✗ ${name}\n      ${error && error.stack ? error.stack : error}`);
    }
  }
  console.log(`\n${cases.length - failures.length}/${cases.length} 通过`);
  if (failures.length > 0) throw new Error(`失败：${failures.join('；')}`);
}

module.exports = { run };
