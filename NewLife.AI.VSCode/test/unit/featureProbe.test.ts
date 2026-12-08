import { describe, it, expect } from 'vitest';
import { probeFeatures } from '../../src/shared/featureProbe';
import * as vscode from '../mocks/vscode';

describe('probeFeatures', () => {
  it('真实宿主只有构造函数时也能探测到 usage 数据部件', () => {
    const features = probeFeatures(vscode as never);
    expect(features.dataPart).toBe(true);
    expect(features.jsonDataPart).toBe(false);
  });

  it('没有 LanguageModelDataPart 构造器时关闭数据部件', () => {
    const api = { ...(vscode as unknown as Record<string, unknown>) };
    delete api.LanguageModelDataPart;
    expect(probeFeatures(api as never).dataPart).toBe(false);
  });
});
