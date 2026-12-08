/**
 * Copilot 消息 → Gemini generateContent 请求体的转换。
 * 只做结构转换，不依赖 vscode 运行时，便于单元测试。
 *
 * 与 OpenAI 的差异：
 * - 角色用 user / model，没有 system 角色，系统提示放 systemInstruction；
 * - 图片是 inlineData + base64；
 * - 工具定义是 tools[].functionDeclarations[]，工具结果用 functionResponse。
 */

export interface GeminiTextPart {
  text: string;
}

export interface GeminiInlineDataPart {
  inlineData: { mimeType: string; data: string };
}

export interface GeminiFunctionCallPart {
  functionCall: { name: string; args: object };
}

export interface GeminiFunctionResponsePart {
  functionResponse: { name: string; response: object };
}

export type GeminiPart = GeminiTextPart | GeminiInlineDataPart | GeminiFunctionCallPart | GeminiFunctionResponsePart;

export interface GeminiContent {
  role: 'user' | 'model';
  parts: GeminiPart[];
}

export interface GeminiFunctionDeclaration {
  name: string;
  description: string;
  parameters: object;
}

export interface GeminiRequest {
  systemInstruction?: { parts: GeminiTextPart[] };
  contents: GeminiContent[];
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

/** 工具结果放在紧随其后的 user 回合里；工具调用 id → 名字由调用历史决定 */
export function convertToGeminiContents(
  messages: readonly unknown[],
  reasoningLookup?: (toolCallIds: readonly string[], text: string) => string | undefined
): GeminiRequest {
  const system: string[] = [];
  const contents: GeminiContent[] = [];
  const callNames = new Map<string, string>();

  for (const raw of messages) {
    if (!raw || typeof raw !== 'object') continue;
    const message = raw as RawMessage;
    const role = normalizeRole(message.role);
    const parts = Array.isArray(message.content) ? message.content : typeof message.content === 'string' ? [message.content] : [];

    const texts: string[] = [];
    const images: GeminiInlineDataPart[] = [];
    const functionCalls: GeminiFunctionCallPart[] = [];
    const functionResponses: GeminiFunctionResponsePart[] = [];
    const callIds: string[] = [];

    for (const part of parts) {
      const call = asFunctionCall(part);
      if (call) {
        functionCalls.push(call.part);
        callIds.push(call.callId);
        callNames.set(call.callId, call.name);
        continue;
      }
      const response = asFunctionResponse(part, callNames);
      if (response) {
        functionResponses.push(response);
        continue;
      }
      const image = asInlineData(part);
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

    const geminiParts: GeminiPart[] = [];
    if (role === 'assistant') {
      const text = texts.join('');
      // Gemini 3 要求回传带回 thoughtSignature 的思考块；我们拿不到签名，
      // 回传无签名思考会被拒绝，因此这里只查一次并明确丢弃（并非漏接参数）。
      if (reasoningLookup?.(callIds, text)) {
        // 保留占位：签名机制接入后在此回传思考 part
      }
      if (text) geminiParts.push({ text });
      geminiParts.push(...images);
      geminiParts.push(...functionCalls);
      if (geminiParts.length > 0) contents.push({ role: 'model', parts: geminiParts });
      continue;
    }

    geminiParts.push(...functionResponses);
    if (texts.length > 0) geminiParts.push({ text: texts.join('') });
    geminiParts.push(...images);
    if (geminiParts.length > 0) contents.push({ role: 'user', parts: geminiParts });
  }

  return {
    systemInstruction: system.length > 0 ? { parts: [{ text: system.join('\n\n') }] } : undefined,
    contents,
  };
}

/** 转换工具定义：Gemini 用 functionDeclarations，parameters 需要 JSON Schema 子集 */
export function convertGeminiTools(
  tools: readonly unknown[] | undefined
): Array<{ functionDeclarations: GeminiFunctionDeclaration[] }> | undefined {
  if (!tools || tools.length === 0) return undefined;
  const declarations: GeminiFunctionDeclaration[] = [];
  for (const tool of tools) {
    if (!tool || typeof tool !== 'object') continue;
    const record = tool as Record<string, unknown>;
    const name = typeof record.name === 'string' ? record.name.trim() : '';
    if (!name) continue;
    declarations.push({
      name,
      description: typeof record.description === 'string' ? record.description : '',
      parameters: sanitizeSchema(isPlainObject(record.inputSchema) ? (record.inputSchema as object) : { type: 'object', properties: {} }),
    });
  }
  return declarations.length > 0 ? [{ functionDeclarations: declarations }] : undefined;
}

/** Gemini 不接受 additionalProperties 等 OpenAPI 之外的键，逐层剔除 */
export function sanitizeSchema(schema: unknown): object {
  if (!isPlainObject(schema)) return { type: 'object', properties: {} };
  const result: Record<string, unknown> = {};
  for (const [key, value] of Object.entries(schema)) {
    if (GEMINI_UNSUPPORTED_KEYS.has(key)) continue;
    if (key === 'properties' && isPlainObject(value)) {
      result.properties = Object.fromEntries(Object.entries(value).map(([name, sub]) => [name, sanitizeSchema(sub)]));
      continue;
    }
    if (key === 'items') {
      result.items = sanitizeSchema(value);
      continue;
    }
    // oneOf/anyOf/allOf 在 OpenAPI 子集里不被接受；取第一个分支近似表达，保持工具可调用
    if (key === 'allOf' || key === 'anyOf' || key === 'oneOf') {
      const first = Array.isArray(value) ? value[0] : undefined;
      if (isPlainObject(first)) Object.assign(result, sanitizeSchema(first));
      continue;
    }
    result[key] = value;
  }
  return result;
}

/**
 * Gemini 的 parameters 只接受 OpenAPI 子集。
 * additionalProperties 与 $schema 会被直接拒绝；default/example/const 等注解不保证被接受，一并去掉。
 */
const GEMINI_UNSUPPORTED_KEYS = new Set([
  'additionalProperties',
  '$schema',
  'default',
  'examples',
  'const',
  'nullable',
  'deprecated',
  'readOnly',
  'writeOnly',
  '$defs',
  'definitions',
  'patternProperties',
  'if',
  'then',
  'else',
  'not',
]);

function normalizeRole(role: number | string | undefined): 'user' | 'assistant' | 'system' {
  if (role === 'system') return 'system';
  if (role === ROLE_ASSISTANT || role === 'assistant') return 'assistant';
  return 'user';
}

function asFunctionCall(part: unknown): { callId: string; name: string; part: GeminiFunctionCallPart } | undefined {
  if (!isPlainObject(part)) return undefined;
  const record = part as RawPart;
  if (typeof record.callId !== 'string' || typeof record.name !== 'string' || !record.callId || !record.name) return undefined;
  return {
    callId: record.callId,
    name: record.name,
    part: { functionCall: { name: record.name, args: isPlainObject(record.input) ? (record.input as object) : {} } },
  };
}

function asFunctionResponse(part: unknown, callNames: Map<string, string>): GeminiFunctionResponsePart | undefined {
  if (!isPlainObject(part)) return undefined;
  const record = part as RawPart;
  if (typeof record.callId !== 'string' || !record.callId || !Array.isArray(record.content)) return undefined;
  const pieces: string[] = [];
  for (const item of record.content as unknown[]) {
    const text = asText(item);
    if (text !== undefined) pieces.push(text);
    else if (asInlineData(item)) pieces.push('[image]');
    else if (isPlainObject(item) && 'value' in item) pieces.push(safeStringify((item as RawPart).value));
  }
  // 名字取不到时用 callId 兜底，保证结构合法
  const name = callNames.get(record.callId) ?? record.callId;
  return { functionResponse: { name, response: { content: pieces.join('\n') } } };
}

function asInlineData(part: unknown): GeminiInlineDataPart | undefined {
  if (!isPlainObject(part)) return undefined;
  const record = part as RawPart;
  const mime = record.mimeType;
  const data = record.data;
  if (typeof mime !== 'string' || !mime.startsWith('image/')) return undefined;
  if (!(data instanceof Uint8Array)) return undefined;
  return { inlineData: { mimeType: mime, data: Buffer.from(data).toString('base64') } };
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
