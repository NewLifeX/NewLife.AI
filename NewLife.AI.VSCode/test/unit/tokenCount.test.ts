import { describe, it, expect } from 'vitest';
import { estimateTokens, estimateMessageTokens } from '../../src/providers/tokenCount';

describe('estimateTokens', () => {
  it('中文按字计，英文按 4 字符计', () => {
    expect(estimateTokens('你好世界')).toBe(4);
    expect(estimateTokens('abcdefgh')).toBe(2);
    expect(estimateTokens('')).toBe(0);
  });

  it('中英混合', () => {
    expect(estimateTokens('你好abcd')).toBe(3);
  });
});

describe('estimateMessageTokens', () => {
  it('统计文本片段', () => {
    const message = { content: [{ value: '你好' }, { value: 'abcdefgh' }] };
    expect(estimateMessageTokens(message)).toBe(4);
  });

  it('图片按保守值计入而不是 0', () => {
    const message = { content: [{ mimeType: 'image/png', data: new Uint8Array([1]) }] };
    expect(estimateMessageTokens(message)).toBeGreaterThanOrEqual(1024);
  });

  it('工具结果与工具调用参数计入', () => {
    const message = { content: [{ callId: 'c', content: [{ value: '结果文本' }] }] };
    expect(estimateMessageTokens(message)).toBeGreaterThan(0);
    const call = { content: [{ callId: 'c', name: 'tool', input: { city: '北京' } }] };
    expect(estimateMessageTokens(call)).toBeGreaterThan(0);
  });
});
