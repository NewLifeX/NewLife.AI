/**
 * Copilot 消息 → OpenAI 兼容消息的转换。
 * 只做结构转换，不依赖 vscode 运行时，便于单元测试。
 */

export interface OpenAITextPart {
  type: 'text';
  text: string;
}

export interface OpenAIImagePart {
  type: 'image_url';
  image_url: { url: string };
}

export type OpenAIContentPart = OpenAITextPart | OpenAIImagePart;

export interface OpenAIToolCall {
  id: string;
  type: 'function';
  function: { name: string; arguments: string };
}

export type OpenAIRole = 'system' | 'user' | 'assistant' | 'tool';

export interface OpenAIMessage {
  role: OpenAIRole;
  content: string | OpenAIContentPart[] | null;
  tool_calls?: OpenAIToolCall[];
  tool_call_id?: string;
  name?: string;
}

export interface OpenAITool {
  type: 'function';
  function: { name: string; description: string; parameters: object };
}

interface RawMessage {
  role?: number | string;
  content?: ReadonlyArray<unknown> | string;
  name?: string;
}

const ROLE_USER = 1;
const ROLE_ASSISTANT = 2;

/**
 * 整轮转换 VS Code 提供的全部消息。
 *
 * 硬规则：
 * 1. assistant 的 tool_calls 必须紧跟同 id 的 tool 消息；
 * 2. 不假定历史是完整原始对话，宿主可能已裁剪；
 * 3. 无法识别的片段忽略，但工具调用与图片必须保留。
 */
export function convertMessages(messages: readonly unknown[]): OpenAIMessage[] {
  const result: OpenAIMessage[] = [];

  for (const raw of messages) {
    if (!raw || typeof raw !== 'object') continue;
    const message = raw as RawMessage;
    const role = normalizeRole(message.role);
    const parts = Array.isArray(message.content) ? message.content : typeof message.content === 'string' ? [message.content] : [];

    const toolCalls: OpenAIToolCall[] = [];
    const toolResults: Array<{ callId: string; text: string; images: OpenAIImagePart[] }> = [];
    const contentParts: OpenAIContentPart[] = [];
    const textPieces: string[] = [];

    for (const part of parts) {
      const toolCall = asToolCall(part);
      if (toolCall) {
        toolCalls.push(toolCall);
        continue;
      }
      const toolResult = asToolResult(part);
      if (toolResult) {
        toolResults.push(toolResult);
        continue;
      }
      const image = asImagePart(part);
      if (image) {
        contentParts.push(image);
        continue;
      }
      const text = asText(part);
      if (text !== undefined) {
        textPieces.push(text);
        continue;
      }
    }

    if (textPieces.length > 0) contentParts.unshift({ type: 'text', text: textPieces.join('') });

    // 工具结果优先成为独立 tool 消息，保证与 assistant.tool_calls 成对
    for (const toolResult of toolResults) {
      result.push({
        role: 'tool',
        tool_call_id: toolResult.callId,
        content: toolResult.text,
      });
      // OpenAI 的 tool 消息只接受文本；图片补在下一条 user 消息里，避免丢图
      contentParts.push(...toolResult.images);
    }

    if (role === 'assistant') {
      if (contentParts.length === 0 && toolCalls.length === 0) continue;
      const assistant: OpenAIMessage = {
        role: 'assistant',
        content: toOpenAIContent(contentParts),
      };
      if (toolCalls.length > 0) assistant.tool_calls = toolCalls;
      result.push(assistant);
      continue;
    }

    if (contentParts.length === 0) continue;
    const user: OpenAIMessage = { role: 'user', content: toOpenAIContent(contentParts) };
    if (message.name) user.name = message.name;
    result.push(user);
  }

  return result;
}

/** 转换工具定义 */
export function convertTools(tools: readonly unknown[] | undefined): OpenAITool[] | undefined {
  if (!tools || tools.length === 0) return undefined;
  const converted: OpenAITool[] = [];
  for (const tool of tools) {
    if (!tool || typeof tool !== 'object') continue;
    const record = tool as Record<string, unknown>;
    const name = typeof record.name === 'string' ? record.name.trim() : '';
    if (!name) continue;
    converted.push({
      type: 'function',
      function: {
        name,
        description: typeof record.description === 'string' ? record.description : '',
        parameters: isPlainObject(record.inputSchema) ? (record.inputSchema as object) : { type: 'object', properties: {} },
      },
    });
  }
  return converted.length > 0 ? converted : undefined;
}

function normalizeRole(role: number | string | undefined): 'user' | 'assistant' {
  if (role === ROLE_ASSISTANT || role === 'assistant') return 'assistant';
  return 'user';
}

function toOpenAIContent(parts: OpenAIContentPart[]): string | OpenAIContentPart[] | null {
  if (parts.length === 0) return null;
  if (parts.length === 1 && parts[0].type === 'text') return parts[0].text;
  return parts;
}

function asToolCall(part: unknown): OpenAIToolCall | undefined {
  if (!isPlainObject(part)) return undefined;
  const callId = (part as Record<string, unknown>).callId;
  const name = (part as Record<string, unknown>).name;
  if (typeof callId !== 'string' || typeof name !== 'string' || !callId || !name) return undefined;
  const input = (part as Record<string, unknown>).input;
  return {
    id: callId,
    type: 'function',
    function: { name, arguments: safeStringify(input ?? {}) },
  };
}

function asToolResult(part: unknown): { callId: string; text: string; images: OpenAIImagePart[] } | undefined {
  if (!isPlainObject(part)) return undefined;
  const callId = (part as Record<string, unknown>).callId;
  const content = (part as Record<string, unknown>).content;
  if (typeof callId !== 'string' || !callId || !Array.isArray(content)) return undefined;
  const pieces: string[] = [];
  const images: OpenAIImagePart[] = [];
  for (const item of content) {
    const text = asText(item);
    if (text !== undefined) pieces.push(text);
    else {
      const image = asImagePart(item);
      if (image) {
        pieces.push('[image]');
        images.push(image);
      } else if (isPlainObject(item) && 'value' in item) {
        pieces.push(safeStringify((item as Record<string, unknown>).value));
      }
    }
  }
  return { callId, text: pieces.join('\n'), images };
}

function asImagePart(part: unknown): OpenAIImagePart | undefined {
  if (!isPlainObject(part)) return undefined;
  const record = part as Record<string, unknown>;
  const mime = record.mimeType;
  const data = record.data;
  if (typeof mime !== 'string' || !mime.startsWith('image/')) return undefined;
  if (!(data instanceof Uint8Array)) return undefined;
  return {
    type: 'image_url',
    image_url: { url: `data:${mime};base64,${Buffer.from(data).toString('base64')}` },
  };
}

function asText(part: unknown): string | undefined {
  if (typeof part === 'string') return part;
  if (!isPlainObject(part)) return undefined;
  const record = part as Record<string, unknown>;
  // ToolCallPart / ToolResultPart / DataPart 都带自己的结构，避免误判
  if ('callId' in record || 'mimeType' in record) return undefined;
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
