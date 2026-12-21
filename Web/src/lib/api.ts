import type { Conversation, Message, UserSettings, ModelInfo } from '@/types'
import i18n from '@/i18n'
import { showToast } from '@/stores/toastStore'

const BASE_URL = import.meta.env.VITE_API_BASE_URL || ''

const SSE_MAX_RETRIES = 3

const DRAFT_KEY = 'chat.draft'

/** 跳转登录前保存当前输入框内容到 sessionStorage，避免用户已输入内容因整页跳转而丢失。
 *  背景：Cookie 认证模式下，token 过期后 API 返回 401，
 *  整页跳转 SSO 会导致 React 状态全部丢失。 */
function saveDraftBeforeRedirect() {
  try {
    const textarea = document.querySelector('textarea') as HTMLTextAreaElement | null
    const text = textarea?.value?.trim()
    if (text) {
      sessionStorage.setItem(DRAFT_KEY, JSON.stringify({ text, timestamp: Date.now() }))
    }
  } catch { /* 静默忽略 */ }
}

/** 是否正在跳转登录，防止多次重定向 */
let isRedirectingToLogin = false

/** 未登录时跳转到登录页，登录页除外；登录完成后跳回当前地址 */
function redirectToLogin() {
  if (isRedirectingToLogin) return
  if (window.location.pathname.toLowerCase().startsWith('/admin/')) return
  isRedirectingToLogin = true
  saveDraftBeforeRedirect()
  const returnUrl = encodeURIComponent(window.location.href)
  window.location.href = `/Admin/User/Login?r=${returnUrl}`
}

async function fetchSSE(
  url: string,
  init: RequestInit,
  onEvent: (event: ChatStreamEvent) => void,
): Promise<void> {
  let lastError: Error | undefined
  for (let attempt = 0; attempt <= SSE_MAX_RETRIES; attempt++) {
    if (attempt > 0) {
      const delay = Math.min(1000 * Math.pow(2, attempt - 1), 4000) + Math.random() * 500
      await new Promise((r) => setTimeout(r, delay))
      if (init.signal?.aborted) throw new DOMException('Aborted', 'AbortError')
    }
    let streamStarted = false
    try {
      const res = await fetch(url, init)
      if (!res.ok) {
        if (res.status === 401) redirectToLogin()
        if (res.status === 403) {
          try {
            const body = await res.clone().json()
            if (body?.code === 'CHAT_FORBIDDEN') {
              showToast('warning', body.message ?? i18n.t('errors.forbiddenChat'))
            } else {
              showToast('warning', i18n.t('errors.forbiddenResource'))
            }
          } catch {
            showToast('warning', i18n.t('errors.forbiddenResource'))
          }
          throw new DOMException('Forbidden', 'AbortError')
        }
        if (res.status === 429) {
          try {
            const body = await res.clone().json()
            if (body?.code === 'QUOTA_EXCEEDED') {
              showToast('error', body.message ?? i18n.t('errors.quotaExceeded'))
            } else {
              showToast('error', i18n.t('errors.rateLimited'))
            }
          } catch {
            showToast('error', i18n.t('errors.rateLimited'))
          }
          throw new DOMException('Rate limited', 'AbortError')
        }
        throw new Error(`SSE ${res.status}: ${res.statusText}`)
      }
      const reader = res.body?.getReader()
      if (!reader) throw new Error('No response body')
      streamStarted = true
      const decoder = new TextDecoder()
      let buffer = ''
      while (true) {
        const { done, value } = await reader.read()
        if (done) break
        buffer += decoder.decode(value, { stream: true })
        const lines = buffer.split('\n')
        buffer = lines.pop() ?? ''
        for (const line of lines) {
          if (!line.startsWith('data: ')) continue
          const json = line.slice(6).trim()
          if (!json) continue
          try {
            const event = JSON.parse(json) as ChatStreamEvent
            onEvent(event)
          } catch { /* skip malformed lines */ }
        }
      }
      return
    } catch (err) {
      if (err instanceof DOMException && err.name === 'AbortError') throw err
      // 流已开始读取后中断不再重试，避免非幂等操作产生重复数据
      if (streamStarted) throw err instanceof Error ? err : new Error(String(err))
      lastError = err instanceof Error ? err : new Error(String(err))
      if (attempt === SSE_MAX_RETRIES) {
        // 最终重试仍失败，弹出友好提示
        if (lastError.message.includes('Failed to fetch') || lastError.message === 'Network error: server unreachable') {
          showToast('error', i18n.t('errors.networkUnreachable'))
        } else {
          showToast('error', i18n.t('errors.requestFailed', { message: lastError.message }))
        }
        throw lastError
      }
    }
  }
}

async function request<T>(path: string, options?: RequestInit): Promise<T> {
  let res: Response
  try {
    // FormData 时不设置 Content-Type，让浏览器自动加 multipart boundary
    const isFormData = options?.body instanceof FormData
    res = await fetch(`${BASE_URL}${path}`, {
      ...options,
      headers: isFormData
        ? { ...(options?.headers as Record<string, string>) }
        : {
            'Content-Type': 'application/json',
            ...options?.headers,
          },
    })
  } catch {
    // 网络不通 / DNS 解析失败 / 后端未启动
    showToast('error', i18n.t('errors.networkUnreachable'))
    throw new Error('Network error: server unreachable')
  }
  if (!res.ok) {
    if (res.status === 404) {
      showToast('error', i18n.t('errors.notFound', { path }))
    } else if (res.status === 401) {
      redirectToLogin()
    } else if (res.status === 403) {
      try {
        const body = await res.clone().json()
        if (body?.code === 'CHAT_FORBIDDEN') {
          showToast('warning', body.message ?? i18n.t('errors.forbiddenChat'))
        } else {
          showToast('warning', i18n.t('errors.forbiddenResource'))
        }
      } catch {
        showToast('warning', i18n.t('errors.forbiddenResource'))
      }
    } else if (res.status === 429) {
      try {
        const body = await res.clone().json()
        if (body?.code === 'QUOTA_EXCEEDED') {
          showToast('error', body.message ?? i18n.t('errors.quotaExceeded'))
        } else {
          showToast('error', i18n.t('errors.rateLimited'))
        }
      } catch {
        showToast('error', i18n.t('errors.rateLimited'))
      }
    } else if (res.status === 400) {
      try {
        const body = await res.clone().json()
        const msg = typeof body === 'string' ? body : (body?.message || body?.title || '')
        showToast('error', msg || i18n.t('errors.badRequest'))
      } catch {
        showToast('error', i18n.t('errors.badRequest'))
      }
    } else if (res.status >= 500) {
      showToast('error', i18n.t('errors.serverError', { status: res.status }))
    } else {
      showToast('error', i18n.t('errors.requestFailedStatus', { status: res.status, statusText: res.statusText }))
    }
    throw new Error(`API ${res.status}: ${res.statusText}`)
  }
  // 204 No Content 或 202 Accepted 可能没有响应体，直接跳过 JSON 解析
  const contentType = res.headers.get('Content-Type') ?? ''
  if (res.status === 204 || (!contentType.includes('json') && !contentType.includes('text/plain'))) {
    return undefined as T
  }
  return res.json() as Promise<T>
}

// ── Conversations ──

interface PagedResult<T> {
  items: T[]
  total: number
  page: number
  pageSize: number
}

interface ConversationDto {
  id: string
  title: string
  modelId: number
  lastMessageTime: string
  isPinned: boolean
  icon?: string
  iconColor?: string
}

function toConversation(dto: ConversationDto): Conversation {
  return {
    id: dto.id,
    title: dto.title,
    modelId: dto.modelId,
    isPinned: dto.isPinned,
    icon: dto.icon,
    iconColor: dto.iconColor,
    updatedAt: dto.lastMessageTime,
  }
}

export async function fetchConversations(page = 1, pageSize = 50, keyword?: string): Promise<Conversation[]> {
  const params = new URLSearchParams({ pageIndex: String(page), pageSize: String(pageSize) })
  if (keyword?.trim()) params.set('keyword', keyword.trim())
  const result = await request<PagedResult<ConversationDto>>(
    `/api/conversations?${params}`,
  )
  return result.items.map(toConversation)
}

/** 消息搜索结果 */
export interface MessageSearchResult {
  id: string
  conversationId: string
  conversationTitle: string
  role: string
  content: string
  createTime: string
}

/** 全文搜索消息内容 */
export async function searchMessages(keyword: string, page = 1, pageSize = 20): Promise<PagedResult<MessageSearchResult>> {
  const params = new URLSearchParams({ keyword, pageIndex: String(page), pageSize: String(pageSize) })
  return request<PagedResult<MessageSearchResult>>(`/api/messages/search?${params}`)
}

export async function createConversation(title?: string, modelId?: number): Promise<Conversation> {
  const dto = await request<ConversationDto>('/api/conversations', {
    method: 'POST',
    body: JSON.stringify({ title, modelId }),
  })
  return toConversation(dto)
}

export async function updateConversation(
  id: string,
  data: { title?: string; modelId?: number },
): Promise<Conversation> {
  const dto = await request<ConversationDto>(`/api/conversations/${id}`, {
    method: 'PUT',
    body: JSON.stringify(data),
  })
  return toConversation(dto)
}

export async function deleteConversation(id: string): Promise<void> {
  await request<boolean>(`/api/conversations/${id}`, { method: 'DELETE' })
}

/** 若会话无消息则删除（服务端权威判断），返回是否实际删除 */
export async function deleteConversationIfEmpty(id: string): Promise<boolean> {
  try {
    await request<void>(`/api/conversations/${id}/if-empty`, { method: 'DELETE' })
    return true
  } catch {
    return false
  }
}

export async function pinConversation(id: string, isPinned: boolean): Promise<void> {
  await request<boolean>(`/api/conversations/${id}/pin?isPinned=${isPinned}`, {
    method: 'PATCH',
  })
}

// ── Messages ──

interface MessageDto {
  id: string
  conversationId: string
  role: string
  content: string
  thinkingMode: number
  createTime: string
  status?: number
  thinkingContent?: string
  attachments?: string
  toolCalls?: Array<{
    id: string
    name: string
    status: number
    arguments?: string
    result?: string
  }>
  inputTokens?: number
  outputTokens?: number
  totalTokens?: number
  feedbackType?: number
  modelName?: string
}

function toMessage(dto: MessageDto): Message {
  const statusMap: Record<number, Message['status']> = { 0: 'streaming', 1: 'done', 2: 'error' }
  const toolStatusMap: Record<number, 'calling' | 'done' | 'error'> = {
    0: 'calling',
    1: 'done',
    2: 'error',
  }
  return {
    id: dto.id,
    conversationId: dto.conversationId,
    role: dto.role as Message['role'],
    content: dto.content,
    createdAt: dto.createTime,
    status: statusMap[dto.status ?? 1] ?? 'done',
    thinkingContent: dto.thinkingContent,
    toolCalls: dto.toolCalls?.map((tc) => ({
      id: tc.id,
      name: tc.name,
      status: toolStatusMap[tc.status] ?? 'done',
      arguments: tc.arguments,
      result: tc.result,
    })),
    usage: dto.totalTokens ? {
      inputTokens: dto.inputTokens,
      outputTokens: dto.outputTokens,
      totalTokens: dto.totalTokens,
    } : undefined,
    feedbackType: dto.feedbackType,
    attachments: dto.attachments,
    model: dto.modelName,
  }
}

export async function fetchMessages(conversationId: string): Promise<Message[]> {
  const dtos = await request<MessageDto[]>(`/api/conversations/${conversationId}/messages`)
  return dtos.map(toMessage)
}

// ── SSE Streaming ──

export interface ChatStreamEvent {
  type: 'message_start' | 'thinking_delta' | 'thinking_done' | 'content_delta' | 'tool_call_start' | 'tool_call_done' | 'tool_call_error' | 'message_done' | 'error'
  messageId?: string
  model?: string
  content?: string
  thinkingTime?: number
  toolCallId?: string
  name?: string
  arguments?: string
  result?: string
  error?: string
  code?: string
  message?: string
  /** 是否值得重试。false 表示重试无法解决，需要更换模型/密钥或调整输入 */
  retryable?: boolean
  usage?: {
    inputTokens?: number
    outputTokens?: number
    totalTokens?: number
  }
  title?: string
  /** 完成原因。message_done 时携带，refusal 表示被内容安全策略拒答 */
  finishReason?: string
}

export async function streamMessage(
  conversationId: string,
  content: string,
  thinkingMode: number,
  onEvent: (event: ChatStreamEvent) => void,
  signal?: AbortSignal,
  attachmentIds?: string[],
  modelId?: number,
): Promise<void> {
  await fetchSSE(
    `${BASE_URL}/api/conversations/${conversationId}/messages`,
    {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({
        content,
        thinkingMode,
        modelId: modelId || undefined,
        attachmentIds: attachmentIds?.length ? attachmentIds : undefined,
      }),
      signal,
    },
    onEvent,
  )
}

// ── Messages Actions ──

export async function editMessage(id: string, content: string): Promise<Message> {
  const dto = await request<MessageDto>(`/api/messages/${id}`, {
    method: 'PUT',
    body: JSON.stringify({ content }),
  })
  return toMessage(dto)
}

export async function streamRegenerate(
  messageId: string,
  onEvent: (event: ChatStreamEvent) => void,
  signal?: AbortSignal,
): Promise<void> {
  await fetchSSE(
    `${BASE_URL}/api/messages/${messageId}/regenerate/stream`,
    { method: 'POST', signal },
    onEvent,
  )
}

export async function streamEditAndResend(
  messageId: string,
  content: string,
  onEvent: (event: ChatStreamEvent) => void,
  signal?: AbortSignal,
): Promise<void> {
  await fetchSSE(
    `${BASE_URL}/api/messages/${messageId}/edit-and-resend`,
    {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ content }),
      signal,
    },
    onEvent,
  )
}

export async function stopGeneration(id: string): Promise<void> {
  await request<void>(`/api/messages/${id}/stop`, { method: 'POST' })
}

export async function deleteMessage(id: string): Promise<void> {
  await request<void>(`/api/messages/${id}`, { method: 'DELETE' })
}

// ── Feedback ──

export async function submitFeedback(
  messageId: string,
  type: 'like' | 'dislike',
  reason?: string,
): Promise<void> {
  await request<void>(`/api/messages/${messageId}/feedback`, {
    method: 'POST',
    body: JSON.stringify({ type: type === 'like' ? 1 : 2, reason }),
  })
}

export async function deleteFeedback(messageId: string): Promise<void> {
  await request<void>(`/api/messages/${messageId}/feedback`, { method: 'DELETE' })
}

// ── Models ──

interface ModelInfoDto {
  id: number
  code: string
  name: string
  provider?: string
  supportThinking: boolean
  supportFunction: boolean
  supportVision: boolean
  supportAudio: boolean
  supportSpeech: boolean
  supportImage: boolean
  supportVideo: boolean
  contextLength: number
}

export async function fetchModels(): Promise<ModelInfo[]> {
  const dtos = await request<ModelInfoDto[]>('/api/models')
  return dtos.map((d) => ({
    id: d.id,
    code: d.code,
    name: d.name,
    provider: d.provider || undefined,
    supportThinking: d.supportThinking,
    supportFunction: d.supportFunction,
    supportVision: d.supportVision,
    supportAudio: d.supportAudio,
    supportSpeech: d.supportSpeech,
    supportImage: d.supportImage,
    supportVideo: d.supportVideo,
    contextLength: d.contextLength || undefined,
  }))
}

// ── User Settings ──

interface UserSettingsDto {
  language: string
  theme: string
  fontSize: number
  sendShortcut: string
  defaultModel: number
  defaultThinkingMode: number
  contextRounds: number
  nickname: string
  userBackground: string
  responseStyle: number
  systemPrompt: string
  allowTraining: boolean
  mcpEnabled: boolean
  showToolCalls: boolean
  streamingSpeed: number
  contentWidth: number
  thinkingLayout?: number
  enableLearning: boolean
}

function toUserSettings(dto: UserSettingsDto): UserSettings {
  return {
    theme: dto.theme as UserSettings['theme'],
    language: dto.language,
    fontSize: dto.fontSize,
    sendShortcut: dto.sendShortcut as UserSettings['sendShortcut'],
    defaultModel: dto.defaultModel,
    defaultThinkingMode: dto.defaultThinkingMode,
    contextRounds: dto.contextRounds,
    nickname: dto.nickname ?? '',
    userBackground: dto.userBackground ?? '',
    responseStyle: dto.responseStyle ?? 0,
    systemPrompt: dto.systemPrompt,
    mcpEnabled: dto.mcpEnabled,
    showToolCalls: dto.showToolCalls ?? false,
    allowTraining: dto.allowTraining,
    contentWidth: dto.contentWidth || 960,
    thinkingLayout: dto.thinkingLayout ?? 0,
    enableLearning: dto.enableLearning ?? true,
  }
}

export async function fetchUserSettings(): Promise<UserSettings> {
  const dto = await request<UserSettingsDto>('/api/user/settings')
  return toUserSettings(dto)
}

export async function saveUserSettings(settings: UserSettings): Promise<UserSettings> {
  const dto = await request<UserSettingsDto>('/api/user/settings', {
    method: 'PUT',
    body: JSON.stringify({
      language: settings.language,
      theme: settings.theme,
      fontSize: settings.fontSize,
      sendShortcut: settings.sendShortcut ?? 'Enter',
      defaultModel: settings.defaultModel ?? 0,
      defaultThinkingMode: settings.defaultThinkingMode ?? 0,
      contextRounds: settings.contextRounds ?? 20,
      nickname: settings.nickname ?? '',
      userBackground: settings.userBackground ?? '',
      responseStyle: settings.responseStyle ?? 0,
      systemPrompt: settings.systemPrompt ?? '',
      allowTraining: settings.allowTraining ?? false,
      mcpEnabled: settings.mcpEnabled,
      showToolCalls: settings.showToolCalls ?? false,
      contentWidth: settings.contentWidth ?? 960,
      thinkingLayout: settings.thinkingLayout ?? 0,
      enableLearning: settings.enableLearning ?? true,
    }),
  })
  return toUserSettings(dto)
}

// ── Share ──

export async function createShareLink(
  conversationId: string,
  expireMinutes?: number,
): Promise<{ url: string; createTime: string; expireTime?: string }> {
  return request(`/api/conversations/${conversationId}/share`, {
    method: 'POST',
    body: JSON.stringify({ expireMinutes }),
  })
}

export async function revokeShareLink(token: string): Promise<void> {
  await request<boolean>(`/api/share/${token}`, { method: 'DELETE' })
}

export interface SharedConversationContent {
  conversationId: string
  messages: Array<{
    id: string
    conversationId: string
    role: 'user' | 'assistant'
    content: string
    createdAt: string
    modelName?: string
    usage?: { inputTokens?: number; outputTokens?: number; totalTokens?: number }
  }>
  createTime: string
  expireTime?: string
  anchorMessageId?: string
  snapshotTitle?: string
  creatorName?: string
  siteTitle?: string
}

export async function fetchSharedConversation(token: string): Promise<SharedConversationContent | null> {
  try {
    return await request<SharedConversationContent>(`/api/share/${token}`)
  } catch {
    return null
  }
}

// ── Attachments ──

export async function uploadAttachment(
  file: File,
): Promise<{ id: number; fileName: string; url: string; size: number }> {
  const formData = new FormData()
  formData.append('file', file)
  const res = await fetch(`${BASE_URL}/api/attachments`, {
    method: 'POST',
    body: formData,
  })
  if (!res.ok) throw new Error(`Upload ${res.status}`)
  return res.json()
}

export interface AttachmentInfo {
  id: number
  fileName: string
  size: number
  url: string
  isImage: boolean
}

export async function fetchAttachmentInfos(ids: number[]): Promise<AttachmentInfo[]> {
  if (ids.length === 0) return []
  return request<AttachmentInfo[]>(`/api/attachments/info?ids=${ids.join(',')}`)
}

// ── MCP Servers ──

export interface McpServer {
  id: number
  name: string
  endpoint: string
  transportType: string
  authType: string
  enable: boolean
  sort: number
  remark?: string
}

export async function fetchMcpServers(): Promise<McpServer[]> {
  return request<McpServer[]>('/api/mcp/servers')
}

export async function toggleMcpServer(id: number, enabled: boolean): Promise<void> {
  await request<void>(`/api/mcp/servers/${id}`, {
    method: 'PUT',
    body: JSON.stringify({ enable: enabled }),
  })
}

// ── User Profile ──

export interface UserProfile {
  nickname: string
  account: string
  avatar?: string
  role?: string
  roles?: Array<{ name: string; isSystem: boolean }>
  department?: string
  email?: string
  mobile?: string
  remark?: string
}

export async function fetchUserProfile(): Promise<UserProfile> {
  return request<UserProfile>('/api/user/profile')
}

// ── Data Management ──

export async function exportUserData(): Promise<Blob> {
  const res = await fetch(`${BASE_URL}/api/user/data/export`)
  if (!res.ok) throw new Error(`Export ${res.status}`)
  return res.blob()
}

export async function clearUserData(): Promise<void> {
  await request<void>('/api/user/data/clear', { method: 'DELETE' })
}

export async function importUserData(file: File): Promise<{ imported: number }> {
  const form = new FormData()
  form.append('file', file)
  const res = await fetch(`${BASE_URL}/api/user/data/import`, { method: 'POST', body: form })
  if (!res.ok) throw new Error(`Import ${res.status}`)
  return res.json()
}

// ── Presets ──

export interface Preset {
  id: number
  name: string
  modelId: number
  modelName?: string
  skillCode?: string
  systemPrompt?: string
  prompt?: string
  thinkingMode: number
  isDefault: boolean
  sort: number
}

export async function fetchPresets(): Promise<Preset[]> {
  return request<Preset[]>('/api/presets')
}

export async function createPreset(data: Omit<Preset, 'id' | 'modelName'>): Promise<Preset> {
  return request<Preset>('/api/presets', { method: 'POST', body: JSON.stringify(data), headers: { 'Content-Type': 'application/json' } })
}

export async function updatePreset(id: number, data: Omit<Preset, 'id' | 'modelName'>): Promise<Preset> {
  return request<Preset>(`/api/presets/${id}`, { method: 'PUT', body: JSON.stringify(data), headers: { 'Content-Type': 'application/json' } })
}

export async function deletePreset(id: number): Promise<void> {
  await request<void>(`/api/presets/${id}`, { method: 'DELETE' })
}

// ── Usage Statistics ──

export interface UsageSummary {
  conversations: number
  messages: number
  inputTokens: number
  outputTokens: number
  totalTokens: number
  cachedInputTokens?: number
  cacheHitRate?: number
  lastActiveTime?: string
}

export interface DailyUsage {
  date: string
  calls: number
  inputTokens: number
  outputTokens: number
  totalTokens: number
  cachedInputTokens?: number
  cacheHitRate?: number
}

export interface ModelUsage {
  modelId: number
  calls: number
  totalTokens: number
}

export async function fetchUsageSummary(): Promise<UsageSummary> {
  return request<UsageSummary>('/api/usage/summary')
}

export async function fetchDailyUsage(start?: string, end?: string): Promise<DailyUsage[]> {
  const params = new URLSearchParams()
  if (start) params.set('start', start)
  if (end) params.set('end', end)
  const qs = params.toString()
  return request<DailyUsage[]>(`/api/usage/daily${qs ? '?' + qs : ''}`)
}

export async function fetchModelUsage(): Promise<ModelUsage[]> {
  return request<ModelUsage[]>('/api/usage/models')
}

// ── System Config ──

export interface SuggestedQuestion {
  title?: string
  question: string
  icon?: string
  color?: string
}

export interface SystemConfig {
  appName: string
  siteTitle: string
  /** Logo地址。欢迎页自定义Logo图片URL，为空时显示默认图标 */
  logoUrl?: string
  /** 品牌主色 HEX。空值时前端使用默认 #5B5BFF */
  themeColor?: string
  /** 品牌渐变（两个 HEX 逗号分隔，如 "#5B5BFF,#8B5CF6"）。空值时使用默认蓝紫渐变 */
  brandGradient?: string
  /** 欢迎语。欢迎页大标题，空值时前端使用默认文案 */
  welcomeMessage?: string
  /** 欢迎副标题。欢迎页大标题下方的引导文案，空值时前端使用默认文案 */
  welcomeSubtitle?: string
  /** 客服文本。侧边栏或悬浮球中显示的帮助链接文字，为空时不展示 */
  supportText?: string
  /** 客服链接。点击客服文本跳转的 URL */
  supportUrl?: string
  /** 客服入口位置。0=不显示，1=侧边栏底部，2=新对话按钮下方，3=悬浮球 */
  supportPosition?: number
  /** 错误引导文案。对话生成出错时在错误信息下方显示的引导内容，为空时不追加 */
  errorGuidance?: string
  /** 分享链接默认有效期（分钟），0 表示永不过期 */
  shareExpireMinutes?: number
  suggestedQuestions: SuggestedQuestion[]
}

export async function fetchSystemConfig(): Promise<SystemConfig> {
  return request<SystemConfig>('/api/system/config')
}

// ── System Settings (admin only) ──

export interface SystemSettings {
  // 站点配置
  name: string
  siteTitle: string
  logoUrl: string
  /** 全局系统指令。注入每一个用户的每一次对话，置于模型指令之后作为兜底行为准则 */
  systemInstruction: string
  /** 欢迎语。欢迎页大标题，空值时前端使用默认文案 */
  welcomeMessage: string
  /** 欢迎副标题。欢迎页大标题下方的引导文案，空值时前端使用默认文案 */
  welcomeSubtitle: string
  /** 客服文本。侧边栏或悬浮球中显示的帮助链接文字，为空时不展示 */
  supportText: string
  /** 客服链接。点击客服文本跳转的 URL */
  supportUrl: string
  /** 客服入口位置。0=不显示，1=侧边栏底部，2=新对话按钮下方，3=悬浮球 */
  supportPosition: number
  autoGenerateTitle: boolean
  /** 错误引导文案。对话生成出错时在错误信息下方显示的引导内容，为空时不追加 */
  errorGuidance: string
  // 对话默认
  defaultModel: number
  defaultThinkingMode: number
  defaultContextRounds: number
  enableUserIsolation: boolean
  /** 重排序模型编码。CrossEncoder 二次精排场景使用，为空时跳过重排 */
  rerankModel: string
  // 上传与分享
  maxAttachmentSize: number
  allowedExtensions: string
  defaultImageSize: string
  shareExpireMinutes: number
  allowAnonymousShare: boolean
  // 网关
  enableGateway: boolean
  gatewayRateLimit: number
  enableGatewayDomainMode: boolean
  // 工具能力
  enableFunctionCalling: boolean
  /** 启用 MCP 工具调用 */
  enableMcp: boolean
  toolSlotLimit: number
  toolResultMaxChars: number
  toolMaxIterations: number
  skillBudgetChars: number
  /** SQL查询允许的非查询操作。逗号分隔，默认允许 INSERT 和 UPDATE；SELECT/WITH 始终允许 */
  querySqlAllowedOperations: string
  // 系统功能
  enableUsageStats: boolean
  enableSuggestedQuestionCache: boolean
  backgroundGeneration: boolean
  maxMessagesPerMinute: number
  // 学习记忆
  enableAutoLearning: boolean
  lightweightModel: string
  embedModel: string
  minLearningContentLength: number
}

export interface ModelOption {
  id: number
  name: string
  isChatModel?: boolean
}

export interface SystemSettingsWithModels extends SystemSettings {
  models: ModelOption[]
}

export async function fetchSystemSettings(): Promise<SystemSettingsWithModels> {
  return request<SystemSettingsWithModels>('/api/system/settings')
}

export async function saveSystemSettings(data: Partial<SystemSettings>): Promise<void> {
  return request<void>('/api/system/settings', { method: 'PUT', body: JSON.stringify(data) })
}

// ── Skills ──

export interface Skill {
  id: number
  code: string
  name: string
  icon?: string
  category?: string
  description?: string
  isSystem: boolean
  type?: string
}

export async function fetchAllSkills(category?: string): Promise<Skill[]> {
  const params = category ? `?category=${encodeURIComponent(category)}` : ''
  return request<Skill[]>(`/api/skills${params}`)
}

export async function fetchUserSkills(): Promise<Skill[]> {
  return request<Skill[]>('/api/user/skills')
}

export async function fetchSkillCategories(): Promise<Record<string, string>> {
  return request<Record<string, string>>('/api/skills/categories')
}

export async function fetchMentionSkills(keyword?: string, limit = 20): Promise<Skill[]> {
  const params = new URLSearchParams()
  if (keyword) params.set('keyword', keyword)
  if (limit !== 20) params.set('limit', String(limit))
  const qs = params.toString()
  return request<Skill[]>(`/api/skills/mention${qs ? '?' + qs : ''}`)
}

export async function setConversationSkill(conversationId: string, skillId: number): Promise<void> {
  await request<void>(`/api/conversations/${conversationId}/skill`, {
    method: 'PUT',
    body: JSON.stringify({ skillId }),
  })
}

// SkillInfo / AgentInfo 类型别名，兼容 StarChat 共享组件
export type SkillInfo = Skill

export interface AgentInfo {
  id: number
  code: string
  name: string
  icon?: string
  category?: string
  description?: string
}

export async function fetchAgents(category?: string): Promise<AgentInfo[]> {
  const params = category ? `?category=${encodeURIComponent(category)}` : ''
  return request<AgentInfo[]>(`/api/agents${params}`)
}

// ── Memory ──

export interface MemoryItem {
  id: string
  category: string
  key: string
  value: string
  confidence: number
  enable: boolean
  createTime: string
  updateTime: string
}

export interface MemoryList {
  total: number
  pageIndex: number
  pageSize: number
  items: MemoryItem[]
}

export async function fetchMemories(pageIndex = 1, pageSize = 20, category?: string): Promise<MemoryList> {
  const params = new URLSearchParams({ pageIndex: String(pageIndex), pageSize: String(pageSize) })
  if (category) params.set('category', category)
  return request<MemoryList>(`/api/memory?${params}`)
}

export async function addMemory(data: { category?: string; key: string; value: string; confidence?: number }): Promise<{ success: boolean; id: string }> {
  return request(`/api/memory`, {
    method: 'POST',
    body: JSON.stringify(data),
  })
}

export async function updateMemory(id: string, data: { value?: string; confidence?: number; category?: string; enable?: boolean }): Promise<void> {
  await request<void>(`/api/memory/${id}`, {
    method: 'PUT',
    body: JSON.stringify(data),
  })
}

export async function deleteMemory(id: string): Promise<void> {
  await request<void>(`/api/memory/${id}`, { method: 'DELETE' })
}

// ── Image Editing ──

export interface ImageEditResult {
  created: number
  data: { revised_prompt?: string; content?: string }[]
}

export async function editImage(
  image: Blob,
  prompt: string,
  model: string,
  mask?: Blob,
  size?: string,
): Promise<ImageEditResult> {
  const formData = new FormData()
  formData.append('image', image, 'image.png')
  formData.append('prompt', prompt)
  formData.append('model', model)
  if (mask) formData.append('mask', mask, 'mask.png')
  if (size) formData.append('size', size)
  return request<ImageEditResult>('/api/images/edits', {
    method: 'POST',
    body: formData,
  })
}

// ── AppKey Management ──

export interface AppKeyItem {
  id: number
  name: string
  secretMask: string
  enable: boolean
  models: string | null
  expireTime: string | null
  lastCallTime: string
  createTime: string
}

export interface AppKeyCreateResult {
  id: number
  name: string
  secret: string
  createTime: string
}

export async function fetchAppKeys(): Promise<AppKeyItem[]> {
  return request<AppKeyItem[]>('/api/appkeys')
}

export async function createAppKey(data: {
  name: string
  expireTime?: string
  models?: string
}): Promise<AppKeyCreateResult> {
  return request<AppKeyCreateResult>('/api/appkeys', {
    method: 'POST',
    body: JSON.stringify(data),
  })
}

export async function updateAppKey(
  id: number,
  data: { name?: string; enable?: boolean; expireTime?: string; models?: string },
): Promise<AppKeyItem> {
  return request<AppKeyItem>(`/api/appkeys/${id}`, {
    method: 'PUT',
    body: JSON.stringify(data),
  })
}

export async function deleteAppKey(id: number): Promise<void> {
  await request<void>(`/api/appkeys/${id}`, { method: 'DELETE' })
}


// -- Providers & Models Management (admin only) --

export async function fetchProviders(): Promise<import('@/types').ProviderItem[]> {
  return request<import('@/types').ProviderItem[]>('/api/providers')
}

export async function updateProvider(
  id: number,
  data: { enable?: boolean; apiKey?: string; remark?: string },
): Promise<import('@/types').ProviderItem> {
  return request<import('@/types').ProviderItem>(`/api/providers/${id}`, {
    method: 'PUT',
    body: JSON.stringify(data),
  })
}

export async function refreshProviderModels(id: number): Promise<void> {
  await request<void>(`/api/providers/${id}/refresh`, { method: 'POST' })
}

export async function fetchModelsManage(): Promise<import('@/types').ModelManageItem[]> {
  return request<import('@/types').ModelManageItem[]>('/api/models/manage')
}

export async function updateModelSettings(
  id: number,
  data: {
    enable?: boolean
    contextLength?: number
    supportThinking?: boolean
    supportFunction?: boolean
    supportVision?: boolean
    supportAudio?: boolean
    supportImage?: boolean
    supportVideo?: boolean
    locked?: boolean
  },
): Promise<void> {
  await request<void>(`/api/models/${id}/settings`, {
    method: 'PUT',
    body: JSON.stringify(data),
  })
}
