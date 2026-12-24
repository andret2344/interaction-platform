import { defineConfig } from '@playwright/test'

export default defineConfig({
  testDir: './e2e',
  workers: 1,
  timeout: 55_000,
  expect: { timeout: 9_000 },
  reporter: './e2e/reporter.ts',
  preserveOutput: 'never',
  use: {
    baseURL: 'http://127.0.0.1:5173',
    launchOptions: { executablePath: process.env.PLAYWRIGHT_CHROMIUM_EXECUTABLE_PATH || undefined },
    viewport: { width: 1440, height: 900 },
    trace: 'off', video: 'off', screenshot: 'off',
  },
  testIgnore: [
    ...(process.env.IP_ISOLATED_TRAY === '1' ? [] : ['**/native.spec.ts']),
    ...(process.env.IP_TEST_PWA === '1' ? [] : ['**/offline.spec.ts']),
  ],
})
