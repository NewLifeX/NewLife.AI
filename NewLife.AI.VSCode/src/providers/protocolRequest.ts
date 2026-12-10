import * as vscode from 'vscode';
import type { ResolvedModel } from './merge';
import type { RequestProtocol } from './openai-compatible/client';
import { convertMessages, convertTools, attachReasoningContent, type ReasoningStore } from './openai-compatible/messages';
import { chatEndpoint } from './endpoints';
import { convertAnthropicTools, convertToAnthropicMessages } from './anthropic/messages';
import { convertGeminiTools, convertToGeminiContents } from './gemini/messages';
import { convertResponsesTools, convertToResponsesInput } from './responses/messages';

export interface RequestBuildInput {
  protocol: RequestProtocol;
  model: ResolvedModel;
  messages: readonly vscode.LanguageModelChatRequestMessage[];
  tools: readonly unknown[] | undefined;
  toolMode: vscode.LanguageModelChatToolMode;
  /** 带工具请求的历史思考回填（DeepSeek 等） */
  reasoning: ReasoningStore;
  /** 是否回填 reasoning_content / 思考块 */
  attachReasoning: boolean;
  /** 思考档位（仅 DeepSeek）；none 表示关闭 */
  reasoningEffort?: string;
}

export interface BuildRequestResult {
  body: Record<string, unknown>;
  /** 对话端点路径；Gemini 含模型 id */
  chatPath: string;
  /** Chat 协议的转换结果，token 估算与思考参数都依赖它 */
  chatMessages: ReturnType<typeof convertMessages>;
  /** 声明的函数工具名 */
  toolNames: string[];
}

/** 请求构造结果，供服务商层记录日志与统计 */
export type RequestBuildResult = BuildRequestResult;

/**
 * 按协议构造请求体。
 * 各协议共用同一份 Copilot 消息历史，只是结构与系统提示位置不同。
 */
export function buildProtocolRequest(input: RequestBuildInput): RequestBuildResult {
  const { protocol, model, messages, tools, toolMode, reasoning, attachReasoning, reasoningEffort } = input;
  const useTools = tools && tools.length > 0 && model.capabilities.toolCalling ? tools : undefined;
  const chatMessages = convertMessages(messages);
  if (attachReasoning && useTools) attachReasoningContent(chatMessages, reasoning);
  // DeepSeek 工具请求按官方要求关闭思考；非 DeepSeek 传 undefined，不写任何思考字段
  const thinking = toolMode === vscode.LanguageModelChatToolMode.Required && useTools ? undefined : reasoningEffort;
  if (protocol === 'responses') {
    const converted = convertToResponsesInput(messages, (ids, text) => reasoning.find(ids, text));
    const body: Record<string, unknown> = {
      model: model.id,
      input: converted.input,
      stream: true,
      max_output_tokens: Math.max(1, model.maxOutputTokens),
    };
    if (converted.instructions) body.instructions = converted.instructions;
    // Responses 的思考强度是顶层 reasoning_effort
    if (thinking) body.reasoning_effort = thinking;
    const convertedTools = convertResponsesTools(useTools);
    if (convertedTools) {
      body.tools = convertedTools;
      body.tool_choice = toolMode === vscode.LanguageModelChatToolMode.Required ? 'required' : 'auto';
    }
    return { body, chatPath: chatEndpoint(protocol, model.id), chatMessages, toolNames: namesOf(convertedTools) };
  }

  if (protocol === 'anthropic') {
    const converted = convertToAnthropicMessages(messages, (ids, text) => reasoning.find(ids, text));
    const body: Record<string, unknown> = {
      model: model.id,
      messages: converted.messages,
      max_tokens: Math.max(1, model.maxOutputTokens),
      stream: true,
    };
    if (converted.system) body.system = converted.system;
    // Anthropic 的思考强度在顶层 thinking.budget_tokens，且必须小于 max_tokens
    if (thinking) {
      const maxTokens = Math.max(1, model.maxOutputTokens);
      const budget = Math.min(ANTHROPIC_THINKING_BUDGET[thinking] ?? 4096, Math.max(1024, maxTokens - 1024));
      body.thinking = { type: 'enabled', budget_tokens: Math.min(budget, Math.max(1, maxTokens - 1)) };
    }
    const convertedTools = convertAnthropicTools(useTools);
    // Anthropic 没有 required 模式：保持自动，模型仍会按需调用工具
    if (convertedTools) body.tools = convertedTools;
    return { body, chatPath: chatEndpoint(protocol, model.id), chatMessages, toolNames: namesOf(convertedTools) };
  }

  if (protocol === 'gemini') {
    const converted = convertToGeminiContents(messages, (ids, text) => reasoning.find(ids, text));
    // 显式给出输出上限，否则 Gemini 默认按模型上限生成，长回答容易撞到配额
    const body: Record<string, unknown> = {
      contents: converted.contents,
      generationConfig: { maxOutputTokens: Math.max(1, model.maxOutputTokens) },
    };
    if (thinking) {
      const budget = GEMINI_THINKING_BUDGET[thinking] ?? -1;
      (body.generationConfig as Record<string, unknown>).thinkingConfig = {
        includeThoughts: true,
        // Gemini 要求思考预算小于输出上限；放不下时压到 1/4，-1（模型自定）原样保留
        thinkingBudget: budget < 0 ? budget : Math.min(budget, Math.max(256, Math.floor(model.maxOutputTokens / 4))),
      };
    }
    if (converted.systemInstruction) body.systemInstruction = converted.systemInstruction;
    const convertedTools = convertGeminiTools(useTools);
    if (convertedTools) body.tools = convertedTools;
    return { body, chatPath: chatEndpoint(protocol, model.id), chatMessages, toolNames: namesOf(convertedTools) };
  }

  const convertedTools = convertTools(useTools);
  const body: Record<string, unknown> = { model: model.id, messages: chatMessages, stream: true };
  if (thinking) body.reasoning_effort = thinking;
  if (convertedTools) {
    body.tools = convertedTools;
    body.tool_choice = toolMode === vscode.LanguageModelChatToolMode.Required ? 'required' : 'auto';
  }
  return { body, chatPath: chatEndpoint(protocol, model.id), chatMessages, toolNames: namesOf(convertedTools) };
}

/** 思考档位到 Anthropic thinking 预算的映射；官方要求 budget_tokens < max_tokens */
const ANTHROPIC_THINKING_BUDGET: Record<string, number> = { low: 2048, high: 8192, max: 16384 };

/** 思考档位到 Gemini thinkingBudget 的映射；-1 表示交给模型自行决定 */
const GEMINI_THINKING_BUDGET: Record<string, number> = { low: 2048, high: 8192, max: -1 };

function namesOf(tools: readonly unknown[] | undefined): string[] {
  if (!tools) return [];
  const names: string[] = [];
  for (const tool of tools) {
    if (!tool || typeof tool !== 'object') continue;
    const record = tool as Record<string, unknown>;
    // Chat / Responses / Anthropic 是扁平 name，Gemini 包在 functionDeclarations 里
    if (typeof record.name === 'string' && record.name) names.push(record.name);
    else if (Array.isArray(record.functionDeclarations)) {
      for (const declaration of record.functionDeclarations as unknown[]) {
        const name = (declaration as Record<string, unknown> | null)?.name;
        if (typeof name === 'string' && name) names.push(name);
      }
    }
    const fn = record.function;
    if (fn && typeof fn === 'object' && typeof (fn as Record<string, unknown>).name === 'string') {
      names.push((fn as Record<string, unknown>).name as string);
    }
  }
  return names;
}
