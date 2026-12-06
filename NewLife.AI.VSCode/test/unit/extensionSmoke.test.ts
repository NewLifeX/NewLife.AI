import { describe, it, expect, beforeEach, afterEach } from 'vitest';
import * as fs from 'fs';
import * as os from 'os';
import * as path from 'path';
import { activate, deactivate } from '../../src/extension';
import { mockState, createExtensionContext, ExtensionMode } from '../mocks/vscode';

let dir: string;

beforeEach(async () => {
  dir = await fs.promises.mkdtemp(path.join(os.tmpdir(), 'newlife-ai-smoke-'));
  mockState.reset();
});

afterEach(async () => {
  deactivate();
  await fs.promises.rm(dir, { recursive: true, force: true });
});

async function writeProviders(providers: Record<string, unknown>): Promise<void> {
  await fs.promises.writeFile(
    path.join(dir, 'providers.json'),
    JSON.stringify({ version: 1, providers }),
    'utf8'
  );
}

describe('扩展激活冒烟', () => {
  it('生产模式不暴露任何接口，开发/测试模式才能写入密钥', async () => {
    const production = createExtensionContext(dir);
    expect(await activate(production as never)).toBeUndefined();
    deactivate();

    mockState.reset();
    const development = createExtensionContext(dir, ExtensionMode.Development);
    const api = await activate(development as never);
    expect(api).toBeDefined();
    await api!.setApiKey('deepseek', 'sk-test-1234567890abcdef');
    expect(mockState.secretValues.get('provider.deepseek.apiKey')).toBe('sk-test-1234567890abcdef');
  });

  it('注册全部预置服务商、命令、状态栏与对话查询', async () => {
    await writeProviders({
      deepseek: { enabled: true, models: ['deepseek-flash', 'deepseek-v4-pro'] },
    });
    mockState.secretValues.set('provider.deepseek.apiKey', 'sk-test-1234567890abcdef');

    const context = createExtensionContext(dir);
    await activate(context as never);

    const vendors = mockState.modelProviders.map((entry) => entry.vendor);
    expect(vendors).toEqual([
      'newlife-ai-deepseek',
      'newlife-ai-aliyun-bailian',
      'newlife-ai-tencent-hunyuan',
      'newlife-ai-volcengine-ark',
      'newlife-ai-siliconflow',
      'newlife-ai-moonshot',
      'newlife-ai-zhipu',
      'newlife-ai-newlife-ai',
      'newlife-ai-custom-1',
      'newlife-ai-custom-2',
      'newlife-ai-custom-3',
    ]);

    const commandIds = mockState.commands.map((command) => command.id);
    expect(commandIds).toContain('newlife-ai-provider.manageModels');
    expect(commandIds).toContain('newlife-ai-provider.showDashboard');
    expect(commandIds).toContain('newlife-ai-provider.exportUsage');
    expect(commandIds).toContain('newlife-ai-provider.clearUsage');
    expect(commandIds).toContain('newlife-ai-provider.setBudget');
    expect(commandIds).toContain('newlife-ai-provider.showStatus');

    expect(mockState.statusBarItems).toHaveLength(1);
    expect(mockState.statusBarItems[0].text).toContain('$(chip)');
    expect(mockState.chatParticipants.map((entry) => entry.id)).toContain('newlife-ai-provider.usage');
    expect(mockState.languageModelSelections).toContainEqual({ vendor: 'deepseek' });
    expect(mockState.languageModelSelections).toContainEqual({ vendor: 'newlife-ai-deepseek' });

    const provider = mockState.modelProviders.find((entry) => entry.vendor === 'newlife-ai-deepseek')!.instance;
    const models = await provider.provideLanguageModelChatInformation({ silent: true }, {
      isCancellationRequested: false,
    });
    expect(models.map((model: { id: string }) => model.id)).toEqual(['deepseek-flash', 'deepseek-v4-pro']);
    const flash = models[0];
    expect(flash.name).toBe('DeepSeek Flash');
    expect(flash.maxInputTokens).toBe(655_360);
    expect(flash.maxOutputTokens).toBe(393_216);
    expect(flash.capabilities.toolCalling).toBe(true);
    expect(flash.capabilities.imageInput).toBe(true);
    expect(flash.detail).toBe('DeepSeek 官方');
    expect(flash.version).toMatch(/^\d{4}-\d{2}-\d{2}$/);
    expect(flash.isUserSelectable).toBe(true);
    const schema = (flash as unknown as { configurationSchema?: { properties: Record<string, { enum: string[]; default: string }> } })
      .configurationSchema;
    expect(schema?.properties.reasoningEffort.enum).toEqual(['none', 'low', 'high', 'max']);
    expect(schema?.properties.reasoningEffort.default).toBe('none');
  });

  it('未配置密钥的服务商返回空模型列表', async () => {
    await writeProviders({
      deepseek: { enabled: true, models: ['deepseek-flash'] },
    });
    const context = createExtensionContext(dir);
    await activate(context as never);
    const provider = mockState.modelProviders.find((entry) => entry.vendor === 'newlife-ai-deepseek')!.instance;
    const models = await provider.provideLanguageModelChatInformation({ silent: true }, {
      isCancellationRequested: false,
    });
    expect(models).toEqual([]);
  });

  it('参数缺失的模型不注册，并在日志中说明', async () => {
    await writeProviders({
      siliconflow: { enabled: true, models: ['mystery-model'] },
    });
    mockState.secretValues.set('provider.siliconflow.apiKey', 'sk-test-1234567890abcdef');
    const context = createExtensionContext(dir);
    await activate(context as never);
    const provider = mockState.modelProviders.find((entry) => entry.vendor === 'newlife-ai-siliconflow')!.instance;
    const models = await provider.provideLanguageModelChatInformation({ silent: true }, {
      isCancellationRequested: false,
    });
    expect(models).toEqual([]);
    expect(mockState.output.some((line) => line.includes('mystery-model') && line.includes('WARN'))).toBe(true);
  });

  it('自定义端点使用用户显示名与自定义 Base URL', async () => {
    await writeProviders({
      'custom-1': {
        enabled: true,
        displayName: '公司内网网关',
        baseUrl: 'https://gw.corp/v1',
        models: ['internal-large'],
        modelOverrides: {
          'internal-large': { maxInputTokens: 32_000, maxOutputTokens: 4_096, toolCalling: true },
        },
      },
    });
    const context = createExtensionContext(dir);
    await activate(context as never);
    const provider = mockState.modelProviders.find((entry) => entry.vendor === 'newlife-ai-custom-1')!.instance;
    const models = await provider.provideLanguageModelChatInformation({ silent: true }, {
      isCancellationRequested: false,
    });
    expect(models).toHaveLength(1);
    expect(models[0].detail).toBe('公司内网网关');
    expect(models[0].maxInputTokens).toBe(32_000);
    expect(models[0].capabilities.toolCalling).toBe(true);
    expect(models[0].capabilities.imageInput).toBe(false);
  });

  it('token 计数为纯文本返回正数', async () => {
    await writeProviders({
      deepseek: { enabled: true, models: ['deepseek-flash'] },
    });
    mockState.secretValues.set('provider.deepseek.apiKey', 'sk-test-1234567890abcdef');
    const context = createExtensionContext(dir);
    await activate(context as never);
    const provider = mockState.modelProviders.find((entry) => entry.vendor === 'newlife-ai-deepseek')!.instance;
    const count = await provider.provideTokenCount({}, '你好世界', { isCancellationRequested: false });
    expect(count).toBe(4);
  });
});
