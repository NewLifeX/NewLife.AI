/** 粗略 token 估算：中文按 1 字 1 token，ASCII 按 4 字符 1 token。用于没有精确分词器时的兜底 */
export function estimateTokens(text: string): number {
  if (!text) return 0;
  let cjk = 0;
  let other = 0;
  for (const char of text) {
    const code = char.codePointAt(0) ?? 0;
    if (isCjk(code)) cjk++;
    else other++;
  }
  return Math.ceil(cjk + other / 4);
}

/** 估算一条消息的 token；未知内容按保守值计入，不当成 0 */
export function estimateMessageTokens(message: unknown): number {
  if (typeof message === 'string') return estimateTokens(message);
  if (!message || typeof message !== 'object') return 0;
  const record = message as Record<string, unknown>;
  const content = record.content;
  if (typeof content === 'string') return estimateTokens(content);
  if (!Array.isArray(content)) return 0;

  let total = 0;
  for (const part of content) {
    if (typeof part === 'string') {
      total += estimateTokens(part);
      continue;
    }
    if (!part || typeof part !== 'object') continue;
    const item = part as Record<string, unknown>;
    if (typeof item.value === 'string') {
      total += estimateTokens(item.value);
      continue;
    }
    if (typeof item.mimeType === 'string' && item.data instanceof Uint8Array) {
      // 图片 token 因模型而异，按固定保守值计入
      total += 1_024;
      continue;
    }
    if (Array.isArray(item.content)) {
      total += estimateMessageTokens({ content: item.content });
      continue;
    }
    if (item.input && typeof item.input === 'object') {
      total += estimateTokens(JSON.stringify(item.input));
      continue;
    }
  }
  return total;
}

function isCjk(code: number): boolean {
  return (
    (code >= 0x4e00 && code <= 0x9fff) ||
    (code >= 0x3400 && code <= 0x4dbf) ||
    (code >= 0x3040 && code <= 0x30ff) ||
    (code >= 0xac00 && code <= 0xd7af) ||
    (code >= 0xf900 && code <= 0xfaff)
  );
}
