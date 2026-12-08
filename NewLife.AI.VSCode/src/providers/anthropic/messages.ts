/**
 * Copilot 消息 → Anthropic Messages 请求体的转换。
 * 只做结构转换，不依赖 vscode 运行时，便于单元测试。
 *
 * 与 OpenAI 的差异：
 * - system 是顶层字段，不是消息；
 * - max_tokens 必填；
 * - 工具结果是 user 消息里的 tool_result 块，必须紧跟带 tool_use 的 assistant 消息；
 * - 图片块是 type=image + base64 source。
 */

export interface AnthropicTextBlock {
  type: 'text';
  text: string;
}

export interface AnthropicImageBlock {
  type: 'image';
  source: { type: 'base64'; media_type: string; data: string };
}

export interface AnthropicToolUseBlock {
  type: 'tool_use';
  id: string;
  name: string;
  input: object;
}

export interface AnthropicToolResultBlock {
  type: 'tool_result';
  tool_use_id: string;
  content: string;
}

export interface AnthropicThinkingBlock {
  type: 'thinking';
  thinking: string;
  signature?: string;
}

export type AnthropicContentBlock =
  | AnthropicTextBlock
  | AnthropicImageBlock
  | AnthropicToolUseBlock
  | AnthropicToolResultBlock
  | AnthropicThinkingBlock;

export interface AnthropicMessage {
  role: 'user' | 'assistant';
  content: AnthropicContentBlock[];
}

export interface AnthropicTool {
  name: string;
  description: string;
  input_schema: object;
}

export interface AnthropicRequest {
  system?: string;
  messages: AnthropicMessage[];
}

interface RawPart {
  callId?: unknown;
  name?: unknown;
  input?: unknown;
  content?: unknown;
  mimeType?: unknown;
  data?: unknown;
  value?: unknown;
  text?: unknown;
}

interface RawMessage {
  role?: number | string;
  content?: ReadonlyArray<unknown> | string;
}

const ROLE_ASSISTANT = 2;

/** 工具结果必须包成 user 消息且紧跟 assistant，这里按此顺序输出 */
export function convertToAnthropicMessages(
  messages: readonly unknown[],
  reasoningLookup?: (toolCallIds: readonly string[], text: string) => string | undefined
): AnthropicRequest {
  const system: string[] = [];
  const result: AnthropicMessage[] = [];

  for (const raw of messages) {
    if (!raw || typeof raw !== 'object') continue;
    const message = raw as RawMessage;
    const role = normalizeRole(message.role);
    const parts = Array.isArray(message.content) ? message.content : typeof message.content === 'string' ? [message.content] : [];

    const toolUses: AnthropicToolUseBlock[] = [];
    const toolResults: AnthropicToolResultBlock[] = [];
    const texts: string[] = [];
    const images: AnthropicImageBlock[] = [];

    for (const part of parts) {
      const call = asToolUse(part);
      if (call) {
        toolUses.push(call);
        continue;
      }
      const toolResult = asToolResult(part);
      if (toolResult) {
        toolResults.push(toolResult);
        continue;
      }
      const image = asImage(part);
      if (image) {
        images.push(image);
        continue;
      }
      const text = asText(part);
      if (text !== undefined) texts.push(text);
    }

    if (role === 'system') {
      const text = texts.join('\n');
      if (text) system.push(text);
      continue;
    }

    if (role === 'assistant') {
      const text = texts.join('');
      // Anthropic 要求 thinking 块带回上一轮真实签名；拿不到签名时回传会被拒绝，
      // 所以这里只查一次、明确丢弃（并非漏接参数）。
      if (reasoningLookup?.(toolUses.map((call) => call.id), text)) {
        // 保留占位：签名机制接入后在此回传 thinking 块
      }
      const blocks: AnthropicContentBlock[] = [];
      if (text) blocks.push({ type: 'text', text });
      blocks.push(...images);
      blocks.push(...toolUses);
      if (blocks.length === 0) continue;
      result.push({ role: 'assistant', content: blocks });
      if (toolResults.length > 0) result.push({ role: 'user', content: toolResults });
      continue;
    }

    const blocks: AnthropicContentBlock[] = [];
    blocks.push(...toolResults);
    if (texts.length > 0) blocks.push({ type: 'text', text: texts.join('') });
    blocks.push(...images);
    if (blocks.length === 0) continue;
    result.push({ role: 'user', content: blocks });
  }

  return {
    system: system.length > 0 ? system.join('\n\n') : undefined,
    messages: result,
  };
}

/** 转换工具定义：Anthropic 用 input_schema */
export function convertAnthropicTools(tools: readonly unknown[] | undefined): AnthropicTool[] | undefined {
  if (!tools || tools.length === 0) return undefined;
  const converted: AnthropicTool[] = [];
  for (const tool of tools) {
    if (!tool || typeof tool !== 'object') continue;
    const record = tool as Record<string, unknown>;
    const name = typeof record.name === 'string' ? record.name.trim() : '';
    if (!name) continue;
    converted.push({
      name,
      description: typeof record.description === 'string' ? record.description : '',
      input_schema: isPlainObject(record.inputSchema) ? (record.inputSchema as object) : { type: 'object', properties: {} },
    });
  }
  return converted.length > 0 ? converted : undefined;
}

function normalizeRole(role: number | string | undefined): 'user' | 'assistant' | 'system' {
  if (role === 'system') return 'system';
  if (role === ROLE_ASSISTANT || role === 'assistant') return 'assistant';
  return 'user';
}

function asToolUse(part: unknown): AnthropicToolUseBlock | undefined {
  if (!isPlainObject(part)) return undefined;
  const record = part as RawPart;
  if (typeof record.callId !== 'string' || typeof record.name !== 'string' || !record.callId || !record.name) return undefined;
  return {
    type: 'tool_use',
    id: record.callId,
    name: record.name,
    input: isPlainObject(record.input) ? (record.input as object) : {},
  };
}

function asToolResult(part: unknown): AnthropicToolResultBlock | undefined {
  if (!isPlainObject(part)) return undefined;
  const record = part as RawPart;
  if (typeof record.callId !== 'string' || !record.callId || !Array.isArray(record.content)) return undefined;
  const pieces: string[] = [];
  for (const item of record.content as unknown[]) {
    const text = asText(item);
    if (text !== undefined) pieces.push(text);
    else {
      const image = asImage(item);
      if (image) pieces.push('[image]');
      else if (isPlainObject(item) && 'value' in item) pieces.push(safeStringify((item as RawPart).value));
    }
  }
  return { type: 'tool_result', tool_use_id: record.callId, content: pieces.join('\n') };
}

function asImage(part: unknown): AnthropicImageBlock | undefined {
  if (!isPlainObject(part)) return undefined;
  const record = part as RawPart;
  const mime = record.mimeType;
  const data = record.data;
  if (typeof mime !== 'string' || !mime.startsWith('image/')) return undefined;
  if (!(data instanceof Uint8Array)) return undefined;
  return {
    type: 'image',
    source: { type: 'base64', media_type: mime, data: Buffer.from(data).toString('base64') },
  };
}

function asText(part: unknown): string | undefined {
  if (typeof part === 'string') return part;
  if (!isPlainObject(part)) return undefined;
  const record = part as RawPart;
  if ('callId' in record || 'mimeType' in record) return undefined;
  if (typeof record.text === 'string') return record.text;
  const value = record.value;
  if (typeof value === 'string') return value;
  if (value !== undefined && !('type' in record)) return safeStringify(value);
  return undefined;
}

function safeStringify(value: unknown): string {
  try {
    return JSON.stringify(value);
  } catch {
    return String(value);
  }
}

function isPlainObject(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null;
}
