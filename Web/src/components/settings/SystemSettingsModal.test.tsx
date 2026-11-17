import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { act } from 'react'
import { createRoot, type Root } from 'react-dom/client'
import i18n from '@/i18n'
import * as api from '@/lib/api'
import { SystemSettingsModal } from './SystemSettingsModal'
import { defaultSettings } from './systemSettingsDefaults'

vi.mock('@/lib/api', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/lib/api')>()
  return {
    ...actual,
    fetchSystemSettings: vi.fn(),
    saveSystemSettings: vi.fn(),
  }
})

const mockedFetch = vi.mocked(api.fetchSystemSettings)

describe('SystemSettingsModal', () => {
  let container: HTMLDivElement
  let root: Root

  beforeEach(() => {
    container = document.createElement('div')
    document.body.appendChild(container)
    root = createRoot(container)
  })

  afterEach(async () => {
    await act(async () => root.unmount())
    container.remove()
  })

  it('加载成功后渲染设置弹窗与全部 Tab', async () => {
    mockedFetch.mockResolvedValue({ ...defaultSettings, models: [] })

    await act(async () => {
      root.render(<SystemSettingsModal open onClose={() => {}} />)
    })
    await act(async () => {})

    const dialog = document.querySelector('[role="dialog"]')
    expect(dialog).not.toBeNull()

    const text = document.body.textContent ?? ''
    expect(text).toContain(i18n.t('systemSettings.tabs.gateway'))
    expect(text).toContain(i18n.t('systemSettings.tabs.tools'))
    expect(text).toContain(i18n.t('systemSettings.tabs.learning'))
  })

  it('加载失败时禁用保存按钮，避免默认值覆盖后端配置', async () => {
    mockedFetch.mockRejectedValue(new Error('load failed'))

    await act(async () => {
      root.render(<SystemSettingsModal open onClose={() => {}} />)
    })
    await act(async () => {})

    const saveText = i18n.t('common.save')
    const saveButton = Array.from(document.querySelectorAll('button')).find(
      (button) => button.textContent?.trim() === saveText,
    )
    expect(saveButton).toBeDefined()
    expect(saveButton?.disabled).toBe(true)
  })
})
