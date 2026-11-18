import type { ChatStreamEvent } from '@/lib/api'

/** 错误块隐藏标记。与后端 ChatErrorExplainService.ErrorBlockMarker 保持一致，用于刷新去重 */
export const ERROR_BLOCK_MARKER = '<!--ai-error-->'

/** 从错误事件中取出可展示文案。优先使用后端已本地化的 message，回退原始 error，最后使用调用方兜底文案 */
export function getErrorMessage(
  event: Pick<ChatStreamEvent, 'message' | 'error'>,
  fallback: string,
): string {
  const text = event.message?.trim() || event.error?.trim()
  return text || fallback
}

/**
 * 把错误块追加到已生成正文末尾。
 * 生成中途失败时保留半截回答，错误原因与建议作为独立段落附在后面，而不是覆盖正文。
 * @param content 已生成的正文
 * @param block 错误块（后端生成，已本地化）
 * @returns 追加后的正文；正文为空时直接返回错误块
 */
export function appendErrorBlock(
  content: string | null | undefined,
  block: string | null | undefined,
): string {
  const text = (content ?? '').trimEnd()
  const piece = (block ?? '').trim()
  if (!piece) return text
  // 同一错误可能因重连/重放重复推送，已包含相同错误块时不重复追加
  if (text.includes(piece)) return text
  return text ? `${text}\n\n${piece}` : piece
}
