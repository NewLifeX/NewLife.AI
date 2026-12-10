/**
 * Copilot 消息 → OpenAI Responses API 请求体的转换。
 * 只做结构转换，不依赖 vscode 运行时，便于单元测试。
 *
 * 与 Chat Completions 的差异：
 * - 历史消息放进 input[]，系统提示提升为顶层 instructions；
 * - 工具调用与工具结果是独立的 input item，不再嵌在 assistant 消息里；
 * - 工具定义是扁平结构（type=function + name + parameters）。
 */

export interface ResponsesInputText {
  type: 'input_text';
  text: string;
}

export interface ResponsesInputImage {
  type: 'input_image';
  image_url: string;
}

export type ResponsesMessageContent = ResponsesInputText | ResponsesInputImage;

export interface ResponsesMessageItem {
  type: 'message';
  role: 'user' | 'assistant';
  content: ResponsesMessageContent[];
}

export interface ResponsesFunctionCallItem {
  type: 'function_call';
  call_id: string;
  name: string;
  arguments: string;
}

export interface ResponsesFunctionResultItem {
  type: 'function_call_output';
  call_id: string;
  output: string;
}

export interface ResponsesReasoningItem {
  type: 'reasoning';
  summary: Array<{ type: 'summary_text'; text: string }>;
  content?: Array<{ type: 'reasoning_text'; text: string }>;
}

export type ResponsesInputItem =
  | ResponsesMessageItem
  | ResponsesFunctionCallItem
  | ResponsesFunctionResultItem
  | ResponsesReasoningItem;

export interface ResponsesRequest {
  instructions?: string;
  input: ResponsesInputItem[];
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

/** 整轮转换。系统提示统一进 instructions，工具调用与结果保持配对。 */
export function convertToResponsesInput(
  messages: readonly unknown[],
  reasoningLookup?: (toolCallIds: readonly string[], text: string) => string | undefined
): ResponsesRequest {
  const instructions: string[] = [];
  const input: ResponsesInputItem[] = [];

  for (const raw of messages) {
    if (!raw || typeof raw !== 'object') continue;
    const message = raw as RawMessage;
    const role = normalizeRole(message.role);
    const parts = Array.isArray(message.content) ? message.content : typeof message.content === 'string' ? [message.content] : [];

    const toolCalls: ResponsesFunctionCallItem[] = [];
    const toolResults: ResponsesFunctionResultItem[] = [];
    const contentParts: ResponsesMessageContent[] = [];
    const textPieces: string[] = [];

    for (const part of parts) {
      const toolCall = asFunctionCall(part);
      if (toolCall) {
        toolCalls.push(toolCall);
        continue;
      }
      const toolResult = asFunctionResult(part);
      if (toolResult) {
        toolResults.push(toolResult);
        continue;
      }
      const image = asInputImage(part);
      if (image) {
        contentParts.push(image);
        continue;
      }
      const text = asText(part);
      if (text !== undefined) textPieces.push(text);
    }

    if (textPieces.length > 0) contentParts.unshift({ type: 'input_text', text: textPieces.join('') });

    if (role === 'system') {
      const text = textPieces.join('\n');
      if (text) instructions.push(text);
      continue;
    }

    if (role === 'assistant') {
      const text = textPieces.join('');
      const reasoning = reasoningLookup?.(toolCalls.map((call) => call.call_id), text);
      if (reasoning) input.push({ type: 'reasoning', summary: [], content: [{ type: 'reasoning_text', text: reasoning }] });
      if (contentParts.length > 0) input.push({ type: 'message', role: 'assistant', content: contentParts });
      for (const call of toolCalls) input.push(call);
      continue;
    }

    // 工具结果紧跟 assistant 的 function_call，满足 Responses 的配对校验
    for (const resultItem of toolResults) input.push(resultItem);
    if (contentParts.length > 0) input.push({ type: 'message', role: 'user', content: contentParts });
  }

  return {
    instructions: instructions.length > 0 ? instructions.join('\n\n') : undefined,
    input,
  };
}

/** 转换工具定义：Responses 使用扁平的 function 结构 */
export function convertResponsesTools(
  tools: readonly unknown[] | undefined
): Array<{ type: 'function'; name: string; description: string; parameters: object }> | undefined {
  if (!tools || tools.length === 0) return undefined;
  const converted: Array<{ type: 'function'; name: string; description: string; parameters: object }> = [];
  for (const tool of tools) {
    if (!tool || typeof tool !== 'object') continue;
    const record = tool as Record<string, unknown>;
    const name = typeof record.name === 'string' ? record.name.trim() : '';
    if (!name) continue;
    converted.push({
      type: 'function',
      name,
      description: typeof record.description === 'string' ? record.description : '',
      parameters: isPlainObject(record.inputSchema) ? (record.inputSchema as object) : { type: 'object', properties: {} },
    });
  }
  return converted.length > 0 ? converted : undefined;
}

function normalizeRole(role: number | string | undefined): 'user' | 'assistant' | 'system' {
  if (role === 'system') return 'system';
  if (role === ROLE_ASSISTANT || role === 'assistant') return 'assistant';
  return 'user';
}

function asFunctionCall(part: unknown): ResponsesFunctionCallItem | undefined {
  if (!isPlainObject(part)) return undefined;
  const record = part as RawPart;
  if (typeof record.callId !== 'string' || typeof record.name !== 'string' || !record.callId || !record.name) return undefined;
  return {
    type: 'function_call',
    call_id: record.callId,
    name: record.name,
    arguments: safeStringify(record.input ?? {}),
  };
}

function asFunctionResult(part: unknown): ResponsesFunctionResultItem | undefined {
  if (!isPlainObject(part)) return undefined;
  const record = part as RawPart;
  if (typeof record.callId !== 'string' || !record.callId || !Array.isArray(record.content)) return undefined;
  const pieces: string[] = [];
  for (const item of record.content as unknown[]) {
    const text = asText(item);
    if (text !== undefined) pieces.push(text);
    else {
      const image = asInputImage(item);
      if (image) pieces.push('[image]');
      else if (isPlainObject(item) && 'value' in item) pieces.push(safeStringify((item as RawPart).value));
    }
  }
  return { type: 'function_call_output', call_id: record.callId, output: pieces.join('\n') };
}

function asInputImage(part: unknown): ResponsesInputImage | undefined {
  if (!isPlainObject(part)) return undefined;
  const record = part as RawPart;
  const mime = record.mimeType;
  const data = record.data;
  if (typeof mime !== 'string' || !mime.startsWith('image/')) return undefined;
  if (!(data instanceof Uint8Array)) return undefined;
  return { type: 'input_image', image_url: 'data:' + mime + ';base64,' + Buffer.from(data).toString('base64') };
}

function asText(part: unknown): string | undefined {
  if (typeof part === 'string') return part;
  if (!isPlainObject(part)) return undefined;
  const record = part as RawPart;
  // ToolCallPart / ToolResultPart / DataPart 结构不当作正文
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
