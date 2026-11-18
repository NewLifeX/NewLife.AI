import { test as setup, expect } from '@playwright/test'
import { fileURLToPath } from 'node:url'
import { login, openChat } from './helpers'

const authFile = fileURLToPath(new URL('./.auth/user.json', import.meta.url))

setup('登录并保存会话状态', async ({ page }) => {
  await login(page)
  await openChat(page)
  await expect(page.locator('textarea[placeholder="发消息..."]')).toBeVisible()

  // 清理该测试账号的历史会话，避免失败用例留下的数据影响后续断言（只影响 e2e 账号）
  const res = await page.request.get('/api/conversations?pageIndex=1&pageSize=100')
  if (res.ok()) {
    const data = await res.json()
    for (const item of data.items ?? []) await page.request.delete(`/api/conversations/${item.id}`)
  }

  await page.context().storageState({ path: authFile })
})
