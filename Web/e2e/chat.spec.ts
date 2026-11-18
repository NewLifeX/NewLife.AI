import { test, expect } from '@playwright/test'
import fs from 'node:fs'
import { assistantMessages, cleanupConversation, E2E_MODEL, newChat, openChat, selectModel, sendMessage, waitForAssistant } from './helpers'

// ChatAI Web 端到端测试。需要真实可用的对话模型（默认 Qwen3.6 Flash），用于验证流式回复与多轮上下文。
// 会话在用例结束时通过 API 删除，避免污染开发库。

test.describe('聊天界面', () => {
  test('未登录访问聊天页时跳转登录页', async ({ browser }) => {
    const context = await browser.newContext({ storageState: { cookies: [], origins: [] } })
    const page = await context.newPage()

    await page.goto('/chat')

    await expect(page).toHaveURL(/\/Admin\/User\/Login/, { timeout: 30_000 })
    await expect(page.locator('#username')).toBeVisible()
    await context.close()
  })

  test('登录后展示空状态、推荐问题与输入框', async ({ page }) => {
    await openChat(page)

    await expect(page.getByText('有什么我能帮你的吗？')).toBeVisible()
    await expect(page.getByRole('button', { name: /新对话/ })).toBeVisible()
    await expect(page.getByRole('button', { name: '附件' })).toBeVisible()
    await expect(page.locator('textarea[placeholder="发消息..."]')).toBeVisible()
  })

  test('可以切换对话模型', async ({ page }) => {
    await newChat(page)

    await selectModel(page, E2E_MODEL)

    await expect(page.locator('main button:has-text("expand_more")').first()).toContainText(E2E_MODEL)
  })
})

test.describe('文字对话', () => {
  test('单轮：发送消息收到模型回复', async ({ page }) => {
    await newChat(page)
    await selectModel(page)

    await sendMessage(page, '只输出这个标记，不要输出其它任何内容：E2E-OK-2468')
    const text = await waitForAssistant(page, 1)

    expect(text).toContain('E2E-OK-2468')
    await cleanupConversation(page)
  })

  test('多轮：第二轮能引用第一轮内容', async ({ page }) => {
    await newChat(page)
    await selectModel(page)

    await sendMessage(page, '请记住数字 42。只回答：收到')
    await waitForAssistant(page, 1)

    await sendMessage(page, '刚才让你记住的数字是多少？只回答数字本身')
    const text = await waitForAssistant(page, 2)

    expect(text).toContain('42')
    await cleanupConversation(page)
  })

  test('会话在刷新后保留且消息不丢失', async ({ page }) => {
    await newChat(page)
    await selectModel(page)
    const marker = `E2E-PERSIST-${Date.now()}`

    await sendMessage(page, `只输出这个标记：${marker}`)
    await waitForAssistant(page, 1)
    const url = page.url()

    await page.reload()

    await expect(page).toHaveURL(url)
    await expect(assistantMessages(page)).toHaveCount(1, { timeout: 60_000 })
    await expect(page.locator('main')).toContainText(marker)
    await cleanupConversation(page)
  })
})

test.describe('附件对话', () => {
  test('上传文本附件后模型能读到文件内容', async ({ page }, testInfo) => {
    const filePath = testInfo.outputPath('e2e-attachment.txt')
    fs.writeFileSync(filePath, '项目代号：E2E-ATTACHMENT-7788\n用途：端到端测试附件对话链路\n', 'utf8')

    await newChat(page)
    await selectModel(page)

    const chooserPromise = page.waitForEvent('filechooser')
    await page.getByTestId('chat-input').getByRole('button', { name: '附件' }).click()
    const chooser = await chooserPromise
    await chooser.setFiles(filePath)

    await expect(page.getByText('e2e-attachment.txt').first()).toBeVisible({ timeout: 30_000 })

    await sendMessage(page, '附件里的项目代号是什么？只输出代号本身')
    const text = await waitForAssistant(page, 1)

    expect(text).toContain('E2E-ATTACHMENT-7788')
    await cleanupConversation(page)
  })
})
