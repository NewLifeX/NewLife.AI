import { defineConfig, devices } from '@playwright/test'

const baseURL = process.env.E2E_BASE_URL ?? 'http://127.0.0.1:5199'
// 可选：使用本机已安装的浏览器通道（chrome/msedge）。默认使用 Playwright 自带 Chromium。
// 本机已装 Chrome 但 Playwright 浏览器版本不匹配时可设 E2E_CHANNEL=chrome。
const channel = process.env.E2E_CHANNEL

// ChatAI 端到端测试。默认自动拉起已构建的 Release 程序；已有实例在跑时直接复用。
// 前置：dotnet build NewLife.ChatAI\NewLife.ChatAI.csproj -c Release，并执行一次 e2e/seed-user.ps1 准备测试账号。
export default defineConfig({
  testDir: './e2e',
  timeout: 180_000,
  expect: { timeout: 30_000 },
  fullyParallel: false,
  workers: 1,
  retries: 0,
  reporter: [['list']],
  use: {
    baseURL,
    ...(channel ? { channel } : {}),
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
    actionTimeout: 30_000,
  },
  projects: [
    { name: 'setup', testMatch: /auth\.setup\.ts/ },
    {
      name: 'chromium',
      use: {
        ...devices['Desktop Chrome'],
        storageState: 'e2e/.auth/user.json',
      },
      dependencies: ['setup'],
    },
  ],
  webServer: process.env.E2E_BASE_URL
    ? undefined
    : {
        command: `..\\Bin\\Web\\net10.0\\ChatAI.exe --urls ${baseURL}`,
        cwd: '..\\NewLife.ChatAI',
        url: `${baseURL}/api/health`,
        reuseExistingServer: true,
        timeout: 180_000,
        stdout: 'ignore',
        stderr: 'pipe',
      },
})
