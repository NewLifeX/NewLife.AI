import { describe, it, expect } from 'vitest';
import {
  adjustBaseUrl,
  chatEndpoint,
  effectiveProtocol,
  expandUrlVariables,
  hasVersionSegment,
  isProviderProtocol,
  modelsEndpoint,
  withProtocolVersion,
} from '../../src/providers/endpoints';
import { getPreset } from '../../src/providers/preset';

const custom = getPreset('custom-1')!;
const deepseek = getPreset('deepseek')!;
const bailian = getPreset('aliyun-bailian')!;

describe('接口协议选择', () => {
  it('auto 与空值回落到预置协议，显式选择优先', () => {
    expect(effectiveProtocol(undefined, deepseek)).toBe('chat');
    expect(effectiveProtocol('auto', bailian)).toBe('chat');
    expect(effectiveProtocol('responses', deepseek)).toBe('responses');
    expect(effectiveProtocol('gemini', custom)).toBe('gemini');
  });

  it('只接受已知协议值', () => {
    expect(isProviderProtocol('responses')).toBe(true);
    expect(isProviderProtocol('auto')).toBe(true);
    expect(isProviderProtocol('openai')).toBe(false);
    expect(isProviderProtocol(undefined)).toBe(false);
  });

  it('既有的版本段不会被重复追加', () => {
    expect(hasVersionSegment('https://api.x.com/v1')).toBe(true);
    expect(hasVersionSegment('https://api.x.com/api/v3')).toBe(true);
    expect(hasVersionSegment('https://api.x.com/v1beta')).toBe(true);
    expect(hasVersionSegment('https://api.x.com')).toBe(false);
  });

  it('自定义位根地址按协议补版本段', () => {
    // 截图中的网关：只写根地址，需要补 /v1
    expect(adjustBaseUrl('https://api.xingchiapi.com', undefined, 'responses', custom)).toBe('https://api.xingchiapi.com/v1');
    expect(adjustBaseUrl('https://api.xingchiapi.com/v1', undefined, 'responses', custom)).toBe('https://api.xingchiapi.com/v1');
    expect(adjustBaseUrl('https://generativelanguage.googleapis.com', undefined, 'gemini', custom)).toBe(
      'https://generativelanguage.googleapis.com/v1beta'
    );
    expect(adjustBaseUrl('http://localhost:5080', undefined, 'chat', custom)).toBe('http://localhost:5080/v1');
  });

  it('Base URL 中的 ${env:KEY} 会展开，缺失时保留原文', () => {
    process.env.NL_TEST_BASE_URL = 'https://env.example.com';
    try {
      expect(adjustBaseUrl('${env:NL_TEST_BASE_URL}', undefined, 'chat', custom)).toBe('https://env.example.com/v1');
      expect(expandUrlVariables('${env:NL_TEST_BASE_URL}/v1')).toBe('https://env.example.com/v1');
      expect(expandUrlVariables('${env:NL_TEST_MISSING}')).toBe('${env:NL_TEST_MISSING}');
    } finally {
      delete process.env.NL_TEST_BASE_URL;
    }
  });

  it('预置服务商切换协议时回到服务商根地址再补版本段', () => {    expect(withProtocolVersion('https://api.deepseek.com', 'chat', deepseek)).toBe('https://api.deepseek.com/v1');
    expect(withProtocolVersion('https://api.deepseek.com', 'responses', deepseek)).toBe('https://api.deepseek.com/v1');
    // 百炼默认已带 /compatible-mode/v1，切换协议后不应出现 /v4/v1 这类拼接
    expect(withProtocolVersion(bailian.baseUrl, 'responses', bailian)).toBe('https://dashscope.aliyuncs.com/compatible-mode/v1');
  });

  it('对话端点与模型列表端点按协议区分', () => {
    expect(chatEndpoint('chat', 'm')).toBe('/chat/completions');
    expect(chatEndpoint('responses', 'm')).toBe('/responses');
    expect(chatEndpoint('anthropic', 'm')).toBe('/messages');
    expect(chatEndpoint('gemini', 'gemini-2.5-pro')).toBe('/models/gemini-2.5-pro:streamGenerateContent?alt=sse');
    expect(modelsEndpoint('chat', '/models')).toBe('/models');
    expect(modelsEndpoint('gemini', '/models')).toBe('/models');
  });
});
