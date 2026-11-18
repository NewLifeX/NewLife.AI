import { expect, Page } from '@playwright/test'

/** E2E 登录账号。由 e2e/seed-user.ps1 在开发库中创建/重置 */
export const E2E_USER = process.env.E2E_USER ?? 'e2e'
export const E2E_PASSWORD = process.env.E2E_PASSWORD ?? 'E2ePass!2026'

/** 实时对话使用的模型显示名。需为已配置可用密钥的对话模型 */
export const E2E_MODEL = process.env.E2E_MODEL ?? 'Qwen3.6 Flash'

/** 通过 Cube 登录页登录，并进入 /chat */
export async function login(page: Page) {
  await page.goto('/Admin/User/Login?r=%2Fchat')
  await page.fill('#username', E2E_USER)
  await page.fill('#password', E2E_PASSWORD)
  await page.click('#login-btn')
  await page.waitForURL(url => !url.pathname.startsWith('/Admin/User/Login'), { timeout: 60_000 })
}

/** 打开聊天首页并等待输入框出现 */
export async function openChat(page: Page) {
  await page.goto('/chat')
  await expect(page.locator('textarea[placeholder="发消息..."]')).toBeVisible({ timeout: 30_000 })
}

/** 新建会话，等待欢迎页出现 */
export async function newChat(page: Page) {
  await openChat(page)
  const button = page.getByRole('button', { name: /新对话/ }).first()
  if (await button.isVisible().catch(() => false)) await button.click()
  await expect(page.getByText('有什么我能帮你的吗？')).toBeVisible({ timeout: 15_000 })
}

/** 在模型选择器中选中指定模型（已是当前模型时直接返回） */
export async function selectModel(page: Page, model = E2E_MODEL) {
  const header = page.locator('main button:has-text("expand_more")').first()
  await expect(header).toBeVisible()

  const current = await header.innerText()
  if (current.includes(model)) return

  await header.click()
  // 下拉项渲染在浮层（可能挂到 body），不能限定在 main 内
  const item = page.locator(`button.w-full:has-text("${model}")`).first()
  await expect(item).toBeVisible({ timeout: 15_000 })
  await item.click()
  await expect(header).toContainText(model, { timeout: 15_000 })
}

/** 输入并发送一条消息 */
export async function sendMessage(page: Page, text: string) {
  const box = page.locator('textarea[placeholder="发消息..."]')
  await box.fill(text)
  await box.press('Enter')
}

/** 已完成回复的助手消息集合（以操作栏 refresh 按钮为标志） */
export function assistantMessages(page: Page) {
  return page.locator('main div.group.w-full').filter({ has: page.getByRole('button', { name: 'refresh' }) })
}

/** 流式进行中的停止按钮（ico 字体文本为 stop，无 aria-label，不能用 getByRole 名称匹配） */
function stopButton(page: Page) {
  return page.getByTestId('chat-input').locator('button:has-text("stop")')
}

/**
 * 等待第 count 条助手消息流式结束并渲染出内容。
 * 仅看 stop 按钮会与“流尚未开始”竞争，因此同时要求消息内出现正文容器（.prose，流式中后才挂载）。
 */
export async function waitForAssistant(page: Page, count = 1) {
  await expect(assistantMessages(page)).toHaveCount(count, { timeout: 150_000 })

  const message = assistantMessages(page).nth(count - 1)
  await expect
    .poll(
      async () => {
        const streaming = await stopButton(page).count()
        const rendered = await message.locator('.prose').count()
        return streaming === 0 && rendered > 0
      },
      { timeout: 150_000, intervals: [500, 1000, 2000] },
    )
    .toBe(true)

  return await message.innerText()
}

/** 通过 API 删除当前会话，避免用例数据残留在开发库 */
export async function cleanupConversation(page: Page) {
  const match = page.url().match(/\/chat\/(\d+)/)
  if (match) await page.request.delete(`/api/conversations/${match[1]}`)
}
