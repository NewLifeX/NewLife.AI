import { describe, it, expect } from 'vitest';
import * as fs from 'fs';
import * as path from 'path';
import { PRESETS, vscodeVendor } from '../../src/providers/preset';

const manifest = JSON.parse(fs.readFileSync(path.resolve(__dirname, '../../package.json'), 'utf8')) as {
  main: string;
  activationEvents?: string[];
  enabledApiProposals?: string[];
  contributes: {
    languageModelChatProviders: Array<{
      vendor: string;
      displayName: string;
      managementCommand?: string;
      configuration?: { properties?: Record<string, { secret?: boolean }> };
    }>;
    chatParticipants: Array<{ id: string; name: string; commands?: Array<{ name: string }> }>;
    commands: Array<{ command: string }>;
    configuration?: { properties?: Record<string, unknown> };
  };
};

describe('扩展清单', () => {
  it('预置服务商与清单声明完全一致', () => {
    expect(manifest.contributes.languageModelChatProviders.map((item) => item.vendor)).toEqual(
      PRESETS.map((preset) => vscodeVendor(preset.vendor))
    );
    expect(manifest.contributes.languageModelChatProviders.map((item) => item.displayName)).toEqual(
      PRESETS.map((preset) => preset.displayName)
    );
  });

  it('每个服务商都提供管理入口：配置组密钥 + 旧版管理命令', () => {
    for (const provider of manifest.contributes.languageModelChatProviders) {
      // 新版宿主用 configuration 生成“管理模型”入口，apiKey 必须以密钥形式录入
      expect(provider.configuration?.properties?.apiKey?.secret).toBe(true);
      // 旧版宿主只认 managementCommand，保留以免升级前无法配置
      expect(provider.managementCommand).toBe('newlife-ai-provider.manageModels');
      expect(manifest.contributes.commands.map((item) => item.command)).toContain(provider.managementCommand);
    }
  });

  it('价格提示改为公开字段，不再保留实验开关', () => {
    const properties = (manifest.contributes.configuration ?? { properties: {} }).properties ?? {};
    expect(properties).not.toHaveProperty('newlife-ai-provider.experimentalPriceHints');
    expect(properties).toHaveProperty('newlife-ai-provider.pricingCurrency');
    expect(properties).toHaveProperty('newlife-ai-provider.usdToCnyRate');
  });

  it('声明 @usage 参与者与三个命令', () => {
    const participant = manifest.contributes.chatParticipants.find((item) => item.id === 'newlife-ai-provider.usage');
    expect(participant?.name).toBe('usage');
    expect(participant?.commands?.map((command) => command.name)).toEqual(['today', 'export', 'help']);
  });

  it('命令清单覆盖实现中注册的命令', () => {
    const commands = manifest.contributes.commands.map((item) => item.command);
    expect(commands).toEqual(
      expect.arrayContaining([
        'newlife-ai-provider.manageModels',
        'newlife-ai-provider.showDashboard',
        'newlife-ai-provider.showStatus',
        'newlife-ai-provider.diagnostics',
        'newlife-ai-provider.exportUsage',
        'newlife-ai-provider.clearUsage',
        'newlife-ai-provider.setBudget',
        'newlife-ai-provider.editHeaders',
      ])
    );
  });

  it('不声明提案 API，入口指向打包产物', () => {
    expect(manifest.enabledApiProposals).toBeUndefined();
    expect(manifest.main).toBe('./Bin/extension.js');
    expect(manifest.activationEvents).toContain('onStartupFinished');
  });
});
